using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Receptionist.Ai.Booking;

namespace Receptionist.Infrastructure;

// ICalendarProvider over a real Google Calendar. Pre-scoped to ONE calendar (like
// SqlBookingStore is pre-scoped to one TenantId): _calendarId = "primary" or the owner's
// address. Auth is NOT this class's job — it receives a ready CalendarService.
public sealed class GoogleCalendarProvider : ICalendarProvider
{
    private readonly CalendarService _service;
    private readonly string _calendarId;

    public GoogleCalendarProvider(CalendarService service, string calendarId)
    {
        _service = service;
        _calendarId = calendarId;
    }

    public async Task<IReadOnlyList<BusyInterval>> GetBusyAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        // TODO 1: build a FreeBusy query over [fromUtc, toUtc) for our one calendar.
        var req = new FreeBusyRequest
        {
            TimeMinDateTimeOffset = fromUtc,   // *** see the property-name NOTE below ***
            TimeMaxDateTimeOffset = toUtc,
            Items = new[] { new FreeBusyRequestItem { Id = _calendarId } },
        };

        // TODO 2: execute and pull the busy periods for OUR calendar id:
        var resp = await _service.Freebusy.Query(req).ExecuteAsync(ct);
        var periods = resp.Calendars[_calendarId].Busy ?? new List<TimePeriod>();

        // TODO 3: map each TimePeriod -> BusyInterval (both are DateTimeOffset):
        return periods
            .Where(p => p.StartDateTimeOffset is not null && p.EndDateTimeOffset is not null)
            .Select(p => new BusyInterval(p.StartDateTimeOffset!.Value, p.EndDateTimeOffset!.Value))
            .ToList();
    }

    public async Task<string> CreateEventAsync(CalendarEvent calendarEvent, CancellationToken ct)
    {
        // TODO 4: build the event — times are UTC instants:
        var ev = new Event
        {
            Summary = calendarEvent.ServiceName,
            Description = $"Booked by the receptionist for {calendarEvent.CallerName} ({calendarEvent.CallerPhone}).",
            Start = new EventDateTime { DateTimeDateTimeOffset = calendarEvent.StartUtc },
            End = new EventDateTime { DateTimeDateTimeOffset = calendarEvent.EndUtc },
        };

        // TODO 5: insert into our calendar, return the provider's event id (needed later to cancel):
        var created = await _service.Events.Insert(ev, _calendarId).ExecuteAsync(ct);
        return created.Id;
    }
}