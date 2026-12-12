using System.Runtime.CompilerServices;
using System.Text;
using static Receptionist.Abstractions.Utils;

namespace Receptionist.Ai;

public sealed class SentenceChunker
{
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "Dr", "Mr", "Mrs", "Ms", "Prof", "St", "Jr", "Sr", "vs", "etc"
    };

    public async IAsyncEnumerable<SentenceChunk> ChunkAsync(
        IAsyncEnumerable<LlmStreamChunk> chunks,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var buffer = new StringBuilder();
        LlmTokenUsage? finalUsage = null;
        string? finalReason = null;

        await foreach (LlmStreamChunk chunk in chunks.WithCancellation(ct))
        {
            if (!string.IsNullOrEmpty(chunk.TextDelta))
            {
                buffer.Append(chunk.TextDelta);

                // Loop while FindSentenceEnd(buffer) returns a valid end index (> 0):
                //   - Extract sentence = buffer.ToString(0, endIndex).Trim()
                //   - Remove those characters from buffer (buffer.Remove(0, endIndex))
                //   - If !string.IsNullOrEmpty(sentence), yield return new SentenceChunk(sentence)

                int endIndex;
                while ((endIndex = FindSentenceEnd(buffer)) > 0)
                {
                    string sentence = buffer.ToString(0, endIndex).Trim();
                    buffer.Remove(0, endIndex);
                    if (!string.IsNullOrEmpty(sentence))
                    {
                        yield return new SentenceChunk(sentence);
                    }
                }
            }

            if (chunk.TokenUsage is not null) finalUsage = chunk.TokenUsage;
            if (chunk.FinishReason is not null) finalReason = chunk.FinishReason;
        }

        // Flush any remaining non-whitespace text in 'buffer' after the stream ends
        // (e.g., if the LLM ended without punctuation or hit MaxOutputTokens)
        string remaining = buffer.ToString().Trim();
        if (remaining.Length > 0)
        {
            yield return new SentenceChunk(remaining);
        }

        if (finalUsage is not null || finalReason is not null)
        {
            yield return new SentenceChunk(null, finalUsage, finalReason);
        }
    }

    private static int FindSentenceEnd(StringBuilder sb)
    {
        // Scan i from 0 to sb.Length - 2:
        //   - Check if sb[i] is '.', '!', or '?' AND char.IsWhiteSpace(sb[i + 1]).
        //   - If sb[i] == '.', inspect the word immediately before index i:
        //       * Walk backwards to collect letters (or check if the token contains another '.', like "N.J." or "a.m.").
        //       * If it's in Abbreviations (or contains a preceding dot like "N.J."), skip and keep scanning!
        //   - Otherwise return i + 1 (length including the punctuation mark).
        //   - Return -1 if no boundary is found yet.

        for (int i = 0; i < sb.Length - 1; i++)
        {
            char currentChar = sb[i];
            char nextChar = sb[i + 1];
            if ((currentChar == '.' || currentChar == '!' || currentChar == '?') && char.IsWhiteSpace(nextChar))
            {
                if (currentChar == '.')
                {
                    // Check for abbreviations or tokens with preceding dots
                    int j = i - 1;
                    while (j >= 0 && char.IsLetter(sb[j]))
                    {
                        j--;
                    }

                    string wordBeforeDot = sb.ToString(j + 1, i - j - 1);
                    bool isMultiDotAbbrev = j >= 1 && sb[j] == '.' && char.IsLetter(sb[j - 1]);
                    if (Abbreviations.Contains(wordBeforeDot) || isMultiDotAbbrev)
                    {
                        continue;
                    }
                    if (Abbreviations.Contains(wordBeforeDot) || wordBeforeDot.Contains('.'))
                    {
                        continue; // Skip this punctuation mark
                    }
                }
                return i + 1; // Return the length including the punctuation mark
            }
        }

        return -1;
    }
}