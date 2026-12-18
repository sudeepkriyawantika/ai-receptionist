using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Receptionist.Abstractions;
using Receptionist.Ai;
using Receptionist.Ai.Booking;
using Receptionist.Ai.CallControl;
using Receptionist.Ai.CallLog;
using Receptionist.Ai.Voice;
using Receptionist.Infrastructure;
using Receptionist.Telephony;

var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();
app.UseWebSockets();
//Receptionist.Ai.Voice.VoiceTrace.Enabled = true;

// ── Configuration ────────────────────────────────────────────────────────────
IConfiguration configuration = new ConfigurationBuilder().AddUserSecrets<Program>().Build();
AzureOpenAiOptions cfg = configuration.GetSection("AzureOpenAI").Get<AzureOpenAiOptions>()
    ?? throw new InvalidOperationException("Missing AzureOpenAI configuration in user secrets.");

TwilioOptions twilioCfg = configuration.GetSection("Twilio").Get<TwilioOptions>()
    ?? throw new InvalidOperationException("Missing Twilio configuration in user secrets.");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };   // graceful Ctrl+C

var dbOptions = new DbContextOptionsBuilder<BookingDbContext>()
    .UseSqlite(ReceptionistPaths.ConnectionString)   // BaseDirectory, same lesson as tenants.json
    .Options;

// ── Build one isolated agent per tenant, all through the one factory ──────────
await using (var db = new BookingDbContext(dbOptions))
    await db.Database.MigrateAsync(cts.Token);

var store = new TenantStore(
    await new SqlTenantConfigStore(dbOptions).LoadAllAsync(cts.Token));

// Pilot safety: an unseeded shared db means every call is unroutable — fail loud at boot.
if (!store.All.Any())
    throw new InvalidOperationException(
        "No tenants in SQL. Seed first: run the Playground with --seed-tenants.");

//await using (var db = new BookingDbContext(dbOptions))
//    await db.Database.MigrateAsync(cts.Token);

IPromptBuilder promptBuilder = new PromptBuilder(TimeProvider.System);
var embeddingClient = new AzureOpenAiEmbeddingClient(Options.Create(cfg));
var embeddingCache = new SqlEmbeddingCache(dbOptions);
var callLogStore = new SqlCallLogStore(dbOptions);

// ── Per-tenant calendar token store (SAME key-ring + SAME purpose string as onboarding) ──
var keyRing = new DirectoryInfo(ReceptionistPaths.DataProtectionKeyDir);
var protector = DataProtectionProvider.Create(keyRing).CreateProtector("Receptionist.CalendarTokens");
var tokenStore = new SqlCalendarTokenStore(dbOptions, protector);
var graphCfg = configuration.GetSection("Graph");

// Build each tenant's REAL provider from its config + SQL token. Onboarding already happened;
// we only READ silently here. Not-onboarded / Provider=None degrades to Fake — startup NEVER
// blocks on a browser. (Lifted from Playground's proven composition.)
async Task<ICalendarProvider> BuildProviderAsync(TenantConfig tc)
{
    var tenantId = tc.Tenant.TenantId;
    var calId = tc.Calendar.CalendarId ?? "primary";
    switch (tc.Calendar.Provider)
    {
        case CalendarProviderKind.Google:
            var ds = new SqlGoogleDataStore(tokenStore, tenantId);
            var secretPath = Path.Combine(AppContext.BaseDirectory, "google_client_secret.json");
            var svc = await GoogleCalendarAuth.TryCreateServiceFromStoreAsync(secretPath, ds, tenantId, cts.Token);
            if (svc is null)
            {
                Console.WriteLine($"[calendar] {tenantId}: Google — NO token in SQL -> Fake (connect in portal)");
                return new FakeCalendarProvider();
            }
            Console.WriteLine($"[calendar] {tenantId}: Google -> REAL ({calId})");
            return new GoogleCalendarProvider(svc, calId);

        case CalendarProviderKind.Graph:
            var client = GraphCalendarAuth.CreateClientFromStore(
                             graphCfg["ClientId"]!, graphCfg["TenantId"]!, graphCfg["ClientSecret"]!, tokenStore, tenantId);
            Console.WriteLine($"[calendar] {tenantId}: Graph -> REAL ({calId}) — lazy, token checked on first call");
            return new GraphCalendarProvider(client, calId);

        default:
            Console.WriteLine($"[calendar] {tenantId}: Provider=None -> Fake");
            return new FakeCalendarProvider();
    }
}

var providersByTenant = new Dictionary<string, ICalendarProvider>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
    providersByTenant[tc.Tenant.TenantId] = await BuildProviderAsync(tc);

Func<TenantPromptContext, ICalendarProvider> calendarFactory = tenant => providersByTenant[tenant.TenantId];

var factory = new ReceptionistFactory(
    promptBuilder, embeddingClient, embeddingCache, cfg,
    tenant => new SqlBookingStore(dbOptions, tenant.TenantId),
    calendarFactory,                                    // ADD — was defaulting to null -> Fake
    transferFactory: _ => new AmbientCallTransfer());

var agents = new Dictionary<string, ReceptionistAgent>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
    agents[tc.Tenant.TenantId] = await factory.CreateAsync(tc.Tenant, tc.Faq, cts.Token);

