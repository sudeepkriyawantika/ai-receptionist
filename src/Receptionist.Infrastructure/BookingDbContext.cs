using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Receptionist.Infrastructure;

public sealed class BookingDbContext : DbContext, IDataProtectionKeyContext
{
    public BookingDbContext(DbContextOptions<BookingDbContext> options) : base(options) { }

    public DbSet<CalendarTokenRow> CalendarTokens => Set<CalendarTokenRow>();
    public DbSet<BookingRow> Bookings => Set<BookingRow>();
    public DbSet<EmbeddingRow> Embeddings => Set<EmbeddingRow>();
    public DbSet<CallLogRow> CallLogs => Set<CallLogRow>();
    public DbSet<TenantConfigRow> TenantConfigs => Set<TenantConfigRow>();

    // Shared Data Protection key ring (persisted here so both App Services use the SAME keys).
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    // Health Agency intake tables
    public DbSet<ProviderReferralRow> ProviderReferrals => Set<ProviderReferralRow>();
    public DbSet<PatientMessageRow> PatientMessages => Set<PatientMessageRow>();
    public DbSet<JobApplicationRow> JobApplications => Set<JobApplicationRow>();

    // Multi-seat training tables
    public DbSet<TrainingCourseRow> TrainingCourses => Set<TrainingCourseRow>();
    public DbSet<TrainingSessionRow> TrainingSessions => Set<TrainingSessionRow>();
    public DbSet<TrainingEnrollmentRow> TrainingEnrollments => Set<TrainingEnrollmentRow>();

    // Multi-tenant portal RBAC & audit tables
    public DbSet<TenantUserMembershipRow> TenantUserMemberships => Set<TenantUserMembershipRow>();
    public DbSet<PortalAuditLogRow> PortalAuditLogs => Set<PortalAuditLogRow>();

    // Phase 6 Priority 1 & 2 operational tables
    public DbSet<CaregiverCalloutRow> CaregiverCallouts => Set<CaregiverCalloutRow>();
    public DbSet<ClientInquiryRow> ClientInquiries => Set<ClientInquiryRow>();
    public DbSet<ComplaintRow> Complaints => Set<ComplaintRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var b = modelBuilder.Entity<BookingRow>();
        b.HasKey(x => x.ConfirmationId);
        b.Property(x => x.ConfirmationId).HasMaxLength(64);
        b.Property(x => x.TenantId).HasMaxLength(64);
        b.Property(x => x.ServiceId).HasMaxLength(64);
        b.Property(x => x.CallerName).HasMaxLength(200);
        b.Property(x => x.CallerPhone).HasMaxLength(40);
        b.Property(x => x.ExternalEventId).HasMaxLength(256);
        b.HasIndex(x => new { x.TenantId, x.ServiceId, x.StartUtc }).IsUnique();

        var e = modelBuilder.Entity<EmbeddingRow>();
        e.HasKey(x => x.Key);
        e.Property(x => x.Key).HasMaxLength(256);

        var t = modelBuilder.Entity<CalendarTokenRow>();
        t.HasKey(x => new { x.TenantId, x.Provider, x.DataKey });
        t.Property(x => x.TenantId).HasMaxLength(64);
        t.Property(x => x.Provider).HasMaxLength(32);
        t.Property(x => x.DataKey).HasMaxLength(256);

        var c = modelBuilder.Entity<CallLogRow>();
        c.HasKey(x => x.CallId);
        c.Property(x => x.CallId).HasMaxLength(128);
        c.Property(x => x.TenantId).HasMaxLength(64);
        c.Property(x => x.Outcome).HasMaxLength(40);
        c.Property(x => x.ConfirmationId).HasMaxLength(64);
        c.Property(x => x.CallerPhone).HasMaxLength(40);
        c.Property(x => x.ReferenceId).HasMaxLength(64);
        c.Property(x => x.FlowType).HasMaxLength(40);
        c.Property(x => x.LlmCostUsd).HasColumnType("decimal(12,5)");
        c.Property(x => x.TelephonyCostUsd).HasColumnType("decimal(12,5)");
        c.Property(x => x.SpeechCostUsd).HasColumnType("decimal(12,5)");
        c.Property(x => x.TelephonyCostSource).HasMaxLength(16);
        c.HasIndex(x => new { x.TenantId, x.StartedUtc });

        var tc = modelBuilder.Entity<TenantConfigRow>();
        tc.HasKey(x => x.TenantId);
        tc.Property(x => x.TenantId).HasMaxLength(64);

