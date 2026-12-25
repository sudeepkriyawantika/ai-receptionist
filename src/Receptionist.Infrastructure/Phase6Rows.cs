namespace Receptionist.Infrastructure;

public sealed class CaregiverCalloutRow
{
    public string ReferenceId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string? CallId { get; set; }
    public string? CaregiverId { get; set; }
    public string CaregiverName { get; set; } = "";
    public string CaregiverPhone { get; set; } = "";
    public string PatientAssignment { get; set; } = "";
    public string ShiftDate { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime NotifiedUtc { get; set; }
    public string Status { get; set; } = "Open";
    public string? OwnerNotes { get; set; }
}

public sealed class ClientInquiryRow
{
    public string ReferenceId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string? CallId { get; set; }
    public string ClientName { get; set; } = "";
    public string ContactPhone { get; set; } = "";
    public string? ContactEmail { get; set; }
    public string ServiceLocation { get; set; } = "";
    public string CareRequirements { get; set; } = "";
    public string? PreferredSchedule { get; set; }
    public string? PaymentOrInsurance { get; set; }
    public string Status { get; set; } = "New";
    public string? OwnerNotes { get; set; }
    public DateTime CreatedUtc { get; set; }
}

public sealed class ComplaintRow
{
    public string ReferenceId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string? CallId { get; set; }
    public string CallerName { get; set; } = "";
    public string CallerPhone { get; set; } = "";
    public string Category { get; set; } = "General";
    public string Description { get; set; } = "";
    public string AssignedDepartment { get; set; } = "Management";
    public string Severity { get; set; } = "Standard";
    public string Status { get; set; } = "Open";
    public string? ResolutionNotes { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? ResolvedUtc { get; set; }
}
