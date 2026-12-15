using Azure.Core;
using Microsoft.Identity.Client;

namespace Receptionist.Infrastructure;

// Adapts an MSAL IPublicClientApplication to Azure.Core's TokenCredential — the type
// GraphServiceClient consumes (the exact slot InteractiveBrowserCredential used to fill).
// GetToken acquires SILENTLY from the cached account (our SQL cache); a cold/expired cache
// throws MsalUiRequiredException, which we LET SURFACE — a headless server should fail loud
// and re-onboard, never pop a browser mid-call.
public sealed class MsalTokenCredential : TokenCredential
{
    private readonly IPublicClientApplication _app;

    public MsalTokenCredential(IPublicClientApplication app) => _app = app;

    public override async ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken ct)
    {
        var accounts = await _app.GetAccountsAsync();
        if (accounts == null)
            throw new InvalidOperationException("No cached Graph account");
        var result = await _app.AcquireTokenSilent(requestContext.Scopes, accounts.FirstOrDefault()).ExecuteAsync(ct);
        return new AccessToken(result.AccessToken, result.ExpiresOn);
    }

    // TokenCredential requires both; Graph's provider uses the async path.
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken ct) =>
        GetTokenAsync(requestContext, ct).AsTask().GetAwaiter().GetResult();
}