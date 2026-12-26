using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.CallLog;

namespace Receptionist.Infrastructure;

public sealed class SqlCallCostReportStore : ICallCostReportStore
{
    private readonly DbContextOptions<BookingDbContext> _options;
    public SqlCallCostReportStore(DbContextOptions<BookingDbContext> options) => _options = options;

    public async Task<CostSummary> GetSummaryAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var from = fromUtc.UtcDateTime; var to = toUtc.UtcDateTime;
        await using var db = new BookingDbContext(_options);

        // GroupBy(_ => 1): one row of SUM()/COUNT() for the whole window, computed server-side.
        var s = await db.CallLogs
            .Where(x => x.StartedUtc >= from && x.StartedUtc < to)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Calls = g.Count(),
                Duration = g.Sum(x => (long)EF.Functions.DateDiffSecond(x.StartedUtc, x.EndedUtc)),
                InTok = g.Sum(x => (long)x.InputTokens),
                OutTok = g.Sum(x => (long)x.OutputTokens),
                Llm = g.Sum(x => x.LlmCostUsd),
                Tel = g.Sum(x => x.TelephonyCostUsd),
                Speech = g.Sum(x => x.SpeechCostUsd),
                Booked = g.Sum(x => x.Outcome == "Booked" ? 1 : 0),
                Transferred = g.Sum(x => x.Outcome == "Transferred" ? 1 : 0),
                Abandoned = g.Sum(x => x.Outcome == "Abandoned" ? 1 : 0),
            })
            .FirstOrDefaultAsync(ct);

        return s is null
            ? CostSummary.Empty
            : new CostSummary(s.Calls, s.Duration, s.InTok, s.OutTok, s.Llm, s.Tel, s.Speech, s.Booked, s.Transferred, s.Abandoned);
    }

    public async Task<IReadOnlyList<TenantCostRow>> GetByTenantAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var from = fromUtc.UtcDateTime; var to = toUtc.UtcDateTime;
        await using var db = new BookingDbContext(_options);

        var raw = await db.CallLogs
            .Where(x => x.StartedUtc >= from && x.StartedUtc < to)
            .GroupBy(x => x.TenantId)
            .Select(g => new
            {
                TenantId = g.Key,
                Calls = g.Count(),
                Duration = g.Sum(x => (long)EF.Functions.DateDiffSecond(x.StartedUtc, x.EndedUtc)),
                Llm = g.Sum(x => x.LlmCostUsd),
                Tel = g.Sum(x => x.TelephonyCostUsd),
                Speech = g.Sum(x => x.SpeechCostUsd),
                Transferred = g.Sum(x => x.Outcome == "Transferred" ? 1 : 0),
                Abandoned = g.Sum(x => x.Outcome == "Abandoned" ? 1 : 0),
                Booked = g.Sum(x => x.Outcome == "Booked" ? 1 : 0),
            })
            .ToListAsync(ct);

        // Map to the DTO in memory: EF translates the anonymous aggregate cleanly; a
        // positional-record constructor inside a GroupBy Select is the fragile part, so we avoid it.
        return raw
            .Select(r => new TenantCostRow(r.TenantId, r.Calls, r.Duration, r.Llm, r.Tel, r.Speech, r.Transferred, r.Abandoned, r.Booked))
            .ToList();
    }

    public async Task<IReadOnlyList<DailyCostRow>> GetDailyAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var from = fromUtc.UtcDateTime; var to = toUtc.UtcDateTime;
        await using var db = new BookingDbContext(_options);

        var raw = await db.CallLogs
            .Where(x => x.StartedUtc >= from && x.StartedUtc < to)
            .GroupBy(x => x.StartedUtc.Date)   // translates to CAST(StartedUtc AS date)
            .Select(g => new
            {
                Day = g.Key,
                Calls = g.Count(),
                Duration = g.Sum(x => (long)EF.Functions.DateDiffSecond(x.StartedUtc, x.EndedUtc)),
                Total = g.Sum(x => x.LlmCostUsd + x.TelephonyCostUsd + x.SpeechCostUsd),
            })
            .OrderBy(r => r.Day)
            .ToListAsync(ct);

        return raw.Select(r => new DailyCostRow(r.Day, r.Calls, r.Duration, r.Total)).ToList();
    }

    public async Task<IReadOnlyList<CallCostRow>> GetTopCallsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, int limit, CancellationToken ct)
    {
        var from = fromUtc.UtcDateTime; var to = toUtc.UtcDateTime;
        await using var db = new BookingDbContext(_options);

        var raw = await db.CallLogs
            .Where(x => x.StartedUtc >= from && x.StartedUtc < to)
            .Select(x => new
            {
                x.CallId, x.TenantId, x.StartedUtc, x.Outcome,
                DurationSeconds = EF.Functions.DateDiffSecond(x.StartedUtc, x.EndedUtc),
                Total = x.LlmCostUsd + x.TelephonyCostUsd + x.SpeechCostUsd,
            })
            .OrderByDescending(r => r.Total)
            .ThenByDescending(r => r.StartedUtc)
            .Take(limit)
            .ToListAsync(ct);

        return raw
            .Select(r => new CallCostRow(
                r.CallId, r.TenantId,
                new DateTimeOffset(DateTime.SpecifyKind(r.StartedUtc, DateTimeKind.Utc)),
                r.DurationSeconds, r.Outcome, r.Total))
            .ToList();
    }
}
