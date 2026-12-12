namespace Receptionist.Ai.Booking;

// The durable sibling of InMemoryCalendar: booking RULES (slot generation, holds, TTL)
// live here; the one piece of durable state (confirmed bookings) is delegated to IBookingStore.
// Holds and offered slots stay in memory (ephemeral tier). Rule: never await inside the lock.
public sealed class Calendar
{
    private const int BusinessOpenHourUtc = 9;
    private const int BusinessCloseHourUtc = 17;
    private static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SlotOfferDuration = TimeSpan.FromMinutes(10);

    private readonly IBookingStore _store;      // durable: confirmed bookings
    private readonly TimeProvider _clock;
    private readonly object _gate = new();

    private readonly Dictionary<string, (SlotTokenPayload Slot, DateTimeOffset ExpiresUtc)> _slots = new();
    private readonly Dictionary<string, (SlotTokenPayload Slot, DateTimeOffset ExpiresUtc)> _holds = new();

    public Calendar(IBookingStore store, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _store = store;
    }

    // Pure, stateless slot generation — no lock, no state. Same loop you wrote in
    // InMemoryCalendar.GetAvailability, minus the booked/held filtering (callers do that).
    private static List<SlotTokenPayload> GenerateCandidates(string serviceId, DateOnly date, int durationMinutes)
    {
        var candidates = new List<SlotTokenPayload>();
        var startUtc = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessOpenHourUtc, 0, 0, TimeSpan.Zero);
        var closeUtc = new DateTimeOffset(date.Year, date.Month, date.Day, BusinessCloseHourUtc, 0, 0, TimeSpan.Zero);
        var step = TimeSpan.FromMinutes(durationMinutes);

        candidates.AddRange(Enumerable.Range(0, (int)((closeUtc - startUtc).TotalMinutes / durationMinutes))
            .Select(i => new SlotTokenPayload(serviceId, startUtc + TimeSpan.FromMinutes(i * durationMinutes), startUtc + TimeSpan.FromMinutes((i + 1) * durationMinutes))));
        return candidates;
    }

    public async Task<IReadOnlyList<AvailableSlot>> OfferSlotsAsync(
        string serviceId, DateOnly date, int durationMinutes, CancellationToken ct, string? includeHoldId = null)
    {
        var bookedSlots = await _store.GetBookingsForDateAsync(serviceId, date, ct);
        var bookedStartUtc = new HashSet<DateTimeOffset>(bookedSlots.Select(b => b.StartUtc));
        var candidates = GenerateCandidates(serviceId, date, durationMinutes);

        lock (_gate)
        {
            PurgeExpiredHolds();
            PurgeExpiredSlots();


            DateTimeOffset? ownHeldStart =
                includeHoldId is not null && _holds.TryGetValue(includeHoldId, out var own)
                    ? own.Slot.StartUtc : null;

            var availableCandidates = candidates.Where(slot =>
                !bookedStartUtc.Contains(slot.StartUtc) &&
                   (slot.StartUtc == ownHeldStart ||
                    !_holds.Values.Any(h => h.Slot.ServiceId == serviceId && h.Slot.StartUtc == slot.StartUtc))).ToList();

            //var availableCandidates = candidates.Where(slot => !bookedStartUtc.Contains(slot.StartUtc) &&
            //    !_holds.Values.Any(h => h.Slot.ServiceId == serviceId && h.Slot.StartUtc == slot.StartUtc)).ToList();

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
        {
            return HoldResult.Fail("slot_taken");
        }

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
}