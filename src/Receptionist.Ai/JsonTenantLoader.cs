using System.Text.Json;
using Receptionist.Abstractions;
using Receptionist.Ai.Booking;

namespace Receptionist.Ai;

// Loads tenant configuration from a JSON file into a TenantStore.
// The DTO types mirror the FILE's shape, not the domain model — we deserialize into them,
// then map to the domain record ourselves (the DTO boundary).
public static class JsonTenantLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true   // System.Text.Json is case-SENSITIVE by default (Module 3 gotcha)
    };

    public static TenantStore Load(string path)
    {
        // Content files are copied to the OUTPUT dir, but `dotnet run`'s working dir is the
        // PROJECT dir — resolve against BaseDirectory so the copied file is found either way.
        var fullPath = Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path);
        var file = JsonSerializer.Deserialize<TenantFile>(File.ReadAllText(fullPath), Options)
            ?? throw new InvalidOperationException($"Could not parse tenants from '{fullPath}'.");

        var configs = file.Tenants.Select(entry =>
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
                           .Select(d => Enum.Parse<DayOfWeek>(d, ignoreCase: true))
                           .ToHashSet()),
                ToneInstructions: entry.ToneInstructions,
                ServiceArea: entry.ServiceArea,
                Services: entry.Services.Select(s => new TenantServiceInfo(
                    Id:s.Id,
                    Name: s.Name,
                    Description: s.Description,
                    DurationMinutes: s.DurationMinutes,
                    PriceInfo: s.PriceInfo)).ToList(),
                ForbiddenTopics: entry.ForbiddenTopics,
                OffTopicReply: entry.OffTopicReply,
                PromptAdditions: entry.PromptAdditions
            );
            
            return new TenantConfig(context, entry.Faq.ToArray(), entry.PhoneNumbers,
                entry.Calendar is null ? new CalendarConfig(CalendarProviderKind.None, null)
                : new CalendarConfig(Enum.Parse<CalendarProviderKind>(entry.Calendar.Provider, ignoreCase: true), entry.Calendar.CalendarId), 
                entry.TransferNumber);
        }).ToList();
        return new TenantStore(configs);
    }

    // ── DTOs: the JSON file's shape (plain settable props deserialize cleanly) ──
    private sealed class TenantFile
    {
        public List<TenantEntry> Tenants { get; set; } = [];
    }

    private sealed class TenantEntry
    {
        public string TenantId { get; set; } = "";
        public List<string> PhoneNumbers { get; set; } = [];
        public string BusinessName { get; set; } = "";
        public string AgentName { get; set; } = "";
        public string Location { get; set; } = "";
        public string TimeZoneId { get; set; } = "";
        public string ToneInstructions { get; set; } = "";
        public string ServiceArea { get; set; } = "";
        public List<ServiceEntry> Services { get; set; } = [];
        public string ForbiddenTopics { get; set; } = "";
        public string OffTopicReply { get; set; } = "";
        public string PromptAdditions { get; set; } = "";
        public List<string> Faq { get; set; } = [];
        public BusinessHoursEntry BusinessHours { get; set; } = new();
        public CalendarEntry? Calendar { get; set; }
        public string? TransferNumber { get; set; }
    }

    private sealed class ServiceEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public int DurationMinutes { get; set; }
        public string? PriceInfo { get; set; }
    }

    public sealed class BusinessHoursEntry
    { 
        public string Open { get; set; } = ""; 
        public string Close { get; set; } = ""; 
        public string[] OpenDays { get; set; } = []; 
    }

    private sealed class CalendarEntry
    {
        public string Provider { get; set; } = "none";
        public string? CalendarId { get; set; }
    }
}