using static Receptionist.Abstractions.Enums;

namespace Receptionist.Abstractions;

public class Utils
{
    // ---- Messages ---------------------------------------------------------

    // A single message in the conversation.
    //  - For a normal turn, Content holds the text.
    //  - When the ASSISTANT asks to call tools, ToolCalls is set (Content may be empty).
    //  - When WE return a tool's result, Role = Tool, ToolCallId links it back to the
    //    assistant's LlmToolCall.Id, and Content holds the tool's JSON output.
    public sealed record LlmMessage(LlmRole Role, 
        string Content, 
        IReadOnlyList<LlmToolCall>? ToolCalls = null, 
        string? ToolId = null);

    public sealed record LlmRequestOptions(float Temperature = 0.2f, 
        int MaxOutputTokens = 150,
         IReadOnlyList<LlmToolDefinition>? Tools = null);

    public sealed record LlmTokenUsage(int InputTokens, int OutputTokens);

    public sealed record LlmStreamChunk(
        string? TextDelta,
        LlmTokenUsage? TokenUsage = null,
        string? FinishReason = null);

    public sealed record SentenceChunk(
        string? Sentence,
        LlmTokenUsage? TokenUsage = null,
        string? FinishReason = null);

    // ---- Tool calling types ----------------------------------------------

    // What we tell the model a tool IS: a name, a plain-English description, and a
    // JSON Schema string describing its arguments. The model never sees our C# code.
    public sealed record LlmToolDefinition(string Name, 
        string Description, 
        string ParametersJsonSchema);

    // What the model GIVES BACK when it wants a tool run: an id (so the result can be
    // matched to it), the tool name, and the arguments as a JSON string the model wrote.
    public sealed record LlmToolCall(string Id, 
        string Name, 
        string? ArgumentsJson = null);

    // The result of a non-streaming completion. Exactly one of these is the point:
    //  - ToolCalls non-empty -> the model wants us to act (run the tools, feed results back).
    //  - Text non-null       -> the model produced a final spoken answer.
    public sealed record LlmToolCompletion(string? Text, 
        IReadOnlyList<LlmToolCall> ToolCalls, 
        LlmTokenUsage? TokenUsage = null, 
        string? FinishReason = null);
}