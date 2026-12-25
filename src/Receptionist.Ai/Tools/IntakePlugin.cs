using System.ComponentModel;
using System.Text.Json;
using Microsoft.SemanticKernel;
using Receptionist.Ai.Intake;
using Receptionist.Ai.Notifications;

namespace Receptionist.Ai.Tools;

public sealed class IntakePlugin
{
    private readonly string _tenantId;
    private readonly string _businessName;
    private readonly string? _serviceArea;
    private readonly string _referencePrefix;
    private readonly NotificationSettingsEntry? _notifications;
    private readonly IIntakeStore _store;
    private readonly IEmailSender _email;
    private readonly ISmsSender _sms;
    private readonly Func<string?> _callIdAccessor;

    public IntakePlugin(
        TenantEntry tenant,
        IIntakeStore store,
        IEmailSender? email = null,
        ISmsSender? sms = null,
        Func<string?>? callIdAccessor = null)
    {
        _tenantId = tenant.TenantId;
        _businessName = tenant.BusinessName;
        _serviceArea = tenant.ServiceArea;
        _notifications = tenant.Notifications;
        _referencePrefix = string.IsNullOrWhiteSpace(tenant.Notifications?.ReferencePrefix)
            ? "REF"
            : tenant.Notifications!.ReferencePrefix.Trim().ToUpperInvariant();
        _store = store;
        _email = email ?? new NoOpEmailSender();
        _sms = sms ?? new NoOpSmsSender();
        _callIdAccessor = callIdAccessor ?? (() => null);
    }

