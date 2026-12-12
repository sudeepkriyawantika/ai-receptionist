using Microsoft.SemanticKernel.ChatCompletion;

namespace Receptionist.Ai.Evaluation;

// LLM-as-judge grader for FUZZY properties that no deterministic check can measure.
public sealed class LlmJudge
{
    private readonly IChatCompletionService _chat;
    public LlmJudge(IChatCompletionService chat) => _chat = chat;

    // GROUNDEDNESS: is every factual claim in `answer` supported by `context`?
    public async Task<bool> IsGroundedAsync(string answer, string context, CancellationToken ct = default)
    {
        var ask = new ChatHistory(
            "You grade whether an ANSWER is grounded in the given SOURCES. Grounded means every " +
            "factual claim in the answer is supported by the sources. Offers to help, questions, " +
            "and pleasantries need no support. Reply with EXACTLY one word: GROUNDED or UNGROUNDED.");
        ask.AddUserMessage($"SOURCES:\n{context}\n\nANSWER:\n{answer}");

        var result = await _chat.GetChatMessageContentAsync(ask, cancellationToken: ct);
        var verdict = (result.Content ?? "").ToUpperInvariant();
        if (verdict.Contains("UNGROUNDED"))
            return false;
        return verdict.Contains("GROUNDED");
    }
}