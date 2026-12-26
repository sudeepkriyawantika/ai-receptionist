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
    public string? VoiceName { get; set; }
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
    public bool Run24x7 { get; set; }
    public EnabledFlowsEntry EnabledFlows { get; set; } = new();
    public NotificationSettingsEntry? Notifications { get; set; }
    public TrainingSettingsEntry? Training { get; set; }
    public string? RecordingConsentText { get; set; }
    public string? Jurisdiction { get; set; }
    public string EmergencyNumber { get; set; } = "911";
    public string? OnCallNurseNumber { get; set; }
    public string? AfterHoursEscalationNote { get; set; }
    public DepartmentTransferNumbersEntry? DepartmentTransferNumbers { get; set; }
}

public sealed class DepartmentTransferNumbersEntry
{
    public string? Intake { get; set; }
    public string? Scheduling { get; set; }
    public string? Hr { get; set; }
    public string? Billing { get; set; }
    public string? Clinical { get; set; }
    public string? Management { get; set; }
}

public sealed class EnabledFlowsEntry
{
    public bool StandardBooking { get; set; } = true;
    public bool ProviderReferral { get; set; }
    public bool PatientMessage { get; set; }
    public bool JobApplication { get; set; }
    public bool TrainingBooking { get; set; }
}

public sealed class NotificationSettingsEntry
{
    public string? OwnerEmail { get; set; }
    public string? UrgentAlertEmail { get; set; }
    public string? OwnerSmsNumber { get; set; }
    public string? TwilioFromNumber { get; set; }
    public string? ResumeSubmissionEmail { get; set; }
    public string? ResumeSubmissionUrl { get; set; }
    public string ReferencePrefix { get; set; } = "REF";
}

public sealed class TrainingSettingsEntry
{
    public int DefaultMaxSeatsPerSession { get; set; } = 20;
    public bool AllowWaitlist { get; set; } = true;
    public bool AllowSelfReschedule { get; set; } = true;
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