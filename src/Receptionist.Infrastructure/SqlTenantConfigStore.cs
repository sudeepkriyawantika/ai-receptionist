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

    public async Task<TenantEntry?> GetEntryAsync(string tenantId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);

        // TODO 1: find the row — await db.TenantConfigs
        //           .FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);
        //         Plain `==` (translates to SQL) — same lesson as the call-log StringComparison trap.
        var row = await db.TenantConfigs.FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);
        if (row is null)
            return null;

        // TODO 2: no row -> return null (the page turns that into a 404).

        // TODO 3: deserialize row.Json -> TenantEntry using the SAME static `Json` options this class
        //         already holds (PropertyNameCaseInsensitive — the blob must round-trip identically).
        //         If it deserializes to null, throw naming the tenantId — the corrupt-row contract
        //         LoadAllAsync already uses.
        return JsonSerializer.Deserialize<TenantEntry>(row.Json, Json)
            ?? throw new InvalidOperationException($"Corrupt tenant config row for '{row.TenantId}'.");
    }
}