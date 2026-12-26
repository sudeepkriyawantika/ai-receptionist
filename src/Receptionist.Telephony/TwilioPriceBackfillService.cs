using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Receptionist.Ai.CallLog;

namespace Receptionist.Telephony;

// Replaces the duration-based telephony ESTIMATE with Twilio's ACTUAL per-call price. Twilio rates
// calls asynchronously (seconds-to-minutes after hangup), so this polls on an interval: a row stays
// "Estimated" until every leg is priced, at which point we overwrite the cost and flip it to "Actual".
public sealed class TwilioPriceBackfillService : BackgroundService
{
    private readonly ITelephonyCostBackfillStore _store;
    private readonly TwilioPriceLookup _twilio;
    private readonly ILogger _log;
    private readonly bool _enabled;
    private readonly TimeSpan _interval;

    private static readonly TimeSpan Grace  = TimeSpan.FromSeconds(120);   // let Twilio rate the call first
    private static readonly TimeSpan Window  = TimeSpan.FromHours(24);      // stop retrying rows older than this

    public TwilioPriceBackfillService(
        ITelephonyCostBackfillStore store, TwilioOptions twilio, CostRates rates,
        ILogger<TwilioPriceBackfillService> log)
    {
        _store = store;
        _twilio = new TwilioPriceLookup(twilio.AccountSid, twilio.AuthToken);
        _log = log;
        _enabled = rates.UseTwilioActualPricing
                   && !string.IsNullOrWhiteSpace(twilio.AccountSid)
                   && !string.IsNullOrWhiteSpace(twilio.AuthToken);
        var seconds = rates.TwilioBackfillIntervalSeconds <= 0 ? 120 : rates.TwilioBackfillIntervalSeconds;
        _interval = TimeSpan.FromSeconds(seconds);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_enabled)
        {
            _log.LogInformation("Twilio actual-price backfill disabled (toggle off or no credentials).");
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);   // let the host finish starting
            using var timer = new PeriodicTimer(_interval);
            while (!ct.IsCancellationRequested)
            {
                try { await SweepAsync(ct); }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { _log.LogWarning(ex, "Twilio price backfill sweep failed."); }

                if (!await timer.WaitForNextTickAsync(ct)) break;
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var pending = await _store.ListEstimatedAsync(now - Window, now - Grace, limit: 50, ct);
        foreach (var callId in pending)
        {
            ct.ThrowIfCancellationRequested();
            var cost = await _twilio.TryGetCallCostAsync(callId, ct);
            if (cost is null) continue;   // not rated yet — a later sweep will catch it
            await _store.MarkActualAsync(callId, cost.Value, ct);
            _log.LogInformation("telephony price backfilled call={CallId} usd={Usd}", callId, cost.Value);
        }
    }
}
