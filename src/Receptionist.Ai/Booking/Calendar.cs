using Receptionist.Abstractions;

namespace Receptionist.Ai.Booking;

// The durable sibling of InMemoryCalendar: booking RULES (slot generation, holds, TTL)
// live here; the one piece of durable state (confirmed bookings) is delegated to IBookingStore.
// Holds and offered slots stay in memory (ephemeral tier). Rule: never await inside the lock.
public sealed class Calendar
{
    //private const int BusinessOpenHourUtc = 9;
    //private const int BusinessCloseHourUtc = 17;
    //private const int BusinessOpenHourLocal = 9;
    //private const int BusinessCloseHourLocal = 17;

    private readonly TimeZoneInfo _businessTimeZone;
    private static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SlotOfferDuration = TimeSpan.FromMinutes(10);

    private readonly IBookingStore _store;      // durable: confirmed bookings
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Action<string> _trace;

    private readonly ICalendarProvider _calendar;

    private readonly BusinessHours _hours;

    private readonly Dictionary<string, (SlotTokenPayload Slot, DateTimeOffset ExpiresUtc)> _slots = new();
    private readonly Dictionary<string, (SlotTokenPayload Slot, DateTimeOffset ExpiresUtc)> _holds = new();

    public Calendar(IBookingStore store, BusinessHours hours, ICalendarProvider? calendar = null, TimeProvider? clock = null, Action<string>? trace = null, TimeZoneInfo? businessTimeZone = null)
    {
        _clock = clock ?? TimeProvider.System;
        _hours = hours;
        _store = store;
        _calendar = calendar ?? new FakeCalendarProvider();
        _trace = trace ?? (_ => { });
        _businessTimeZone = businessTimeZone ?? TimeZoneInfo.Utc;
    }

    // Pure, stateless slot generation — no lock, no state. Same loop you wrote in
    // InMemoryCalendar.GetAvailability, minus the booked/held filtering (callers do that).
    //private static List<SlotTokenPayload> GenerateCandidates(string serviceId, DateOnly date, int durationMinutes)
    //{
    //    var candidates = new List<SlotTokenPayload>();
    //    var startUtc = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessOpenHourLocal, 0, 0, TimeSpan.Zero);
    //    var closeUtc = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessCloseHourLocal, 0, 0, TimeSpan.Zero);
    //    var step = TimeSpan.FromMinutes(durationMinutes);

    //    candidates.AddRange(Enumerable.Range(0, (int)((closeUtc - startUtc).TotalMinutes / durationMinutes))
    //        .Select(i => new SlotTokenPayload(serviceId, startUtc + TimeSpan.FromMinutes(i * durationMinutes), startUtc + TimeSpan.FromMinutes((i + 1) * durationMinutes))));
    //    return candidates;
    //}

    public bool IsOpenOn(DateOnly date) => _hours.IsOpenOn(date.DayOfWeek);
    public TimeZoneInfo BusinessTimeZone => _businessTimeZone;

    public DateOnly? NextOpenDay(DateOnly date)
    {
        for (var i = 1; i <= 14; i++)
        {
            if (IsOpenOn(date.AddDays(i)))
                return date.AddDays(i);
        }
        return null;
    }

    private static List<SlotTokenPayload> GenerateCandidates(
        string serviceId, DateTimeOffset openUtc, DateTimeOffset closeUtc, int durationMinutes)
    {
        var candidates = new List<SlotTokenPayload>();
        candidates.AddRange(Enumerable.Range(0, (int)((closeUtc - openUtc).TotalMinutes / durationMinutes))
            .Select(i => new SlotTokenPayload(serviceId,
                openUtc + TimeSpan.FromMinutes(i * durationMinutes),
                openUtc + TimeSpan.FromMinutes((i + 1) * durationMinutes))));
        return candidates;
    }

