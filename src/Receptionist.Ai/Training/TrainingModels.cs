namespace Receptionist.Ai.Training;

public static class EnrollmentStatus
{
    public const string Confirmed = "Confirmed";
    public const string Waitlisted = "Waitlisted";
    public const string Cancelled = "Cancelled";
}

public sealed record TrainingCourse(
    string CourseId,
    string TenantId,
    string Name,
    string Description,
    int DurationMinutes,
    bool IsActive);

public sealed record TrainingSession(
    string SessionId,
    string TenantId,
    string CourseId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int MaxCapacity,
    string? LocationOrLink,
    string? ExternalCalendarEventId,
    bool IsCancelled);

public sealed record TrainingSessionAvailability(
    string SessionId,
    string CourseId,
    string CourseName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int MaxCapacity,
    int ConfirmedCount,
    int WaitlistedCount,
    string? LocationOrLink,
    bool IsCancelled)
{
    public int SeatsRemaining => Math.Max(0, MaxCapacity - ConfirmedCount);
    public bool IsFull => SeatsRemaining == 0;
}

public sealed record TrainingEnrollment(
    string EnrollmentId,
    string ReferenceId,
    string TenantId,
    string SessionId,
    string CourseId,
    string CallerName,
    string CallerPhone,
    string? CallerEmail,
    string Status,
    int? WaitlistPosition,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc);

public sealed record TrainingBookingResult(
    bool Success,
    string? Error,
    string? ReferenceId,
    string? Status,
    int? WaitlistPosition,
    TrainingSessionAvailability? Session);

public interface ITrainingStore
{
    Task<IReadOnlyList<TrainingCourse>> ListCoursesAsync(bool activeOnly, CancellationToken ct);
    Task UpsertCourseAsync(TrainingCourse course, CancellationToken ct);

    Task<IReadOnlyList<TrainingSessionAvailability>> ListUpcomingSessionsAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset? toUtc,
        string? courseId,
        bool includeCancelled,
        CancellationToken ct);

    Task<TrainingSessionAvailability?> GetSessionAvailabilityAsync(string sessionId, CancellationToken ct);
    Task<TrainingSession> CreateSessionAsync(TrainingSession session, CancellationToken ct);
    Task<bool> CancelSessionAsync(string sessionId, CancellationToken ct);
    Task<bool> UpdateSessionCapacityAsync(string sessionId, int maxCapacity, CancellationToken ct);

    Task<IReadOnlyList<TrainingEnrollment>> ListEnrollmentsForSessionAsync(string sessionId, CancellationToken ct);
    Task<IReadOnlyList<TrainingEnrollment>> FindEnrollmentsAsync(string? callerPhone, string? referenceId, CancellationToken ct);

    Task<TrainingBookingResult> BookSeatAsync(
        string sessionId,
        string callerName,
        string callerPhone,
        string? callerEmail,
        string referencePrefix,
        CancellationToken ct);

    Task<TrainingBookingResult> JoinWaitlistAsync(
        string sessionId,
        string callerName,
        string callerPhone,
        string? callerEmail,
        string referencePrefix,
        CancellationToken ct);

    Task<TrainingBookingResult> CancelEnrollmentAsync(string referenceId, CancellationToken ct);

    Task<TrainingBookingResult> RescheduleEnrollmentAsync(
        string referenceId,
        string newSessionId,
        bool allowWaitlist,
        CancellationToken ct);

    Task<TrainingBookingResult> PromoteEnrollmentAsync(string referenceId, CancellationToken ct) =>
        Task.FromResult(new TrainingBookingResult(false, "not_supported", null, null, null, null));

    Task<TrainingEnrollment?> PromoteNextFromWaitlistAsync(string sessionId, CancellationToken ct) =>
        Task.FromResult<TrainingEnrollment?>(null);
}
