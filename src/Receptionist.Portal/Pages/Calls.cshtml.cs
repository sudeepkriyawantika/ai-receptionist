using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Receptionist.Ai;
using Receptionist.Ai.CallLog;
using Receptionist.Portal.Auth;

namespace Receptionist.Portal.Pages;

[Authorize(Policy = PortalPolicies.TenantViewer)]
public class CallsModel : PageModel
{
    private readonly ICallLogStore _callLog;
    private readonly ITenantConfigStore _configStore;

    public CallsModel(ICallLogStore callLog, ITenantConfigStore configStore)
    {
        _callLog = callLog;
        _configStore = configStore;
    }

    public string BusinessName { get; private set; } = "";
    public string TimeZoneId { get; private set; } = "UTC";
    public string? OutcomeFilter { get; private set; }
    public string? SearchQuery { get; private set; }
    public IReadOnlyList<CallLogEntry> Entries { get; private set; } = Array.Empty<CallLogEntry>();

    public async Task<IActionResult> OnGetAsync(string tenantId, string? outcome, string? q, CancellationToken ct)
    {
        var entry = await _configStore.GetEntryAsync(tenantId, ct);
        if (entry is null) return NotFound();

        BusinessName = entry.BusinessName;
        TimeZoneId = string.IsNullOrWhiteSpace(entry.TimeZoneId) ? "UTC" : entry.TimeZoneId;
        OutcomeFilter = outcome;
        SearchQuery = q;

        var items = await _callLog.ListByTenantAsync(entry.TenantId, limit: 200, ct);
        if (!string.IsNullOrWhiteSpace(outcome))
            items = items.Where(e => string.Equals(e.Outcome.ToString(), outcome, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            items = items.Where(e =>
                (e.CallerPhone?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.ReferenceId?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (e.ConfirmationId?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }

        Entries = items;
        return Page();
    }
}