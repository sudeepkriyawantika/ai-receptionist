namespace Receptionist.Ai.Booking;

// Per-tenant OAuth token storage (refresh tokens / serialized SDK caches), keyed by
// (tenantId, provider, key). The key is the SDK's OWN cache key (Google uses several;
// MSAL uses one fixed key). CONTRACT IS PLAINTEXT — the SQL adapter encrypts at rest, so
// the auth code above never deals with ciphertext.
public interface ICalendarTokenStore
{
    Task<string?> GetAsync(string tenantId, CalendarProviderKind provider, string key, CancellationToken ct);
    Task SetAsync(string tenantId, CalendarProviderKind provider, string key, string value, CancellationToken ct);
    Task DeleteAsync(string tenantId, CalendarProviderKind provider, string key, CancellationToken ct);
    Task ClearAsync(string tenantId, CalendarProviderKind provider, CancellationToken ct);
}