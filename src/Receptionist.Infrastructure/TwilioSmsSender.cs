using System.Net.Http.Headers;
using System.Text;
using Receptionist.Ai.Notifications;

namespace Receptionist.Infrastructure;

public sealed class TwilioSmsSender : ISmsSender
{
    private readonly HttpClient _http;
    private readonly string _accountSid;
    private readonly string _authToken;
    private readonly string _defaultFromNumber;
    private readonly Action<string>? _trace;

    public TwilioSmsSender(
        HttpClient http,
        string accountSid,
        string authToken,
        string defaultFromNumber,
        Action<string>? trace = null)
    {
        _http = http;
        _accountSid = accountSid;
        _authToken = authToken;
        _defaultFromNumber = defaultFromNumber;
        _trace = trace;
    }

    public async Task<bool> SendAsync(SmsMessage message, CancellationToken ct)
    {
        var from = string.IsNullOrWhiteSpace(message.FromPhoneOverride)
            ? _defaultFromNumber
            : message.FromPhoneOverride;

        if (string.IsNullOrWhiteSpace(_accountSid) ||
            string.IsNullOrWhiteSpace(_authToken) ||
            string.IsNullOrWhiteSpace(from) ||
            string.IsNullOrWhiteSpace(message.ToPhone))
        {
            return false;
        }

        try
        {
            var url = $"https://api.twilio.com/2010-04-01/Accounts/{_accountSid}/Messages.json";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);

            var creds = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_accountSid}:{_authToken}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", creds);
            req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = message.ToPhone.Trim(),
                ["From"] = from.Trim(),
                ["Body"] = message.Body
            });

            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                _trace?.Invoke($"[TwilioSmsSender] Twilio returned {(int)resp.StatusCode} for {message.ToPhone}");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            _trace?.Invoke($"[TwilioSmsSender] Failed to send SMS to {message.ToPhone}: {ex.Message}");
            return false;
        }
    }
}
