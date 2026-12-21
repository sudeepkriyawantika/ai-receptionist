using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Ai;
using Receptionist.Infrastructure;

namespace Receptionist.Portal.Pages;

public class IndexModel : PageModel
{
    private readonly ITenantConfigStore _configStore;
    private readonly IPortalAccessStore _accessStore;

    public IndexModel(ITenantConfigStore configStore, IPortalAccessStore accessStore)
    {
        _configStore = configStore;
        _accessStore = accessStore;
    }

    public IReadOnlyList<TenantConfig> Tenants { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (User.IsInRole(PortalRoles.PlatformAdmin))
        {
            Tenants = await _configStore.LoadAllAsync(ct);
            return Page();
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToPage("/Account/Login");

        var memberships = await _accessStore.GetUserMembershipsAsync(userId, ct);
        if (memberships.Count == 0)
            return RedirectToPage("/Account/AccessDenied");

        return Redirect($"/portal/{memberships[0].TenantId}/overview");
    }
}