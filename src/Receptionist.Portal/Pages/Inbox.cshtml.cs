using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Receptionist.Ai;
using Receptionist.Ai.Intake;
using Receptionist.Infrastructure;
using Receptionist.Portal.Auth;

namespace Receptionist.Portal.Pages;

[Authorize(Policy = PortalPolicies.TenantViewer)]
public sealed class InboxModel : PageModel
{
    private readonly DbContextOptions<BookingDbContext> _dbOptions;
    private readonly ITenantConfigStore _configStore;
    private readonly IPortalAccessStore _accessStore;
    private readonly IResumeStorage _resumeStorage;

    public InboxModel(
        DbContextOptions<BookingDbContext> dbOptions,
        ITenantConfigStore configStore,
        IPortalAccessStore accessStore,
        IResumeStorage resumeStorage)
    {
        _dbOptions = dbOptions;
        _configStore = configStore;
        _accessStore = accessStore;
        _resumeStorage = resumeStorage;
    }

    public string BusinessName { get; private set; } = "";
    public string ActiveTab { get; private set; } = "urgent";
    public string? Banner { get; private set; }

    public IReadOnlyList<ProviderReferral> Referrals { get; private set; } = [];
    public IReadOnlyList<PatientMessage> Messages { get; private set; } = [];
    public IReadOnlyList<JobApplication> Applications { get; private set; } = [];
    public IReadOnlyList<CaregiverCallout> Callouts { get; private set; } = [];
    public IReadOnlyList<ClientInquiry> ClientInquiries { get; private set; } = [];
    public IReadOnlyList<ComplaintRecord> Complaints { get; private set; } = [];
    public Dictionary<string, ReferralEligibilityResult> ReferralScores { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public async Task<IActionResult> OnGetAsync(string tenantId, string? tab, string? updated, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        BusinessName = entry.BusinessName;
        ActiveTab = string.IsNullOrWhiteSpace(tab) ? "urgent" : tab.ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(updated))
            Banner = $"Updated {updated}.";

        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        Messages = ActiveTab == "urgent"
            ? await store.ListPatientMessagesAsync(MessagePriority.Urgent, null, 100, ct)
            : await store.ListPatientMessagesAsync(null, null, 100, ct);
        Referrals = await store.ListProviderReferralsAsync(null, 100, ct);
        ReferralScores = Referrals.ToDictionary(
            r => r.ReferenceId,
            r => ReferralEligibilityScorer.Evaluate(r, entry.ServiceArea),
            StringComparer.OrdinalIgnoreCase);
        Applications = await store.ListJobApplicationsAsync(null, 100, ct);
        Callouts = await store.ListCaregiverCalloutsAsync(null, 100, ct);
        ClientInquiries = await store.ListClientInquiriesAsync(null, 100, ct);
        Complaints = await store.ListComplaintsAsync(null, 100, ct);

        return Page();
    }

    public async Task<IActionResult> OnPostUpdateReferralAsync(
        string tenantId, string referenceId, string status, string? ownerNotes, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        await store.UpdateProviderReferralStatusAsync(referenceId, status, ownerNotes, ct);
        await AuditAsync(entry.TenantId, "ReferralStatusUpdated", "ProviderReferral", referenceId, ct);
        return RedirectToPage(new { tenantId, tab = "referrals", updated = referenceId });
    }

    public async Task<IActionResult> OnPostUpdateMessageAsync(
        string tenantId, string referenceId, string status, string? ownerNotes, string? returnTab, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        await store.UpdatePatientMessageStatusAsync(referenceId, status, ownerNotes, ct);
        await AuditAsync(entry.TenantId, "MessageStatusUpdated", "PatientMessage", referenceId, ct);
        return RedirectToPage(new { tenantId, tab = returnTab ?? "messages", updated = referenceId });
    }

