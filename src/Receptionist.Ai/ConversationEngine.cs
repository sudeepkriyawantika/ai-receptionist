using Receptionist.Abstractions;
using Receptionist.Ai.Tools;
using static Receptionist.Abstractions.Utils;
using static Receptionist.Abstractions.Enums;

namespace Receptionist.Ai;

// The manual tool-calling (ReAct) loop, lifted out of Program so a test can drive it
// with a FAKE ILlmClient instead of a live Azure call and a human at the keyboard.
public sealed class ConversationEngine
{
    private readonly ILlmClient _llm;
    private readonly ToolRegistry _tools;
    private readonly int _maxIterations;
    private readonly Action<string>? _trace;

    public ConversationEngine(
        ILlmClient llm,
        ToolRegistry tools,
        int maxIterations = 5,
        Action<string>? trace = null)
    {
        _llm = llm;
        _tools = tools;
        _maxIterations = maxIterations;
        _trace = trace;
    }

    // Run ONE caller turn to completion. `history` is mutated in place (assistant + tool
    // messages appended), exactly as your Program loop does today.
    public async Task<string> RunTurnAsync(List<LlmMessage> history, CancellationToken ct)
    {
        var options = new LlmRequestOptions(
            Temperature: 0.2f,
            MaxOutputTokens: 300,
            Tools: _tools.Definitions);

        for (int iteration = 1; iteration <= _maxIterations; iteration++)
        {
            LlmToolCompletion completion = await _llm.CompleteChatAsync(history, options, ct);

            // (CASE 1 — no tool calls): if completion.ToolCalls is empty, the model
            //   produced its FINAL answer. Append it to history as an Assistant message
            //   (content = completion.Text ?? "") and return that text.
            if (completion.ToolCalls is null || completion.ToolCalls.Count == 0)
            {
                // CASE 1 — no tool calls: the model produced its FINAL answer.
                string finalAnswer = completion.Text ?? "";
                history.Add(new LlmMessage(LlmRole.Assistant, finalAnswer));
                return finalAnswer;
            }

            // (CASE 2a — the model wants tools): append an Assistant message that carries
            //   completion.ToolCalls (content = completion.Text ?? ""). This MUST come before the
            //   tool results — the API rejects a tool result with no preceding tool-call message.
            history.Add(new LlmMessage(LlmRole.Assistant, completion.Text ?? "", ToolCalls: completion.ToolCalls));

            // (CASE 2b): foreach call in completion.ToolCalls:
            //     - (optional, but do it) print a trace line, e.g.
            //         Console.WriteLine($"   [tool -> {call.Name} {call.ArgumentsJson}]");
            //     - run it:   string result = await toolRegistry.InvokeAsync(call.Name, call.ArgumentsJson, ct);
            //     - print:    Console.WriteLine($"   [tool <- {result}]");
            //     - append a Tool message:  new LlmMessage(LlmRole.Tool, result, ToolCallId: call.Id)
            //   Then let the for-loop continue so the model sees the results and decides again.
            foreach (var call in completion.ToolCalls)
            {
                _trace?.Invoke($"   [tool -> {call.Name} {call.ArgumentsJson}]");
                string result = await _tools.InvokeAsync(call.Name, call.ArgumentsJson, ct);
                _trace?.Invoke($"   [tool <- {result}]");
                history.Add(new LlmMessage(LlmRole.Tool, result, ToolId: call.Id));
            }
        }

        // safety cap hit — return a graceful fallback sentence.
        return "I'm sorry, but I seem to be having trouble understanding your request. Could you please rephrase or provide more details?";
    }
}