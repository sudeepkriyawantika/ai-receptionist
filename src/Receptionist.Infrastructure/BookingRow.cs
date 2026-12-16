namespace Receptionist.Infrastructure;

// EF entity — the SHAPE OF THE ROW, not the domain Booking. Storage concerns only.
public sealed class BookingRow
{
    public string ConfirmationId { get; set; } = "";   // TODO: primary key
    public string TenantId { get; set; } = "";          // TODO: the discriminator — isolation lives here
    public string ServiceId { get; set; } = "";
    public DateTime StartUtc { get; set; }              // store UTC DateTime (Kind=Utc), not DateTimeOffset
    public DateTime EndUtc { get; set; }
    public string CallerName { get; set; } = "";
    public string CallerPhone { get; set; } = "";
    public string? ExternalEventId { get; set; }
}