    [KernelFunction("submit_provider_referral")]
    [Description("Save a referral from an insurance provider with both insurance provider and patient details for the agency owner to review. Confirm key details with the caller BEFORE calling.")]
    public async Task<string> SubmitProviderReferral(
        [Description("Insurance provider representative's full name.")] string providerName,
        [Description("Insurance provider's company or agency name.")] string companyName,
        [Description("Insurance provider's callback phone number, if given.")] string? providerPhone,
        [Description("Insurance provider's email address, if given.")] string? providerEmail,
        [Description("Preferred follow-up method: Call or Email.")] string preferredFollowUp,
        [Description("Patient's full name.")] string patientName,
        [Description("Patient ID or member ID.")] string patientId,
        [Description("Patient's city or town.")] string patientCity,
        [Description("Brief non-clinical summary of the requested care/problem.")] string problemSummary)
    {
        if (string.IsNullOrWhiteSpace(providerPhone) && string.IsNullOrWhiteSpace(providerEmail))
            return JsonSerializer.Serialize(new { success = false, error = "missing_provider_contact", message = "Ask for the provider's phone number or email address." });

        var refId = GenerateRef("PR");
        var now = DateTimeOffset.UtcNow;
        var followUp = string.Equals(preferredFollowUp, "Email", StringComparison.OrdinalIgnoreCase) ? "Email" : "Call";

        var referral = new ProviderReferral(
            refId, _tenantId, _callIdAccessor(),
            providerName.Trim(), companyName.Trim(),
            providerPhone?.Trim(), providerEmail?.Trim(), followUp,
            patientName.Trim(), patientId.Trim(), patientCity.Trim(), problemSummary.Trim(),
            IntakeStatuses.PendingReview, null, now, now);

        await _store.AddProviderReferralAsync(referral, CancellationToken.None);

        var eligibility = ReferralEligibilityScorer.Evaluate(referral, _serviceArea);

        if (!string.IsNullOrWhiteSpace(_notifications?.OwnerEmail))
        {
            await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                _notifications.OwnerEmail!,
                $"[{_businessName}] New Provider Referral ({refId}) — {eligibility.Recommendation}",
                $"Ref: {refId}\nProvider: {providerName} ({companyName})\nContact: {providerPhone ?? "—"} / {providerEmail ?? "—"}\nPreferred Follow-Up: {followUp}\n\nPatient: {patientName}\nPatient ID: {patientId}\nCity: {patientCity}\nSummary: {problemSummary}\n\nAdvisory Eligibility: {eligibility.Score}/100 ({eligibility.Recommendation})\n- {string.Join("\n- ", eligibility.Reasons)}\n\nStatus: Pending Owner Review"),
                CancellationToken.None));
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            referenceId = refId,
            status = IntakeStatuses.PendingReview,
            advisoryScore = eligibility.Score,
            advisoryRecommendation = eligibility.Recommendation
        });
    }

    [KernelFunction("leave_patient_message")]
    [Description("Save a patient or family message or operational issue (non-911). Set isUrgent=true for urgent non-emergency issues like a missed caregiver. Always read back the returned referenceId to the caller.")]
    public async Task<string> LeavePatientMessage(
        [Description("Caller's full name.")] string callerName,
        [Description("Caller's callback phone number.")] string callerPhone,
        [Description("The message or issue details.")] string messageText,
        [Description("Category: Message, Issue, Complaint, or Other.")] string category = "Message",
        [Description("True if urgent non-911 operational issue (e.g., missed caregiver). False for routine messages.")] bool isUrgent = false,
        [Description("Patient's name if different from caller.")] string? patientName = null)
    {
        var refId = GenerateRef("MSG");
        var priority = isUrgent ? MessagePriority.Urgent : MessagePriority.Routine;

        var message = new PatientMessage(
            refId, _tenantId, _callIdAccessor(),
            callerName.Trim(), callerPhone.Trim(), patientName?.Trim(),
            string.IsNullOrWhiteSpace(category) ? "Message" : category.Trim(),
            priority, messageText.Trim(), IntakeStatuses.New, null,
            DateTimeOffset.UtcNow, null);

        await _store.AddPatientMessageAsync(message, CancellationToken.None);

        var targetEmail = isUrgent && !string.IsNullOrWhiteSpace(_notifications?.UrgentAlertEmail)
            ? _notifications.UrgentAlertEmail
            : _notifications?.OwnerEmail;

        if (!string.IsNullOrWhiteSpace(targetEmail))
        {
            var tag = isUrgent ? "URGENT" : "Routine";
            await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                targetEmail!,
                $"[{tag}] [{_businessName}] Patient {message.Category} ({refId})",
                $"Priority: {priority}\nRef: {refId}\nCaller: {callerName} ({callerPhone})\nPatient: {patientName ?? "—"}\n\n{messageText}",
                IsHighPriority: isUrgent),
                CancellationToken.None));
        }

        if (isUrgent && !string.IsNullOrWhiteSpace(_notifications?.OwnerSmsNumber))
        {
            await TrySendAsync(() => _sms.SendAsync(new SmsMessage(
                _notifications.OwnerSmsNumber!,
                $"URGENT [{_businessName}] {refId}: {callerName} ({callerPhone}) - {Truncate(messageText, 120)}",
                _notifications.TwilioFromNumber),
                CancellationToken.None));
        }

        if (!string.IsNullOrWhiteSpace(callerPhone))
        {
            await TrySendAsync(() => _sms.SendAsync(new SmsMessage(
                callerPhone,
                $"{_businessName}: We received your {priority.ToLowerInvariant()} message. Reference #: {refId}. Our team will follow up shortly.",
                _notifications?.TwilioFromNumber),
                CancellationToken.None));
        }

        return JsonSerializer.Serialize(new { success = true, referenceId = refId, priority });
    }

    [KernelFunction("submit_job_application")]
    [Description("Save a job applicant's details for owner review and send resume instructions. Confirm phone and email with the caller BEFORE calling.")]
    public async Task<string> SubmitJobApplication(
        [Description("Applicant's full name.")] string applicantName,
        [Description("Applicant's phone number.")] string phone,
        [Description("Applicant's email address.")] string email,
        [Description("Certification or role (e.g., HHA, CNA, LPN, RN, Caregiver).")] string certification,
        [Description("Years of experience.")] string yearsExperience,
        [Description("Preferred counties or areas to work.")] string preferredCounties,
        [Description("Employment type: FullTime, PartTime, or Either.")] string employmentType = "Either")
    {
        var refId = GenerateRef("JOB");
        var app = new JobApplication(
            refId, _tenantId, _callIdAccessor(),
            applicantName.Trim(), phone.Trim(), email.Trim(),
            certification.Trim(), yearsExperience.Trim(), preferredCounties.Trim(),
            string.IsNullOrWhiteSpace(employmentType) ? "Either" : employmentType.Trim(),
            IntakeStatuses.New, null, null, DateTimeOffset.UtcNow);

        await _store.AddJobApplicationAsync(app, CancellationToken.None);

        var resumeTarget = await BuildResumeTargetAsync(refId, _notifications);

        bool sentToApplicant = false;
        if (!string.IsNullOrWhiteSpace(resumeTarget))
        {
            if (!string.IsNullOrWhiteSpace(email))
            {
                sentToApplicant |= await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                    email,
                    $"{_businessName} — Application Received ({refId})",
                    $"Hi {applicantName},\n\nThank you for your interest in {_businessName}. Your reference number is {refId}.\nPlease submit your resume here: {resumeTarget}\n\nOur team will review your details and reach out."),
                    CancellationToken.None));
            }
            if (!string.IsNullOrWhiteSpace(phone))
            {
                sentToApplicant |= await TrySendAsync(() => _sms.SendAsync(new SmsMessage(
                    phone,
                    $"{_businessName}: Application received (Ref {refId}). Send your resume to: {resumeTarget}",
                    _notifications?.TwilioFromNumber),
                    CancellationToken.None));
            }
            if (sentToApplicant)
                await _store.MarkResumeLinkSentAsync(refId, DateTimeOffset.UtcNow, CancellationToken.None);
        }

        if (!string.IsNullOrWhiteSpace(_notifications?.OwnerEmail))
        {
            await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                _notifications.OwnerEmail!,
                $"[{_businessName}] New Job Application ({refId}) — {certification}",
                $"Ref: {refId}\nName: {applicantName}\nPhone: {phone}\nEmail: {email}\nCertification: {certification}\nExperience: {yearsExperience}\nPreferred Counties: {preferredCounties}\nType: {app.EmploymentType}\nResume Link Sent: {(sentToApplicant ? "Yes" : "No")}"),
                CancellationToken.None));
        }

        return JsonSerializer.Serialize(new
        {
            success = true,
            referenceId = refId,
            resumeInstructionsSent = sentToApplicant,
            resumeTarget
        });
    }

    [KernelFunction("log_caregiver_callout")]
    [Description("Log a caregiver absence or shift call-out so scheduling can immediately cover the patient visit.")]
    public async Task<string> LogCaregiverCallout(
        [Description("Caregiver's full name.")] string caregiverName,
        [Description("Caregiver's callback phone number.")] string caregiverPhone,
        [Description("Assigned patient name or identifier.")] string patientAssignment,
        [Description("Shift date/time they will miss (e.g., 2026-12-26 9am-1pm).")] string shiftDate,
        [Description("Reason for call-out.")] string reason,
        [Description("Optional caregiver employee ID.")] string? caregiverId = null)
    {
        var refId = GenerateRef("CO");
        var callout = new CaregiverCallout(
            refId, _tenantId, _callIdAccessor(),
            caregiverId?.Trim(), caregiverName.Trim(), caregiverPhone.Trim(),
            patientAssignment.Trim(), shiftDate.Trim(), reason.Trim(),
            DateTimeOffset.UtcNow, IntakeStatuses.Open, null);

        await _store.AddCaregiverCalloutAsync(callout, CancellationToken.None);

        var alertEmail = !string.IsNullOrWhiteSpace(_notifications?.UrgentAlertEmail)
            ? _notifications.UrgentAlertEmail
            : _notifications?.OwnerEmail;
        if (!string.IsNullOrWhiteSpace(alertEmail))
        {
            await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                alertEmail!,
                $"[URGENT] [{_businessName}] Caregiver Call-Out ({refId})",
                $"Ref: {refId}\nCaregiver: {caregiverName} (ID: {caregiverId ?? "—"})\nPhone: {caregiverPhone}\nPatient: {patientAssignment}\nShift: {shiftDate}\nReason: {reason}",
                IsHighPriority: true),
                CancellationToken.None));
        }

        if (!string.IsNullOrWhiteSpace(_notifications?.OwnerSmsNumber))
        {
            await TrySendAsync(() => _sms.SendAsync(new SmsMessage(
                _notifications.OwnerSmsNumber!,
                $"CALL-OUT [{_businessName}] {refId}: {caregiverName} missing {shiftDate} for {patientAssignment}.",
                _notifications.TwilioFromNumber),
                CancellationToken.None));
        }

        return JsonSerializer.Serialize(new { success = true, referenceId = refId, status = IntakeStatuses.Open });
    }

    [KernelFunction("submit_client_inquiry")]
    [Description("Save a direct new client or family care inquiry for intake follow-up and assessment scheduling.")]
    public async Task<string> SubmitClientInquiry(
        [Description("Prospective client's full name.")] string clientName,
        [Description("Contact phone number.")] string contactPhone,
        [Description("City, town, or service location.")] string serviceLocation,
        [Description("Requested care needs (non-clinical summary).")] string careRequirements,
        [Description("Contact email address, if given.")] string? contactEmail = null,
        [Description("Preferred care schedule/days.")] string? preferredSchedule = null,
        [Description("Payment or insurance type (Medicare, Medicaid, Private Pay, etc.).")] string? paymentOrInsurance = null)
    {
        var refId = GenerateRef("CLI");
        var inquiry = new ClientInquiry(
            refId, _tenantId, _callIdAccessor(),
            clientName.Trim(), contactPhone.Trim(), contactEmail?.Trim(),
            serviceLocation.Trim(), careRequirements.Trim(),
            preferredSchedule?.Trim(), paymentOrInsurance?.Trim(),
            IntakeStatuses.New, null, DateTimeOffset.UtcNow);

        await _store.AddClientInquiryAsync(inquiry, CancellationToken.None);

        if (!string.IsNullOrWhiteSpace(_notifications?.OwnerEmail))
        {
            await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                _notifications.OwnerEmail!,
                $"[{_businessName}] New Client Inquiry ({refId})",
                $"Ref: {refId}\nClient: {clientName}\nPhone: {contactPhone}\nEmail: {contactEmail ?? "—"}\nLocation: {serviceLocation}\nCare Needs: {careRequirements}\nSchedule: {preferredSchedule ?? "—"}\nPayment/Insurance: {paymentOrInsurance ?? "—"}"),
                CancellationToken.None));
        }

        return JsonSerializer.Serialize(new { success = true, referenceId = refId, status = IntakeStatuses.New });
    }

    [KernelFunction("log_complaint")]
    [Description("Record a complaint or grievance, assign it to the relevant department, and return a reference number.")]
    public async Task<string> LogComplaint(
        [Description("Caller's full name.")] string callerName,
        [Description("Caller's callback phone number.")] string callerPhone,
        [Description("Category (e.g., Caregiver, Scheduling, Billing, ServiceQuality, Other).")] string category,
        [Description("Description of the complaint or grievance.")] string description,
        [Description("Department to assign (Intake, Scheduling, HR, Billing, Clinical, Management).")] string assignedDepartment = "Management",
        [Description("Severity: Standard or High.")] string severity = "Standard")
    {
        var refId = GenerateRef("CMP");
        var complaint = new ComplaintRecord(
            refId, _tenantId, _callIdAccessor(),
            callerName.Trim(), callerPhone.Trim(),
            string.IsNullOrWhiteSpace(category) ? "General" : category.Trim(),
            description.Trim(),
            string.IsNullOrWhiteSpace(assignedDepartment) ? "Management" : assignedDepartment.Trim(),
            string.IsNullOrWhiteSpace(severity) ? "Standard" : severity.Trim(),
            IntakeStatuses.Open, null, DateTimeOffset.UtcNow, null);

        await _store.AddComplaintAsync(complaint, CancellationToken.None);

        var isHigh = string.Equals(severity, "High", StringComparison.OrdinalIgnoreCase);
        var alertEmail = isHigh && !string.IsNullOrWhiteSpace(_notifications?.UrgentAlertEmail)
            ? _notifications.UrgentAlertEmail
            : _notifications?.OwnerEmail;
        if (!string.IsNullOrWhiteSpace(alertEmail))
        {
            await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                alertEmail!,
                $"[{_businessName}] {(isHigh ? "HIGH " : "")}Complaint Logged ({refId}) — {complaint.AssignedDepartment}",
                $"Ref: {refId}\nCaller: {callerName} ({callerPhone})\nCategory: {complaint.Category}\nDepartment: {complaint.AssignedDepartment}\nSeverity: {complaint.Severity}\n\n{description}",
                IsHighPriority: isHigh),
                CancellationToken.None));
        }

        return JsonSerializer.Serialize(new { success = true, referenceId = refId, status = IntakeStatuses.Open, assignedDepartment = complaint.AssignedDepartment });
    }

    private async Task<string?> BuildResumeTargetAsync(string referenceId, NotificationSettingsEntry? notifications)
    {
        var rawUrl = notifications?.ResumeSubmissionUrl?.Trim();
        if (!string.IsNullOrWhiteSpace(rawUrl))
        {
            var needsToken = rawUrl.Contains("{token}", StringComparison.OrdinalIgnoreCase)
                || rawUrl.TrimEnd('/').EndsWith("/apply/upload", StringComparison.OrdinalIgnoreCase)
                || (Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) && (uri.AbsolutePath is "" or "/"));

            if (needsToken)
            {
                var rawToken = ResumeTokenHelper.GenerateToken();
                var hash = ResumeTokenHelper.HashToken(rawToken);
                await _store.SetResumeUploadTokenAsync(referenceId, hash, DateTimeOffset.UtcNow.AddDays(7), CancellationToken.None);

                if (rawUrl.Contains("{token}", StringComparison.OrdinalIgnoreCase))
                    return rawUrl.Replace("{token}", rawToken, StringComparison.OrdinalIgnoreCase);

                var trimmed = rawUrl.TrimEnd('/');
                return trimmed.EndsWith("/apply/upload", StringComparison.OrdinalIgnoreCase)
                    ? $"{trimmed}/{rawToken}"
                    : $"{trimmed}/apply/upload/{rawToken}";
            }

            return rawUrl;
        }

        return notifications?.ResumeSubmissionEmail;
    }

    private string GenerateRef(string kind)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        return $"{_referencePrefix}-{kind}-{DateTime.UtcNow:yyyy}-{suffix}";
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";

    private static async Task<bool> TrySendAsync(Func<Task<bool>> send)
    {
        try { return await send(); }
        catch { return false; }
    }
}
