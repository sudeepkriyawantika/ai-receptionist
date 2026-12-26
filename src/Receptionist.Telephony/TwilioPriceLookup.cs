using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Receptionist.Telephony;

// Fetches a call's ACTUAL price from Twilio's REST API — same raw-HTTP + Basic-auth style as
// TwilioCallTransfer (no SDK dependency). Twilio rates a call asynchronously, so `price` is null
// until it is rated; we return null then and let the backfill sweeper try again later. A
// transferred call has child legs (the <Dial>), each priced separately, so the real cost is the
// parent leg plus every child leg.
public sealed class TwilioPriceLookup
{
    private static readonly HttpClient Http = new();
    private readonly string _accountSid;
    private readonly string _authToken;

    public TwilioPriceLookup(string accountSid, string authToken)
    {
        _accountSid = accountSid;
        _authToken = authToken;
    }

    // Total USD cost (parent + children) once EVERY leg is rated; null if any leg isn't priced yet
    // or a fetch failed (so the caller keeps the estimate and retries on the next sweep).
    public async Task<decimal?> TryGetCallCostAsync(string callSid, CancellationToken ct)
    {
        var parent = await GetAsync(
            $"https://api.twilio.com/2010-04-01/Accounts/{_accountSid}/Calls/{callSid}.json", ct);
        if (parent is null) return null;
        if (!TryReadPrice(parent.Value, out var total)) return null;   // parent not rated yet

        var children = await GetAsync(
            $"https://api.twilio.com/2010-04-01/Accounts/{_accountSid}/Calls.json?ParentCallSid={callSid}&PageSize=100", ct);
        if (children is null) return null;                             // transient fetch failure -> retry

        if (children.Value.TryGetProperty("calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
        {
            foreach (var leg in calls.EnumerateArray())
            {
                if (!TryReadPrice(leg, out var legCost)) return null;  // a leg still pending -> wait
                total += legCost;
            }
        }
        return total;
    }

    private static bool TryReadPrice(JsonElement call, out decimal usd)
    {
        usd = 0m;
        if (!call.TryGetProperty("price", out var priceEl) || priceEl.ValueKind != JsonValueKind.String)
            return false;                                   // null / absent -> not rated yet
        var raw = priceEl.GetString();
        if (string.IsNullOrWhiteSpace(raw)
            || !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var p))
            return false;
        usd = Math.Abs(p);                                  // Twilio reports cost as a negative number
        return true;
    }

    private async Task<JsonElement?> GetAsync(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_accountSid}:{_authToken}"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);

        using var resp = await Http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return doc.RootElement.Clone();   // Clone detaches it from the disposed document
    }
}
