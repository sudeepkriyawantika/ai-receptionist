using System.Text.Json;
using Receptionist.Ai;
using Receptionist.Ai.CallLog;
using Receptionist.Ai.Intake;
using Receptionist.Ai.Notifications;
using Receptionist.Ai.Tools;
using Receptionist.Ai.Training;

namespace Receptionist.Ai.UnitTests;

public class HealthAgencyFlowTests
{
    private static TenantEntry MakeTenant(
        bool allowWaitlist = true,
        bool allowSelfReschedule = true,
        string timeZoneId = "UTC") => new()
    {
        TenantId = "victory-healthcare",
        BusinessName = "Victory Healthcare",
        AgentName = "Aria",
        Location = "South Orange, NJ",
        TimeZoneId = timeZoneId,
        Notifications = new NotificationSettingsEntry
        {
            OwnerEmail = "owner@victory.test",
            UrgentAlertEmail = "urgent@victory.test",
            OwnerSmsNumber = "+15550009999",
            TwilioFromNumber = "+15550001111",
            ResumeSubmissionEmail = "careers@victory.test",
            ReferencePrefix = "VH"
        },
        Training = new TrainingSettingsEntry
        {
            DefaultMaxSeatsPerSession = 2,
            AllowWaitlist = allowWaitlist,
            AllowSelfReschedule = allowSelfReschedule
        }
    };

    // ── IntakePlugin ─────────────────────────────────────────────────────────

    [Fact]
    public async Task SubmitJobApplication_WithPortalBaseUrl_GeneratesHashedTokenLink()
    {
        var store = new InMemoryIntakeStore();
        var email = new RecordingEmailSender();
        var sms = new RecordingSmsSender();
        var tenant = MakeTenant();
        tenant.Notifications!.ResumeSubmissionUrl = "https://portal.victory.test";
        var plugin = new IntakePlugin(tenant, store, email, sms);

        var json = await plugin.SubmitJobApplication(
            "Alice", "+15556667777", "alice@test.com",
            "CNA", "2 years", "Essex", "PartTime");

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
        var target = doc.RootElement.GetProperty("resumeTarget").GetString();
        Assert.NotNull(target);
        Assert.StartsWith("https://portal.victory.test/apply/upload/", target);
        var rawToken = target!.Split('/')[^1];
        Assert.Equal(ResumeTokenHelper.HashToken(rawToken), store.LastTokenHash);
        Assert.NotNull(store.LastTokenExpiresUtc);
    }

    [Fact]
    public void PromptBuilder_RendersJurisdictionEmergencyNumberAnd24x7Mode()
    {
        var builder = new PromptBuilder(TimeProvider.System);
        var ctx = new Receptionist.Abstractions.TenantPromptContext(
            TenantId: "uk-agency",
            BusinessName: "Thames Care",
            AgentName: "Clara",
            Location: "London, UK",
            TimeZoneId: "UTC",
            BusinessHours: new Receptionist.Abstractions.BusinessHours(
                new TimeOnly(9, 0), new TimeOnly(17, 0), new HashSet<DayOfWeek> { DayOfWeek.Monday }),
            ToneInstructions: "Calm and clear",
            ServiceArea: "Greater London",
            Services: [],
            OffTopicReply: "Sorry, cannot help with that.",
            EmergencyNumber: "999",
            Run24x7: true,
            RecordingConsentText: "Calls may be recorded for quality.");

        var prompt = builder.BuildSystemPrompt(ctx);

        Assert.Contains("999", prompt);
        Assert.DoesNotContain("call 911", prompt);
        Assert.Contains("24/7 Intake Enabled", prompt);
        Assert.Contains("Calls may be recorded for quality.", prompt);
    }

    [Fact]
    public async Task SubmitProviderReferral_MissingContact_ReturnsErrorAndDoesNotSave()
    {
        var store = new InMemoryIntakeStore();
        var plugin = new IntakePlugin(MakeTenant(), store);

        var json = await plugin.SubmitProviderReferral(
            "Dr. Smith", "General Hospital", null, "  ",
            "Call", "Jane Doe", "P-123", "Newark", "Home care referral");

        using var doc = JsonDocument.Parse(json);
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("missing_provider_contact", doc.RootElement.GetProperty("error").GetString());
        Assert.Empty(store.Referrals);
    }

