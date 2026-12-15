using System.Globalization;
using Microsoft.Graph;
using Microsoft.Graph.Me.Calendar.GetSchedule;   // GetSchedulePostRequestBody
using Microsoft.Graph.Models;                      // Event, DateTimeTimeZone, ItemBody, BodyType, ScheduleItem, FreeBusyStatus
using Receptionist.Ai.Booking;

namespace Receptionist.Infrastructure;

// ICalendarProvider over a real Microsoft 365 / Outlook calendar via Graph. Pre-scoped to ONE
// mailbox (like GoogleCalendarProvider is pre-scoped to one calendarId). Auth is NOT this class's
// job — it receives a ready GraphServiceClient.
public sealed class GraphCalendarProvider : ICalendarProvider
{
    private readonly GraphServiceClient _graph;
    private readonly string _mailbox;   // owner's SMTP address = the getSchedule "schedule" id

    public GraphCalendarProvider(GraphServiceClient graph, string mailbox)
    {
        _graph = graph;
        _mailbox = mailbox;
    }

    public async Task<IReadOnlyList<BusyInterval>> GetBusyAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        // calendarView over [fromUtc, toUtc): expands recurrences into instances, returns each
        // event's start/end. The Prefer header makes Graph hand us those times in UTC so our
        // existing ParseGraphUtc works unchanged. (More reliable than getSchedule on personal accounts.)
        var resp = await _graph.Me.CalendarView.GetAsync(rc =>
        {
            rc.QueryParameters.StartDateTime = fromUtc.UtcDateTime.ToString("o");
            rc.QueryParameters.EndDateTime = toUtc.UtcDateTime.ToString("o");
            rc.QueryParameters.Select = new[] { "start", "end", "showAs", "subject" };
            rc.QueryParameters.Top = 100;              // a day's events; paginate later if ever needed
            rc.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
        }, ct);

        var events = resp?.Value ?? new List<Event>();

        // keep the non-free events, map to BusyInterval (same half-open contract as before).
        return events
            .Where(e => e.ShowAs is not FreeBusyStatus.Free && e.Start is not null && e.End is not null)
            .Select(e => new BusyInterval(ParseGraphUtc(e.Start!), ParseGraphUtc(e.End!)))
            .ToList();
    }

    public async Task<string> CreateEventAsync(CalendarEvent calendarEvent, CancellationToken ct)
    {
        // 4: Graph wants DateTimeTimeZone, not a raw instant.
        var ev = new Event
        {
            Subject = calendarEvent.ServiceName,
            Body = new ItemBody
            {
                ContentType = BodyType.Text,
                Content = $"Booked by the receptionist for {calendarEvent.CallerName} ({calendarEvent.CallerPhone}).",
            },
            Start = ToGraphUtc(calendarEvent.StartUtc),
            End = ToGraphUtc(calendarEvent.EndUtc),
        };

        // 5: create on the signed-in owner's default calendar; return Graph's event id (for a later cancel).
        var created = await _graph.Me.Events.PostAsync(ev, cancellationToken: ct);
        return created!.Id!;
    }

    // --- the DateTimeOffset <-> DateTimeTimeZone bridge (the part Google's SDK handled for us) ---

    private static DateTimeTimeZone ToGraphUtc(DateTimeOffset instant) => new DateTimeTimeZone
    {
        // UTC wall-clock as an ISO string with NO zone designator; the TimeZone field carries the zone.
        DateTime = instant.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture),
        TimeZone = "UTC",
    };

    private static DateTimeOffset ParseGraphUtc(DateTimeTimeZone dt)
    {
        // We ASKED for UTC, so parse as UTC. (A multi-zone client would honour dt.TimeZone instead.)
        var parsed = DateTime.Parse(dt.DateTime!, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        return new DateTimeOffset(parsed, TimeSpan.Zero);
    }
}