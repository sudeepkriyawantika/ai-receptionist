using Azure.Core;
using Azure.Identity;
using Microsoft.Graph;
using Microsoft.Identity.Client;
using Receptionist.Ai.Booking;

namespace Receptionist.Infrastructure;

public static class GraphCalendarAuth
{
    // Delegated scope: ReadWrite covers BOTH getSchedule (free/busy read) and event create.
    private static readonly string[] Scopes = { "Calendars.ReadWrite" };

    public static async Task<GraphServiceClient> AuthorizeAsync(
        string clientId, string tenantId, string authRecordPath, CancellationToken ct)
    {
        // 1: identify the Entra app, use the loopback redirect you registered, and PERSIST the
        //    token cache so refresh tokens survive restarts.
        var options = new InteractiveBrowserCredentialOptions
        {
            ClientId = clientId,
            TenantId = tenantId,                         // "consumers" (personal MSA) or your work-tenant GUID
            RedirectUri = new Uri("http://localhost"),
            TokenCachePersistenceOptions = new TokenCachePersistenceOptions { Name = "ReceptionistGraphCache" },
        };

        // 2: reuse a saved account silently if we have one (no browser prompt).
        if (File.Exists(authRecordPath))
        {
            using var read = new FileStream(authRecordPath, FileMode.Open, FileAccess.Read);
            options.AuthenticationRecord = await AuthenticationRecord.DeserializeAsync(read, ct);
        }

        var credential = new InteractiveBrowserCredential(options);

        // 3: first run only — do the ONE interactive sign-in and save the record for next time.
        if (options.AuthenticationRecord is null)
        {
            var record = await credential.AuthenticateAsync(new TokenRequestContext(Scopes), ct);
            using var write = new FileStream(authRecordPath, FileMode.Create, FileAccess.Write);
            await record.SerializeAsync(write, ct);
        }

        // 4: Graph client over this credential + our scopes.
        return new GraphServiceClient(credential, Scopes);
    }

    private static IPublicClientApplication BuildApp(
        string clientId, string tenantId, ICalendarTokenStore store, string tenantKey)
    {
        var app = PublicClientApplicationBuilder
            .Create(clientId).WithAuthority(AzureCloudInstance.AzurePublic, tenantId)
            .WithRedirectUri("http://localhost")
            .Build();
        new SqlMsalTokenCache(store, tenantKey).Bind(app.UserTokenCache);
        return app;
    }

    // Onboarding: ONE interactive sign-in; the AfterAccess hook persists the refresh token to SQL.
    public static async Task OnboardAsync(
        string clientId, string tenantId, ICalendarTokenStore store, string tenantKey, CancellationToken ct)
    {
        var app = BuildApp(clientId, tenantId, store, tenantKey);
        
        //   offline_access is implicit -> you get a refresh token; the hook writes the cache to SQL.
        await app.AcquireTokenInteractive(Scopes).WithPrompt(Prompt.SelectAccount).ExecuteAsync(ct);

    }

    // Runtime: a Graph client that acquires tokens SILENTLY from the SQL cache — no browser.
    public static GraphServiceClient CreateClientFromStore(
        string clientId, string tenantId, ICalendarTokenStore store, string tenantKey)
    {
        var app = BuildApp(clientId, tenantId, store, tenantKey);
        
        return new GraphServiceClient(new MsalTokenCredential(app), Scopes);
    }
}