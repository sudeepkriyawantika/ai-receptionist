namespace Receptionist.Ai.Intake;

public static class IntakeStatuses
{
    public const string PendingReview = "PendingReview";
    public const string Accepted = "Accepted";
    public const string Declined = "Declined";
    public const string Contacted = "Contacted";

    public const string New = "New";
    public const string InProgress = "InProgress";
    public const string Resolved = "Resolved";

    public const string Interview = "Interview";
    public const string Hired = "Hired";
    public const string Rejected = "Rejected";

    public const string Open = "Open";
    public const string Covered = "Covered";
    public const string Closed = "Closed";
    public const string AssessmentBooked = "AssessmentBooked";
    public const string Converted = "Converted";
    public const string Investigating = "Investigating";
}

public sealed record CaregiverCallout(
    string ReferenceId,
    string TenantId,
    string? CallId,
    string? CaregiverId,
    string CaregiverName,
    string CaregiverPhone,
    string PatientAssignment,
    string ShiftDate,
    string Reason,
    DateTimeOffset NotifiedUtc,
    string Status,
    string? OwnerNotes);

public sealed record ClientInquiry(
    string ReferenceId,
    string TenantId,
    string? CallId,
    string ClientName,
    string ContactPhone,
    string? ContactEmail,
    string ServiceLocation,
    string CareRequirements,
    string? PreferredSchedule,
    string? PaymentOrInsurance,
    string Status,
    string? OwnerNotes,
    DateTimeOffset CreatedUtc);

public sealed record ComplaintRecord(
    string ReferenceId,
    string TenantId,
    string? CallId,
    string CallerName,
    string CallerPhone,
    string Category,
    string Description,
    string AssignedDepartment,
    string Severity,
    string Status,
    string? ResolutionNotes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ResolvedUtc);

public static class MessagePriority
{
    public const string Urgent = "Urgent";
    public const string Routine = "Routine";
}

public sealed record ProviderReferral(
    string ReferenceId,
    string TenantId,
    string? CallId,
    string ProviderName,
    string CompanyName,
    string? ProviderPhone,
    string? ProviderEmail,
    string PreferredFollowUp,
    string PatientName,
    string PatientId,
    string PatientCity,
    string ProblemSummary,
    string Status,
    string? OwnerNotes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record PatientMessage(
    string ReferenceId,
    string TenantId,
    string? CallId,
    string CallerName,
    string CallerPhone,
    string? PatientName,
    string Category,
    string Priority,
    string MessageText,
    string Status,
    string? OwnerNotes,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ResolvedUtc);

public sealed record JobApplication(
    string ReferenceId,
    string TenantId,
    string? CallId,
    string ApplicantName,
    string Phone,
    string Email,
    string Certification,
    string YearsExperience,
    string PreferredCounties,
    string EmploymentType,
    string Status,
    DateTimeOffset? ResumeLinkSentUtc,
    string? OwnerNotes,
    DateTimeOffset CreatedUtc,
    string? ResumeBlobPath = null,
    string? ResumeFileName = null,
    string? ResumeContentType = null,
    long? ResumeSizeBytes = null,
    DateTimeOffset? ResumeUploadedUtc = null);

public interface IIntakeStore
{
    Task<string> AddProviderReferralAsync(ProviderReferral referral, CancellationToken ct);
    Task<IReadOnlyList<ProviderReferral>> ListProviderReferralsAsync(string? status, int limit, CancellationToken ct);
    Task<ProviderReferral?> GetProviderReferralAsync(string referenceId, CancellationToken ct);
    Task<bool> UpdateProviderReferralStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct);

    Task<string> AddPatientMessageAsync(PatientMessage message, CancellationToken ct);
    Task<IReadOnlyList<PatientMessage>> ListPatientMessagesAsync(string? priority, string? status, int limit, CancellationToken ct);
    Task<PatientMessage?> GetPatientMessageAsync(string referenceId, CancellationToken ct);
    Task<bool> UpdatePatientMessageStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct);

    Task<string> AddJobApplicationAsync(JobApplication application, CancellationToken ct);
    Task<IReadOnlyList<JobApplication>> ListJobApplicationsAsync(string? status, int limit, CancellationToken ct);
    Task<JobApplication?> GetJobApplicationAsync(string referenceId, CancellationToken ct);
    Task<bool> UpdateJobApplicationStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct);
    Task MarkResumeLinkSentAsync(string referenceId, DateTimeOffset sentUtc, CancellationToken ct);
    Task SetResumeUploadTokenAsync(string referenceId, string tokenHash, DateTimeOffset expiresUtc, CancellationToken ct) =>
        Task.CompletedTask;

    Task<string> AddCaregiverCalloutAsync(CaregiverCallout callout, CancellationToken ct) =>
        Task.FromResult(callout.ReferenceId);
    Task<IReadOnlyList<CaregiverCallout>> ListCaregiverCalloutsAsync(string? status, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CaregiverCallout>>([]);
    Task<bool> UpdateCaregiverCalloutStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct) =>
        Task.FromResult(false);

    Task<string> AddClientInquiryAsync(ClientInquiry inquiry, CancellationToken ct) =>
        Task.FromResult(inquiry.ReferenceId);
    Task<IReadOnlyList<ClientInquiry>> ListClientInquiriesAsync(string? status, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ClientInquiry>>([]);
    Task<bool> UpdateClientInquiryStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct) =>
        Task.FromResult(false);

    Task<string> AddComplaintAsync(ComplaintRecord complaint, CancellationToken ct) =>
        Task.FromResult(complaint.ReferenceId);
    Task<IReadOnlyList<ComplaintRecord>> ListComplaintsAsync(string? status, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ComplaintRecord>>([]);
    Task<bool> UpdateComplaintStatusAsync(string referenceId, string status, string? assignedDepartment, string? resolutionNotes, CancellationToken ct) =>
        Task.FromResult(false);
}