        var pr = modelBuilder.Entity<ProviderReferralRow>();
        pr.HasKey(x => x.ReferenceId);
        pr.Property(x => x.ReferenceId).HasMaxLength(64);
        pr.Property(x => x.TenantId).HasMaxLength(64);
        pr.Property(x => x.CallId).HasMaxLength(128);
        pr.Property(x => x.ProviderName).HasMaxLength(200);
        pr.Property(x => x.CompanyName).HasMaxLength(200);
        pr.Property(x => x.ProviderPhone).HasMaxLength(40);
        pr.Property(x => x.ProviderEmail).HasMaxLength(256);
        pr.Property(x => x.PreferredFollowUp).HasMaxLength(32);
        pr.Property(x => x.PatientName).HasMaxLength(200);
        pr.Property(x => x.PatientId).HasMaxLength(100);
        pr.Property(x => x.PatientCity).HasMaxLength(120);
        pr.Property(x => x.Status).HasMaxLength(40);
        pr.HasIndex(x => new { x.TenantId, x.Status, x.CreatedUtc });

        var pm = modelBuilder.Entity<PatientMessageRow>();
        pm.HasKey(x => x.ReferenceId);
        pm.Property(x => x.ReferenceId).HasMaxLength(64);
        pm.Property(x => x.TenantId).HasMaxLength(64);
        pm.Property(x => x.CallId).HasMaxLength(128);
        pm.Property(x => x.CallerName).HasMaxLength(200);
        pm.Property(x => x.CallerPhone).HasMaxLength(40);
        pm.Property(x => x.PatientName).HasMaxLength(200);
        pm.Property(x => x.Category).HasMaxLength(40);
        pm.Property(x => x.Priority).HasMaxLength(24);
        pm.Property(x => x.Status).HasMaxLength(40);
        pm.HasIndex(x => new { x.TenantId, x.Priority, x.Status, x.CreatedUtc });

        var ja = modelBuilder.Entity<JobApplicationRow>();
        ja.HasKey(x => x.ReferenceId);
        ja.Property(x => x.ReferenceId).HasMaxLength(64);
        ja.Property(x => x.TenantId).HasMaxLength(64);
        ja.Property(x => x.CallId).HasMaxLength(128);
        ja.Property(x => x.ApplicantName).HasMaxLength(200);
        ja.Property(x => x.Phone).HasMaxLength(40);
        ja.Property(x => x.Email).HasMaxLength(256);
        ja.Property(x => x.Certification).HasMaxLength(100);
        ja.Property(x => x.YearsExperience).HasMaxLength(64);
        ja.Property(x => x.PreferredCounties).HasMaxLength(500);
        ja.Property(x => x.EmploymentType).HasMaxLength(32);
        ja.Property(x => x.Status).HasMaxLength(40);
        ja.Property(x => x.ResumeUploadTokenHash).HasMaxLength(128);
        ja.Property(x => x.ResumeBlobPath).HasMaxLength(500);
        ja.Property(x => x.ResumeFileName).HasMaxLength(255);
        ja.Property(x => x.ResumeContentType).HasMaxLength(128);
        ja.HasIndex(x => x.ResumeUploadTokenHash);
        ja.HasIndex(x => new { x.TenantId, x.Status, x.CreatedUtc });

        var trc = modelBuilder.Entity<TrainingCourseRow>();
        trc.HasKey(x => x.CourseId);
        trc.Property(x => x.CourseId).HasMaxLength(64);
        trc.Property(x => x.TenantId).HasMaxLength(64);
        trc.Property(x => x.Name).HasMaxLength(200);
        trc.HasIndex(x => new { x.TenantId, x.IsActive });

        var trs = modelBuilder.Entity<TrainingSessionRow>();
        trs.HasKey(x => x.SessionId);
        trs.Property(x => x.SessionId).HasMaxLength(64);
        trs.Property(x => x.TenantId).HasMaxLength(64);
        trs.Property(x => x.CourseId).HasMaxLength(64);
        trs.Property(x => x.LocationOrLink).HasMaxLength(500);
        trs.Property(x => x.ExternalCalendarEventId).HasMaxLength(256);
        trs.Property(x => x.RowVersion).IsRowVersion();
        trs.HasIndex(x => new { x.TenantId, x.CourseId, x.StartUtc });

