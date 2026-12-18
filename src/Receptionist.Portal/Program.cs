using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Receptionist.Ai;
using Receptionist.Ai.Booking;
using Receptionist.Ai.CallLog;
using Receptionist.Infrastructure;
using Receptionist.Portal.OAuth;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// ── Shared STORAGE, not a shared process — same db the voice host writes ──
var dbOptions = new DbContextOptionsBuilder<BookingDbContext>()
    .UseSqlite(ReceptionistPaths.ConnectionString)
    .Options;

await using (var db = new BookingDbContext(dbOptions)) await db.Database.MigrateAsync();

builder.Services.AddRazorPages();

// SHIFT #1 — DI instead of closures. The minimal-API version captured `store`/`callLogStore`
// as locals. Razor Pages builds each PageModel PER REQUEST from the container, so instead we
// REGISTER the stores and the PageModel asks for them in its constructor.
builder.Services.AddSingleton<ICallLogStore>(_ => new SqlCallLogStore(dbOptions));
builder.Services.AddSingleton<ITenantConfigStore>(_ => new SqlTenantConfigStore(dbOptions));

builder.Services.AddSingleton<Receptionist.Portal.OAuth.OAuthStateStore>();

var keyRing = new DirectoryInfo(ReceptionistPaths.DataProtectionKeyDir);
var protector = DataProtectionProvider.Create(keyRing).CreateProtector("Receptionist.CalendarTokens");

builder.Services.AddSingleton<ICalendarTokenStore>(_ => new SqlCalendarTokenStore(dbOptions, protector));

// TenantStore needs an async load → build it here, register the instance.
// (Boot snapshot, like the voice host. Switch to a live read when step E edits config.)
var store = new TenantStore(
    await new SqlTenantConfigStore(dbOptions).LoadAllAsync(CancellationToken.None));
builder.Services.AddSingleton(store);

var app = builder.Build();

var operatorPassword = app.Configuration["Portal:OperatorPassword"]
    ?? throw new InvalidOperationException(
        "Portal:OperatorPassword not set. Run: dotnet user-secrets set \"Portal:OperatorPassword\" \"<pw>\"");

app.UseHttpsRedirection();   // Basic is HTTPS-only — base64 is NOT encryption

app.UseStaticFiles();

app.Use(async (context, next) =>
{
    // Health probe stays open — a monitor shouldn't need the operator password.
    if (context.Request.Path == "/health")
    {
        await next(context);
        return;
    }

    // THE missing piece — the 401 + header that makes the browser show its login box.
    void Challenge()
    {
        context.Response.StatusCode = 401;
        context.Response.Headers.WWWAuthenticate = "Basic realm=\"Receptionist Portal\"";
    }

    string? auth = context.Request.Headers.Authorization;
    if (auth is null || !auth.StartsWith("Basic ", StringComparison.Ordinal))
    {
        Challenge();                 // no/invalid header -> ask for credentials
        return;
    }

    string supplied;
    try
    {
        var raw = Encoding.UTF8.GetString(Convert.FromBase64String(auth["Basic ".Length..]));
        supplied = raw[(raw.IndexOf(':') + 1)..];   // ignore username; password after first ':'
    }
    catch (FormatException)
    {
        Challenge();                 // malformed base64 -> challenge, never 500 or fall through
        return;
    }

    bool ok = CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(operatorPassword));
    if (ok)
    {
        await next(context);         // the ONE success path
        return;
    }

    Challenge();                     // wrong password -> re-challenge
});


app.MapRazorPages();                      // routes to Pages/*.cshtml via their @page directive

var googleSecretPath = Path.Combine(AppContext.BaseDirectory, "google_client_secret.json");

app.MapGet("/portal/{tenantId}/calendar/google/connect",
    async (string tenantId, HttpContext ctx, ICalendarTokenStore tokens, OAuthStateStore states, CancellationToken ct) =>
    {
        var redirectUri = $"{ctx.Request.Scheme}://{ctx.Request.Host}/oauth/google/callback";
        var state = states.Issue(tenantId);
        var ds = new SqlGoogleDataStore(tokens, tenantId);
        var url = await GoogleCalendarAuth.BuildAuthorizationUrlAsync(googleSecretPath, ds, redirectUri, state, ct);
        return Results.Redirect(url);
    });

app.MapGet("/oauth/google/callback",
    async (string? code, string? state, string? error, HttpContext ctx,
           ICalendarTokenStore tokens, ITenantConfigStore configs, OAuthStateStore states, CancellationToken ct) =>
    {
        if (error is not null || code is null || state is null)
            return Results.Redirect("/?calendar=failed");                 // tenant unknown on a bad state
        if (!states.TryConsume(state, out var tenantId, out _))
            return Results.BadRequest("Invalid or expired OAuth state.");  // CSRF guard

        var redirectUri = $"{ctx.Request.Scheme}://{ctx.Request.Host}/oauth/google/callback";   // MUST match step 1
        var ds = new SqlGoogleDataStore(tokens, tenantId);
        await GoogleCalendarAuth.ExchangeCodeAsync(googleSecretPath, ds, tenantId, code, redirectUri, ct);

        var e = await configs.GetEntryAsync(tenantId, ct);
        if (e is null) return Results.NotFound();
        e.Calendar = new CalendarEntry { Provider = "google", CalendarId = "primary" };
        await configs.UpsertAsync(e, ct);

        return Results.Redirect($"/portal/{tenantId}/config?calendar=connected");
    });

app.MapGet("/portal/{tenantId}/calendar/graph/connect",
    async (string tenantId, HttpContext ctx, ICalendarTokenStore tokens, OAuthStateStore states, IConfiguration cfg, CancellationToken ct) =>
    {
        var redirectUri = $"{ctx.Request.Scheme}://{ctx.Request.Host}/oauth/graph/callback";
        var g = cfg.GetSection("Graph");
        var state = states.Issue(tenantId);
        var url = await GraphCalendarAuth.BuildAuthorizationUrlAsync(
            g["ClientId"]!, g["TenantId"]!, g["ClientSecret"]!, tokens, tenantId, redirectUri, state, ct);
        return Results.Redirect(url);
    });

app.MapGet("/oauth/graph/callback",
    async (string? code, string? state, string? error, HttpContext ctx,
           ICalendarTokenStore tokens, ITenantConfigStore configs, OAuthStateStore states, IConfiguration cfg, CancellationToken ct) =>
    {
        if (error is not null || code is null || state is null)
            return Results.Redirect("/?calendar=failed");
        if (!states.TryConsume(state, out var tenantId, out _))
            return Results.BadRequest("Invalid or expired OAuth state.");

        var redirectUri = $"{ctx.Request.Scheme}://{ctx.Request.Host}/oauth/graph/callback";
        var g = cfg.GetSection("Graph");
        var mailbox = await GraphCalendarAuth.ExchangeCodeAsync(
            g["ClientId"]!, g["TenantId"]!, g["ClientSecret"]!, tokens, tenantId, redirectUri, code, ct);

        var e = await configs.GetEntryAsync(tenantId, ct);
        if (e is null) return Results.NotFound();
        e.Calendar = new CalendarEntry { Provider = "graph", CalendarId = mailbox ?? "primary" };
        await configs.UpsertAsync(e, ct);

        return Results.Redirect($"/portal/{tenantId}/config?calendar=connected");
    });

app.MapGet("/health", () => "ok");

app.Run();