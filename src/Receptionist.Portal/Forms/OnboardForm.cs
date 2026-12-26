using System.ComponentModel.DataAnnotations;

namespace Receptionist.Portal.Forms;

// The CREATE form — deliberately smaller than ConfigForm. Onboarding's job is to bring a
// tenant safely into existence as a VALID row; the rest is filled on the edit page right after.
public sealed class OnboardForm
{
    [Required] public string BusinessName { get; set; } = "";
    [Required] public string AgentName { get; set; } = "";
    public string VoiceName { get; set; } = AgentVoiceOptions.DefaultFemale;
    [Required] public string TimeZoneId { get; set; } = "";

    // At least one number — so the tenant is reachable, and so there's something to collision-check.
    [Required] public string FirstPhoneNumber { get; set; } = "";

    public string Template { get; set; } = "HealthAgency";   // HealthAgency | General
}