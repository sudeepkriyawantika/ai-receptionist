namespace Receptionist.Ai.Knowledge;

// Durable cache of embedding vectors, keyed by hash(modelId + text). A derived optimization,
// not a system of record — shared across tenants, safe to delete anytime.
public interface IEmbeddingCache
{
    // Return vectors for the keys that ARE cached. Missing keys are simply absent.
    Task<IReadOnlyDictionary<string, float[]>> GetAsync(IReadOnlyCollection<string> keys, CancellationToken ct);

    // Persist new key→vector pairs (skip keys already present).
    Task SetAsync(IReadOnlyDictionary<string, float[]> vectorsByKey, CancellationToken ct);
}