using Azure.Core;
using Azure.Identity;
using Microsoft.Graph;

namespace Receptionist.Infrastructure;

// Auth is a DIFFERENT concern from the per-call provider, exactly like GoogleCalendarAuth:
// interactive the FIRST time (browser consent), silent afterwards. Google cached the refresh
// token in a FileDataStore; the Microsoft analogue is Azure.Identity's persisted MSAL cache
// (TokenCachePersistenceOptions = the refresh-token store) PLUS a persisted AuthenticationRecord
// that says WHICH account to reuse silently (Google's "user" data-store key).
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
}