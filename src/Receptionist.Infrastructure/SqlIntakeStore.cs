using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.Intake;

namespace Receptionist.Infrastructure;

public sealed class SqlIntakeStore : IIntakeStore
{
    private readonly DbContextOptions<BookingDbContext> _options;
    private readonly string _tenantId;

    public SqlIntakeStore(DbContextOptions<BookingDbContext> options, string tenantId)
    {
        _options = options;
        _tenantId = tenantId;
    }

    public async Task<string> AddProviderReferralAsync(ProviderReferral r, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var now = DateTime.UtcNow;
        var row = new ProviderReferralRow
        {
            ReferenceId = r.ReferenceId,
            TenantId = _tenantId,
            CallId = r.CallId,
            ProviderName = r.ProviderName,
            CompanyName = r.CompanyName,
            ProviderPhone = r.ProviderPhone,
            ProviderEmail = r.ProviderEmail,
            PreferredFollowUp = r.PreferredFollowUp,
            PatientName = r.PatientName,
            PatientId = r.PatientId,
            PatientCity = r.PatientCity,
            ProblemSummary = r.ProblemSummary,
            Status = string.IsNullOrWhiteSpace(r.Status) ? IntakeStatuses.PendingReview : r.Status,
            OwnerNotes = r.OwnerNotes,
            CreatedUtc = now,
            UpdatedUtc = now
        };
        db.ProviderReferrals.Add(row);
        await db.SaveChangesAsync(ct);
        return row.ReferenceId;
    }

