using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;

using System.Runtime.CompilerServices; 
using System.Text;
using static Receptionist.Abstractions.Utils;

using Receptionist.Ai.Guardrails;
using Receptionist.Ai.CallLog;

namespace Receptionist.Ai;

public sealed class SkConversationEngine
{
    private readonly Kernel _kernel;
    private readonly IChatCompletionService _chat;
    private readonly SlidingWindowMemory? _memory;
    private readonly IReadOnlyList<IInputGuardrail> _inputGuards;
    private readonly IReadOnlyList<IOutputGuardrail> _outputGuards;
    private readonly SentenceChunker _chunker = new();

    public SkConversationEngine(Kernel kernel, SlidingWindowMemory? memory = null, IReadOnlyList<IInputGuardrail>? inputGuards = null, IReadOnlyList<IOutputGuardrail>? outputGuards = null)
    {
        _kernel = kernel;
        _chat = kernel.GetRequiredService<IChatCompletionService>();
        _memory = memory;
        _inputGuards = inputGuards ?? Array.Empty<IInputGuardrail>();
        _outputGuards = outputGuards ?? Array.Empty<IOutputGuardrail>();
    }

    public async Task<string> RunTurnAsync(ChatHistory history, CancellationToken ct = default)
    {
        // Get this turn's caller text — the last message's .Content (history[^1].Content ?? "").
        var userInput = history.LastOrDefault()?.Content ?? "";
        // Run each input guardrail; on the FIRST one that returns !Allowed:
        //          - append its SafeResponse to history as an assistant message
        //            (history.AddAssistantMessage(result.SafeResponse!)) so the transcript stays coherent,
        //          - optionally trace the Reason,
        //          - return result.SafeResponse!  (we never call the model — short-circuit).
        foreach (var guard in _inputGuards)
        {
            var result = await guard.CheckAsync(userInput, ct);
            if (!result.Allowed)
            {
                history.AddAssistantMessage(result.SafeResponse!);
                // trace?.Invoke($"[guardrail blocked: {result.Reason}]");
                return result.SafeResponse!;
            }
        }

        if (_memory is not null)
            await _memory.ReduceAsync(history, ct);
        var settings = new OpenAIPromptExecutionSettings
        {
            Temperature = 0.2,
            MaxTokens = 300,

            // THIS one line replaces your entire for-loop. With Auto(), SK calls the model,
            // sees the tool calls, binds the JSON args to your [KernelFunction] parameters,
            // invokes them, feeds the results back, and loops — all inside the single
            // GetChatMessageContentAsync call below — until the model returns a plain answer.
            FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
        };

        var reply = await _chat.GetChatMessageContentAsync(history, settings, _kernel, ct);
        
        string replyText = reply.Content ?? "";
        // 4. Run output guardrails on replyText. On the first !Allowed:
        //    set replyText = result.SafeResponse!  and remember we blocked.
        bool blocked = false;
        foreach (var guard in _outputGuards)
        {
            var result = await guard.CheckAsync(replyText, ct);
            if (!result.Allowed) 
            { 
                replyText = result.SafeResponse!; 
                blocked = true; 
                break; 
            }
        }

        // 5. If blocked, add the SAFE reply to history (NOT the model's bad one — otherwise next
        //    turn the model sees its own violation and may double down). Else keep the original
        //    reply object (it carries metadata).
        if (blocked)
            history.AddAssistantMessage(replyText);
        else
            history.Add(reply);

        return replyText;
    }

    public async IAsyncEnumerable<string> RunTurnStreamingAsync(
        ChatHistory history,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var userInput = history.LastOrDefault()?.Content ?? "";

        foreach (var guard in _inputGuards)
        {
            var result = await guard.CheckAsync(userInput, ct);
            if (!result.Allowed)
            {
                history.AddAssistantMessage(result.SafeResponse!);
                yield return result.SafeResponse!;
                yield break;
            }
        }

        if (_memory is not null) await _memory.ReduceAsync(history, ct);

        var settings = new OpenAIPromptExecutionSettings
        {
            Temperature = 0.2,
            MaxTokens = 300,
            FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()   // tools still auto-invoke mid-stream
        };

        var spoken = new StringBuilder();

        await foreach (SentenceChunk piece in _chunker.ChunkAsync(StreamSk(history, settings, ct), ct))
        {
            if (string.IsNullOrEmpty(piece.Sentence)) continue;   // final usage/finish-reason marker — skip
            string sentence = piece.Sentence!;

            // (OPTIONAL, read teaching note #2): per-sentence OUTPUT check.
            //   Prefer a CHEAP synchronous check here, NOT the LLM _outputGuards (one LLM
            //   call per sentence defeats the point). If a sentence is blocked, yield a safe
            //   line, record it as the spoken text, and stop pulling more sentences.
            spoken.Append(sentence).Append(' ');
            yield return sentence;
        }

        history.AddAssistantMessage(spoken.ToString().Trim());
    }

    // Adapter: SK's streaming updates -> the LlmStreamChunk shape your SentenceChunker already eats.
    private async IAsyncEnumerable<LlmStreamChunk> StreamSk(
        ChatHistory history, OpenAIPromptExecutionSettings settings,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var update in _chat.GetStreamingChatMessageContentsAsync(history, settings, _kernel, ct))
        {
            // Capture token usage into this call's CallRecord. With FunctionChoiceBehavior.Auto()
            // SK makes one model round-trip PER tool-calling iteration + a final text pass, so a
            // usage object can arrive MORE THAN ONCE per turn — AddLlmUsage ACCUMULATES.
            if (update.Metadata is { } meta
                && meta.TryGetValue("Usage", out var u)
                && u is OpenAI.Chat.ChatTokenUsage usage)
            {
                AmbientToolRecorder.Current.Value?.AddLlmUsage(usage.InputTokenCount, usage.OutputTokenCount);
            }

            if (!string.IsNullOrEmpty(update.Content))
                yield return new LlmStreamChunk(update.Content);
        }
    }
}