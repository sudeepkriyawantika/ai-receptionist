using Receptionist.Abstractions;

namespace Receptionist.Ai.Knowledge;

// Builds a vector store from a tenant's knowledge passages. Call BuildAsync ONCE at startup.
public sealed class KnowledgeBase
{
    private readonly IEmbeddingClient _embeddings;
    private readonly IEmbeddingCache _cache;
    public KnowledgeBase(IEmbeddingClient embeddings, IEmbeddingCache cache)   // TODO: add cache
    { _embeddings = embeddings; _cache = cache; }

    public async Task<InMemoryVectorStore> BuildAsync(
        IReadOnlyList<string> passages, Action<string>? trace = null, CancellationToken ct = default)
    {
        var store = new InMemoryVectorStore();
        var keys = passages.Select(Key).ToArray();
        
        var cached = await _cache.GetAsync(keys, ct);
        
        var misses = keys.Select((k, i) => (k, i)).Where(ki => !cached.ContainsKey(ki.k)).ToArray();
        
        var fresh = new Dictionary<string, float[]>();
        if (misses.Any())
        {
            var missTexts = misses.Select(ki => passages[ki.i]).ToArray();
            var vectors = await _embeddings.EmbedAsync(missTexts, ct);
            for (int j = 0; j < misses.Length; j++)
                fresh[misses[j].k] = vectors[j];
            await _cache.SetAsync(fresh, ct);
        }
        
        trace?.Invoke($"[knowledge] {cached.Count} cached, {fresh.Count} embedded");
        
        foreach (var i in Enumerable.Range(0, passages.Count))
        {
            var v = cached.GetValueOrDefault(keys[i]) ?? fresh[keys[i]];
            store.Add(passages[i], v);
        }
        return store;
    }

    // Content-addressed key: hash(modelId + '\0' + text), hex. Model in the key = model-safe cache.
    private string Key(string text)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(_embeddings.ModelId + "\u0000" + text);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    }
}