namespace Receptionist.Infrastructure;

public sealed class CallLogRow
{
    public string CallId { get; set; } = "";     // PK — Twilio CallSid (Guid for non-telephony)
    public string TenantId { get; set; } = "";    // the usual isolation discriminator
    public DateTime StartedUtc { get; set; }      // UTC DateTime, like BookingRow
    public DateTime EndedUtc { get; set; }
    public string Outcome { get; set; } = "";     // CallOutcome.ToString() — readable in the db
    public string? ConfirmationId { get; set; }   // set when Outcome == Booked
    public string? CallerPhone { get; set; }      // null for now
}