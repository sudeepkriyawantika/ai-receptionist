using Receptionist.Ai;

namespace Receptionist.Portal.Forms;

// Mirrors ConfigFormMapper, but BUILDS a brand-new entry rather than merging into an existing one.
public static class OnboardFormMapper
{
    public static TenantEntry ToNewEntry(OnboardForm form, string tenantId)
    {
        var tenantEntry = new TenantEntry()
        {
            TenantId = tenantId,
            BusinessName = form.BusinessName.Trim(),
            AgentName = form.AgentName.Trim(),
            TimeZoneId = form.TimeZoneId.Trim(),
            PhoneNumbers = new List<string> { form.FirstPhoneNumber.Trim() },
            BusinessHours = new BusinessHoursEntry
            {
                Open = "09:00",
                Close = "17:00",
                OpenDays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" }
            },
        };

        return tenantEntry;
    }
}