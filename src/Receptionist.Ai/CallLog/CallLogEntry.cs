namespace Receptionist.Ai.CallLog;

// What a call RESULTED in — derived from which tools fired. Ordered by "success";
// the gap that matters for the exit metric is Transferred vs everything else.
public enum CallOutcome
{
    Abandoned,
    Handled,
    MessageTaken,
    ReferralTaken,
    ApplicationReceived,
    CaregiverCalloutLogged,
    ClientInquiryLogged,
    ComplaintLogged,
    TrainingWaitlisted,
    TrainingCancelled,
    TrainingBooked,
    Transferred,
    Booked
}

// One row per call. CallId = Twilio CallSid (natural unique key); CallerPhone stays
// null until the dialed->tenant <Parameter> routing lands (separate follow-on).
public sealed record CallLogEntry(
    string CallId, string TenantId,
    DateTimeOffset StartedUtc, DateTimeOffset EndedUtc,
    CallOutcome Outcome, string? ConfirmationId, string? CallerPhone,
    string? ReferenceId = null, string? FlowType = null);