    [Fact]
    public async Task SubmitProviderReferral_Valid_SavesPendingReviewAndEmailsOwner()
    {
        var store = new InMemoryIntakeStore();
        var email = new RecordingEmailSender();
        var plugin = new IntakePlugin(MakeTenant(), store, email, callIdAccessor: () => "CALL-1");

        var json = await plugin.SubmitProviderReferral(
            "Dr. Smith", "General Hospital", "+15551112222", null,
            "Email", "Jane Doe", "P-123", "Newark", "Post-op care");

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
        var refId = doc.RootElement.GetProperty("referenceId").GetString();
        Assert.NotNull(refId);
        Assert.StartsWith("VH-PR-", refId);

        Assert.Single(store.Referrals);
        Assert.Equal(IntakeStatuses.PendingReview, store.Referrals[0].Status);
        Assert.Equal("CALL-1", store.Referrals[0].CallId);
        Assert.Single(email.Sent);
        Assert.Equal("owner@victory.test", email.Sent[0].ToEmail);
    }

    [Fact]
    public async Task LeavePatientMessage_Urgent_AlertsUrgentEmailOwnerSmsAndCallerSms()
    {
        var store = new InMemoryIntakeStore();
        var email = new RecordingEmailSender();
        var sms = new RecordingSmsSender();
        var plugin = new IntakePlugin(MakeTenant(), store, email, sms);

        var json = await plugin.LeavePatientMessage(
            "Bob", "+15553334444", "Caregiver did not arrive for 9am visit",
            category: "Issue", isUrgent: true, patientName: "Mary");

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(MessagePriority.Urgent, doc.RootElement.GetProperty("priority").GetString());

        Assert.Single(email.Sent);
        Assert.Equal("urgent@victory.test", email.Sent[0].ToEmail);
        Assert.True(email.Sent[0].IsHighPriority);

        Assert.Equal(2, sms.Sent.Count);
        Assert.Contains(sms.Sent, m => m.ToPhone == "+15550009999" && m.Body.Contains("URGENT"));
        Assert.Contains(sms.Sent, m => m.ToPhone == "+15553334444");
    }

    [Fact]
    public async Task LeavePatientMessage_NotificationFailure_StillSavesRecord()
    {
        var store = new InMemoryIntakeStore();
        var plugin = new IntakePlugin(MakeTenant(), store, new ThrowingEmailSender(), new ThrowingSmsSender());

        var json = await plugin.LeavePatientMessage("Bob", "+15553334444", "Routine callback request");

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Single(store.Messages);
    }

    [Fact]
    public async Task SubmitJobApplication_SendsResumeInstructionsAndMarksSent()
    {
        var store = new InMemoryIntakeStore();
        var email = new RecordingEmailSender();
        var sms = new RecordingSmsSender();
        var plugin = new IntakePlugin(MakeTenant(), store, email, sms);

        var json = await plugin.SubmitJobApplication(
            "Alice", "+15556667777", "alice@test.com",
            "HHA", "3 years", "Essex, Union", "FullTime");

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.True(doc.RootElement.GetProperty("resumeInstructionsSent").GetBoolean());
        Assert.Single(store.Applications);
        Assert.NotNull(store.Applications[0].ResumeLinkSentUtc);
        Assert.Equal(2, email.Sent.Count); // applicant + owner
        Assert.Single(sms.Sent);           // applicant
    }

    // ── TrainingPlugin ───────────────────────────────────────────────────────

    [Fact]
    public async Task ListTrainingSessions_FiltersByCourseName()
    {
        var store = new InMemoryTrainingStore();
        store.SeedSession("S1", "CPR Certification", DateTimeOffset.UtcNow.AddDays(2), maxCapacity: 2);
        store.SeedSession("S2", "HHA Orientation", DateTimeOffset.UtcNow.AddDays(3), maxCapacity: 5);

        var plugin = new TrainingPlugin(MakeTenant(), store);
        var json = await plugin.ListTrainingSessions(courseName: "CPR");

        using var doc = JsonDocument.Parse(json);
        Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal("S1", doc.RootElement[0].GetProperty("sessionId").GetString());
    }

