using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using System.Text;

namespace Receptionist.Ai;

public sealed class SlidingWindowMemory
{
    private readonly IChatCompletionService _chat;
    private readonly string _basePrompt;
    private readonly int _maxUserTurns;
    private string _summary = "";   // running gist of everything evicted so far

    public SlidingWindowMemory(IChatCompletionService chat, string basePrompt, int maxUserTurns = 6)
    {
        _chat = chat;
        _basePrompt = basePrompt;
        _maxUserTurns = maxUserTurns;
    }

    public async Task ReduceAsync(ChatHistory history, CancellationToken ct = default)
    {
        // Collect indices of user messages (m.Role == AuthorRole.User) into a List<int>.
        var userIndices = history.Select((textChat, index) => (m: textChat, i:index)).Where(x => x.m.Role == AuthorRole.User).Select(x => x.i).ToList();

        // If that count <= _maxUserTurns, nothing to evict — return.
        if (userIndices.Count <= _maxUserTurns)
            return;

        // cutIndex = userIndices[userIndices.Count - _maxUserTurns] (first msg to KEEP).
        var cutIndex = userIndices[userIndices.Count - _maxUserTurns];

        // Rrender the messages about to be evicted — history[1] up to (not incl.) cutIndex —
        //    into a plain transcript. 
        string evictedText = history.Skip(1).Take(cutIndex - 1).Select(m => $"{m.Role}: {m.Content}").
            Aggregate(new StringBuilder(), (sb, line) => sb.AppendLine(line)).ToString();

        // Fold the evicted text into the running summary (ONE LLM call):
        //    _summary = await SummarizeAsync(evictedText, ct);
        _summary = await SummarizeAsync(evictedText, ct);

        // NOW drop them: history.RemoveRange(1, cutIndex - 1);
        history.RemoveRange(1, cutIndex - 1);

        // Rewrite the system message so the model still carries the gist
        history[0] = new ChatMessageContent(AuthorRole.System,
            _basePrompt + "\n\n## Earlier in this call (summary)\n" + _summary);
    }

    private async Task<string> SummarizeAsync(string evictedText, CancellationToken ct)
    {
        // A SMALL throwaway history just for this call — never the live conversation.
        var ask = new ChatHistory(
            "You maintain a running summary of a phone call for a receptionist. Given the " +
            "summary so far and new transcript lines, return an UPDATED summary in 3-4 " +
            "sentences. Always preserve caller identity (name, phone), what they want, and any " +
            "decisions or facts already established. Be terse; drop pleasantries.");

        ask.AddUserMessage(
            $"Summary so far:\n{(_summary.Length == 0 ? "(none yet)" : _summary)}\n\n" +
            $"New lines to fold in:\n{evictedText}");

        // Call the model and return its text. Pass NO execution settings so tools can't fire during summarization
        var executionSettings = new PromptExecutionSettings
        {
            FunctionChoiceBehavior = FunctionChoiceBehavior.None()  // no tools during summarization
        };
        var result = await _chat.GetChatMessageContentAsync(ask, cancellationToken: ct, executionSettings: executionSettings);
        return result.Content ?? _summary;
    }
}