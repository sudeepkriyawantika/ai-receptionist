using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.CallLog;

namespace Receptionist.Infrastructure;

public sealed class SqlTelephonyCostBackfillStore : ITelephonyCostBackfillStore
{
    private readonly DbContextOptions<BookingDbContext> _options;
    public SqlTelephonyCostBackfillStore(DbContextOptions<BookingDbContext> options) => _options = options;

    public async Task<IReadOnlyList<string>> ListEstimatedAsync(
        DateTimeOffset notBefore, DateTimeOffset notAfter, int limit, CancellationToken ct)
    {
        var from = notBefore.UtcDateTime; var to = notAfter.UtcDateTime;
        await using var db = new BookingDbContext(_options);
        return await db.CallLogs
            .Where(x => x.TelephonyCostSource == "Estimated" && x.EndedUtc >= from && x.EndedUtc <= to)
            .OrderBy(x => x.EndedUtc)
            .Take(limit)
            .Select(x => x.CallId)
            .ToListAsync(ct);
    }

    public async Task MarkActualAsync(string callId, decimal telephonyCostUsd, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.CallLogs.FirstOrDefaultAsync(x => x.CallId == callId, ct);
        if (row is null) return;
        row.TelephonyCostUsd = telephonyCostUsd;
        row.TelephonyCostSource = "Actual";
        await db.SaveChangesAsync(ct);
    }
}
