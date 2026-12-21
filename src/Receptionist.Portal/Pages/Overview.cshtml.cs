using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Receptionist.Ai;
using Receptionist.Ai.Intake;
using Receptionist.Ai.Training;
using Receptionist.Infrastructure;
using Receptionist.Portal.Auth;

namespace Receptionist.Portal.Pages;

[Authorize(Policy = PortalPolicies.TenantViewer)]
public sealed class OverviewModel : PageModel
{
    private readonly DbContextOptions<BookingDbContext> _dbOptions;
    private readonly ITenantConfigStore _configStore;

    public OverviewModel(DbContextOptions<BookingDbContext> dbOptions, ITenantConfigStore configStore)
    {
        _dbOptions = dbOptions;
        _configStore = configStore;
    }

    public string BusinessName { get; private set; } = "";
    public string TenantId { get; private set; } = "";
    public int UrgentOpenCount { get; private set; }
    public int PendingReferralsCount { get; private set; }
    public int NewApplicationsCount { get; private set; }
    public int UpcomingSessionsCount { get; private set; }
    public int CallsLast7Days { get; private set; }
    public IReadOnlyList<PatientMessage> RecentUrgent { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(string tenantId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        BusinessName = entry.BusinessName;
        TenantId = entry.TenantId;

        var intake = new SqlIntakeStore(_dbOptions, entry.TenantId);
        var training = new SqlTrainingStore(_dbOptions, entry.TenantId);

        var urgent = await intake.ListPatientMessagesAsync(MessagePriority.Urgent, null, 20, ct);
        RecentUrgent = urgent.Where(m => m.Status != IntakeStatuses.Resolved).Take(5).ToList();
        UrgentOpenCount = urgent.Count(m => m.Status != IntakeStatuses.Resolved);

        var referrals = await intake.ListProviderReferralsAsync(IntakeStatuses.PendingReview, 100, ct);
        PendingReferralsCount = referrals.Count;

        var apps = await intake.ListJobApplicationsAsync(IntakeStatuses.New, 100, ct);
        NewApplicationsCount = apps.Count;

        var sessions = await training.ListUpcomingSessionsAsync(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(60), null, false, ct);
        UpcomingSessionsCount = sessions.Count;

        await using var db = new BookingDbContext(_dbOptions);
        var since = DateTime.UtcNow.AddDays(-7);
        CallsLast7Days = await db.CallLogs.CountAsync(c => c.TenantId == entry.TenantId && c.StartedUtc >= since, ct);

        return Page();
    }
}
