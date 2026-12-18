using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Receptionist.Portal.OAuth;

public sealed class OAuthStateStore
{
    private sealed record Entry(string TenantId, string? Verifier, DateTimeOffset ExpiresUtc);
    private readonly ConcurrentDictionary<string, Entry> _map = new();

    public string Issue(string tenantId)
    {
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        _map[state] = new Entry(tenantId, Verifier: null, DateTimeOffset.UtcNow.AddMinutes(10));
        return state;
    }

    public void Attach(string state, string verifier)
    {
        if (!_map.TryGetValue(state, out var e))
            throw new InvalidOperationException("Unknown OAuth state.");
        _map[state] = e with { Verifier = verifier };
    }

    public bool TryConsume(string state, out string tenantId, out string? verifier)
    {
        tenantId = "";
        verifier = null;
        if (string.IsNullOrEmpty(state) || !_map.TryRemove(state, out var e))
            return false;                                  // single-use: a replay finds nothing
        if (DateTimeOffset.UtcNow > e.ExpiresUtc)
            return false;                                  // expired
        tenantId = e.TenantId;
        verifier = e.Verifier;
        return true;
    }

    // Base64Url so the value survives a query string untouched (+ / = are reserved there).
    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}