using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Ai;
using Receptionist.Ai.CallLog;

namespace Receptionist.Portal.Pages;

public class CallsModel : PageModel
{
    private readonly ICallLogStore _callLog;
    private readonly TenantStore _tenants;

    // SHIFT #1 in action — the stores arrive by constructor injection, not a captured local.
    public CallsModel(ICallLogStore callLog, TenantStore tenants)
    {
        _callLog = callLog;
        _tenants = tenants;
    }

    // The view reads these off the model after OnGetAsync populates them.
    public string BusinessName { get; private set; } = "";
    public IReadOnlyList<CallLogEntry> Entries { get; private set; } = Array.Empty<CallLogEntry>();

    // `tenantId` is bound automatically from the {tenantId} route segment in the @page directive.
    public async Task<IActionResult> OnGetAsync(string tenantId, CancellationToken ct)
    {
        // TODO 1: resolve the tenant MISS-SAFELY — a bad id must 404, not throw a 500:
        var tc = _tenants.All.FirstOrDefault(t =>
            string.Equals(t.Tenant.TenantId, tenantId, StringComparison.OrdinalIgnoreCase));
        if (tc is null) return NotFound();

        BusinessName = tc.Tenant.BusinessName;

        Entries = await _callLog.ListByTenantAsync(tc.Tenant.TenantId, limit: 100, ct);

        return Page();   // renders Calls.cshtml against this now-populated model
    }
}