    public async Task<IReadOnlyList<AvailableSlot>> OfferSlotsAsync(
        string serviceId, DateOnly date, int durationMinutes, CancellationToken ct, string? includeHoldId = null)
    {
        if (!_hours.IsOpenOn(date.DayOfWeek))
            return Array.Empty<AvailableSlot>();

        var bookedSlots = await _store.GetBookingsForDateAsync(serviceId, date, ct);
        var bookedStartUtc = new HashSet<DateTimeOffset>(bookedSlots.Select(b => b.StartUtc));

        // fetch the owner's busy windows for THIS day's business hours, before the lock.
        //var dayOpen = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessOpenHourLocal, 0, 0, TimeSpan.Zero);
        //var dayClose = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessCloseHourLocal, 0, 0, TimeSpan.Zero);

        // Resolve the tenant-local business window ONCE, use it for BOTH free/busy and candidates:
        var (openUtc, closeUtc) = BusinessWindowUtc(date);

        //IReadOnlyList<BusyInterval> busy = await _calendar.GetBusyAsync(openUtc, closeUtc, ct);
        IReadOnlyList<BusyInterval> busy = await SafeGetBusyAsync(openUtc, closeUtc, ct);

        var candidates = GenerateCandidates(serviceId, openUtc, closeUtc, durationMinutes);

        lock (_gate)
        {
            PurgeExpiredHolds();
            PurgeExpiredSlots();

            DateTimeOffset? ownHeldStart =
                includeHoldId is not null && _holds.TryGetValue(includeHoldId, out var own)
                    ? own.Slot.StartUtc : null;

            var availableCandidates = candidates.Where(slot =>
                !bookedStartUtc.Contains(slot.StartUtc) &&
                // TODO 5: AND the slot must not overlap ANY busy window.
                //   Half-open overlap test: two intervals [aS,aE) and [bS,bE) overlap iff aS < bE && bS < aE.
                !busy.Any(b => slot.StartUtc < b.EndUtc && b.StartUtc < slot.EndUtc) &&
                (slot.StartUtc == ownHeldStart ||
                 !_holds.Values.Any(h => h.Slot.ServiceId == serviceId && h.Slot.StartUtc == slot.StartUtc))).ToList();

            var availableSlots = new List<AvailableSlot>();
            foreach (var slot in availableCandidates)
            {
                var slotId = Guid.NewGuid().ToString("N");
                _slots[slotId] = (slot, _clock.GetUtcNow() + SlotOfferDuration);
                availableSlots.Add(new AvailableSlot(slotId, slot.ServiceId, slot.StartUtc, slot.EndUtc));
            }
            return availableSlots;
        }
    }

    public async Task<HoldResult> TryHoldAsync(string slotId, CancellationToken ct)
    {
        SlotTokenPayload slot;

        lock (_gate)
        {
            PurgeExpiredHolds();
            PurgeExpiredSlots();

            if (_slots.TryGetValue(slotId, out var slotEntry))
            {
                slot = slotEntry.Slot;
            }
            else
            {
                return HoldResult.Fail("unknown_slot");
            }
        }

        var bookingsForDate = await _store.GetBookingsForDateAsync(slot.ServiceId, DateOnly.FromDateTime(slot.StartUtc.DateTime), ct);
        if (bookingsForDate.Any(b => b.StartUtc == slot.StartUtc))
            return HoldResult.Fail("slot_taken");

        // TODO 1: re-check the OWNER'S calendar at hold time (doc: "free/busy check at hold time").
        //   The owner may have blocked this time in their own app since we offered it.
        //   Fetch busy for the slot's OWN window and fail on overlap (same half-open test as sub-step 1):
        //var busy = await _calendar.GetBusyAsync(slot.StartUtc, slot.EndUtc, ct);
        var busy = await SafeGetBusyAsync(slot.StartUtc, slot.EndUtc, ct);

        if (busy.Any(b => slot.StartUtc < b.EndUtc && b.StartUtc < slot.EndUtc))
            return HoldResult.Fail("slot_taken");

        lock (_gate)
        {
            if (_holds.Values.Any(h => h.Slot.ServiceId == slot.ServiceId && h.Slot.StartUtc == slot.StartUtc))
            {
                return HoldResult.Fail("slot_held");
            }
            else
            {
                var holdId = Guid.NewGuid().ToString("N");
                var expiresUtc = _clock.GetUtcNow() + HoldDuration;
                _holds[holdId] = (slot, expiresUtc);
                return HoldResult.Ok(holdId, expiresUtc);
            }
        }
    }

