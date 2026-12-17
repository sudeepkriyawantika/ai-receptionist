namespace Receptionist.Ai.CallLog;

// Append-only for now (the portal will add reads later). Same port/adapter shape as IBookingStore.
public interface ICallLogStore
{
    Task AppendAsync(CallLogEntry entry, CancellationToken ct);

    // Read side for the portal. Most-recent-first, capped — an unbounded "give me every
    // call" query is a footgun once a tenant has a year of calls. The cap is the contract.
    Task<IReadOnlyList<CallLogEntry>> ListByTenantAsync(string tenantId, int limit, CancellationToken ct);
}