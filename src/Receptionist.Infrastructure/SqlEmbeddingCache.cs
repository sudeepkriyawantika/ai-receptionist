using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.Knowledge;

namespace Receptionist.Infrastructure;

public sealed class SqlEmbeddingCache : IEmbeddingCache
{
    private readonly DbContextOptions<BookingDbContext> _options;
    public SqlEmbeddingCache(DbContextOptions<BookingDbContext> options) => _options = options;

    public async Task<IReadOnlyDictionary<string, float[]>> GetAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        
        var rows = await db.Embeddings.Where(r => keys.Contains(r.Key)).ToListAsync(ct);
        
        return rows.ToDictionary(r => r.Key, r => BytesToFloats(r.Vector));
    }

    public async Task SetAsync(IReadOnlyDictionary<string, float[]> vectorsByKey, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        
        var existingKeys = await db.Embeddings.Where(r => vectorsByKey.Keys.Contains(r.Key)).Select(r => r.Key).ToListAsync(ct);
        var newVectors = vectorsByKey.Where(kvp => !existingKeys.Contains(kvp.Key)).ToDictionary(kvp => kvp.Key, kvp => kvp.Value);

        foreach (var kvp in newVectors)
        {
            var row = new EmbeddingRow
            {
                Key = kvp.Key,
                Vector = FloatsToBytes(kvp.Value),
                CreatedUtc = DateTime.UtcNow
            };
            db.Embeddings.Add(row);
        }

        await db.SaveChangesAsync(ct);
    }

    // A vector is just contiguous 32-bit floats. (Same-machine round-trip; cross-platform you'd pin endianness.)
    private static byte[] FloatsToBytes(float[] v) { var b = new byte[v.Length * sizeof(float)]; Buffer.BlockCopy(v, 0, b, 0, b.Length); return b; }
    private static float[] BytesToFloats(byte[] b) { var v = new float[b.Length / sizeof(float)]; Buffer.BlockCopy(b, 0, v, 0, b.Length); return v; }
}