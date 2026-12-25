using Microsoft.EntityFrameworkCore;
using Receptionist.Ai.Training;

namespace Receptionist.Infrastructure;

public sealed class SqlTrainingStore : ITrainingStore
{
    private readonly DbContextOptions<BookingDbContext> _options;
    private readonly string _tenantId;

    public SqlTrainingStore(DbContextOptions<BookingDbContext> options, string tenantId)
    {
        _options = options;
        _tenantId = tenantId;
    }

    public async Task<IReadOnlyList<TrainingCourse>> ListCoursesAsync(bool activeOnly, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var q = db.TrainingCourses.Where(x => x.TenantId == _tenantId);
        if (activeOnly) q = q.Where(x => x.IsActive);
        var rows = await q.OrderBy(x => x.Name).ToListAsync(ct);
        return rows.Select(MapCourse).ToList();
    }

    public async Task UpsertCourseAsync(TrainingCourse course, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var existing = await db.TrainingCourses.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.CourseId == course.CourseId, ct);
        if (existing is null)
        {
            db.TrainingCourses.Add(new TrainingCourseRow
            {
                CourseId = course.CourseId,
                TenantId = _tenantId,
                Name = course.Name,
                Description = course.Description,
                DurationMinutes = course.DurationMinutes,
                IsActive = course.IsActive
            });
        }
        else
        {
            existing.Name = course.Name;
            existing.Description = course.Description;
            existing.DurationMinutes = course.DurationMinutes;
            existing.IsActive = course.IsActive;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TrainingSessionAvailability>> ListUpcomingSessionsAsync(
        DateTimeOffset fromUtc, DateTimeOffset? toUtc, string? courseId, bool includeCancelled, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var from = fromUtc.UtcDateTime;
        var q = db.TrainingSessions.Where(x => x.TenantId == _tenantId && x.StartUtc >= from);
        if (toUtc.HasValue) q = q.Where(x => x.StartUtc < toUtc.Value.UtcDateTime);
        if (!string.IsNullOrWhiteSpace(courseId)) q = q.Where(x => x.CourseId == courseId);
        if (!includeCancelled) q = q.Where(x => !x.IsCancelled);

        var sessions = await q.OrderBy(x => x.StartUtc).ToListAsync(ct);
        if (sessions.Count == 0) return [];

        var sessionIds = sessions.Select(s => s.SessionId).ToList();
        var courses = await db.TrainingCourses.Where(c => c.TenantId == _tenantId)
            .ToDictionaryAsync(c => c.CourseId, c => c.Name, ct);

        var counts = await db.TrainingEnrollments
            .Where(e => e.TenantId == _tenantId && sessionIds.Contains(e.SessionId) && e.Status != EnrollmentStatus.Cancelled)
            .GroupBy(e => new { e.SessionId, e.Status })
            .Select(g => new { g.Key.SessionId, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);

        return sessions.Select(s =>
        {
            var confirmed = counts.FirstOrDefault(c => c.SessionId == s.SessionId && c.Status == EnrollmentStatus.Confirmed)?.Count ?? 0;
            var waitlisted = counts.FirstOrDefault(c => c.SessionId == s.SessionId && c.Status == EnrollmentStatus.Waitlisted)?.Count ?? 0;
            return new TrainingSessionAvailability(
                s.SessionId,
                s.CourseId,
                courses.GetValueOrDefault(s.CourseId, s.CourseId),
                AsUtc(s.StartUtc),
                AsUtc(s.EndUtc),
                s.MaxCapacity,
                confirmed,
                waitlisted,
                s.LocationOrLink,
                s.IsCancelled);
        }).ToList();
    }

    public async Task<TrainingSessionAvailability?> GetSessionAvailabilityAsync(string sessionId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        return await GetAvailabilityInternalAsync(db, sessionId, ct);
    }

    public async Task<TrainingSession> CreateSessionAsync(TrainingSession session, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = new TrainingSessionRow
        {
            SessionId = string.IsNullOrWhiteSpace(session.SessionId) ? Guid.NewGuid().ToString("N")[..12] : session.SessionId,
            TenantId = _tenantId,
            CourseId = session.CourseId,
            StartUtc = session.StartUtc.UtcDateTime,
            EndUtc = session.EndUtc.UtcDateTime,
            MaxCapacity = session.MaxCapacity,
            LocationOrLink = session.LocationOrLink,
            ExternalCalendarEventId = session.ExternalCalendarEventId,
            IsCancelled = false
        };
        db.TrainingSessions.Add(row);
        await db.SaveChangesAsync(ct);
        return new TrainingSession(row.SessionId, row.TenantId, row.CourseId, AsUtc(row.StartUtc), AsUtc(row.EndUtc),
            row.MaxCapacity, row.LocationOrLink, row.ExternalCalendarEventId, row.IsCancelled);
    }

    public async Task<bool> CancelSessionAsync(string sessionId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == sessionId, ct);
        if (row is null) return false;
        row.IsCancelled = true;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> UpdateSessionCapacityAsync(string sessionId, int maxCapacity, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == sessionId, ct);
        if (row is null || maxCapacity < 1) return false;
        row.MaxCapacity = maxCapacity;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<TrainingEnrollment>> ListEnrollmentsForSessionAsync(string sessionId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var rows = await db.TrainingEnrollments
            .Where(x => x.TenantId == _tenantId && x.SessionId == sessionId)
            .OrderBy(x => x.Status == EnrollmentStatus.Confirmed ? 0 : x.Status == EnrollmentStatus.Waitlisted ? 1 : 2)
            .ThenBy(x => x.WaitlistPosition ?? int.MaxValue)
            .ThenBy(x => x.CreatedUtc)
            .ToListAsync(ct);
        return rows.Select(MapEnrollment).ToList();
    }

    public async Task<IReadOnlyList<TrainingEnrollment>> FindEnrollmentsAsync(string? callerPhone, string? referenceId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var q = db.TrainingEnrollments.Where(x => x.TenantId == _tenantId);
        if (!string.IsNullOrWhiteSpace(referenceId))
        {
            q = q.Where(x => x.ReferenceId == referenceId.Trim());
        }
        else if (!string.IsNullOrWhiteSpace(callerPhone))
        {
            var norm = NormalizePhone(callerPhone);
            q = q.Where(x => x.CallerPhone == norm && x.Status != EnrollmentStatus.Cancelled);
        }
        else
        {
            return [];
        }

        var rows = await q.OrderByDescending(x => x.CreatedUtc).ToListAsync(ct);
        return rows.Select(MapEnrollment).ToList();
    }

    public async Task<TrainingBookingResult> BookSeatAsync(
        string sessionId, string callerName, string callerPhone, string? callerEmail, string referencePrefix, CancellationToken ct)
    {
        var phone = NormalizePhone(callerPhone);
        await using var db = new BookingDbContext(_options);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);

        var session = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == sessionId, ct);
        if (session is null || session.IsCancelled)
            return new TrainingBookingResult(false, "session_not_found", null, null, null, null);

        var duplicate = await db.TrainingEnrollments.AnyAsync(
            x => x.TenantId == _tenantId && x.SessionId == sessionId && x.CallerPhone == phone && x.Status != EnrollmentStatus.Cancelled, ct);
        if (duplicate)
            return new TrainingBookingResult(false, "duplicate_booking", null, null, null, await GetAvailabilityInternalAsync(db, sessionId, ct));

        var confirmed = await db.TrainingEnrollments.CountAsync(
            x => x.TenantId == _tenantId && x.SessionId == sessionId && x.Status == EnrollmentStatus.Confirmed, ct);
        if (confirmed >= session.MaxCapacity)
            return new TrainingBookingResult(false, "session_full", null, null, null, await GetAvailabilityInternalAsync(db, sessionId, ct));

        var now = DateTime.UtcNow;
        var refId = GenerateRef(referencePrefix);
        db.TrainingEnrollments.Add(new TrainingEnrollmentRow
        {
            EnrollmentId = Guid.NewGuid().ToString("N")[..16],
            ReferenceId = refId,
            TenantId = _tenantId,
            SessionId = sessionId,
            CourseId = session.CourseId,
            CallerName = callerName.Trim(),
            CallerPhone = phone,
            CallerEmail = callerEmail?.Trim(),
            Status = EnrollmentStatus.Confirmed,
            WaitlistPosition = null,
            CreatedUtc = now,
            UpdatedUtc = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(ct);
            return new TrainingBookingResult(false, "duplicate_or_conflict", null, null, null, await GetAvailabilityInternalAsync(db, sessionId, ct));
        }

        return new TrainingBookingResult(true, null, refId, EnrollmentStatus.Confirmed, null, await GetAvailabilityInternalAsync(db, sessionId, ct));
    }

    public async Task<TrainingBookingResult> JoinWaitlistAsync(
        string sessionId, string callerName, string callerPhone, string? callerEmail, string referencePrefix, CancellationToken ct)
    {
        var phone = NormalizePhone(callerPhone);
        await using var db = new BookingDbContext(_options);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);

        var session = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == sessionId, ct);
        if (session is null || session.IsCancelled)
            return new TrainingBookingResult(false, "session_not_found", null, null, null, null);

