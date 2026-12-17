namespace Receptionist.Ai;

// The persisted shape of tenant config — the DTO boundary. Produced from a JSON file today
// and from a SQL blob next; mapped to the domain TenantConfig by TenantConfigMapper.
public sealed class TenantFile { public List<TenantEntry> Tenants { get; set; } = []; }

public sealed class TenantEntry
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

public sealed class ServiceEntry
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

public sealed class CalendarEntry
{
    public string Provider { get; set; } = "none";
    public string? CalendarId { get; set; }
}