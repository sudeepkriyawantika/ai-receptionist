namespace Receptionist.Ai.Booking;

// No real I/O — this is the "no database yet" implementation. It honours the async
// contract with Task.FromResult so the SQL store can replace it without changing callers.
public sealed class InMemoryBookingStore : IBookingStore
{
    private readonly Dictionary<(string ServiceId, DateTimeOffset StartUtc), Booking> _bookings = new();
    private readonly object _gate = new();   // still needed WITHIN this one process

    public Task<IReadOnlyList<Booking>> GetBookingsForDateAsync(string serviceId, DateOnly dateUtc, CancellationToken ct)
    {
        lock (_gate)
        {
            IReadOnlyList<Booking> bookings = _bookings.Where(kvp => kvp.Key.ServiceId == serviceId && DateOnly.FromDateTime(kvp.Key.StartUtc.UtcDateTime) == dateUtc)
                                      .Select(kvp => kvp.Value)
                                      .ToList();
            return Task.FromResult(bookings);
        }
    }

    public Task<bool> TryAddBookingAsync(Booking booking, CancellationToken ct)
    {
        lock (_gate)
        {
            var key = (booking.ServiceId, booking.StartUtc);
            if (_bookings.ContainsKey(key))
            {
                return Task.FromResult(false);
            }

            _bookings[key] = booking;
            return Task.FromResult(true);
        }
    }

    public Task SetExternalEventIdAsync(string confirmationId, string externalEventId, CancellationToken ct)
    {
        lock (_gate)
        {
            var match = _bookings.FirstOrDefault(kvp => kvp.Value.ConfirmationId == confirmationId);
            if (match.Value is not null)   // Booking is a record CLASS → default KVP has Value == null = "not found"
                _bookings[match.Key] = match.Value with { ExternalEventId = externalEventId };
            return Task.CompletedTask;
        }
    }
}