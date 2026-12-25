using System.ComponentModel;
using System.Text.Json;
using Microsoft.SemanticKernel;
using Receptionist.Ai.Notifications;
using Receptionist.Ai.Training;

namespace Receptionist.Ai.Tools;

public sealed class TrainingPlugin
{
    private readonly string _businessName;
    private readonly string _referencePrefix;
    private readonly bool _allowWaitlist;
    private readonly bool _allowSelfReschedule;
    private readonly string? _twilioFrom;
    private readonly TimeZoneInfo _tz;
    private readonly ITrainingStore _store;
    private readonly ISmsSender _sms;

    public TrainingPlugin(
        TenantEntry tenant,
        ITrainingStore store,
        ISmsSender? sms = null)
    {
        _businessName = tenant.BusinessName;
        _referencePrefix = string.IsNullOrWhiteSpace(tenant.Notifications?.ReferencePrefix)
            ? "TRN"
            : $"{tenant.Notifications!.ReferencePrefix.Trim().ToUpperInvariant()}-TRN";
        _allowWaitlist = tenant.Training?.AllowWaitlist ?? true;
        _allowSelfReschedule = tenant.Training?.AllowSelfReschedule ?? true;
        _twilioFrom = tenant.Notifications?.TwilioFromNumber;
        _tz = ResolveTimeZone(tenant.TimeZoneId);
        _store = store;
        _sms = sms ?? new NoOpSmsSender();
    }

