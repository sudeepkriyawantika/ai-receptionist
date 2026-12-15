using Microsoft.Identity.Client;
using Receptionist.Ai.Booking;

namespace Receptionist.Infrastructure;

// The Graph analogue of SqlGoogleDataStore. Azure.Identity's InteractiveBrowserCredential can
// only persist its cache to the OS (TokenCachePersistenceOptions), NOT to our SQL — so the
// per-tenant path drops to MSAL's IPublicClientApplication, whose UserTokenCache exposes
// before/after-access hooks we point at the encrypted ICalendarTokenStore. One blob per tenant.
public sealed class SqlMsalTokenCache
{
    private const string CacheKey = "msal_v3";   // MSAL keeps ONE cache blob; we scope by tenantId
    private readonly ICalendarTokenStore _store;
    private readonly string _tenantId;

    public SqlMsalTokenCache(ICalendarTokenStore store, string tenantId)
    {
        _store = store;
        _tenantId = tenantId;
    }

    // Point an app's user cache at us: load before MSAL reads, save after MSAL writes.
    public void Bind(ITokenCache cache)
    {
        cache.SetBeforeAccessAsync(OnBeforeAccessAsync);
        cache.SetAfterAccessAsync(OnAfterAccessAsync);
    }

    private async Task OnBeforeAccessAsync(TokenCacheNotificationArgs args)
    {
        // TODO 1: GetAsync the stored blob for (_tenantId, Graph, CacheKey).
        //   null -> just return (cold cache; MSAL will fall back to interactive).
        //   else -> it's base64: Convert.FromBase64String(...), then
        //           args.TokenCache.DeserializeMsalV3(bytes).
        var blobKey = await _store.GetAsync(tenantId: _tenantId, CalendarProviderKind.Graph, CacheKey, CancellationToken.None);
        if (blobKey != null)
        {
            var byteResult = Convert.FromBase64String(blobKey);
            args.TokenCache.DeserializeMsalV3(byteResult);
        }
    }

    private async Task OnAfterAccessAsync(TokenCacheNotificationArgs args)
    {
        // TODO 2: if (!args.HasStateChanged) return;   // MSAL didn't change anything -> don't rewrite
        //   var bytes = args.TokenCache.SerializeMsalV3();
        //   SetAsync Convert.ToBase64String(bytes) under (_tenantId, Graph, CacheKey).
        //   We hand plaintext base64; SqlCalendarTokenStore encrypts below the seam.

        if (!args.HasStateChanged)
            return;
        var bytes = args.TokenCache.SerializeMsalV3();
        await _store.SetAsync(_tenantId, CalendarProviderKind.Graph, CacheKey, Convert.ToBase64String(bytes), CancellationToken.None);
    }
}