    public async Task<BookResult> TryBookAsync(string holdId, string callerName, string callerPhone, CancellationToken ct)
    {
        SlotTokenPayload slot;
        lock (_gate)
        {
            bool existedBeforePurge = _holds.ContainsKey(holdId);
            PurgeExpiredHolds();
            if (!_holds.TryGetValue(holdId, out var holdEntry))
                return BookResult.Fail(existedBeforePurge ? "hold_expired" : "hold_not_found");
            slot = holdEntry.Slot;
        }

        var confirmationId = Guid.NewGuid().ToString("N");
        var booking = new Booking(confirmationId, slot.ServiceId, slot.StartUtc, slot.EndUtc, callerName, callerPhone);
        var ok = await _store.TryAddBookingAsync(booking, ct);
        if (!ok)
        {
            return BookResult.Fail("slot_taken");
        }

        // TODO 2: mirror the booking onto the owner's real calendar — BEST EFFORT.
        //   The slot is already ours in SQL, so a calendar hiccup must NOT fail the booking.
        try
        {
            var evt = new CalendarEvent(slot.ServiceId, slot.StartUtc, slot.EndUtc, callerName, callerPhone);
            var externalId = await _calendar.CreateEventAsync(evt, ct);
            await _store.SetExternalEventIdAsync(confirmationId, externalId, ct);   // best-effort, same catch covers it
            _trace($"[calendar] event {externalId} mirrored for {confirmationId}");
        }
        catch (Exception ex)
        {
            _trace($"[calendar] WARN mirror failed for {confirmationId}: {ex.Message}");
            //     // swallow — do not rethrow; reconciliation heals the mirror
        }

        lock (_gate) { _holds.Remove(holdId); }
        return BookResult.Ok(confirmationId);
    }

    private void PurgeExpiredHolds()
    {
        // remove every _holds entry whose ExpiresUtc <= _clock.GetUtcNow().
        var now = _clock.GetUtcNow();
        _holds.Keys.Where(holdId => _holds[holdId].ExpiresUtc <= now).ToList().ForEach(holdId => _holds.Remove(holdId));
    }

    // Caller must already hold _gate. Exact mirror of PurgeExpiredHolds.
    private void PurgeExpiredSlots()
    {
        // Remove every _slots entry whose ExpiresUtc <= _clock.GetUtcNow().
        _slots.Keys.Where(slotId => _slots[slotId].ExpiresUtc <= _clock.GetUtcNow()).ToList().ForEach(slotId => _slots.Remove(slotId));
    }

    private (DateTimeOffset OpenUtc, DateTimeOffset CloseUtc) BusinessWindowUtc(DateOnly date)
    {
        var localOpen = date.ToDateTime(_hours.Open);    // Kind=Unspecified
        var localClose = date.ToDateTime(_hours.Close);
        var openUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localOpen, _businessTimeZone));
        var closeUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localClose, _businessTimeZone));
        return (openUtc, closeUtc);
    }

    private async Task<IReadOnlyList<BusyInterval>> SafeGetBusyAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        try
        {
            return await _calendar.GetBusyAsync(fromUtc, toUtc, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _trace($"[calendar] free/busy read failed, degrading to our-bookings-only: {ex.Message}");
            return Array.Empty<BusyInterval>();
        }
    }
}