namespace Receptionist.Infrastructure;

public sealed class TrainingCourseRow
{
    public string CourseId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int DurationMinutes { get; set; } = 60;
    public bool IsActive { get; set; } = true;
}

public sealed class TrainingSessionRow
{
    public string SessionId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string CourseId { get; set; } = "";
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public int MaxCapacity { get; set; } = 20;
    public string? LocationOrLink { get; set; }
    public string? ExternalCalendarEventId { get; set; }
    public bool IsCancelled { get; set; }
    public byte[]? RowVersion { get; set; }
}

public sealed class TrainingEnrollmentRow
{
    public string EnrollmentId { get; set; } = "";
    public string ReferenceId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string CourseId { get; set; } = "";
    public string CallerName { get; set; } = "";
    public string CallerPhone { get; set; } = "";
    public string? CallerEmail { get; set; }
    public string Status { get; set; } = "Confirmed";
    public int? WaitlistPosition { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
}
