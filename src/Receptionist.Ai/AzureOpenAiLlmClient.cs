using Azure;
using Azure.AI.OpenAI;
using Microsoft.Extensions.Options;
using OpenAI.Chat;
using Receptionist.Abstractions;
using System.Runtime.CompilerServices;
using static Receptionist.Abstractions.Utils;

namespace Receptionist.Ai;

public sealed class AzureOpenAiLlmClient : ILlmClient
{
    private readonly ChatClient _chatClient;

    public AzureOpenAiLlmClient(IOptions<AzureOpenAiOptions> options)
    {
        AzureOpenAiOptions cfg = options.Value;

        var azureClient = new AzureOpenAIClient(
            new Uri(cfg.Endpoint),
            new AzureKeyCredential(cfg.ApiKey));

        _chatClient = azureClient.GetChatClient(cfg.DeploymentName);
    }

    public async Task<LlmToolCompletion> CompleteChatAsync(IReadOnlyList<LlmMessage> messages,
        LlmRequestOptions? options = null,
        CancellationToken ct = default)
    {
        List<ChatMessage> sdkMessages = messages.Select(ToSdkMessage).ToList();
        var sdkOptions = BuildOptions(options);

        var result = await _chatClient.CompleteChatAsync(sdkMessages, sdkOptions, cancellationToken: ct);
        ChatCompletion completion = result.Value;
        // Gather any text parts (may be empty when the model only wants tool calls).
        string? text = string.Concat(completion.Content.Where(p => p.Kind == ChatMessageContentPartKind.Text).Select(p => p.Text));
        if (string.IsNullOrEmpty(text))
            text = null;

        // Map the SDK's tool calls onto our provider-neutral type
        IReadOnlyList<LlmToolCall> toolCalls = completion.ToolCalls.Select(tc =>
            new LlmToolCall(tc.Id, tc.FunctionName, tc.FunctionArguments?.ToString())).ToList();

        LlmTokenUsage? tokenUsage = completion.Usage is not null? new LlmTokenUsage(completion.Usage.InputTokenCount, 
            completion.Usage.OutputTokenCount) : null;

        return new LlmToolCompletion(text, toolCalls, tokenUsage, completion.FinishReason.ToString());
    }

    public async IAsyncEnumerable<LlmStreamChunk> StreamChatAsync(
        IReadOnlyList<LlmMessage> messages,
        LlmRequestOptions? options = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        // Cast the first branch to ChatMessage so C# infers the common base type
        List<ChatMessage> sdkMessages = messages.Select(msg => msg.Role switch
        {
            Enums.LlmRole.System => (ChatMessage)new SystemChatMessage(msg.Content),
            Enums.LlmRole.User => new UserChatMessage(msg.Content),
            Enums.LlmRole.Assistant => new AssistantChatMessage(msg.Content),
            // ToolChatMessage requires a toolCallId; we'll add that in Module 3
            _ => throw new NotSupportedException($"Unsupported role: {msg.Role}")
        }).ToList();

        var sdkOptions = new ChatCompletionOptions
        {
            Temperature = options?.Temperature ?? 0.2f,
            MaxOutputTokenCount = options?.MaxOutputTokens ?? 150
        };

        // 'await foreach' ensures the underlying async enumerator (HTTP SSE stream) is disposed on cancel/error
        await foreach (StreamingChatCompletionUpdate update in
            _chatClient.CompleteChatStreamingAsync(sdkMessages, sdkOptions, cancellationToken: ct))
        {
            // ContentUpdate is a collection of parts, not a string
            foreach (ChatMessageContentPart part in update.ContentUpdate)
            {
                if (!string.IsNullOrEmpty(part.Text))
                {
                    yield return new LlmStreamChunk(part.Text);
                }
            }

            if (update.Usage is not null || update.FinishReason is not null)
            {
                var tokenUsage = update.Usage is not null
                    ? new LlmTokenUsage(update.Usage.InputTokenCount, update.Usage.OutputTokenCount)
                    : null;

                yield return new LlmStreamChunk(
                    TextDelta: null,
                    TokenUsage: tokenUsage,
                    FinishReason: update.FinishReason?.ToString());
            }
        }
    }

    private static ChatMessage ToSdkMessage(LlmMessage msg) => msg.Role switch
    {
        Enums.LlmRole.System => new SystemChatMessage(msg.Content),
        Enums.LlmRole.User => new UserChatMessage(msg.Content),
        Enums.LlmRole.Assistant => BuildAssistantMessage(msg),
        // A tool-result message must carry the id of the call it answers.
        Enums.LlmRole.Tool => new ToolChatMessage(
            msg.ToolId ?? throw new InvalidOperationException("Tool message requires a ToolId."),
            msg.Content),
        _ => throw new NotSupportedException($"Unsupported role: {msg.Role}")
    };

    // An assistant message may be plain text, or a request to call one or more tools.
    private static AssistantChatMessage BuildAssistantMessage(LlmMessage msg)
    {
        if (msg.ToolCalls is { Count: > 0 })
        {
            IEnumerable<ChatToolCall> sdkCalls = msg.ToolCalls.Select(tc =>
                ChatToolCall.CreateFunctionToolCall(tc.Id, tc.Name, BinaryData.FromString(tc.ArgumentsJson ?? "{}")));

            var message = new AssistantChatMessage(sdkCalls);
            if (!string.IsNullOrEmpty(msg.Content))
            {
                message.Content.Add(ChatMessageContentPart.CreateTextPart(msg.Content));
            }
            return message;
        }

        return new AssistantChatMessage(msg.Content);
    }

    // Build the SDK options, advertising our tool "menu" when we have one.
    private static ChatCompletionOptions BuildOptions(LlmRequestOptions? options)
    {
        var sdkOptions = new ChatCompletionOptions
        {
            Temperature = options?.Temperature ?? 0.2f,
            MaxOutputTokenCount = options?.MaxOutputTokens ?? 150
        };

        if (options?.Tools is { Count: > 0 })
        {
            foreach (LlmToolDefinition tool in options.Tools)
            {
                sdkOptions.Tools.Add(ChatTool.CreateFunctionTool(
                    functionName: tool.Name,
                    functionDescription: tool.Description,
                    functionParameters: BinaryData.FromString(tool.ParametersJsonSchema)));
            }
        }

        return sdkOptions;
    }
}