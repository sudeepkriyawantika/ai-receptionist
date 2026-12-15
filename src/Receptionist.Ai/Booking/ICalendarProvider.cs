using static Receptionist.Ai.Booking.ICalendarProvider;

namespace Receptionist.Ai.Booking;

// A window the owner's real calendar reports as unavailable. Half-open [StartUtc, EndUtc).
public readonly record struct BusyInterval(DateTimeOffset StartUtc, DateTimeOffset EndUtc);
public sealed record CalendarConfig(CalendarProviderKind Provider, string? CalendarId);

// What we write to the owner's calendar when a booking confirms.
public sealed record CalendarEvent(
    string ServiceName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string CallerName,
    string CallerPhone);

public enum CalendarProviderKind { None, Google, Graph }

// The OWNER's real calendar (Google / Microsoft Graph). A DIFFERENT authority from
// IBookingStore: the owner edits it directly, so we READ their busy windows and WRITE
// our confirmed bookings into it. Pre-scoped to one tenant's calendar, exactly like
// SqlBookingStore is pre-scoped to one TenantId.
public interface ICalendarProvider
{
    // Busy windows overlapping [fromUtc, toUtc). Empty = the owner is free all window.
    Task<IReadOnlyList<BusyInterval>> GetBusyAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);

    // Create the event on the owner's calendar; return the provider's event id (for a later cancel).
    Task<string> CreateEventAsync(CalendarEvent calendarEvent, CancellationToken ct);    
}

// The always-free, write-to-nowhere provider — the ICalendarProvider analogue of
// InMemoryBookingStore. Lets Calendar depend on the port before any real adapter exists,
// and keeps availability behaviour IDENTICAL to today (nothing is ever busy).
public sealed class FakeCalendarProvider : ICalendarProvider
{
    public Task<IReadOnlyList<BusyInterval>> GetBusyAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) => Task.FromResult<IReadOnlyList<BusyInterval>>(Array.Empty<BusyInterval>());

    public Task<string> CreateEventAsync(CalendarEvent calendarEvent, CancellationToken ct) => Task.FromResult(Guid.NewGuid().ToString("N"));
}