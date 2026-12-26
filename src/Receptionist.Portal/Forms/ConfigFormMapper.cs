using Receptionist.Ai;

namespace Receptionist.Portal.Forms;

public static class ConfigFormMapper
{
    private const int BlankRows = 3;
    public static ConfigForm ToForm(TenantEntry e) => new()
    {
        BusinessName = e.BusinessName,
        AgentName = e.AgentName,
        VoiceName = string.IsNullOrWhiteSpace(e.VoiceName) ? AgentVoiceOptions.DefaultFemale : e.VoiceName,
        Location = e.Location,
        TimeZoneId = e.TimeZoneId,
        ToneInstructions = e.ToneInstructions,
        ServiceArea = e.ServiceArea,
        OffTopicReply = e.OffTopicReply,
        PromptAdditions = e.PromptAdditions,
        ForbiddenTopics = e.ForbiddenTopics,
        TransferNumber = e.TransferNumber,
        Open = e.BusinessHours.Open,
        Close = e.BusinessHours.Close,
        OpenDays = e.BusinessHours.OpenDays.ToList(),
        PhoneNumbersText = string.Join("\n", e.PhoneNumbers),
        FaqText = string.Join("\n", e.Faq),
        Services = ToServiceForms(e.Services),

        Run24x7 = e.Run24x7,
        FlowStandardBooking = e.EnabledFlows?.StandardBooking ?? true,
        FlowProviderReferral = e.EnabledFlows?.ProviderReferral ?? false,
        FlowPatientMessage = e.EnabledFlows?.PatientMessage ?? false,
        FlowJobApplication = e.EnabledFlows?.JobApplication ?? false,
        FlowTrainingBooking = e.EnabledFlows?.TrainingBooking ?? false,
        RecordingConsentText = e.RecordingConsentText,

        OwnerEmail = e.Notifications?.OwnerEmail,
        UrgentAlertEmail = e.Notifications?.UrgentAlertEmail,
        OwnerSmsNumber = e.Notifications?.OwnerSmsNumber,
        TwilioFromNumber = e.Notifications?.TwilioFromNumber,
        ResumeSubmissionEmail = e.Notifications?.ResumeSubmissionEmail,
        ResumeSubmissionUrl = e.Notifications?.ResumeSubmissionUrl,
        ReferencePrefix = e.Notifications?.ReferencePrefix ?? "REF",

        DefaultMaxSeatsPerSession = e.Training?.DefaultMaxSeatsPerSession ?? 20,
        AllowWaitlist = e.Training?.AllowWaitlist ?? true,
        AllowSelfReschedule = e.Training?.AllowSelfReschedule ?? true,

        Jurisdiction = e.Jurisdiction ?? "US",
        EmergencyNumber = string.IsNullOrWhiteSpace(e.EmergencyNumber) ? "911" : e.EmergencyNumber,
        OnCallNurseNumber = e.OnCallNurseNumber,
        AfterHoursEscalationNote = e.AfterHoursEscalationNote,
        DeptIntake = e.DepartmentTransferNumbers?.Intake,
        DeptScheduling = e.DepartmentTransferNumbers?.Scheduling,
        DeptHr = e.DepartmentTransferNumbers?.Hr,
        DeptBilling = e.DepartmentTransferNumbers?.Billing,
        DeptClinical = e.DepartmentTransferNumbers?.Clinical,
        DeptManagement = e.DepartmentTransferNumbers?.Management
    };