        var duplicate = await db.TrainingEnrollments.AnyAsync(
            x => x.TenantId == _tenantId && x.SessionId == sessionId && x.CallerPhone == phone && x.Status != EnrollmentStatus.Cancelled, ct);
        if (duplicate)
            return new TrainingBookingResult(false, "duplicate_booking", null, null, null, await GetAvailabilityInternalAsync(db, sessionId, ct));

        var maxPos = await db.TrainingEnrollments
            .Where(x => x.TenantId == _tenantId && x.SessionId == sessionId && x.Status == EnrollmentStatus.Waitlisted)
            .MaxAsync(x => (int?)x.WaitlistPosition, ct) ?? 0;

        var now = DateTime.UtcNow;
        var refId = GenerateRef(referencePrefix);
        var pos = maxPos + 1;
        db.TrainingEnrollments.Add(new TrainingEnrollmentRow
        {
            EnrollmentId = Guid.NewGuid().ToString("N")[..16],
            ReferenceId = refId,
            TenantId = _tenantId,
            SessionId = sessionId,
            CourseId = session.CourseId,
            CallerName = callerName.Trim(),
            CallerPhone = phone,
            CallerEmail = callerEmail?.Trim(),
            Status = EnrollmentStatus.Waitlisted,
            WaitlistPosition = pos,
            CreatedUtc = now,
            UpdatedUtc = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new TrainingBookingResult(true, null, refId, EnrollmentStatus.Waitlisted, pos, await GetAvailabilityInternalAsync(db, sessionId, ct));
    }

    public async Task<TrainingBookingResult> CancelEnrollmentAsync(string referenceId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        var row = await db.TrainingEnrollments.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId.Trim(), ct);
        if (row is null)
            return new TrainingBookingResult(false, "booking_not_found", null, null, null, null);

        row.Status = EnrollmentStatus.Cancelled;
        row.WaitlistPosition = null;
        row.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return new TrainingBookingResult(true, null, row.ReferenceId, EnrollmentStatus.Cancelled, null, await GetAvailabilityInternalAsync(db, row.SessionId, ct));
    }

