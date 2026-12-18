using System.ComponentModel.DataAnnotations;

namespace Receptionist.Portal.Forms;

public sealed class ConfigForm
{
    [Required] public string BusinessName { get; set; } = "";
    [Required] public string AgentName { get; set; } = "";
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
}