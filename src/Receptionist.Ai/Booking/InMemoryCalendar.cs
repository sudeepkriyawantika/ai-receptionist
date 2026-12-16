namespace Receptionist.Ai.Booking;

// A confirmed booking. Server-owned — the model never constructs one of these,
// it only ever receives a ConfirmationId back.
public sealed record Booking(string ConfirmationId, string ServiceId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, 
    string CallerName, string CallerPhone, string? ExternalEventId = null);

// Outcome of asking to hold a slot: either a HoldId + expiry, or a reason string.
public sealed record HoldResult(bool Success, string? HoldId, DateTimeOffset? ExpiresUtc, string? Error)
{
    public static HoldResult Ok(string holdId, DateTimeOffset expiresUtc) => new(true, holdId, expiresUtc, null);
    public static HoldResult Fail(string error) => new(false, null, null, error);
}

// Outcome of asking to book: either a ConfirmationId, or a reason string.
public sealed record BookResult(bool Success, string? ConfirmationId, string? Error)
{
    public static BookResult Ok(string confirmationId) => new(true, confirmationId, null);
    public static BookResult Fail(string error) => new(false, null, error);
}

public sealed record AvailableSlot(string SlotId, string ServiceId, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

// The authoritative booking state for one tenant, held in memory.
//
// The model proposes a slot; only this type knows
// what is actually free, and only this type mutates state. All access is guarded by
// a single lock so two concurrent calls can never double-book — concurrency lives
// HERE so that nothing upstream (tools, loop, model) has to think about it.
public sealed class InMemoryCalendar
{
    // Business hours, in UTC for now.
    // (Real tenants have a timezone — that moves onto the tenant in Module 7.)
    private const int BusinessOpenHourUtc = 9;
    private const int BusinessCloseHourUtc = 17;
    private static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SlotOfferDuration = TimeSpan.FromMinutes(10);

    // Slots we've OFFERED, keyed by a short opaque slot id. The authoritative slot facts
    // live HERE (server-side); the model just carries the id back. Same idea as _holds.
    private readonly Dictionary<string, (SlotTokenPayload Slot, DateTimeOffset ExpiresUtc)> _slots = new();

    private readonly object _gate = new();

    // Confirmed bookings, keyed by (serviceId, startUtc) so a clash is an O(1) lookup.
    private readonly Dictionary<(string ServiceId, DateTimeOffset StartUtc), Booking> _bookings = new();

    // Live holds, keyed by hold id. A hold past its ExpiresUtc is treated as gone.
    private readonly Dictionary<string, (SlotTokenPayload Slot, DateTimeOffset ExpiresUtc)> _holds = new();

    private readonly TimeProvider _clock;

    public InMemoryCalendar(TimeProvider? clock = null)
    {
        // store `clock ?? TimeProvider.System` in _clock.
        // Injecting the clock lets a unit test fast-forward past HoldDuration
        // without a real Thread.Sleep. (This is why we don't call DateTimeOffset.UtcNow directly.)
        _clock = clock ?? TimeProvider.System;
    }

    // All the bookable slots for a service on a given date.
    public IReadOnlyList<SlotTokenPayload> GetAvailability(string serviceId, DateOnly date, int durationMinutes)
    {
        lock (_gate)
        {
            // call PurgeExpiredHolds() first, so expired holds free their slots up.
            PurgeExpiredHolds();

            // build candidate slots for `date`:
            //   - first start = `date` at BusinessOpenHourUtc:00:00 UTC
            //     (new DateTimeOffset(date.Year, date.Month, date.Day, BusinessOpenHourUtc, 0, 0, TimeSpan.Zero))
            //   - step forward by durationMinutes
            //   - stop once a slot's END would pass BusinessCloseHourUtc
            //   - each candidate = (startUtc, endUtc = startUtc + durationMinutes)
            var candidates = new List<SlotTokenPayload>();
            var startUtc = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessOpenHourUtc, 0, 0, TimeSpan.Zero);
            var closeUtc = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessCloseHourUtc, 0, 0, TimeSpan.Zero);
            var step = TimeSpan.FromMinutes(durationMinutes);

            for (var slotStart = startUtc; slotStart + step <= closeUtc; slotStart += step)
            {
                candidates.Add(new SlotTokenPayload(serviceId, slotStart, slotStart + step));
            }

            //  keep only candidates that are NEITHER booked NOR currently held:
            //   - booked -> _bookings.ContainsKey((serviceId, startUtc))
            //   - held   -> any _holds value whose Slot.ServiceId == serviceId && Slot.StartUtc == startUtc

            candidates.RemoveAll(slot => _bookings.ContainsKey((slot.ServiceId, slot.StartUtc)) ||
                               _holds.Values.Any(hold => hold.Slot.ServiceId == slot.ServiceId && hold.Slot.StartUtc == slot.StartUtc));

            // project each survivor into SlotTokenPayload(serviceId, startUtc, endUtc) and return a list.
            // (Note: the calendar returns PLAIN payloads. Minting the signed token is the TOOL's job,
            // not the calendar's — crypto and state stay in separate components.)
            return candidates;
        }
    }

    public IReadOnlyList<AvailableSlot> OfferSlots(string serviceId, DateOnly date, int durationMinutes)
    {
        lock (_gate)
        {
            // 1. reuse the existing availability logic (reentrant lock — safe):
            var free = GetAvailability(serviceId, date, durationMinutes);

            // 2. keep the registry from growing without bound:
            PurgeExpiredSlots();

            // 3. staple a fresh handle onto each free slot, file it
            //    server-side, and return the id + facts.
            var result = new List<AvailableSlot>(free.Count);
            foreach (var slot in free)
            {
                string id = Guid.NewGuid().ToString("N");
                _slots[id] = (slot, _clock.GetUtcNow() + SlotOfferDuration);
                result.Add(new AvailableSlot(id, slot.ServiceId, slot.StartUtc, slot.EndUtc));
            }
            return result;
        }
    }

    // Place a short-lived hold so another caller can't take this slot mid-conversation.
    public HoldResult TryHold(SlotTokenPayload slot)
    {
        lock (_gate)
        {
            // PurgeExpiredHolds() first.
            PurgeExpiredHolds();
            // already booked?  -> HoldResult.Fail("slot_taken").
            if (_bookings.ContainsKey((slot.ServiceId, slot.StartUtc)))
            {
                return HoldResult.Fail("slot_taken");
            }
            // already has a live hold? -> HoldResult.Fail("slot_held").
            if (_holds.Values.Any(hold => hold.Slot.ServiceId == slot.ServiceId && hold.Slot.StartUtc == slot.StartUtc))
            {
                return HoldResult.Fail("slot_held");
            }
            // otherwise create the hold
            var holdId = Guid.NewGuid().ToString("N");
            var expiresUtc = _clock.GetUtcNow() + HoldDuration;
            _holds[holdId] = (slot, expiresUtc);
            return HoldResult.Ok(holdId, expiresUtc);
        }
    }

    public HoldResult TryHold(string slotId)
    {
        lock (_gate)
        {
            PurgeExpiredHolds();
            PurgeExpiredSlots();

            // Look up slotId in _slots. If it's not there (never offered, or the offer
            //    expired and got purged), return HoldResult.Fail("unknown_slot").
            if (!_slots.TryGetValue(slotId, out var slotEntry))
            {
                return HoldResult.Fail("unknown_slot");
            }

            // Otherwise DELEGATE to the existing TryHold(SlotTokenPayload) overload with
            //    the looked-up payload, and return its result.
            return TryHold(slotEntry.Slot);
        }
    }

    // Turn a live hold into a confirmed booking.
    public BookResult TryBook(string holdId, string callerName, string callerPhone)
    {
        lock (_gate)
        {
            // PurgeExpiredHolds() first.
            PurgeExpiredHolds();
            // _holds doesn't contain holdId (never existed, or expired & purged)
            //          -> BookResult.Fail("hold_expired").
            if (!_holds.TryGetValue(holdId, out var hold))
            {
                return BookResult.Fail("hold_expired");
            }
            // defensive re-check: that slot somehow already booked? -> Fail("slot_taken").
            if (_bookings.ContainsKey((hold.Slot.ServiceId, hold.Slot.StartUtc)))
            {
                return BookResult.Fail("slot_taken");
            }
            // commit the booking
            var confirmationId = Guid.NewGuid().ToString("N");
            var booking = new Booking(confirmationId, hold.Slot.ServiceId, hold.Slot.StartUtc, hold.Slot.EndUtc, callerName, callerPhone);
            _bookings[(hold.Slot.ServiceId, hold.Slot.StartUtc)] = booking;
            _holds.Remove(holdId);
            return BookResult.Ok(confirmationId);
        }
    }

    // Caller must already hold _gate.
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
}