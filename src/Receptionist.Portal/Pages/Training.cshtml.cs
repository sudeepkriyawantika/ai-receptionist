using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Receptionist.Ai;
using Receptionist.Ai.Training;
using Receptionist.Infrastructure;
using Receptionist.Portal.Auth;

namespace Receptionist.Portal.Pages;

[Authorize(Policy = PortalPolicies.TenantViewer)]
public sealed class TrainingModel : PageModel
{
    private readonly DbContextOptions<BookingDbContext> _dbOptions;
    private readonly ITenantConfigStore _configStore;

    public TrainingModel(DbContextOptions<BookingDbContext> dbOptions, ITenantConfigStore configStore)
    {
        _dbOptions = dbOptions;
        _configStore = configStore;
    }

    public string BusinessName { get; private set; } = "";
    public string TimeZoneId { get; private set; } = "UTC";
    public string? SelectedSessionId { get; private set; }
    public string? Banner { get; private set; }
    public IReadOnlyList<TrainingCourse> Courses { get; private set; } = [];
    public IReadOnlyList<TrainingSessionAvailability> Sessions { get; private set; } = [];
    public IReadOnlyList<TrainingEnrollment> SelectedRoster { get; private set; } = [];

    [BindProperty] public string NewCourseId { get; set; } = "";
    [BindProperty] public DateOnly NewDate { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddDays(7));
    [BindProperty] public TimeOnly NewStartTime { get; set; } = new(10, 0);
    [BindProperty] public int NewDurationMinutes { get; set; } = 120;
    [BindProperty] public int NewMaxCapacity { get; set; } = 20;
    [BindProperty] public string? NewLocation { get; set; }

    [BindProperty] public string CourseName { get; set; } = "";
    [BindProperty] public string? CourseDescription { get; set; }
    [BindProperty] public int CourseDurationMinutes { get; set; } = 120;

    public async Task<IActionResult> OnGetAsync(string tenantId, string? sessionId, string? msg, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        BusinessName = entry.BusinessName;
        TimeZoneId = string.IsNullOrWhiteSpace(entry.TimeZoneId) ? "UTC" : entry.TimeZoneId;
        Banner = msg;
        SelectedSessionId = sessionId;

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        Courses = await store.ListCoursesAsync(activeOnly: false, ct);
        if (Courses.Count == 0)
        {
            var defaultCourse = new TrainingCourse("default-training", entry.TenantId, "Caregiver Training Session",
                "General orientation and training course.", 120, true);
            await store.UpsertCourseAsync(defaultCourse, ct);
            Courses = [defaultCourse];
        }

        NewCourseId = Courses[0].CourseId;
        NewMaxCapacity = entry.Training?.DefaultMaxSeatsPerSession ?? 20;
        Sessions = await store.ListUpcomingSessionsAsync(DateTimeOffset.UtcNow.AddDays(-1), null, null, includeCancelled: true, ct);

        if (!string.IsNullOrWhiteSpace(sessionId))
            SelectedRoster = await store.ListEnrollmentsForSessionAsync(sessionId, ct);

        return Page();
    }

    public async Task<IActionResult> OnPostAddSessionAsync(string tenantId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var tz = ResolveTz(entry.TimeZoneId);
        var localStart = NewDate.ToDateTime(NewStartTime);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified), tz);
        var endUtc = startUtc.AddMinutes(Math.Clamp(NewDurationMinutes, 15, 600));

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        var created = await store.CreateSessionAsync(new TrainingSession(
            Guid.NewGuid().ToString("N")[..12],
            entry.TenantId,
            NewCourseId,
            new DateTimeOffset(startUtc, TimeSpan.Zero),
            new DateTimeOffset(endUtc, TimeSpan.Zero),
            Math.Clamp(NewMaxCapacity, 1, 500),
            NewLocation?.Trim(),
            null,
            false), ct);

        return RedirectToPage(new { tenantId, sessionId = created.SessionId, msg = "Training session scheduled." });
    }

    public async Task<IActionResult> OnPostCancelSessionAsync(string tenantId, string sessionId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        await store.CancelSessionAsync(sessionId, ct);
        return RedirectToPage(new { tenantId, msg = "Session cancelled." });
    }

    public async Task<IActionResult> OnPostCancelEnrollmentAsync(string tenantId, string sessionId, string referenceId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        await store.CancelEnrollmentAsync(referenceId, ct);
        return RedirectToPage(new { tenantId, sessionId, msg = $"Cancelled booking {referenceId}." });
    }

    public async Task<IActionResult> OnPostPromoteEnrollmentAsync(string tenantId, string sessionId, string referenceId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        var result = await store.PromoteEnrollmentAsync(referenceId, ct);
        var msg = result.Success
            ? $"Promoted {referenceId} from waitlist to Confirmed."
            : $"Could not promote {referenceId}: {result.Error}.";
        return RedirectToPage(new { tenantId, sessionId, msg });
    }

    public async Task<IActionResult> OnPostMoveEnrollmentAsync(string tenantId, string sessionId, string referenceId, string newSessionId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        var allowWaitlist = entry.Training?.AllowWaitlist ?? true;
        var result = await store.RescheduleEnrollmentAsync(referenceId, newSessionId, allowWaitlist, ct);
        var msg = result.Success
            ? $"Moved {referenceId} to session {newSessionId} ({result.Status})."
            : $"Could not move {referenceId}: {result.Error}.";
        return RedirectToPage(new { tenantId, sessionId, msg });
    }

    public async Task<IActionResult> OnPostAddCourseAsync(string tenantId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        if (string.IsNullOrWhiteSpace(CourseName))
            return RedirectToPage(new { tenantId, msg = "Course name is required." });

        var id = new string(CourseName.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        if (string.IsNullOrWhiteSpace(id)) id = $"course-{Guid.NewGuid():N}"[..12];

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        await store.UpsertCourseAsync(new TrainingCourse(
            id, entry.TenantId, CourseName.Trim(), CourseDescription?.Trim() ?? "",
            Math.Clamp(CourseDurationMinutes, 15, 600), true), ct);

        return RedirectToPage(new { tenantId, msg = $"Added course '{CourseName.Trim()}'." });
    }

    public async Task<IActionResult> OnGetExportCsvAsync(string tenantId, string sessionId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlTrainingStore(_dbOptions, entry.TenantId);
        var roster = await store.ListEnrollmentsForSessionAsync(sessionId, ct);

        static string Esc(string? value)
        {
            var s = value ?? "";
            return $"\"{s.Replace("\"", "\"\"")}\"";
        }

        var lines = new List<string> { "ReferenceId,Name,Phone,Email,Status,WaitlistPosition,CreatedUtc" };
        foreach (var e in roster)
        {
            lines.Add(string.Join(",",
                Esc(e.ReferenceId),
                Esc(e.CallerName),
                Esc(e.CallerPhone),
                Esc(e.CallerEmail),
                Esc(e.Status),
                e.WaitlistPosition?.ToString() ?? "",
                Esc(e.CreatedUtc.ToString("O"))));
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(string.Join("\r\n", lines) + "\r\n");
        return File(bytes, "text/csv", $"{tenantId}-training-{sessionId}-roster.csv");
    }

    private static TimeZoneInfo ResolveTz(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { return TimeZoneInfo.Utc; }
    }
}
