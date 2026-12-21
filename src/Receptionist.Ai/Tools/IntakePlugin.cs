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

        if (!string.IsNullOrWhiteSpace(_notifications?.OwnerEmail))
        {
            await TrySendAsync(() => _email.SendAsync(new EmailMessage(
                _notifications.OwnerEmail!,
                $"[{_businessName}] New Provider Referral ({refId})",
                $"Ref: {refId}\nProvider: {providerName} ({companyName})\nContact: {providerPhone ?? "—"} / {providerEmail ?? "—"}\nPreferred Follow-Up: {followUp}\n\nPatient: {patientName}\nPatient ID: {patientId}\nCity: {patientCity}\nSummary: {problemSummary}\n\nStatus: Pending Owner Review"),
                CancellationToken.None));
        }

        return JsonSerializer.Serialize(new { success = true, referenceId = refId, status = IntakeStatuses.PendingReview });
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
