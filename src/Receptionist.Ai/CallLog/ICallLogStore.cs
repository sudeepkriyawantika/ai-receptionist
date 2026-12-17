namespace Receptionist.Ai.CallLog;

// Append-only for now (the portal will add reads later). Same port/adapter shape as IBookingStore.
public interface ICallLogStore
{
    Task AppendAsync(CallLogEntry entry, CancellationToken ct);
}