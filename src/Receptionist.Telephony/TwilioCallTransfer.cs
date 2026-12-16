using System.Net.Http;
using System.Text;
using Receptionist.Ai.CallControl;

namespace Receptionist.Telephony;

// Twilio adapter for ICallTransfer. The REST-side sibling of TwilioMediaStream: where the media
// stream carries audio over the live WebSocket, THIS reaches Twilio's REST API to re-point the
// SAME live call at a human. One instance PER CALL — it closes over this call's CallSid.
public sealed class TwilioCallTransfer : ICallTransfer
{
    // HttpClient is thread-safe for sends and meant to be reused; one shared instance avoids
    // socket exhaustion. We never mutate DefaultRequestHeaders on it (see TODO 3).
    private static readonly HttpClient Http = new();

    private readonly string _accountSid;
    private readonly string _authToken;
    private readonly string _targetNumber;   // tenant's human line, E.164 (+1973…)
    private readonly string _callSid;        // THIS live call, from the media stream's start event

    public TwilioCallTransfer(string accountSid, string authToken, string targetNumber, string callSid)
    {
        _accountSid = accountSid;
        _authToken = authToken;
        _targetNumber = targetNumber;
        _callSid = callSid;
    }

    public async Task<TransferResult> TransferAsync(CancellationToken ct)
    {
        string twiml = $"<Response><Dial>{_targetNumber}</Dial></Response>";

        string url = $"https://api.twilio.com/2010-04-01/Accounts/{_accountSid}/Calls/{_callSid}.json";

        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_accountSid}:{_authToken}"));
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", basic);

        req.Content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("Twiml", twiml) });

        using var resp = await Http.SendAsync(req, ct);
        if (resp.IsSuccessStatusCode) return new TransferResult(true, null);

        string body = await resp.Content.ReadAsStringAsync(ct);
        Console.Error.WriteLine($"[transfer] twilio REST {(int)resp.StatusCode}: {body}");
        return new TransferResult(false, "twilio_rest_failed");
    }
}