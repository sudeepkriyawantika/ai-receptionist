using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Ai;
using Receptionist.Portal.Auth;
using Receptionist.Portal.Forms;

namespace Receptionist.Portal.Pages;

[Authorize(Policy = PortalPolicies.TenantOwnerOrAdmin)]
public class ConfigModel : PageModel
{
    private readonly ITenantConfigStore _configStore;
    public ConfigModel(ITenantConfigStore configStore) => _configStore = configStore;

    public TenantEntry Entry { get; private set; } = new();   // read-only cards + title
    public bool Saved { get; private set; }

    [BindProperty] public ConfigForm Form { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(string tenantId, bool saved, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        Entry = entry;
        Saved = saved;
        Form = ConfigFormMapper.ToForm(entry);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string tenantId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        Entry = entry;   

        if (!TimeOnly.TryParse(Form.Open, out _))
            ModelState.AddModelError("Form.Open", "Not a valid time (HH:mm).");
        if (!TimeOnly.TryParse(Form.Close, out _))
            ModelState.AddModelError("Form.Close", "Not a valid time (HH:mm).");

        try { TimeZoneInfo.FindSystemTimeZoneById(Form.TimeZoneId); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            ModelState.AddModelError("Form.TimeZoneId", "Unknown time zone id.");
        }

        foreach (var d in Form.OpenDays)
            if (!Enum.TryParse<DayOfWeek>(d, ignoreCase: true, out _))
                ModelState.AddModelError("Form.OpenDays", $"'{d}' is not a day of the week.");


        for (int i = 0; i < Form.Services.Count; i++)
        {
            var row = Form.Services[i];
            if (string.IsNullOrWhiteSpace(row.Name)) continue;

            if (int.TryParse(row.DurationMinutes, out var mins) && mins > 0)
            { 
            }
            else
            {
                ModelState.AddModelError($"Form.Services[{i}].DurationMinutes",
            "Duration must be a positive whole number of minutes.");
            }
        }

        if (!ModelState.IsValid)
            return Page();   

        ConfigFormMapper.ApplyTo(Form, entry);
        await _configStore.UpsertAsync(entry, ct);

        return RedirectToPage(new { tenantId, saved = true });
    }

    public async Task<IActionResult> OnPostAddServiceAsync(string tenantId, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        Entry = entry;

        Form.Services.Add(new ServiceForm());
        ModelState.Clear();        // ← the key line; see note below
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveServiceAsync(string tenantId, int index, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();
        Entry = entry;

        if (index >= 0 && index < Form.Services.Count)
            Form.Services.RemoveAt(index);
        ModelState.Clear();
        return Page();
    }
}