// Twilio POSTs THIS endpoint (form-urlencoded) the instant a call arrives.
// Our RESPONSE BODY is TwiML — the XML script telling Twilio what to do with the call.
app.MapPost("/incoming-call", async (HttpRequest request) =>
{
    
    string greeting = "Hello, you've reached Victory Healthcare. This is Sarah. How can I help?";
    string safe = System.Security.SecurityElement.Escape(greeting);

    string host = request.Headers["X-Forwarded-Host"].FirstOrDefault() ?? request.Host.Value;
    //string twiml = $"""<?xml version="1.0" encoding="UTF-8"?><Response><Connect><Stream url="wss://{host}/media"/></Connect></Response>""";
    string twiml = $"""<?xml version="1.0" encoding="UTF-8"?><Response><Connect><Stream url="wss://{host}/media" statusCallback="https://{host}/stream-status" statusCallbackMethod="POST"/></Connect></Response>""";

    //string twiml = $"""
    //<?xml version="1.0" encoding="UTF-8"?>
    //<Response>
    //  <Say voice="Polly.Joanna">{safe}</Say>
    //</Response>
    //""";  // TODO 5

    // Hand it back as XML so Twilio parses it as TwiML.
    return Results.Text(twiml, "application/xml");
});

app.MapPost("/stream-status", async (HttpRequest request) =>
{
    var form = await request.ReadFormAsync();
    Console.WriteLine("[stream-status] " + string.Join(" | ", form.Select(kv => $"{kv.Key}={kv.Value}")));
    return Results.Ok();
});

app.Map("/media", async (HttpContext context) =>
{
    if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
    using var ws = await context.WebSockets.AcceptWebSocketAsync();
    Console.WriteLine("[media] socket accepted");

    // ONE object = the caller's mic AND speaker (IAudioInput + IAudioOutput).
    await using var media = new TwilioMediaStream(ws);

    await media.StartedAsync.WaitAsync(TimeSpan.FromSeconds(5));

    var activeConfig = store.ResolveByPhone("+19735550100");
    var agent = agents[activeConfig.Tenant.TenantId];
    var tenant = activeConfig.Tenant;

    AzureSpeechOptions speechCfg = configuration.GetSection("AzureSpeech").Get<AzureSpeechOptions>()
        ?? throw new InvalidOperationException("Missing AzureSpeech configuration in user secrets.");
    var speechOptions = Options.Create(speechCfg);

    // Per-call transfer target: re-point THIS call (media.CallSid) at the tenant's human line.
    // Must be set BEFORE awaiting the loop so the AsyncLocal flows into the transfer tool.
    // TODO 1: guard both inputs — a tenant with no TransferNumber, or a (shouldn't-happen) null
    //   CallSid, means "can't transfer" -> leave the slot null so the proxy falls back to NoOp.
    var startedUtc = DateTimeOffset.UtcNow;
    AmbientToolRecorder.Current.Value = new CallRecord();
    AmbientCallTransfer.Current.Value =
        !string.IsNullOrWhiteSpace(activeConfig.TransferNumber) && media.CallSid is not null
            ? new TwilioCallTransfer(twilioCfg.AccountSid, twilioCfg.AuthToken,
                                     activeConfig.TransferNumber!, media.CallSid)
            : null;

    //IVoiceActivityDetector vad = new EnergyVoiceActivityDetector(thresholdRms: 500);
    IVoiceActivityDetector vad = new WebRtcVoiceActivityDetector(aggressiveness: 3);
    var turnTaker = new TurnTaker(startFrames: 6, endSilenceFrames: 35);
    await using var stt = new AzureSpeechToText(speechOptions, media, vad, turnTaker);
    using var tts = new AzureSpeechTextToSpeech(speechOptions, media);
    var loop = new VoiceLoop(stt, tts);

    string greeting = $"Hello, you've reached {tenant.BusinessName}. This is {tenant.AgentName}. How can I help?";
    try
    {
        await loop.RunAsync(agent, greeting, context.RequestAborted);
    }
    finally
    {
        var rec = AmbientToolRecorder.Current.Value;

        // The join: no caller turns at all -> Abandoned; otherwise the tools decide.
        var outcome = loop.CallerTurns == 0
            ? CallOutcome.Abandoned
            : (rec?.DeriveOutcome() ?? CallOutcome.Handled);

        // Best-effort + must OUTLIVE the call -> CancellationToken.None, NOT context.RequestAborted.
        try
        {
            await callLogStore.AppendAsync(new CallLogEntry(
                CallId: media.CallSid ?? Guid.NewGuid().ToString("N"),  // PK never empty
                TenantId: tenant.TenantId,
                StartedUtc: startedUtc,
                EndedUtc: DateTimeOffset.UtcNow,
                Outcome: outcome,
                ConfirmationId: rec?.ConfirmationId,
                CallerPhone: null),                                    // populated when dialed->tenant routing lands
                CancellationToken.None);
            Console.WriteLine($"[calllog] {outcome} call={media.CallSid}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[calllog] WARN append failed: {ex.Message}");
        }
    }

    Console.WriteLine("[media] call ended");
});

app.MapGet("/health", () => "ok");

app.Run();