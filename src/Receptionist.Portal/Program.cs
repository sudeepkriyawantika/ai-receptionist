using Microsoft.EntityFrameworkCore;
using Receptionist.Ai;
using Receptionist.Ai.CallLog;
using Receptionist.Infrastructure;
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
app.MapGet("/health", () => "ok");

app.Run();