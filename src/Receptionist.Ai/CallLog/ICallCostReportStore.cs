namespace Receptionist.Ai.CallLog;

// Read-only reporting port for the admin dashboard. Every aggregate is computed in SQL
// (GROUP BY), never by pulling rows into memory — the dashboard must stay cheap at a year of calls.
public interface ICallCostReportStore
{
    Task<CostSummary> GetSummaryAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
    Task<IReadOnlyList<TenantCostRow>> GetByTenantAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
    Task<IReadOnlyList<DailyCostRow>> GetDailyAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
    Task<IReadOnlyList<CallCostRow>> GetTopCallsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, int limit, CancellationToken ct);
}

// Token/duration sums are long: a busy month can exceed int.MaxValue tokens.
public sealed record CostSummary(
    int Calls, long DurationSeconds, long InputTokens, long OutputTokens,
    decimal LlmUsd, decimal TelephonyUsd, decimal SpeechUsd,
    int Booked, int Transferred, int Abandoned)
{
    public decimal TotalUsd => LlmUsd + TelephonyUsd + SpeechUsd;
    public static CostSummary Empty { get; } = new(0, 0, 0, 0, 0m, 0m, 0m, 0, 0, 0);
}

public sealed record TenantCostRow(
    string TenantId, int Calls, long DurationSeconds,
    decimal LlmUsd, decimal TelephonyUsd, decimal SpeechUsd,
    int Transferred, int Abandoned, int Booked)
{
    public decimal TotalUsd => LlmUsd + TelephonyUsd + SpeechUsd;
}

public sealed record DailyCostRow(DateTime Day, int Calls, long DurationSeconds, decimal TotalUsd);

public sealed record CallCostRow(
    string CallId, string TenantId, DateTimeOffset StartedUtc,
    int DurationSeconds, string Outcome, decimal TotalUsd);
