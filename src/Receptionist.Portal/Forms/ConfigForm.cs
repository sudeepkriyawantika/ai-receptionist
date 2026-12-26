using System.ComponentModel.DataAnnotations;

namespace Receptionist.Portal.Forms;

public sealed class ConfigForm
{
    [Required] public string BusinessName { get; set; } = "";
    [Required] public string AgentName { get; set; } = "";
    public string VoiceName { get; set; } = AgentVoiceOptions.DefaultFemale;
    public string Location { get; set; } = "";
    [Required] public string TimeZoneId { get; set; } = "";
    public string ToneInstructions { get; set; } = "";
    public string ServiceArea { get; set; } = "";
    public string OffTopicReply { get; set; } = "";
    public string PromptAdditions { get; set; } = "";
    public string ForbiddenTopics { get; set; } = "";
    public string? TransferNumber { get; set; }
    public string Open { get; set; } = "";
    public string Close { get; set; } = "";
    public List<string> OpenDays { get; set; } = new();
    public string PhoneNumbersText { get; set; } = "";   // newline-separated in the <textarea>
    public string FaqText { get; set; } = "";               // newline-separated, one entry per line
    public List<ServiceForm> Services { get; set; } = new();

    // Health Agency & 24/7 settings
    public bool Run24x7 { get; set; }
    public bool FlowStandardBooking { get; set; } = true;
    public bool FlowProviderReferral { get; set; }
    public bool FlowPatientMessage { get; set; }
    public bool FlowJobApplication { get; set; }
    public bool FlowTrainingBooking { get; set; }
    public string? RecordingConsentText { get; set; }

    // Notification settings
    public string? OwnerEmail { get; set; }
    public string? UrgentAlertEmail { get; set; }
    public string? OwnerSmsNumber { get; set; }
    public string? TwilioFromNumber { get; set; }
    public string? ResumeSubmissionEmail { get; set; }
    public string? ResumeSubmissionUrl { get; set; }
    public string ReferencePrefix { get; set; } = "REF";

    // Training settings
    public int DefaultMaxSeatsPerSession { get; set; } = 20;
    public bool AllowWaitlist { get; set; } = true;
    public bool AllowSelfReschedule { get; set; } = true;

    // Jurisdiction, emergency & escalation settings
    public string? Jurisdiction { get; set; } = "US";
    public string EmergencyNumber { get; set; } = "911";
    public string? OnCallNurseNumber { get; set; }
    public string? AfterHoursEscalationNote { get; set; }

    // Department transfer numbers
    public string? DeptIntake { get; set; }
    public string? DeptScheduling { get; set; }
    public string? DeptHr { get; set; }
    public string? DeptBilling { get; set; }
    public string? DeptClinical { get; set; }
    public string? DeptManagement { get; set; }
}