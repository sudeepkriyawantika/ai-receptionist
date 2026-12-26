using Receptionist.Abstractions;
using Receptionist.Ai.Booking;

namespace Receptionist.Ai;

// The DTO boundary mapping: persisted TenantEntry -> domain TenantConfig. One copy, two sources.
public static class TenantConfigMapper
{
    public static TenantConfig ToConfig(TenantEntry entry)
    {
        var context = new TenantPromptContext(
            TenantId: entry.TenantId,
            BusinessName: entry.BusinessName,
            AgentName: entry.AgentName,
            Location: entry.Location,
            TimeZoneId: entry.TimeZoneId,
            BusinessHours: new BusinessHours(
                TimeOnly.Parse(entry.BusinessHours.Open),
                TimeOnly.Parse(entry.BusinessHours.Close),
                entry.BusinessHours.OpenDays
                    .Select(d => Enum.Parse<DayOfWeek>(d, ignoreCase: true)).ToHashSet()),
            ToneInstructions: entry.ToneInstructions,
            ServiceArea: entry.ServiceArea,
            Services: entry.Services.Select(s => new TenantServiceInfo(
                Id: s.Id, Name: s.Name, Description: s.Description,
                DurationMinutes: s.DurationMinutes, PriceInfo: s.PriceInfo)).ToList(),
            ForbiddenTopics: entry.ForbiddenTopics,
            OffTopicReply: entry.OffTopicReply,
            PromptAdditions: entry.PromptAdditions,
            EmergencyNumber: string.IsNullOrWhiteSpace(entry.EmergencyNumber) ? "911" : entry.EmergencyNumber,
            Run24x7: entry.Run24x7,
            RecordingConsentText: entry.RecordingConsentText);

        return new TenantConfig(
            context, entry.Faq.ToArray(), entry.PhoneNumbers,
            entry.Calendar is null
                ? new CalendarConfig(CalendarProviderKind.None, null)
                : new CalendarConfig(Enum.Parse<CalendarProviderKind>(entry.Calendar.Provider, ignoreCase: true), entry.Calendar.CalendarId),
            entry.TransferNumber,
            string.IsNullOrWhiteSpace(entry.VoiceName) ? null : entry.VoiceName.Trim());
    }
}