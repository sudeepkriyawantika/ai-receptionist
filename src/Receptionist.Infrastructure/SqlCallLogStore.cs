using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.CallLog;

namespace Receptionist.Infrastructure;

public sealed class SqlCallLogStore : ICallLogStore
{
    private readonly DbContextOptions<BookingDbContext> _options;
    public SqlCallLogStore(DbContextOptions<BookingDbContext> options) => _options = options;

    public async Task AppendAsync(CallLogEntry entry, CancellationToken ct)
    {
        if (entry is null)
            return;
        
        await using var db = new BookingDbContext(_options);
        
        var callLogRow = new CallLogRow() { 
            Outcome = entry.Outcome.ToString(),
            CallerPhone = entry.CallerPhone,
            CallId = entry.CallId,
            ConfirmationId = entry.ConfirmationId,
            TenantId = entry.TenantId,
            EndedUtc = entry.EndedUtc.UtcDateTime,
            StartedUtc = entry.StartedUtc.UtcDateTime,
            ReferenceId = entry.ReferenceId,
            FlowType = entry.FlowType,
            DurationSeconds = entry.DurationSeconds,
            InputTokens = entry.InputTokens,
            OutputTokens = entry.OutputTokens,
            TtsCharacters = entry.TtsCharacters,
            LlmCostUsd = entry.LlmCostUsd,
            TelephonyCostUsd = entry.TelephonyCostUsd,
            SpeechCostUsd = entry.SpeechCostUsd,
            TelephonyCostSource = entry.TelephonyCostSource
        };
        
        db.CallLogs.Add(callLogRow);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<CallLogEntry>> ListByTenantAsync(
    string tenantId, int limit, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);

        var rows = await db.CallLogs
            .Where(x => x.TenantId == tenantId)              // FIX A: == translates; .Equals(…, StringComparison) does NOT
            .OrderByDescending(x => x.EndedUtc)
            .Take(limit)
            .ToListAsync(ct);                                // FIX C: async + honors the token

        return rows.Select(row => new CallLogEntry(
            CallId: row.CallId,
            TenantId: row.TenantId,
            StartedUtc: new DateTimeOffset(DateTime.SpecifyKind(row.StartedUtc, DateTimeKind.Utc)),  // FIX B
            EndedUtc: new DateTimeOffset(DateTime.SpecifyKind(row.EndedUtc, DateTimeKind.Utc)),   // FIX B
            Outcome: Enum.Parse<CallOutcome>(row.Outcome, ignoreCase: true),
            ConfirmationId: row.ConfirmationId,
            CallerPhone: row.CallerPhone,
            ReferenceId: row.ReferenceId,
            FlowType: row.FlowType,
            InputTokens: row.InputTokens,
            OutputTokens: row.OutputTokens,
            TtsCharacters: row.TtsCharacters,
            DurationSeconds: row.DurationSeconds,
            LlmCostUsd: row.LlmCostUsd,
            TelephonyCostUsd: row.TelephonyCostUsd,
            SpeechCostUsd: row.SpeechCostUsd,
            TelephonyCostSource: row.TelephonyCostSource)).ToList();
    }
}