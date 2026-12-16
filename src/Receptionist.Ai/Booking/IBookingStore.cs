namespace Receptionist.Ai.Booking;

// The persistence contract for the ONE piece of durable state: confirmed bookings.
// Holds and offered slots are ephemeral and stay in the calendar's memory.
// The calendar depends on THIS, never on a concrete store — so an in-memory impl
// (tests / no-DB-yet) and a SQL impl are interchangeable.
public interface IBookingStore
{
    Task<IReadOnlyList<Booking>> GetBookingsForDateAsync(string serviceId, DateOnly dateUtc, CancellationToken ct);

    Task<bool> TryAddBookingAsync(Booking booking, CancellationToken ct);

    Task SetExternalEventIdAsync(string confirmationId, string externalEventId, CancellationToken ct);
}