    [KernelFunction("list_training_sessions")]
    [Description("List upcoming training sessions with local date/time and seats remaining. Always call before offering training dates to the caller.")]
    public async Task<string> ListTrainingSessions(
        [Description("Optional course name filter.")] string? courseName = null,
        [Description("Number of days ahead to search (default 60).")] int daysAhead = 60)
    {
        var now = DateTimeOffset.UtcNow;
        var to = now.AddDays(Math.Clamp(daysAhead, 1, 180));
        var sessions = await _store.ListUpcomingSessionsAsync(now, to, null, includeCancelled: false, CancellationToken.None);

        if (!string.IsNullOrWhiteSpace(courseName))
        {
            sessions = sessions
                .Where(s => s.CourseName.Contains(courseName.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var shaped = sessions.Select(s =>
        {
            var localStart = TimeZoneInfo.ConvertTime(s.StartUtc, _tz);
            var localEnd = TimeZoneInfo.ConvertTime(s.EndUtc, _tz);
            return new
            {
                sessionId = s.SessionId,
                courseName = s.CourseName,
                date = localStart.ToString("yyyy-MM-dd"),
                startTime = localStart.ToString("HH:mm"),
                endTime = localEnd.ToString("HH:mm"),
                seatsRemaining = s.SeatsRemaining,
                isFull = s.IsFull,
                waitlistedCount = s.WaitlistedCount,
                location = s.LocationOrLink
            };
        });

        return JsonSerializer.Serialize(shaped);
    }

    [KernelFunction("book_training_seat")]
    [Description("Book one seat in a specific training session. Prevents duplicate bookings for the same caller. If full, returns session_full so you can offer the waitlist or next date.")]
    public async Task<string> BookTrainingSeat(
        [Description("The sessionId returned by list_training_sessions.")] string sessionId,
        [Description("Caller's full name.")] string callerName,
        [Description("Caller's phone number.")] string callerPhone,
        [Description("Caller's email address, if provided.")] string? callerEmail = null)
    {
        var result = await _store.BookSeatAsync(sessionId, callerName, callerPhone, callerEmail, _referencePrefix, CancellationToken.None);
        if (!result.Success)
            return JsonSerializer.Serialize(new { success = false, error = result.Error, allowWaitlist = _allowWaitlist });

        if (result.Session is not null)
        {
            var local = TimeZoneInfo.ConvertTime(result.Session.StartUtc, _tz);
            await TrySmsAsync(callerPhone,
                $"{_businessName}: Your training seat for {result.Session.CourseName} on {local:MMM d, yyyy h:mm tt} is confirmed. Ref #: {result.ReferenceId}");
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            referenceId = result.ReferenceId,
            status = result.Status,
            seatsRemaining = result.Session?.SeatsRemaining
        });
    }

    [KernelFunction("join_training_waitlist")]
    [Description("Place the caller on the waitlist for a full training session.")]
    public async Task<string> JoinTrainingWaitlist(
        [Description("The sessionId returned by list_training_sessions.")] string sessionId,
        [Description("Caller's full name.")] string callerName,
        [Description("Caller's phone number.")] string callerPhone,
        [Description("Caller's email address, if provided.")] string? callerEmail = null)
    {
        if (!_allowWaitlist)
            return JsonSerializer.Serialize(new { success = false, error = "waitlist_disabled" });

        var result = await _store.JoinWaitlistAsync(sessionId, callerName, callerPhone, callerEmail, _referencePrefix, CancellationToken.None);
        if (!result.Success)
            return JsonSerializer.Serialize(new { success = false, error = result.Error });

        await TrySmsAsync(callerPhone,
            $"{_businessName}: You are #{result.WaitlistPosition} on the waitlist for {result.Session?.CourseName}. Ref #: {result.ReferenceId}");

        return JsonSerializer.Serialize(new
        {
            success = true,
            referenceId = result.ReferenceId,
            status = result.Status,
            waitlistPosition = result.WaitlistPosition
        });
    }

    [KernelFunction("find_training_bookings")]
    [Description("Look up a caller's existing training booking(s) by phone number or referenceId so they can cancel or reschedule.")]
    public async Task<string> FindTrainingBookings(
        [Description("Caller's phone number, if known.")] string? callerPhone = null,
        [Description("Booking reference ID, if known.")] string? referenceId = null)
    {
        var items = await _store.FindEnrollmentsAsync(callerPhone, referenceId, CancellationToken.None);
        return JsonSerializer.Serialize(items.Select(e => new
        {
            referenceId = e.ReferenceId,
            sessionId = e.SessionId,
            status = e.Status,
            waitlistPosition = e.WaitlistPosition,
            callerName = e.CallerName
        }));
    }

    [KernelFunction("cancel_training_booking")]
    [Description("Cancel an existing training booking or waitlist entry using its referenceId.")]
    public async Task<string> CancelTrainingBooking(
        [Description("The booking referenceId.")] string referenceId)
    {
        var result = await _store.CancelEnrollmentAsync(referenceId, CancellationToken.None);
        if (!result.Success)
            return JsonSerializer.Serialize(new { success = false, error = result.Error });

        string? promotedRef = null;
        if (_allowWaitlist && result.Session is not null && !result.Session.IsFull)
        {
            var promoted = await _store.PromoteNextFromWaitlistAsync(result.Session.SessionId, CancellationToken.None);
            if (promoted is not null)
            {
                promotedRef = promoted.ReferenceId;
                var local = TimeZoneInfo.ConvertTime(result.Session.StartUtc, _tz);
                await TrySmsAsync(promoted.CallerPhone,
                    $"{_businessName}: Good news! A seat opened up for {result.Session.CourseName} on {local:MMM d, yyyy h:mm tt}. You are now CONFIRMED. Ref #: {promoted.ReferenceId}");
            }
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            referenceId = result.ReferenceId,
            status = result.Status,
            waitlistPromotedReferenceId = promotedRef
        });
    }

    [KernelFunction("reschedule_training_booking")]
    [Description("Move an existing training booking to a different sessionId.")]
    public async Task<string> RescheduleTrainingBooking(
        [Description("The existing booking referenceId.")] string referenceId,
        [Description("The new sessionId from list_training_sessions.")] string newSessionId)
    {
        if (!_allowSelfReschedule)
            return JsonSerializer.Serialize(new { success = false, error = "reschedule_disabled" });

        var result = await _store.RescheduleEnrollmentAsync(referenceId, newSessionId, _allowWaitlist, CancellationToken.None);
        if (!result.Success)
            return JsonSerializer.Serialize(new { success = false, error = result.Error });

        return JsonSerializer.Serialize(new
        {
            success = true,
            referenceId = result.ReferenceId,
            status = result.Status,
            waitlistPosition = result.WaitlistPosition
        });
    }

    private async Task TrySmsAsync(string phone, string body)
    {
        if (string.IsNullOrWhiteSpace(phone)) return;
        try { await _sms.SendAsync(new SmsMessage(phone, body, _twilioFrom), CancellationToken.None); }
        catch { /* Non-blocking notification failure */ }
    }

    private static TimeZoneInfo ResolveTimeZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { return TimeZoneInfo.Utc; }
    }
}
