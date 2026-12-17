using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Receptionist.Ai;

namespace Receptionist.Infrastructure;

public sealed class SqlTenantConfigStore : ITenantConfigStore
{
    private readonly DbContextOptions<BookingDbContext> _options;

    // SAME case-insensitive contract the file loader uses — the blob round-trips through this.
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public SqlTenantConfigStore(DbContextOptions<BookingDbContext> options) => _options = options;

    public async Task<IReadOnlyList<TenantConfig>> LoadAllAsync(CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var rows = await db.TenantConfigs.ToListAsync(ct);

        var result = new List<TenantConfig>(rows.Count);
        foreach (var row in rows)
        {
            var entry = JsonSerializer.Deserialize<TenantEntry>(row.Json, Json)
                ?? throw new InvalidOperationException($"Corrupt tenant config row for '{row.TenantId}'.");
            result.Add(TenantConfigMapper.ToConfig(entry));
        }
        return result;   // empty when unseeded -> caller builds an empty TenantStore, no crash
    }

    public async Task UpsertAsync(TenantEntry entry, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var json = JsonSerializer.Serialize(entry, Json);

        var row = db.TenantConfigs.Where(x => x.TenantId.Equals(entry.TenantId)).FirstOrDefault();
        if (row != null)
        {
            row.Json = json;
            row.UpdatedUtc = DateTime.UtcNow;
        }
        else
        {
            var newRow = new TenantConfigRow()
            {
                TenantId = entry.TenantId,
                Json = json,
                UpdatedUtc = DateTime.UtcNow
            };
            db.TenantConfigs.Add(newRow);
        }
        await db.SaveChangesAsync(ct);
    }
}