using Google.Apis.Json;
using Google.Apis.Util.Store;
using Receptionist.Ai.Booking;

namespace Receptionist.Infrastructure;

// Bridges Google's OAuth token cache onto OUR per-tenant encrypted ICalendarTokenStore.
// FileDataStore wrote each TokenResponse as a JSON file; this writes the SAME JSON into an
// encrypted SQL cell, scoped to ONE tenant. Google can't tell the difference — IDataStore
// is the abstraction it actually depends on.
public sealed class SqlGoogleDataStore : IDataStore
{
    private readonly ICalendarTokenStore _store;
    private readonly string _tenantId;

    public SqlGoogleDataStore(ICalendarTokenStore store, string tenantId)
    {
        _store = store;
        _tenantId = tenantId;
    }

    // Google's flow only stores one type (TokenResponse), but FileDataStore folds the type
    // into its on-disk key so two types never collide. We mirror that so our DataKey is a
    // faithful stand-in for "the SDK's own cache key".
    private static string StoredKey<T>(string key) => $"{key}:{typeof(T).FullName}";

    public async Task StoreAsync<T>(string key, T value)
    {
        // The exact blob FileDataStore would have written — we just relocate + encrypt it.
        var json = NewtonsoftJsonSerializer.Instance.Serialize(value);
        await _store.SetAsync(_tenantId, CalendarProviderKind.Google, StoredKey<T>(key), json, CancellationToken.None);
    }

    public async Task<T> GetAsync<T>(string key)
    {
        var json = await _store.GetAsync(_tenantId, CalendarProviderKind.Google, StoredKey<T>(key), CancellationToken.None);
        if (json is null)
            return default!;   // cache MISS -> Google runs the interactive flow
        return NewtonsoftJsonSerializer.Instance.Deserialize<T>(json);
    }

    public async Task DeleteAsync<T>(string key)
    {
        await _store.DeleteAsync(_tenantId, CalendarProviderKind.Google, StoredKey<T>(key), CancellationToken.None);
    }

    public async Task ClearAsync()
    {
        await _store.ClearAsync(_tenantId, CalendarProviderKind.Google, CancellationToken.None);
    }
}