        var tre = modelBuilder.Entity<TrainingEnrollmentRow>();
        tre.HasKey(x => x.EnrollmentId);
        tre.Property(x => x.EnrollmentId).HasMaxLength(64);
        tre.Property(x => x.ReferenceId).HasMaxLength(64);
        tre.Property(x => x.TenantId).HasMaxLength(64);
        tre.Property(x => x.SessionId).HasMaxLength(64);
        tre.Property(x => x.CourseId).HasMaxLength(64);
        tre.Property(x => x.CallerName).HasMaxLength(200);
        tre.Property(x => x.CallerPhone).HasMaxLength(40);
        tre.Property(x => x.CallerEmail).HasMaxLength(256);
        tre.Property(x => x.Status).HasMaxLength(24);
        tre.HasIndex(x => x.ReferenceId).IsUnique();
        tre.HasIndex(x => new { x.TenantId, x.SessionId, x.Status });
        // Prevent duplicate active bookings/waitlist entries for the same phone in a session
        tre.HasIndex(x => new { x.TenantId, x.SessionId, x.CallerPhone })
            .IsUnique()
            .HasFilter("[Status] IN ('Confirmed', 'Waitlisted')");

        var mem = modelBuilder.Entity<TenantUserMembershipRow>();
        mem.HasKey(x => x.Id);
        mem.Property(x => x.Id).HasMaxLength(64);
        mem.Property(x => x.UserId).HasMaxLength(450);
        mem.Property(x => x.TenantId).HasMaxLength(64);
        mem.Property(x => x.Role).HasMaxLength(32);
        mem.Property(x => x.InvitedByUserId).HasMaxLength(450);
        mem.HasIndex(x => new { x.UserId, x.TenantId }).IsUnique();
        mem.HasIndex(x => new { x.TenantId, x.IsActive });

        var aud = modelBuilder.Entity<PortalAuditLogRow>();
        aud.HasKey(x => x.Id);
        aud.Property(x => x.Id).HasMaxLength(64);
        aud.Property(x => x.UserId).HasMaxLength(450);
        aud.Property(x => x.TenantId).HasMaxLength(64);
        aud.Property(x => x.Action).HasMaxLength(100);
        aud.Property(x => x.TargetType).HasMaxLength(64);
        aud.Property(x => x.TargetId).HasMaxLength(128);
        aud.HasIndex(x => new { x.TenantId, x.TimestampUtc });

        var co = modelBuilder.Entity<CaregiverCalloutRow>();
        co.HasKey(x => x.ReferenceId);
        co.Property(x => x.ReferenceId).HasMaxLength(64);
        co.Property(x => x.TenantId).HasMaxLength(64);
        co.Property(x => x.CallId).HasMaxLength(128);
        co.Property(x => x.CaregiverId).HasMaxLength(64);
        co.Property(x => x.CaregiverName).HasMaxLength(200);
        co.Property(x => x.CaregiverPhone).HasMaxLength(40);
        co.Property(x => x.PatientAssignment).HasMaxLength(200);
        co.Property(x => x.ShiftDate).HasMaxLength(64);
        co.Property(x => x.Status).HasMaxLength(40);
        co.HasIndex(x => new { x.TenantId, x.Status, x.NotifiedUtc });

        var ci = modelBuilder.Entity<ClientInquiryRow>();
        ci.HasKey(x => x.ReferenceId);
        ci.Property(x => x.ReferenceId).HasMaxLength(64);
        ci.Property(x => x.TenantId).HasMaxLength(64);
        ci.Property(x => x.CallId).HasMaxLength(128);
        ci.Property(x => x.ClientName).HasMaxLength(200);
        ci.Property(x => x.ContactPhone).HasMaxLength(40);
        ci.Property(x => x.ContactEmail).HasMaxLength(256);
        ci.Property(x => x.ServiceLocation).HasMaxLength(200);
        ci.Property(x => x.PreferredSchedule).HasMaxLength(200);
        ci.Property(x => x.PaymentOrInsurance).HasMaxLength(200);
        ci.Property(x => x.Status).HasMaxLength(40);
        ci.HasIndex(x => new { x.TenantId, x.Status, x.CreatedUtc });

        var cp = modelBuilder.Entity<ComplaintRow>();
        cp.HasKey(x => x.ReferenceId);
        cp.Property(x => x.ReferenceId).HasMaxLength(64);
        cp.Property(x => x.TenantId).HasMaxLength(64);
        cp.Property(x => x.CallId).HasMaxLength(128);
        cp.Property(x => x.CallerName).HasMaxLength(200);
        cp.Property(x => x.CallerPhone).HasMaxLength(40);
        cp.Property(x => x.Category).HasMaxLength(64);
        cp.Property(x => x.AssignedDepartment).HasMaxLength(64);
        cp.Property(x => x.Severity).HasMaxLength(32);
        cp.Property(x => x.Status).HasMaxLength(40);
        cp.HasIndex(x => new { x.TenantId, x.Status, x.CreatedUtc });
    }
}
