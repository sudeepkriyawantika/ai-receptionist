using Microsoft.AspNetCore.Mvc.Rendering;

namespace Receptionist.Portal.Forms;

public static class TimeZoneOptions
{
    public static readonly IReadOnlyList<(string Id, string Label)> Supported =
    [
        ("Etc/GMT", "GMT (UTC+0)"),
        ("Europe/London", "UK Time (GMT/BST)"),
        ("America/New_York", "Eastern Time (US)"),
        ("America/Chicago", "Central Time (US)"),
        ("America/Denver", "Mountain Time (US)"),
        ("America/Phoenix", "Mountain Time — Arizona, no DST (US)"),
        ("America/Los_Angeles", "Pacific Time (US)"),
        ("America/Anchorage", "Alaska Time (US)"),
        ("Pacific/Honolulu", "Hawaii Time (US)")
    ];

    public static IReadOnlyList<SelectListItem> ForSelect(string? currentId = null)
    {
        var items = Supported
            .Select(tz => new SelectListItem($"{tz.Label} — {tz.Id}", tz.Id))
            .ToList();

        if (!string.IsNullOrWhiteSpace(currentId) &&
            !Supported.Any(tz => string.Equals(tz.Id, currentId, StringComparison.OrdinalIgnoreCase)))
        {
            items.Insert(0, new SelectListItem($"{currentId} (current)", currentId));
        }

        return items;
    }
}
