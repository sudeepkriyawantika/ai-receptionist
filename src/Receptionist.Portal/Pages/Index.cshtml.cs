using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Ai;

namespace Receptionist.Portal.Pages;

public class IndexModel : PageModel
{
    private readonly ITenantConfigStore _configStore;
    public IndexModel(ITenantConfigStore configStore) => _configStore = configStore;

    public IReadOnlyList<TenantConfig> Tenants { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Tenants = await _configStore.LoadAllAsync(ct);
    }
}