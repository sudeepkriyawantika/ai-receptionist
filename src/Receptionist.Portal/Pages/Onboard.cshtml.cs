using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Ai;
using Receptionist.Portal.Forms;

namespace Receptionist.Portal.Pages;

public class OnboardModel : PageModel
{
    private readonly ITenantConfigStore _configStore;
    public OnboardModel(ITenantConfigStore configStore) => _configStore = configStore;

    [BindProperty] public OnboardForm Form { get; set; } = new();

    public void OnGet() { }   // blank form

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Page();
        
        try { TimeZoneInfo.FindSystemTimeZoneById(Form.TimeZoneId); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            ModelState.AddModelError("Form.TimeZoneId", "Unknown time zone id.");
        }

        var existing = await _configStore.LoadAllAsync(ct);
        var tenantId = TenantIdFactory.Create(
            Form.BusinessName,
            candidate => existing.Any(c =>
                c.Tenant.TenantId.Equals(candidate, StringComparison.OrdinalIgnoreCase)));

        var phone = TenantStore.Normalize(Form.FirstPhoneNumber);
        if (existing.Any(x => x.PhoneNumbers.Any(p => TenantStore.Normalize(p) == phone)))
            ModelState.AddModelError("Form.FirstPhoneNumber", "That number already belongs to a tenant.");

        if (!ModelState.IsValid) return Page();

        var entry = OnboardFormMapper.ToNewEntry(Form, tenantId);
        await _configStore.UpsertAsync(entry, ct);

        return RedirectToPage("Config", new { tenantId = entry.TenantId });
    }
}