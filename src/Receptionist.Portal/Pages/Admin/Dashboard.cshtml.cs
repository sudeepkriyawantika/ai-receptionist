using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Receptionist.Ai;
using Receptionist.Ai.CallLog;
using Receptionist.Portal.Auth;

namespace Receptionist.Portal.Pages.Admin;

[Authorize(Policy = PortalPolicies.PlatformAdminOnly)]
public class DashboardModel : PageModel
{
    private readonly ICallCostReportStore _report;
    private readonly ITenantConfigStore _configStore;
    private readonly CostRates _rates;

    public DashboardModel(ICallCostReportStore report, ITenantConfigStore configStore, IOptions<CostRates> rates)
    {
        _report = report;
        _configStore = configStore;
        _rates = rates.Value;
    }

    public string Range { get; private set; } = "7d";
    public DateTimeOffset FromUtc { get; private set; }
    public DateTimeOffset ToUtc { get; private set; }
    public decimal BillingMarkup => _rates.BillingMarkup <= 0m ? 1m : _rates.BillingMarkup;

    public CostSummary Summary { get; private set; } = CostSummary.Empty;
    public IReadOnlyList<TenantRowVm> Tenants { get; private set; } = Array.Empty<TenantRowVm>();
    public IReadOnlyList<DailyCostRow> Daily { get; private set; } = Array.Empty<DailyCostRow>();
    public IReadOnlyList<CallRowVm> TopCalls { get; private set; } = Array.Empty<CallRowVm>();

    public decimal TotalBilled => Summary.TotalUsd * BillingMarkup;
    public decimal TotalMargin => TotalBilled - Summary.TotalUsd;

    public sealed record TenantRowVm(string TenantId, string Name, TenantCostRow Data);
    public sealed record CallRowVm(string TenantName, CallCostRow Data);

    public async Task OnGetAsync(string? range, DateTime? from, DateTime? to, CancellationToken ct)
    {
        Range = string.IsNullOrWhiteSpace(range) ? "7d" : range;
        var now = DateTimeOffset.UtcNow;
        (FromUtc, ToUtc) = Range switch
        {
            "today" => (new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero), now),
            "30d"   => (now.AddDays(-30), now),
            "custom" when from is not null && to is not null =>
                (new DateTimeOffset(DateTime.SpecifyKind(from.Value.Date, DateTimeKind.Utc), TimeSpan.Zero),
                 new DateTimeOffset(DateTime.SpecifyKind(to.Value.Date.AddDays(1), DateTimeKind.Utc), TimeSpan.Zero)),
            _ => (now.AddDays(-7), now),   // "7d" default
        };

        Summary = await _report.GetSummaryAsync(FromUtc, ToUtc, ct);
        Daily = await _report.GetDailyAsync(FromUtc, ToUtc, ct);

        // tenantId -> business name (one load, then a lookup)
        var all = await _configStore.LoadAllAsync(ct);
        var names = all.ToDictionary(c => c.Tenant.TenantId, c => c.Tenant.BusinessName);

        var byTenant = await _report.GetByTenantAsync(FromUtc, ToUtc, ct);
        Tenants = byTenant
            .OrderByDescending(t => t.TotalUsd)
            .Select(t => new TenantRowVm(t.TenantId, names.GetValueOrDefault(t.TenantId, t.TenantId), t))
            .ToList();

        var top = await _report.GetTopCallsAsync(FromUtc, ToUtc, 10, ct);
        TopCalls = top
            .Select(c => new CallRowVm(names.GetValueOrDefault(c.TenantId, c.TenantId), c))
            .ToList();
    }
}
