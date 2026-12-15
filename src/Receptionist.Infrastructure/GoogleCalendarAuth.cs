using Google.Apis.Auth.OAuth2;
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
    public static CalendarService CreateService(UserCredential credential) => new CalendarService(new BaseClientService.Initializer
    {
        HttpClientInitializer = credential,
        ApplicationName = "Receptionist",
    });
}