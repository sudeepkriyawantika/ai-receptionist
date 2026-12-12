namespace Receptionist.Ai.Voice;

// Decides whether a partial hypothesis heard WHILE THE AGENT IS SPEAKING is a real barge-in
// (caller wants the floor) or just a cough / backchannel to speak over. Pure + unit-testable.
public sealed class BargeInPolicy
{
    // Stored WITHOUT punctuation/hyphens so "mm-hmm" and "uh-huh" match after normalization.
    private static readonly HashSet<string> Backchannels = new(StringComparer.OrdinalIgnoreCase)
    {
        "mm", "mmm", "mmhmm", "mhm", "uhhuh", "uh", "um", "uhm", "hmm", "hm",
        "ah", "oh", "yeah", "yep", "yup", "ok", "okay", "right", "sure", "huh"
    };

    private readonly int _minContentWords;

    public BargeInPolicy(int minContentWords = 1) => _minContentWords = minContentWords;

    public bool ShouldInterrupt(string? partialHypothesis)
    {
        if (string.IsNullOrWhiteSpace(partialHypothesis)) return false;
        
        foreach (var token in partialHypothesis.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var contentToken = new string(token.Where(char.IsLetter).ToArray());
            if (contentToken.Length >= 2 && !Backchannels.Contains(contentToken))
                return true;        // found a content word → barge-in
        }
        
        var contentTokens = partialHypothesis.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(token => new string(token.Where(char.IsLetter).ToArray()))
            .Where(contentToken => contentToken.Length >= 2 && !Backchannels.Contains(contentToken))
            .ToList();
        return contentTokens.Count >= _minContentWords;
    }
}