namespace Receptionist.Infrastructure;

public sealed class ProviderReferralRow
{
    public string ReferenceId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string? CallId { get; set; }
    public string ProviderName { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string? ProviderPhone { get; set; }
    public string? ProviderEmail { get; set; }
    public string PreferredFollowUp { get; set; } = "Call";
    public string PatientName { get; set; } = "";
    public string PatientId { get; set; } = "";
    public string PatientCity { get; set; } = "";
    public string ProblemSummary { get; set; } = "";
    public string Status { get; set; } = "PendingReview";
    public string? OwnerNotes { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
}
