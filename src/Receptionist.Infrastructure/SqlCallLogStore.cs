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
            StartedUtc = entry.StartedUtc.UtcDateTime
        };
        
        db.CallLogs.Add(callLogRow);
        await db.SaveChangesAsync(ct);
    }
}