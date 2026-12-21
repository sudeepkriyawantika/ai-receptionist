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
}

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
}
