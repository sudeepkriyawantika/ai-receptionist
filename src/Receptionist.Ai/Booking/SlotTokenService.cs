using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Receptionist.Ai.Booking;

// The slot facts we want to carry inside a token. Everything here is data the model
// is allowed to see; the SIGNATURE is what it can't forge.
public sealed record SlotTokenPayload(
    string ServiceId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc);

// Issues and verifies opaque, signed slot tokens (capability tokens).
// Token format:  base64(payloadJson) + "." + base64(hmac(payloadJson))
public sealed class SlotTokenService
{
    private readonly byte[] _key;

    public SlotTokenService(string secret)
    {
        // The HMAC key. In production this comes from Key Vault, not a string literal.
        _key = Encoding.UTF8.GetBytes(secret);
    }

    // Turn a payload into an opaque signed token string.
    public string Issue(SlotTokenPayload payload)
    {
        // Serialize `payload` to JSON, then to UTF-8 bytes.
        byte[] payloadBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
        // Compute the signature
        byte[] sig = HMACSHA256.HashData(_key, payloadBytes);
        // Return
        return Convert.ToBase64String(payloadBytes) + "." + Convert.ToBase64String(sig);
    }

    // Verify a token and, if valid, recover its payload. Returns false on anything suspicious.
    public bool TryRead(string token, out SlotTokenPayload payload)
    {
        payload = null!;

        // Split `token` on '.'. If you don't get exactly 2 parts, return false.
        var tokenParts = token.Split('.');
        if (tokenParts.Length != 2)
        {
            return false;
        }

        // Base64-decode part[0] (payload bytes) and part[1] (the provided signature).
        // Wrap decoding in try/catch — a malformed token must return false, not throw.
        byte[] payloadBytes;
        byte[] providedSig;
        try
        {
            payloadBytes = Convert.FromBase64String(tokenParts[0]);
            providedSig = Convert.FromBase64String(tokenParts[1]);
        }
        catch
        {
            return false;
        }

        // Recompute the HMAC over the payload bytes with _key.
        byte[] recomputedSig = HMACSHA256.HashData(_key, payloadBytes);
        // Compare recomputed vs provided signature with
        // If they differ, return false (tampered or forged).

        var isvalid = CryptographicOperations.FixedTimeEquals(recomputedSig, providedSig);
        if (!isvalid)
        {
            return false;
        }

        // Only now deserialize the payload JSON, assign `payload`, return true.
        var payloadJson = Encoding.UTF8.GetString(payloadBytes);
        payload = JsonSerializer.Deserialize<SlotTokenPayload>(payloadJson);
        return true;
    }
}