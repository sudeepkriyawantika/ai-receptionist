namespace Receptionist.Infrastructure;

public sealed class PatientMessageRow
{
    public string ReferenceId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string? CallId { get; set; }
    public string CallerName { get; set; } = "";
    public string CallerPhone { get; set; } = "";
    public string? PatientName { get; set; }
    public string Category { get; set; } = "Message";
    public string Priority { get; set; } = "Routine";
    public string MessageText { get; set; } = "";
    public string Status { get; set; } = "New";
    public string? OwnerNotes { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? ResolvedUtc { get; set; }
}