    public static void ApplyTo(ConfigForm form, TenantEntry e)
    {
        e.BusinessName = form.BusinessName.Trim();
        e.AgentName = form.AgentName.Trim();
        e.VoiceName = NullIfEmpty(form.VoiceName) ?? AgentVoiceOptions.DefaultFemale;
        e.Location = form.Location.Trim();
        e.TimeZoneId = form.TimeZoneId.Trim();
        e.ToneInstructions = form.ToneInstructions;
        e.ServiceArea = form.ServiceArea.Trim();
        e.OffTopicReply = form.OffTopicReply;
        e.PromptAdditions = form.PromptAdditions;
        e.ForbiddenTopics = form.ForbiddenTopics;
        e.TransferNumber = string.IsNullOrWhiteSpace(form.TransferNumber) ? null : form.TransferNumber.Trim();

        e.BusinessHours.Open = form.Open;
        e.BusinessHours.Close = form.Close;
        e.BusinessHours.OpenDays = form.OpenDays.ToArray();

        e.PhoneNumbers = form.PhoneNumbersText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        e.Run24x7 = form.Run24x7;
        e.RecordingConsentText = NullIfEmpty(form.RecordingConsentText);
        e.EnabledFlows = new EnabledFlowsEntry
        {
            StandardBooking = form.FlowStandardBooking,
            ProviderReferral = form.FlowProviderReferral,
            PatientMessage = form.FlowPatientMessage,
            JobApplication = form.FlowJobApplication,
            TrainingBooking = form.FlowTrainingBooking
        };
        e.Notifications = new NotificationSettingsEntry
        {
            OwnerEmail = NullIfEmpty(form.OwnerEmail),
            UrgentAlertEmail = NullIfEmpty(form.UrgentAlertEmail),
            OwnerSmsNumber = NullIfEmpty(form.OwnerSmsNumber),
            TwilioFromNumber = NullIfEmpty(form.TwilioFromNumber),
            ResumeSubmissionEmail = NullIfEmpty(form.ResumeSubmissionEmail),
            ResumeSubmissionUrl = NullIfEmpty(form.ResumeSubmissionUrl),
            ReferencePrefix = string.IsNullOrWhiteSpace(form.ReferencePrefix) ? "REF" : form.ReferencePrefix.Trim().ToUpperInvariant()
        };
        e.Training = new TrainingSettingsEntry
        {
            DefaultMaxSeatsPerSession = Math.Clamp(form.DefaultMaxSeatsPerSession, 1, 500),
            AllowWaitlist = form.AllowWaitlist,
            AllowSelfReschedule = form.AllowSelfReschedule
        };
        e.Jurisdiction = NullIfEmpty(form.Jurisdiction);
        e.EmergencyNumber = string.IsNullOrWhiteSpace(form.EmergencyNumber) ? "911" : form.EmergencyNumber.Trim();
        e.OnCallNurseNumber = NullIfEmpty(form.OnCallNurseNumber);
        e.AfterHoursEscalationNote = NullIfEmpty(form.AfterHoursEscalationNote);
        e.DepartmentTransferNumbers = new DepartmentTransferNumbersEntry
        {
            Intake = NullIfEmpty(form.DeptIntake),
            Scheduling = NullIfEmpty(form.DeptScheduling),
            Hr = NullIfEmpty(form.DeptHr),
            Billing = NullIfEmpty(form.DeptBilling),
            Clinical = NullIfEmpty(form.DeptClinical),
            Management = NullIfEmpty(form.DeptManagement)
        };

        ApplyListsTo(form, e);
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<ServiceForm> ToServiceForms(IEnumerable<ServiceEntry> services) =>
    services.Select(s => new ServiceForm
    {
        Id = s.Id,
        Name = s.Name,
        Description = s.Description,
        DurationMinutes = s.DurationMinutes.ToString(),
        PriceInfo = s.PriceInfo ?? "",
    }).ToList();

    // called at the end of ApplyTo, after the scalar/hours/phones writes:
    private static void ApplyListsTo(ConfigForm form, TenantEntry e)
    {
        // --- FAQ: one entry per non-empty line (mirrors the PhoneNumbers split) ---
        e.Faq = form.FaqText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        // --- Services: rebuild from rows that carry a Name (blank Name => dropped = delete) ---
        // Pass 1: seed 'taken' with every SURVIVING existing id up front, so a slug minted for a
        // new row can't collide with an existing id that happens to appear later in the list.
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in form.Services)
        {
            if (string.IsNullOrWhiteSpace(row.Name)) continue;   // this row will be dropped — don't reserve its id
            var existingId = row.Id.Trim();
            if (existingId.Length > 0) taken.Add(existingId);
        }

        // Pass 2: build the kept list; mint an id only for new rows (empty Id).
        var kept = new List<ServiceEntry>();
        foreach (var row in form.Services)
        {
            var name = row.Name.Trim();
            if (name.Length == 0) continue;                      // the delete / ignore rule

            var id = row.Id.Trim();
            if (id.Length == 0)
            {
                id = TenantIdFactory.Create(name, taken.Contains); // pure slug maker — operator never types an id
                taken.Add(id);                                     // so two new rows can't mint the same slug
            }

            kept.Add(new ServiceEntry
            {
                Id = id,
                Name = name,
                Description = row.Description.Trim(),
                DurationMinutes = int.Parse(row.DurationMinutes),
                PriceInfo = string.IsNullOrWhiteSpace(row.PriceInfo) ? null : row.PriceInfo.Trim(),
            });
        }
        e.Services = kept;

        // Calendar is still deliberately NOT touched — it's owned by the OAuth connect flow.
    }
}