    public async Task<TrainingBookingResult> RescheduleEnrollmentAsync(
        string referenceId, string newSessionId, bool allowWaitlist, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);

        var row = await db.TrainingEnrollments.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId.Trim(), ct);
        if (row is null || row.Status == EnrollmentStatus.Cancelled)
            return new TrainingBookingResult(false, "booking_not_found", null, null, null, null);

        var target = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == newSessionId, ct);
        if (target is null || target.IsCancelled)
            return new TrainingBookingResult(false, "session_not_found", null, null, null, null);

        var duplicate = await db.TrainingEnrollments.AnyAsync(
            x => x.TenantId == _tenantId && x.SessionId == newSessionId && x.CallerPhone == row.CallerPhone &&
                 x.Status != EnrollmentStatus.Cancelled && x.EnrollmentId != row.EnrollmentId, ct);
        if (duplicate)
            return new TrainingBookingResult(false, "duplicate_booking", null, null, null, await GetAvailabilityInternalAsync(db, newSessionId, ct));

        var confirmed = await db.TrainingEnrollments.CountAsync(
            x => x.TenantId == _tenantId && x.SessionId == newSessionId && x.Status == EnrollmentStatus.Confirmed, ct);

        if (confirmed < target.MaxCapacity)
        {
            row.SessionId = newSessionId;
            row.CourseId = target.CourseId;
            row.Status = EnrollmentStatus.Confirmed;
            row.WaitlistPosition = null;
        }
        else if (allowWaitlist)
        {
            var maxPos = await db.TrainingEnrollments
                .Where(x => x.TenantId == _tenantId && x.SessionId == newSessionId && x.Status == EnrollmentStatus.Waitlisted)
                .MaxAsync(x => (int?)x.WaitlistPosition, ct) ?? 0;
            row.SessionId = newSessionId;
            row.CourseId = target.CourseId;
            row.Status = EnrollmentStatus.Waitlisted;
            row.WaitlistPosition = maxPos + 1;
        }
        else
        {
            return new TrainingBookingResult(false, "session_full", null, null, null, await GetAvailabilityInternalAsync(db, newSessionId, ct));
        }

        row.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new TrainingBookingResult(true, null, row.ReferenceId, row.Status, row.WaitlistPosition, await GetAvailabilityInternalAsync(db, newSessionId, ct));
    }

    public async Task<TrainingBookingResult> PromoteEnrollmentAsync(string referenceId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);

        var row = await db.TrainingEnrollments.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.ReferenceId == referenceId.Trim(), ct);
        if (row is null || row.Status != EnrollmentStatus.Waitlisted)
            return new TrainingBookingResult(false, "not_waitlisted", null, null, null, null);

        var session = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == row.SessionId, ct);
        if (session is null || session.IsCancelled)
            return new TrainingBookingResult(false, "session_not_found", null, null, null, null);

        var confirmed = await db.TrainingEnrollments.CountAsync(
            x => x.TenantId == _tenantId && x.SessionId == row.SessionId && x.Status == EnrollmentStatus.Confirmed, ct);
        if (confirmed >= session.MaxCapacity)
            return new TrainingBookingResult(false, "session_full", null, null, null, await GetAvailabilityInternalAsync(db, row.SessionId, ct));

        row.Status = EnrollmentStatus.Confirmed;
        row.WaitlistPosition = null;
        row.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await ReindexWaitlistAsync(db, row.SessionId, ct);
        await tx.CommitAsync(ct);
        return new TrainingBookingResult(true, null, row.ReferenceId, EnrollmentStatus.Confirmed, null, await GetAvailabilityInternalAsync(db, row.SessionId, ct));
    }

    public async Task<TrainingEnrollment?> PromoteNextFromWaitlistAsync(string sessionId, CancellationToken ct)
    {
        await using var db = new BookingDbContext(_options);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);

        var session = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == sessionId, ct);
        if (session is null || session.IsCancelled)
            return null;

        var confirmed = await db.TrainingEnrollments.CountAsync(
            x => x.TenantId == _tenantId && x.SessionId == sessionId && x.Status == EnrollmentStatus.Confirmed, ct);
        if (confirmed >= session.MaxCapacity)
            return null;

        var next = await db.TrainingEnrollments
            .Where(x => x.TenantId == _tenantId && x.SessionId == sessionId && x.Status == EnrollmentStatus.Waitlisted)
            .OrderBy(x => x.WaitlistPosition ?? int.MaxValue)
            .ThenBy(x => x.CreatedUtc)
            .FirstOrDefaultAsync(ct);
        if (next is null)
            return null;

        next.Status = EnrollmentStatus.Confirmed;
        next.WaitlistPosition = null;
        next.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await ReindexWaitlistAsync(db, sessionId, ct);
        await tx.CommitAsync(ct);
        return MapEnrollment(next);
    }

    private async Task ReindexWaitlistAsync(BookingDbContext db, string sessionId, CancellationToken ct)
    {
        var waitlisted = await db.TrainingEnrollments
            .Where(x => x.TenantId == _tenantId && x.SessionId == sessionId && x.Status == EnrollmentStatus.Waitlisted)
            .OrderBy(x => x.WaitlistPosition ?? int.MaxValue)
            .ThenBy(x => x.CreatedUtc)
            .ToListAsync(ct);
        for (var i = 0; i < waitlisted.Count; i++)
            waitlisted[i].WaitlistPosition = i + 1;
        await db.SaveChangesAsync(ct);
    }

    private async Task<TrainingSessionAvailability?> GetAvailabilityInternalAsync(BookingDbContext db, string sessionId, CancellationToken ct)
    {
        var s = await db.TrainingSessions.FirstOrDefaultAsync(x => x.TenantId == _tenantId && x.SessionId == sessionId, ct);
        if (s is null) return null;
        var courseName = await db.TrainingCourses.Where(c => c.TenantId == _tenantId && c.CourseId == s.CourseId)
            .Select(c => c.Name).FirstOrDefaultAsync(ct) ?? s.CourseId;
        var confirmed = await db.TrainingEnrollments.CountAsync(
            e => e.TenantId == _tenantId && e.SessionId == sessionId && e.Status == EnrollmentStatus.Confirmed, ct);
        var waitlisted = await db.TrainingEnrollments.CountAsync(
            e => e.TenantId == _tenantId && e.SessionId == sessionId && e.Status == EnrollmentStatus.Waitlisted, ct);
        return new TrainingSessionAvailability(s.SessionId, s.CourseId, courseName, AsUtc(s.StartUtc), AsUtc(s.EndUtc),
            s.MaxCapacity, confirmed, waitlisted, s.LocationOrLink, s.IsCancelled);
    }

    private static string NormalizePhone(string phone) =>
        new(phone.Where(c => char.IsDigit(c) || c == '+').ToArray());

    private static string GenerateRef(string prefix)
    {
        var p = string.IsNullOrWhiteSpace(prefix) ? "TRN" : prefix.Trim().ToUpperInvariant();
        var code = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        return $"{p}-{DateTime.UtcNow:yyyy}-{code}";
    }

    private static DateTimeOffset AsUtc(DateTime dt) => new(DateTime.SpecifyKind(dt, DateTimeKind.Utc));

    private static TrainingCourse MapCourse(TrainingCourseRow r) =>
        new(r.CourseId, r.TenantId, r.Name, r.Description, r.DurationMinutes, r.IsActive);

    private static TrainingEnrollment MapEnrollment(TrainingEnrollmentRow r) => new(
        r.EnrollmentId, r.ReferenceId, r.TenantId, r.SessionId, r.CourseId,
        r.CallerName, r.CallerPhone, r.CallerEmail, r.Status, r.WaitlistPosition,
        AsUtc(r.CreatedUtc), AsUtc(r.UpdatedUtc));
}