    [Fact]
    public async Task BookTrainingSeat_SendsSmsAndPreventsDuplicate()
    {
        var store = new InMemoryTrainingStore();
        store.SeedSession("S1", "HHA Orientation", DateTimeOffset.UtcNow.AddDays(5), maxCapacity: 1);
        var sms = new RecordingSmsSender();
        var plugin = new TrainingPlugin(MakeTenant(), store, sms);

        var first = await plugin.BookTrainingSeat("S1", "Alice", "+15551234567", "alice@test.com");
        using (var d1 = JsonDocument.Parse(first))
        {
            Assert.True(d1.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(EnrollmentStatus.Confirmed, d1.RootElement.GetProperty("status").GetString());
            Assert.Equal(0, d1.RootElement.GetProperty("seatsRemaining").GetInt32());
        }
        Assert.Single(sms.Sent);

        var dup = await plugin.BookTrainingSeat("S1", "Alice", "+15551234567", "alice@test.com");
        using (var d2 = JsonDocument.Parse(dup))
        {
            Assert.False(d2.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal("already_booked", d2.RootElement.GetProperty("error").GetString());
        }
    }

    [Fact]
    public async Task JoinTrainingWaitlist_RespectsDisabledFlagAndAssignsPosition()
    {
        var store = new InMemoryTrainingStore();
        store.SeedSession("S1", "HHA Orientation", DateTimeOffset.UtcNow.AddDays(5), maxCapacity: 1);

        var disabledPlugin = new TrainingPlugin(MakeTenant(allowWaitlist: false), store);
        var blocked = await disabledPlugin.JoinTrainingWaitlist("S1", "Bob", "+15550002222");
        using (var d = JsonDocument.Parse(blocked))
            Assert.Equal("waitlist_disabled", d.RootElement.GetProperty("error").GetString());

        var enabledPlugin = new TrainingPlugin(MakeTenant(allowWaitlist: true), store);
        var ok = await enabledPlugin.JoinTrainingWaitlist("S1", "Bob", "+15550002222");
        using (var d = JsonDocument.Parse(ok))
        {
            Assert.True(d.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(EnrollmentStatus.Waitlisted, d.RootElement.GetProperty("status").GetString());
            Assert.Equal(1, d.RootElement.GetProperty("waitlistPosition").GetInt32());
        }
    }

    [Fact]
    public async Task RescheduleTrainingBooking_RespectsDisabledFlag()
    {
        var store = new InMemoryTrainingStore();
        var plugin = new TrainingPlugin(MakeTenant(allowSelfReschedule: false), store);

        var json = await plugin.RescheduleTrainingBooking("VH-TRN-1", "S2");
        using var doc = JsonDocument.Parse(json);
        Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("reschedule_disabled", doc.RootElement.GetProperty("error").GetString());
    }

    // ── CallRecord ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("submit_provider_referral", """{"success":true,"referenceId":"VH-PR-1"}""", CallOutcome.ReferralTaken, "Referral", "VH-PR-1")]
    [InlineData("leave_patient_message", """{"success":true,"referenceId":"VH-MSG-1"}""", CallOutcome.MessageTaken, "Message", "VH-MSG-1")]
    [InlineData("submit_job_application", """{"success":true,"referenceId":"VH-JOB-1"}""", CallOutcome.ApplicationReceived, "JobApplication", "VH-JOB-1")]
    [InlineData("book_training_seat", """{"success":true,"referenceId":"VH-TRN-1","status":"Confirmed"}""", CallOutcome.TrainingBooked, "Training", "VH-TRN-1")]
    [InlineData("book_training_seat", """{"success":true,"referenceId":"VH-TRN-2","status":"Waitlisted"}""", CallOutcome.TrainingWaitlisted, "Training", "VH-TRN-2")]
    [InlineData("join_training_waitlist", """{"success":true,"referenceId":"VH-TRN-3"}""", CallOutcome.TrainingWaitlisted, "Training", "VH-TRN-3")]
    [InlineData("cancel_training_booking", """{"success":true,"referenceId":"VH-TRN-4"}""", CallOutcome.TrainingCancelled, "Training", "VH-TRN-4")]
    [InlineData("reschedule_training_booking", """{"success":true,"referenceId":"VH-TRN-5","status":"Confirmed"}""", CallOutcome.TrainingBooked, "Training", "VH-TRN-5")]
    [InlineData("log_caregiver_callout", """{"success":true,"referenceId":"VH-CO-1"}""", CallOutcome.CaregiverCalloutLogged, "Callout", "VH-CO-1")]
    [InlineData("submit_client_inquiry", """{"success":true,"referenceId":"VH-CLI-1"}""", CallOutcome.ClientInquiryLogged, "ClientInquiry", "VH-CLI-1")]
    [InlineData("log_complaint", """{"success":true,"referenceId":"VH-CMP-1"}""", CallOutcome.ComplaintLogged, "Complaint", "VH-CMP-1")]
    public void CallRecord_Observe_MapsAgencyOutcomesAndReferences(
        string toolName, string resultJson, CallOutcome expectedOutcome, string expectedFlow, string expectedRef)
    {
        var rec = new CallRecord();
        rec.Observe(toolName, resultJson);

        Assert.True(rec.AnyToolFired);
        Assert.Equal(expectedOutcome, rec.DeriveOutcome());
        Assert.Equal(expectedFlow, rec.FlowType);
        Assert.Equal(expectedRef, rec.ReferenceId);
    }

    [Fact]
    public void CallRecord_Observe_IgnoresMalformedJson()
    {
        var rec = new CallRecord();
        rec.Observe("submit_provider_referral", "{not valid json");
        Assert.Equal(CallOutcome.Handled, rec.DeriveOutcome());
        Assert.Null(rec.ReferenceId);
    }

    // ── Phase 6: Eligibility scoring & Priority 1/2 intake tools ─────────────

    [Fact]
    public void ReferralEligibilityScorer_ScoresEligibleAndFlagsClinicalExclusions()
    {
        var eligible = new ProviderReferral(
            "VH-PR-1", "victory-healthcare", null, "Dr. Lee", "Aetna", "+15551112222", null, "Call",
            "Jane Doe", "M-123", "Newark", "Daily personal care assistance", IntakeStatuses.PendingReview, null,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        var res1 = ReferralEligibilityScorer.Evaluate(eligible, "Essex County including Newark and South Orange");
        Assert.Equal(100, res1.Score);
        Assert.Equal("LikelyEligible", res1.Recommendation);

        var excluded = eligible with { PatientCity = "Miami", ProblemSummary = "Needs IV infusion and ventilator support" };
        var res2 = ReferralEligibilityScorer.Evaluate(excluded, "Essex County, NJ");
        Assert.True(res2.Score < 50);
        Assert.Equal("ManualCheckRequired", res2.Recommendation);
        Assert.Contains(res2.Reasons, r => r.Contains("iv infusion", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Phase6Tools_LogCalloutInquiryAndComplaint()
    {
        var store = new InMemoryIntakeStore();
        var email = new RecordingEmailSender();
        var sms = new RecordingSmsSender();
        var plugin = new IntakePlugin(MakeTenant(), store, email, sms);

        var co = await plugin.LogCaregiverCallout("Sam", "+15551110000", "Mary", "2026-12-26 9am", "Flu", "CG-9");
        using (var d = JsonDocument.Parse(co))
            Assert.True(d.RootElement.GetProperty("success").GetBoolean());

        var cli = await plugin.SubmitClientInquiry("Pat", "+15552220000", "Union", "Companion care", "pat@test.com", "Weekdays", "Medicaid");
        using (var d = JsonDocument.Parse(cli))
            Assert.True(d.RootElement.GetProperty("success").GetBoolean());

        var cmp = await plugin.LogComplaint("Lee", "+15553330000", "Scheduling", "Late caregiver arrival", "Scheduling", "High");
        using (var d = JsonDocument.Parse(cmp))
            Assert.Equal("Scheduling", d.RootElement.GetProperty("assignedDepartment").GetString());

        Assert.Equal(3, email.Sent.Count);
        Assert.Single(sms.Sent);
    }

    // ── Test Fakes ───────────────────────────────────────────────────────────

    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];
        public Task<bool> SendAsync(EmailMessage message, CancellationToken ct) { Sent.Add(message); return Task.FromResult(true); }
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public Task<bool> SendAsync(EmailMessage message, CancellationToken ct) => throw new InvalidOperationException("SMTP down");
    }

    private sealed class RecordingSmsSender : ISmsSender
    {
        public List<SmsMessage> Sent { get; } = [];
        public Task<bool> SendAsync(SmsMessage message, CancellationToken ct) { Sent.Add(message); return Task.FromResult(true); }
    }

    private sealed class ThrowingSmsSender : ISmsSender
    {
        public Task<bool> SendAsync(SmsMessage message, CancellationToken ct) => throw new InvalidOperationException("Twilio down");
    }

    private sealed class InMemoryIntakeStore : IIntakeStore
    {
        public List<ProviderReferral> Referrals { get; } = [];
        public List<PatientMessage> Messages { get; } = [];
        public List<JobApplication> Applications { get; } = [];
        public string? LastTokenHash { get; private set; }
        public DateTimeOffset? LastTokenExpiresUtc { get; private set; }

        public Task<string> AddProviderReferralAsync(ProviderReferral referral, CancellationToken ct) { Referrals.Add(referral); return Task.FromResult(referral.ReferenceId); }
        public Task<IReadOnlyList<ProviderReferral>> ListProviderReferralsAsync(string? status, int limit, CancellationToken ct) => Task.FromResult<IReadOnlyList<ProviderReferral>>(Referrals);
        public Task<ProviderReferral?> GetProviderReferralAsync(string referenceId, CancellationToken ct) => Task.FromResult(Referrals.FirstOrDefault(r => r.ReferenceId == referenceId));
        public Task<bool> UpdateProviderReferralStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct) => Task.FromResult(false);

        public Task<string> AddPatientMessageAsync(PatientMessage message, CancellationToken ct) { Messages.Add(message); return Task.FromResult(message.ReferenceId); }
        public Task<IReadOnlyList<PatientMessage>> ListPatientMessagesAsync(string? priority, string? status, int limit, CancellationToken ct) => Task.FromResult<IReadOnlyList<PatientMessage>>(Messages);
        public Task<PatientMessage?> GetPatientMessageAsync(string referenceId, CancellationToken ct) => Task.FromResult(Messages.FirstOrDefault(m => m.ReferenceId == referenceId));
        public Task<bool> UpdatePatientMessageStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct) => Task.FromResult(false);

        public Task<string> AddJobApplicationAsync(JobApplication application, CancellationToken ct) { Applications.Add(application); return Task.FromResult(application.ReferenceId); }
        public Task<IReadOnlyList<JobApplication>> ListJobApplicationsAsync(string? status, int limit, CancellationToken ct) => Task.FromResult<IReadOnlyList<JobApplication>>(Applications);
        public Task<JobApplication?> GetJobApplicationAsync(string referenceId, CancellationToken ct) => Task.FromResult(Applications.FirstOrDefault(a => a.ReferenceId == referenceId));
        public Task<bool> UpdateJobApplicationStatusAsync(string referenceId, string status, string? ownerNotes, CancellationToken ct) => Task.FromResult(false);
        public Task MarkResumeLinkSentAsync(string referenceId, DateTimeOffset sentUtc, CancellationToken ct)
        {
            var idx = Applications.FindIndex(a => a.ReferenceId == referenceId);
            if (idx >= 0) Applications[idx] = Applications[idx] with { ResumeLinkSentUtc = sentUtc };
            return Task.CompletedTask;
        }
        public Task SetResumeUploadTokenAsync(string referenceId, string tokenHash, DateTimeOffset expiresUtc, CancellationToken ct)
        {
            LastTokenHash = tokenHash;
            LastTokenExpiresUtc = expiresUtc;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryTrainingStore : ITrainingStore
    {
        private readonly List<(TrainingSession Session, string CourseName)> _sessions = [];
        private readonly List<TrainingEnrollment> _enrollments = [];

        public void SeedSession(string sessionId, string courseName, DateTimeOffset startUtc, int maxCapacity) =>
            _sessions.Add((new TrainingSession(sessionId, "victory-healthcare", "C1", startUtc, startUtc.AddHours(2), maxCapacity, "Room 1", null, false), courseName));

        public Task<IReadOnlyList<TrainingCourse>> ListCoursesAsync(bool activeOnly, CancellationToken ct) => Task.FromResult<IReadOnlyList<TrainingCourse>>([]);
        public Task UpsertCourseAsync(TrainingCourse course, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<TrainingSessionAvailability>> ListUpcomingSessionsAsync(DateTimeOffset fromUtc, DateTimeOffset? toUtc, string? courseId, bool includeCancelled, CancellationToken ct)
        {
            var list = _sessions.Select(s => ToAvailability(s.Session, s.CourseName)).ToList();
            return Task.FromResult<IReadOnlyList<TrainingSessionAvailability>>(list);
        }

        public Task<TrainingSessionAvailability?> GetSessionAvailabilityAsync(string sessionId, CancellationToken ct)
        {
            var s = _sessions.FirstOrDefault(x => x.Session.SessionId == sessionId);
            return Task.FromResult(s.Session is null ? null : ToAvailability(s.Session, s.CourseName));
        }

        public Task<TrainingSession> CreateSessionAsync(TrainingSession session, CancellationToken ct) => Task.FromResult(session);
        public Task<bool> CancelSessionAsync(string sessionId, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> UpdateSessionCapacityAsync(string sessionId, int maxCapacity, CancellationToken ct) => Task.FromResult(false);
        public Task<IReadOnlyList<TrainingEnrollment>> ListEnrollmentsForSessionAsync(string sessionId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<TrainingEnrollment>>(_enrollments.Where(e => e.SessionId == sessionId).ToList());
        public Task<IReadOnlyList<TrainingEnrollment>> FindEnrollmentsAsync(string? callerPhone, string? referenceId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<TrainingEnrollment>>(_enrollments.Where(e => e.CallerPhone == callerPhone || e.ReferenceId == referenceId).ToList());

        public Task<TrainingBookingResult> BookSeatAsync(string sessionId, string callerName, string callerPhone, string? callerEmail, string referencePrefix, CancellationToken ct)
        {
            var entry = _sessions.FirstOrDefault(x => x.Session.SessionId == sessionId);
            if (entry.Session is null) return Task.FromResult(new TrainingBookingResult(false, "session_not_found", null, null, null, null));
            if (_enrollments.Any(e => e.SessionId == sessionId && e.CallerPhone == callerPhone && e.Status != EnrollmentStatus.Cancelled))
                return Task.FromResult(new TrainingBookingResult(false, "already_booked", null, null, null, ToAvailability(entry.Session, entry.CourseName)));

            var confirmed = _enrollments.Count(e => e.SessionId == sessionId && e.Status == EnrollmentStatus.Confirmed);
            if (confirmed >= entry.Session.MaxCapacity)
                return Task.FromResult(new TrainingBookingResult(false, "session_full", null, null, null, ToAvailability(entry.Session, entry.CourseName)));

            var refId = $"{referencePrefix}-{_enrollments.Count + 1}";
            _enrollments.Add(new TrainingEnrollment(Guid.NewGuid().ToString("N"), refId, "victory-healthcare", sessionId, entry.Session.CourseId, callerName, callerPhone, callerEmail, EnrollmentStatus.Confirmed, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            return Task.FromResult(new TrainingBookingResult(true, null, refId, EnrollmentStatus.Confirmed, null, ToAvailability(entry.Session, entry.CourseName)));
        }

        public Task<TrainingBookingResult> JoinWaitlistAsync(string sessionId, string callerName, string callerPhone, string? callerEmail, string referencePrefix, CancellationToken ct)
        {
            var entry = _sessions.FirstOrDefault(x => x.Session.SessionId == sessionId);
            if (entry.Session is null) return Task.FromResult(new TrainingBookingResult(false, "session_not_found", null, null, null, null));
            var pos = _enrollments.Count(e => e.SessionId == sessionId && e.Status == EnrollmentStatus.Waitlisted) + 1;
            var refId = $"{referencePrefix}-WL-{pos}";
            _enrollments.Add(new TrainingEnrollment(Guid.NewGuid().ToString("N"), refId, "victory-healthcare", sessionId, entry.Session.CourseId, callerName, callerPhone, callerEmail, EnrollmentStatus.Waitlisted, pos, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            return Task.FromResult(new TrainingBookingResult(true, null, refId, EnrollmentStatus.Waitlisted, pos, ToAvailability(entry.Session, entry.CourseName)));
        }

        public Task<TrainingBookingResult> CancelEnrollmentAsync(string referenceId, CancellationToken ct) => Task.FromResult(new TrainingBookingResult(false, "not_found", null, null, null, null));
        public Task<TrainingBookingResult> RescheduleEnrollmentAsync(string referenceId, string newSessionId, bool allowWaitlist, CancellationToken ct) => Task.FromResult(new TrainingBookingResult(false, "not_found", null, null, null, null));

        private TrainingSessionAvailability ToAvailability(TrainingSession s, string courseName) => new(
            s.SessionId, s.CourseId, courseName, s.StartUtc, s.EndUtc, s.MaxCapacity,
            _enrollments.Count(e => e.SessionId == s.SessionId && e.Status == EnrollmentStatus.Confirmed),
            _enrollments.Count(e => e.SessionId == s.SessionId && e.Status == EnrollmentStatus.Waitlisted),
            s.LocationOrLink, s.IsCancelled);
    }
}
