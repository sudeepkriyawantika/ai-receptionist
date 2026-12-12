namespace Receptionist.Ai.Knowledge;

// One stored passage and its vector.
public sealed record KnowledgeChunk(string Text, float[] Embedding);

// A retrieval result: the passage plus how well it matched (1.0 = identical meaning).
public sealed record SearchHit(string Text, float Score);

// A tiny brute-force vector store: write-once at startup, read-only during calls.
// No lock — immutable-after-init state needs no synchronization.
public sealed class InMemoryVectorStore
{
    private readonly List<KnowledgeChunk> _chunks = new();

    public void Add(string text, float[] embedding) => _chunks.Add(new KnowledgeChunk(text, embedding));

    public void AddRange(IEnumerable<KnowledgeChunk> chunks) => _chunks.AddRange(chunks);

    // Return the k chunks whose vectors are most similar to `query`, best first.
    public IReadOnlyList<SearchHit> Search(float[] query, int k)
    {
        var scores = new List<(KnowledgeChunk Chunk, float Score)>(_chunks.Count);
        // for each chunk, compute CosineSimilarity(query, chunk.Embedding).
        foreach (var chunk in _chunks)
        {
            float score = CosineSimilarity(query, chunk.Embedding);
            scores.Add((chunk, score));        
        }
        // order by score descending, take k, project to SearchHit(chunk.Text, score).
        // (If _chunks has fewer than k, Take(k) just returns them all — fine.)
        scores.Sort((a, b) => b.Score.CompareTo(a.Score));
        return scores.Take(k).Select(x => new SearchHit(x.Chunk.Text, x.Score)).ToList();
    }

    // cos(θ) = (a · b) / (||a|| · ||b||).  Ranges -1..1; for text embeddings, ~0..1 in practice.
    private static float CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length)
            throw new ArgumentException($"Vector length mismatch: {a.Length} vs {b.Length} — different embedding models?");
        // single pass — accumulate dot = Σ aᵢ·bᵢ, normA = Σ aᵢ², normB = Σ bᵢ².
        var dot = 0.0;
        var normA = 0.0;
        var normB = 0.0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }
        // return dot / (sqrt(normA) * sqrt(normB));
        // guard the zero vector — if either norm is 0, return 0 (don't divide by zero).
        // (Use double accumulators, cast the result back to float, to limit rounding drift.)
        if (normA == 0 || normB == 0)
            return 0;
        return (float)(dot / (Math.Sqrt(normA) * Math.Sqrt(normB)));
    }
}