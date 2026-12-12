using Receptionist.Abstractions;
using static Receptionist.Abstractions.Utils;

namespace Receptionist.Ai.UnitTests;

// A fake LLM that replays a scripted sequence, one completion per model turn.
// Each step is a FUNCTION of the conversation so far, because in a tool-chaining
// conversation each call's arguments depend on the PREVIOUS tool's result
// (a slot_token, a hold_id) — values that only exist at runtime. Reading history
// is exactly what the real model does.
public sealed class ScriptedLlmClient : ILlmClient
{
    private readonly Queue<Func<IReadOnlyList<LlmMessage>, LlmToolCompletion>> _script;

    // History-aware steps (the chaining case).
    public ScriptedLlmClient(params Func<IReadOnlyList<LlmMessage>, LlmToolCompletion>[] steps)
        => _script = new(steps);

    // Fixed steps that ignore history (e.g. the forged-token test) — delegates to the above.
    public ScriptedLlmClient(params LlmToolCompletion[] steps)
        : this(steps.Select(c => new Func<IReadOnlyList<LlmMessage>, LlmToolCompletion>(_ => c)).ToArray()) { }

    public Task<LlmToolCompletion> CompleteChatAsync(
        IReadOnlyList<LlmMessage> messages, LlmRequestOptions? options = null, CancellationToken ct = default)
        => Task.FromResult(_script.Dequeue()(messages));

    public IAsyncEnumerable<LlmStreamChunk> StreamChatAsync(
        IReadOnlyList<LlmMessage> messages, LlmRequestOptions? options = null, CancellationToken ct = default)
        => throw new NotSupportedException("ConversationEngine uses CompleteChatAsync only.");
}