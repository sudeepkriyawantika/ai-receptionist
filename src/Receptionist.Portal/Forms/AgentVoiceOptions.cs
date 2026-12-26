using Microsoft.AspNetCore.Mvc.Rendering;

namespace Receptionist.Portal.Forms;

public static class AgentVoiceOptions
{
    public const string DefaultFemale = "en-US-LunaNeural";
    public const string DefaultMale = "en-US-GuyNeural";

    public static readonly IReadOnlyList<(string Id, string Label)> Supported =
    [
        (DefaultFemale, "Female (Luna)"),
        (DefaultMale, "Male (Guy)")
    ];

    public static IReadOnlyList<SelectListItem> ForSelect(string? currentVoice = null)
    {
        var items = Supported
            .Select(v => new SelectListItem(v.Label, v.Id))
            .ToList();

        if (!string.IsNullOrWhiteSpace(currentVoice) &&
            !Supported.Any(v => string.Equals(v.Id, currentVoice, StringComparison.OrdinalIgnoreCase)))
        {
            items.Insert(0, new SelectListItem($"{currentVoice} (custom)", currentVoice));
        }

        return items;
    }
}
