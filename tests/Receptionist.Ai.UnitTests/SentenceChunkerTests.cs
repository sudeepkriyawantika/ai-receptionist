using static Receptionist.Abstractions.Utils;

namespace Receptionist.Ai.UnitTests;

public class SentenceChunkerTests
{
    // "Hel" + "lo! How " + "can I help?" -> ["Hello!", "How can I help?"]
    // "Call Dr. Smith in South Orange, N.J. at 9.30 " + "a.m. today." -> 1 sentence
    // "Please hang up and call 911. Help is on the way." -> 2 sentences
    // "We serve Essex County" (no trailing punctuation) -> 1 sentence + 1 metadata chunk
    // Add tests for above 4 sentences

    private static async IAsyncEnumerable<LlmStreamChunk> ToChunksAsync(params string[] deltas)
    {
        foreach (string delta in deltas)
        {
            yield return new LlmStreamChunk(delta);
        }
        await Task.CompletedTask;
    }

    /// <summary>
    /// //"Hel" + "lo! How " + "can I help?" -> ["Hello!", "How can I help?"]
    /// </summary>
    [Fact]
    public async Task SentenceChunker_Returns_Correctly_Formatted_Sentences()
    {
        var chunker = new SentenceChunker();
        var sentences = new List<string>();

        await foreach (SentenceChunk chunk in chunker.ChunkAsync(ToChunksAsync("Hel", "lo! How ", "can I help?")))
        {
            if (chunk.Sentence is not null)
                sentences.Add(chunk.Sentence);
        }

        Assert.Equal(["Hello!", "How can I help?"], sentences);
    }

    /// <summary>
    /// "Call Dr. Smith in South Orange, N.J. at 9.30 " + "a.m. today." -> 1 sentence
    /// </summary>
    /// <returns></returns>
    [Fact]
    public async Task SentenceChunker_Returns_OneSentence()
    {
        var chunker = new SentenceChunker();
        var sentences = new List<string>();

        await foreach (SentenceChunk chunk in chunker.ChunkAsync(ToChunksAsync("Call Dr. Smith in South Orange, N.J. at 9.30 ", "a.m. today.")))
        {
            if (chunk.Sentence is not null)
                sentences.Add(chunk.Sentence);
        }
        Assert.Equal(["Call Dr. Smith in South Orange, N.J. at 9.30 a.m. today."], sentences);
    }

    /// <summary>
    /// "Please hang up and call 911. Help is on the way."
    /// </summary>
    /// <returns></returns>
    [Fact]
    public async Task SentenceChunker_Returns_TwoSentences()
    {
        var chunker = new SentenceChunker();
        var sentences = new List<string>();
        await foreach (SentenceChunk chunk in chunker.ChunkAsync(ToChunksAsync("Please hang up and call 911. Help is on the way.")))
        {
            if (chunk.Sentence is not null)
                sentences.Add(chunk.Sentence);
        }
        Assert.Equal(["Please hang up and call 911.", "Help is on the way."], sentences);
    }

    /// <summary>
    /// "We serve Essex County" (no trailing punctuation) -> 1 sentence + 1 metadata chunk
    /// </summary>
    /// <returns></returns>
    [Fact]
    public async Task SentenceChunker_Returns_OneSentence_OneMetadata()
    {
        var chunker = new SentenceChunker();
        var sentences = new List<string>();
        await foreach (SentenceChunk chunk in chunker.ChunkAsync(ToChunksAsync("We serve Essex County")))
        {
            if (chunk.Sentence is not null)
                sentences.Add(chunk.Sentence);
        }
        Assert.Equal(["We serve Essex County"], sentences);
    }
}
