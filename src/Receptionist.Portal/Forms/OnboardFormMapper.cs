using Receptionist.Ai;

namespace Receptionist.Portal.Forms;

// Mirrors ConfigFormMapper, but BUILDS a brand-new entry rather than merging into an existing one.
public static class OnboardFormMapper
{
    public static TenantEntry ToNewEntry(OnboardForm form, string tenantId)
    {
        var isAgency = string.Equals(form.Template, "HealthAgency", StringComparison.OrdinalIgnoreCase);
        var prefix = new string(tenantId.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => char.ToUpperInvariant(p[0])).Take(3).ToArray());
        if (string.IsNullOrWhiteSpace(prefix)) prefix = "REF";

        var tenantEntry = new TenantEntry()
        {
            TenantId = tenantId,
            BusinessName = form.BusinessName.Trim(),
            AgentName = form.AgentName.Trim(),
            VoiceName = string.IsNullOrWhiteSpace(form.VoiceName) ? AgentVoiceOptions.DefaultFemale : form.VoiceName.Trim(),
            TimeZoneId = form.TimeZoneId.Trim(),
            PhoneNumbers = new List<string> { form.FirstPhoneNumber.Trim() },
            BusinessHours = new BusinessHoursEntry
            {
                Open = "09:00",
                Close = "17:00",
                OpenDays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }
            },
            Run24x7 = isAgency,
            EnabledFlows = new EnabledFlowsEntry
            {
                StandardBooking = !isAgency,
                ProviderReferral = isAgency,
                PatientMessage = isAgency,
                JobApplication = isAgency,
                TrainingBooking = isAgency
            },
            Notifications = new NotificationSettingsEntry
            {
                ReferencePrefix = prefix
            },
            Training = new TrainingSettingsEntry
            {
                DefaultMaxSeatsPerSession = 20,
                AllowWaitlist = true,
                AllowSelfReschedule = true
            }
        };

        return tenantEntry;
    }
}