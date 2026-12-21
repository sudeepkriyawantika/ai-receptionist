namespace Receptionist.Infrastructure;

public sealed class JobApplicationRow
{
    public string ReferenceId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string? CallId { get; set; }
    public string ApplicantName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Certification { get; set; } = "";
    public string YearsExperience { get; set; } = "";
    public string PreferredCounties { get; set; } = "";
    public string EmploymentType { get; set; } = "Either";
    public string Status { get; set; } = "New";
    public DateTime? ResumeLinkSentUtc { get; set; }
    public string? ResumeUploadTokenHash { get; set; }
    public DateTime? ResumeUploadTokenExpiresUtc { get; set; }
    public string? ResumeBlobPath { get; set; }
    public string? ResumeFileName { get; set; }
    public string? ResumeContentType { get; set; }
    public long? ResumeSizeBytes { get; set; }
    public DateTime? ResumeUploadedUtc { get; set; }
    public string? OwnerNotes { get; set; }
    public DateTime CreatedUtc { get; set; }
}