    public async Task<IActionResult> OnPostUpdateApplicationAsync(
        string tenantId, string referenceId, string status, string? ownerNotes, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        await store.UpdateJobApplicationStatusAsync(referenceId, status, ownerNotes, ct);
        await AuditAsync(entry.TenantId, "ApplicationStatusUpdated", "JobApplication", referenceId, ct);
        return RedirectToPage(new { tenantId, tab = "applicants", updated = referenceId });
    }

    public async Task<IActionResult> OnGetDownloadResumeAsync(string tenantId, string referenceId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        var app = await store.GetJobApplicationAsync(referenceId, ct);
        if (app is null || string.IsNullOrWhiteSpace(app.ResumeBlobPath))
            return NotFound();

        await AuditAsync(entry.TenantId, "ResumeDownloaded", "JobApplication", referenceId, ct);

        var sasUrl = await _resumeStorage.GetDownloadUrlAsync(app.ResumeBlobPath, TimeSpan.FromMinutes(5), ct);
        if (!string.IsNullOrWhiteSpace(sasUrl))
            return Redirect(sasUrl);

        var stream = await _resumeStorage.OpenReadAsync(app.ResumeBlobPath, ct);
        if (stream is null) return NotFound();

        return File(stream, app.ResumeContentType ?? "application/octet-stream", app.ResumeFileName ?? $"{referenceId}-resume");
    }

    public async Task<IActionResult> OnPostRegenerateResumeLinkAsync(string tenantId, string referenceId, string? overrideEmail, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        var rawToken = ResumeTokenHelper.GenerateToken();
        var hash = ResumeTokenHelper.HashToken(rawToken);
        await store.SetResumeUploadTokenAsync(referenceId, hash, DateTimeOffset.UtcNow.AddDays(7), ct);
        await AuditAsync(entry.TenantId, "ResumeLinkIssued", "JobApplication", referenceId, ct);

        var uploadUrl = $"{Request.Scheme}://{Request.Host}/apply/upload/{rawToken}";
        var note = string.IsNullOrWhiteSpace(overrideEmail) ? "" : $" (intended for {overrideEmail.Trim()})";
        return RedirectToPage(new { tenantId, tab = "applicants", updated = $"{referenceId}{note} — upload link (7d): {uploadUrl}" });
    }

    public async Task<IActionResult> OnPostUpdateCalloutAsync(
        string tenantId, string referenceId, string status, string? ownerNotes, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        await store.UpdateCaregiverCalloutStatusAsync(referenceId, status, ownerNotes, ct);
        await AuditAsync(entry.TenantId, "CalloutStatusUpdated", "CaregiverCallout", referenceId, ct);
        return RedirectToPage(new { tenantId, tab = "callouts", updated = referenceId });
    }

    public async Task<IActionResult> OnPostUpdateInquiryAsync(
        string tenantId, string referenceId, string status, string? ownerNotes, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        await store.UpdateClientInquiryStatusAsync(referenceId, status, ownerNotes, ct);
        await AuditAsync(entry.TenantId, "InquiryStatusUpdated", "ClientInquiry", referenceId, ct);
        return RedirectToPage(new { tenantId, tab = "inquiries", updated = referenceId });
    }

    public async Task<IActionResult> OnPostUpdateComplaintAsync(
        string tenantId, string referenceId, string status, string? assignedDepartment, string? resolutionNotes, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        var store = new SqlIntakeStore(_dbOptions, entry.TenantId);
        await store.UpdateComplaintStatusAsync(referenceId, status, assignedDepartment, resolutionNotes, ct);
        await AuditAsync(entry.TenantId, "ComplaintStatusUpdated", "Complaint", referenceId, ct);
        return RedirectToPage(new { tenantId, tab = "complaints", updated = referenceId });
    }

    private async Task AuditAsync(string tenantId, string action, string targetType, string targetId, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        await _accessStore.WriteAuditLogAsync(userId, tenantId, action, targetType, targetId, ct);
    }
}
