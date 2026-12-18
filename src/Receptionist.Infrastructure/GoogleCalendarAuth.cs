using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Requests;
using Google.Apis.Calendar.v3;
using Google.Apis.Services;
using Google.Apis.Util.Store;

namespace Receptionist.Infrastructure;

// Authorization is a DIFFERENT concern from the per-call provider: interactive the first
// time (browser consent), silent afterwards (FileDataStore caches the refresh token).
public static class GoogleCalendarAuth
{
    public static async Task<UserCredential> AuthorizeAsync(
        string clientSecretPath, string tokenStorePath, CancellationToken ct)
    {
        // TODO 1: load the client secret JSON you downloaded:
        using var stream = new FileStream(clientSecretPath, FileMode.Open, FileAccess.Read);
        var secrets = (await GoogleClientSecrets.FromStreamAsync(stream, ct)).Secrets;

        // TODO 2: authorize for OFFLINE access (so we get a refresh token), full Calendar scope
        //   (FreeBusy read + Events write), persisting to a folder that survives restarts:
        return await GoogleWebAuthorizationBroker.AuthorizeAsync(
            secrets,
            new[] { CalendarService.Scope.Calendar },
            "user",                                   // data-store key: one owner for the single-tenant MVP
            ct,
            new FileDataStore(tokenStorePath, fullPath: true));
    }

    public static async Task<UserCredential> AuthorizeAsync(
    string clientSecretPath, IDataStore dataStore, string user, CancellationToken ct)
    {
        using var stream = new FileStream(clientSecretPath, FileMode.Open, FileAccess.Read);
        var secrets = (await GoogleClientSecrets.FromStreamAsync(stream, ct)).Secrets;

        return await GoogleWebAuthorizationBroker.AuthorizeAsync(
            secrets,
            new[] { CalendarService.Scope.Calendar },
            user,                                     // data-store key == tenantId
            ct,
            dataStore);                               // our SQL bridge, not a FileDataStore
    }

    public static CalendarService CreateService(UserCredential credential) => new CalendarService(new BaseClientService.Initializer
    {
        HttpClientInitializer = credential,
        ApplicationName = "Receptionist",
    });

    public static async Task<CalendarService?> TryCreateServiceFromStoreAsync(
    string clientSecretPath, IDataStore dataStore, string user, CancellationToken ct)
    {
        using var stream = new FileStream(clientSecretPath, FileMode.Open, FileAccess.Read);
        var secrets = (await GoogleClientSecrets.FromStreamAsync(stream, ct)).Secrets;

        // The flow is the broker's engine WITHOUT the browser step: same secrets + scope + data store.
        var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = secrets,
            Scopes = new[] { CalendarService.Scope.Calendar },
            DataStore = dataStore,
        });

        var token = await flow.LoadTokenAsync(user, ct);
        if (token is null) return null;
        return CreateService(new UserCredential(flow, user, token));
    }

    private static GoogleAuthorizationCodeFlow CreateFlow(ClientSecrets secrets, IDataStore dataStore) =>
        new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = secrets,
            Scopes = new[] { CalendarService.Scope.Calendar },
            DataStore = dataStore,
        });

    // WEB onboarding step 1: the consent URL the operator's browser is redirected to.
    public static async Task<string> BuildAuthorizationUrlAsync(
        string clientSecretPath, IDataStore dataStore, string redirectUri, string state, CancellationToken ct)
    {
        using var stream = new FileStream(clientSecretPath, FileMode.Open, FileAccess.Read);
        var secrets = (await GoogleClientSecrets.FromStreamAsync(stream, ct)).Secrets;
        var flow = CreateFlow(secrets, dataStore);

        var req = (GoogleAuthorizationCodeRequestUrl)flow.CreateAuthorizationCodeRequest(redirectUri);
        req.AccessType = "offline";   // issue a refresh token
        req.Prompt = "consent";   // force it to be re-issued (not just on first ever consent)
        req.State = state;       // our CSRF guard, echoed back to the callback
        return req.Build().ToString();
    }

    // WEB onboarding step 2: exchange the code; the flow PERSISTS the token to dataStore under `tenantId`.
    public static async Task ExchangeCodeAsync(
        string clientSecretPath, IDataStore dataStore, string tenantId, string code, string redirectUri, CancellationToken ct)
    {
        using var stream = new FileStream(clientSecretPath, FileMode.Open, FileAccess.Read);
        var secrets = (await GoogleClientSecrets.FromStreamAsync(stream, ct)).Secrets;
        var flow = CreateFlow(secrets, dataStore);

        // Writes the refresh token into SqlGoogleDataStore (keyed by tenantId) as a side effect.
        await flow.ExchangeCodeForTokenAsync(tenantId, code, redirectUri, ct);
    }
}