    public async Task<IReadOnlyList<ProviderReferral>> ListProviderReferralsAsync(string? status, int limit, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var q = db.ProviderReferrals.Where(x => x.TenantId == _tenantId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
        var rows = await q.OrderByDescending(x => x.CreatedUtc).Take(limit).ToListAsync(ct);
        return rows.Select(MapReferral).ToList();
    }

    public async Task<ProviderReferral?> GetProviderReferralAsync(string referenceId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.ProviderReferrals.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        return row is null ? null : MapReferral(row);
    }

    public async Task<bool> UpdateProviderReferralStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.ProviderReferrals.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        if (row is null) return false;
        row.Status = status;
        row.OwnerNotes = ownerNotes;
        row.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<string> AddPatientMessageAsync(PatientMessage m, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = new PatientMessageRow
        {
            ReferenceId = m.ReferenceId,
            TenantId = _tenantId,
            CallId = m.CallId,
            CallerName = m.CallerName,
            CallerPhone = m.CallerPhone,
            PatientName = m.PatientName,
            Category = m.Category,
            Priority = string.IsNullOrWhiteSpace(m.Priority) ? MessagePriority.Routine : m.Priority,
            MessageText = m.MessageText,
            Status = string.IsNullOrWhiteSpace(m.Status) ? IntakeStatuses.New : m.Status,
            OwnerNotes = m.OwnerNotes,
            CreatedUtc = DateTime.UtcNow,
            ResolvedUtc = null
        };
        db.PatientMessages.Add(row);
        await db.SaveChangesAsync(ct);
        return row.ReferenceId;
    }

    public async Task<IReadOnlyList<PatientMessage>> ListPatientMessagesAsync(string? priority, string? status, int limit, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var q = db.PatientMessages.Where(x => x.TenantId == _tenantId);
        if (!string.IsNullOrWhiteSpace(priority)) q = q.Where(x => x.Priority == priority);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
        var rows = await q.OrderByDescending(x => x.Priority == MessagePriority.Urgent)
            .ThenByDescending(x => x.CreatedUtc)
            .Take(limit)
            .ToListAsync(ct);
        return rows.Select(MapMessage).ToList();
    }

    public async Task<PatientMessage?> GetPatientMessageAsync(string referenceId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.PatientMessages.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        return row is null ? null : MapMessage(row);
    }

    public async Task<bool> UpdatePatientMessageStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.PatientMessages.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        if (row is null) return false;
        row.Status = status;
        row.OwnerNotes = ownerNotes;
        if (string.Equals(status, IntakeStatuses.Resolved, StringComparison.OrdinalIgnoreCase))
            row.ResolvedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<string> AddJobApplicationAsync(JobApplication a, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = new JobApplicationRow
        {
            ReferenceId = a.ReferenceId,
            TenantId = _tenantId,
            CallId = a.CallId,
            ApplicantName = a.ApplicantName,
            Phone = a.Phone,
            Email = a.Email,
            Certification = a.Certification,
            YearsExperience = a.YearsExperience,
            PreferredCounties = a.PreferredCounties,
            EmploymentType = a.EmploymentType,
            Status = string.IsNullOrWhiteSpace(a.Status) ? IntakeStatuses.New : a.Status,
            ResumeLinkSentUtc = a.ResumeLinkSentUtc?.UtcDateTime,
            OwnerNotes = a.OwnerNotes,
            CreatedUtc = DateTime.UtcNow
        };
        db.JobApplications.Add(row);
        await db.SaveChangesAsync(ct);
        return row.ReferenceId;
    }

    public async Task<IReadOnlyList<JobApplication>> ListJobApplicationsAsync(string? status, int limit, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var q = db.JobApplications.Where(x => x.TenantId == _tenantId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
        var rows = await q.OrderByDescending(x => x.CreatedUtc).Take(limit).ToListAsync(ct);
        return rows.Select(MapApplication).ToList();
    }

    public async Task<JobApplication?> GetJobApplicationAsync(string referenceId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.JobApplications.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        return row is null ? null : MapApplication(row);
    }

    public async Task<bool> UpdateJobApplicationStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.JobApplications.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        if (row is null) return false;
        row.Status = status;
        row.OwnerNotes = ownerNotes;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task MarkResumeLinkSentAsync(string referenceId, DateTimeOffset sentUtc, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.JobApplications.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        if (row is null) return;
        row.ResumeLinkSentUtc = sentUtc.UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    public async Task SetResumeUploadTokenAsync(string referenceId, string tokenHash, DateTimeOffset expiresUtc, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.JobApplications.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId, ct);
        if (row is null) return;
        row.ResumeUploadTokenHash = tokenHash;
        row.ResumeUploadTokenExpiresUtc = expiresUtc.UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    private static DateTimeOffset AsUtc(DateTime dt) => new(DateTime.SpecifyKind(dt, DateTimeKind.Utc));

    private static ProviderReferral MapReferral(ProviderReferralRow r) => new(
        r.ReferenceId, r.TenantId, r.CallId,
        r.ProviderName, r.CompanyName, r.ProviderPhone, r.ProviderEmail, r.PreferredFollowUp,
        r.PatientName, r.PatientId, r.PatientCity, r.ProblemSummary,
        r.Status, r.OwnerNotes, AsUtc(r.CreatedUtc), AsUtc(r.UpdatedUtc));

    private static PatientMessage MapMessage(PatientMessageRow r) => new(
        r.ReferenceId, r.TenantId, r.CallId,
        r.CallerName, r.CallerPhone, r.PatientName,
        r.Category, r.Priority, r.MessageText,
        r.Status, r.OwnerNotes, AsUtc(r.CreatedUtc),
        r.ResolvedUtc.HasValue ? AsUtc(r.ResolvedUtc.Value) : null);

    private static JobApplication MapApplication(JobApplicationRow r) => new(
        r.ReferenceId, r.TenantId, r.CallId,
        r.ApplicantName, r.Phone, r.Email,
        r.Certification, r.YearsExperience, r.PreferredCounties, r.EmploymentType,
        r.Status, r.ResumeLinkSentUtc.HasValue ? AsUtc(r.ResumeLinkSentUtc.Value) : null,
        r.OwnerNotes, AsUtc(r.CreatedUtc),
        r.ResumeBlobPath, r.ResumeFileName, r.ResumeContentType, r.ResumeSizeBytes,
        r.ResumeUploadedUtc.HasValue ? AsUtc(r.ResumeUploadedUtc.Value) : null);
}
