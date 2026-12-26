using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Receptionist.Abstractions;
using Receptionist.Ai;
using Receptionist.Ai.Booking;
using Receptionist.Ai.CallControl;
using Receptionist.Ai.CallLog;
using Receptionist.Ai.Notifications;
using Receptionist.Ai.Voice;
using Receptionist.Infrastructure;
using Receptionist.Telephony;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);

// ── Configuration ────────────────────────────────────────────────────────────
// builder.Configuration already layers appsettings -> environment variables -> user-secrets (Dev only).
// Azure App Service "application settings" arrive as environment variables, so this is what lets prod
// find its secrets. AddUserSecrets alone read a dev-only file that is never published.
IConfiguration configuration = builder.Configuration;
AzureOpenAiOptions cfg = configuration.GetSection("AzureOpenAI").Get<AzureOpenAiOptions>()
    ?? throw new InvalidOperationException("Missing AzureOpenAI configuration in user secrets.");

TwilioOptions twilioCfg = configuration.GetSection("Twilio").Get<TwilioOptions>()
    ?? throw new InvalidOperationException("Missing Twilio configuration in user secrets.");

var appInsightConnString = configuration["ApplicationInsights:ConnectionString"]
    ?? throw new InvalidOperationException("Missing ApplicationInsights:ConnectionString in user secrets.");
builder.Services.AddApplicationInsightsTelemetry(o => o.ConnectionString = appInsightConnString);

// Shared, persisted Data Protection key ring (same DB + same app name as the Portal) so the voice
// host can DECRYPT the calendar OAuth tokens the Portal encrypted. A per-App-Service local key
// folder would be unique → every calendar would silently fall back to Fake.
builder.Services.AddDbContext<BookingDbContext>(o =>
    o.UseSqlServer(ReceptionistDatabase.GetConnectionString(configuration),
        sql => sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)));

builder.Services.AddDataProtection()
    .SetApplicationName("Receptionist")              // MUST equal the Portal's → same key scope
    .PersistKeysToDbContext<BookingDbContext>();

// Background: replace the telephony ESTIMATE with Twilio's ACTUAL per-call price once Twilio rates
// the call. Runs in-process; disables itself when the toggle is off or credentials are absent.
builder.Services.AddHostedService(sp => new TwilioPriceBackfillService(
    new SqlTelephonyCostBackfillStore(ReceptionistDatabase.BuildOptions(configuration)),
    twilioCfg,
    configuration.GetSection("CostRates").Get<CostRates>() ?? new CostRates(),
    sp.GetRequiredService<ILoggerFactory>().CreateLogger<TwilioPriceBackfillService>()));

var app = builder.Build();
app.UseWebSockets();
//Receptionist.Ai.Voice.VoiceTrace.Enabled = true;

var telemetry = app.Services.GetRequiredService<TelemetryClient>();
var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Telephony");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };   // graceful Ctrl+C

var dbOptions = ReceptionistDatabase.BuildOptions(configuration);

// ── Build one isolated agent per tenant, all through the one factory ──────────
// In production, schema migrations run during CI/CD (`dotnet ef database update`).
if (app.Environment.IsDevelopment())
{
    await using var db = new BookingDbContext(dbOptions);
    await db.Database.MigrateAsync(cts.Token);
}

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
var costRates = configuration.GetSection("CostRates").Get<CostRates>() ?? new CostRates();

// ── Per-tenant calendar token store (SAME key-ring + SAME purpose string as onboarding) ──
var protector = app.Services.GetRequiredService<IDataProtectionProvider>()
    .CreateProtector("Receptionist.CalendarTokens");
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
var emailSendersByTenant = new Dictionary<string, IEmailSender>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
{
    providersByTenant[tc.Tenant.TenantId] = await BuildProviderAsync(tc);
    if (tc.Calendar.Provider == CalendarProviderKind.Graph &&
        !string.IsNullOrWhiteSpace(graphCfg["ClientId"]) &&
        !string.IsNullOrWhiteSpace(graphCfg["TenantId"]) &&
        !string.IsNullOrWhiteSpace(graphCfg["ClientSecret"]))
    {
        var mailClient = GraphCalendarAuth.CreateClientFromStore(
            graphCfg["ClientId"]!, graphCfg["TenantId"]!, graphCfg["ClientSecret"]!, tokenStore, tc.Tenant.TenantId);
        emailSendersByTenant[tc.Tenant.TenantId] = new GraphEmailSender(mailClient, Console.WriteLine);
        Console.WriteLine($"[email] {tc.Tenant.TenantId}: GraphEmailSender enabled");
    }
    else
    {
        emailSendersByTenant[tc.Tenant.TenantId] = new NoOpEmailSender();
    }
}

Func<TenantPromptContext, ICalendarProvider> calendarFactory = tenant => providersByTenant[tenant.TenantId];

var configStore = new SqlTenantConfigStore(dbOptions);
var entriesByTenant = new Dictionary<string, TenantEntry>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
{
    var e = await configStore.GetEntryAsync(tc.Tenant.TenantId, cts.Token);
    if (e is not null) entriesByTenant[tc.Tenant.TenantId] = e;
}

using var smsHttp = new HttpClient();
var smsSender = new TwilioSmsSender(smsHttp, twilioCfg.AccountSid, twilioCfg.AuthToken, twilioCfg.FromNumber ?? "", Console.WriteLine);

var factory = new ReceptionistFactory(
    promptBuilder, embeddingClient, embeddingCache, cfg,
    tenant => new SqlBookingStore(dbOptions, tenant.TenantId),
    calendarFactory,
    transferFactory: _ => new AmbientCallTransfer(),
    intakeStoreFactory: tenant => new SqlIntakeStore(dbOptions, tenant.TenantId),
    trainingStoreFactory: tenant => new SqlTrainingStore(dbOptions, tenant.TenantId),
    emailFactory: tenant => emailSendersByTenant.GetValueOrDefault(tenant.TenantId) ?? new NoOpEmailSender(),
    smsFactory: _ => smsSender,
    tenantEntryLookup: id => entriesByTenant.GetValueOrDefault(id));

var agents = new Dictionary<string, ReceptionistAgent>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
    agents[tc.Tenant.TenantId] = await factory.CreateAsync(tc.Tenant, tc.Faq, cts.Token);

// Twilio POSTs THIS endpoint (form-urlencoded) the instant a call arrives.
// Our RESPONSE BODY is TwiML — the XML script telling Twilio what to do with the call.
app.MapPost("/incoming-call", async (HttpRequest request) =>
{
    var form = await request.ReadFormAsync();
    string from = form["From"].ToString();     // caller ID, E.164
    string to = form["To"].ToString();       // the number they dialed → routes to the tenant

    // Route at the webhook so an unknown number is rejected cleanly, before we open a media stream.
    try { store.ResolveByPhone(to); }
    catch (KeyNotFoundException)
    {
        Console.WriteLine($"[incoming-call] no tenant for dialed '{to}' — rejecting");
        string reject = """<?xml version="1.0" encoding="UTF-8"?><Response><Say>Sorry, this number is not in service.</Say><Hangup/></Response>""";
        return Results.Text(reject, "application/xml");
    }

    string host = request.Headers["X-Forwarded-Host"].FirstOrDefault() ?? request.Host.Value;
    string fromAttr = System.Security.SecurityElement.Escape(from);
    string dialedAttr = System.Security.SecurityElement.Escape(to);

    string twiml = $"""<?xml version="1.0" encoding="UTF-8"?><Response><Connect><Stream url="wss://{host}/media" statusCallback="https://{host}/stream-status" statusCallbackMethod="POST"><Parameter name="from" value="{fromAttr}"/><Parameter name="dialed" value="{dialedAttr}"/></Stream></Connect></Response>""";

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

    TenantConfig activeConfig;
    try
    {
        activeConfig = store.ResolveByPhone(media.Dialed ?? "");
    }
    catch (KeyNotFoundException)
    {
        // /incoming-call already validated this; a miss here means config changed mid-call or the
        // stream was opened without the parameter. Can't serve an unknown tenant → close cleanly.
        Console.WriteLine($"[media] no tenant for dialed '{media.Dialed}' — closing");
        return;
    }
    var agent = agents[activeConfig.Tenant.TenantId];
    var tenant = activeConfig.Tenant;

    AzureSpeechOptions speechCfg = configuration.GetSection("AzureSpeech").Get<AzureSpeechOptions>()
        ?? throw new InvalidOperationException("Missing AzureSpeech configuration in user secrets.");
    if (!string.IsNullOrWhiteSpace(activeConfig.VoiceName))
    {
        speechCfg = new AzureSpeechOptions
        {
            Key = speechCfg.Key,
            Region = speechCfg.Region,
            VoiceName = activeConfig.VoiceName
        };
    }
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

    using var op = telemetry.StartOperation<RequestTelemetry>("InboundCall");
    op.Telemetry.Properties["tenant"] = tenant.TenantId;   // lets you filter/split calls by tenant

    string greeting = $"Hello, you've reached {tenant.BusinessName}. This is {tenant.AgentName}. How can I help?";
    try
    {
        await loop.RunAsync(agent, greeting, context.RequestAborted);
    }
    finally
    {
        var rec = AmbientToolRecorder.Current.Value;
        var endedUtc = DateTimeOffset.UtcNow;   // captured once so the call-log and the metric agree

        // The join: no caller turns at all -> Abandoned; otherwise the tools decide.
        var outcome = loop.CallerTurns == 0
            ? CallOutcome.Abandoned
            : (rec?.DeriveOutcome() ?? CallOutcome.Handled);

        // Best-effort + must OUTLIVE the call -> CancellationToken.None, NOT context.RequestAborted.
        try
        {
            var durationSeconds = (int)Math.Round((endedUtc - startedUtc).TotalSeconds);
            var cost = CallCostCalculator.Compute(
                rec?.InputTokens ?? 0, rec?.OutputTokens ?? 0, rec?.TtsCharacters ?? 0,
                (endedUtc - startedUtc).TotalSeconds, costRates);

            await callLogStore.AppendAsync(new CallLogEntry(
                CallId: media.CallSid ?? Guid.NewGuid().ToString("N"),  // PK never empty
                TenantId: tenant.TenantId,
                StartedUtc: startedUtc,
                EndedUtc: endedUtc,
                Outcome: outcome,
                ConfirmationId: rec?.ConfirmationId,
                CallerPhone: string.IsNullOrWhiteSpace(media.From) ? null : media.From,
                ReferenceId: rec?.ReferenceId,
                FlowType: rec?.FlowType,
                InputTokens: rec?.InputTokens ?? 0,
                OutputTokens: rec?.OutputTokens ?? 0,
                TtsCharacters: rec?.TtsCharacters ?? 0,
                DurationSeconds: durationSeconds,
                LlmCostUsd: cost.LlmUsd,
                TelephonyCostUsd: cost.TelephonyUsd,
                SpeechCostUsd: cost.SpeechUsd),
                CancellationToken.None);
            logger.LogInformation("call {Outcome} call={CallId}", outcome, media.CallSid);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "call-log append failed for call {CallId}", media.CallSid);
        }

        // SDK 3.x: TelemetryClient.TrackEvent has NO OpenTelemetry equivalent → it is silently dropped
        // (that's why customEvents is empty). The OTel-native way to land a row in the customEvents table
        // is an ILogger record whose template carries the special {microsoft.custom_event.name} placeholder:
        // its VALUE becomes the event name, and every other structured field becomes a property.
        logger.LogInformation(
            "{microsoft.custom_event.name} tenant={tenant} outcome={outcome} durationSeconds={durationSeconds} callerTurns={callerTurns} confirmationId={confirmationId}",
            "CallCompleted", tenant.TenantId, outcome.ToString(), (endedUtc - startedUtc).TotalSeconds, loop.CallerTurns, rec?.ConfirmationId);

        // Colours the call green/red in the portal's end-to-end view. Abandoned = caller never
        // engaged -> not a successful service; every other outcome did real work -> success.
        op.Telemetry.Success = outcome != CallOutcome.Abandoned;
    }

    logger.LogInformation("call ended call={CallId}", media.CallSid);
});

app.MapPost("/internal/reload-tenants", async (HttpRequest request, CancellationToken ct) =>
{
    var expectedKey = configuration["Portal:ReloadApiKey"];
    if (!string.IsNullOrWhiteSpace(expectedKey))
    {
        var provided = request.Headers["X-Reload-Key"].FirstOrDefault();
        if (!string.Equals(provided, expectedKey, StringComparison.Ordinal))
            return Results.Unauthorized();
    }

    var reloadedConfigs = await configStore.LoadAllAsync(ct);
    var reloadedStore = new TenantStore(reloadedConfigs);
    var reloadedEntries = new Dictionary<string, TenantEntry>(StringComparer.OrdinalIgnoreCase);
    var reloadedProviders = new Dictionary<string, ICalendarProvider>(StringComparer.OrdinalIgnoreCase);
    var reloadedEmails = new Dictionary<string, IEmailSender>(StringComparer.OrdinalIgnoreCase);
    var reloadedAgents = new Dictionary<string, ReceptionistAgent>(StringComparer.OrdinalIgnoreCase);

    foreach (var tc in reloadedStore.All)
    {
        var e = await configStore.GetEntryAsync(tc.Tenant.TenantId, ct);
        if (e is not null) reloadedEntries[tc.Tenant.TenantId] = e;
        reloadedProviders[tc.Tenant.TenantId] = await BuildProviderAsync(tc);
        reloadedEmails[tc.Tenant.TenantId] = tc.Calendar.Provider == CalendarProviderKind.Graph &&
            !string.IsNullOrWhiteSpace(graphCfg["ClientId"]) &&
            !string.IsNullOrWhiteSpace(graphCfg["TenantId"]) &&
            !string.IsNullOrWhiteSpace(graphCfg["ClientSecret"])
            ? new GraphEmailSender(GraphCalendarAuth.CreateClientFromStore(
                graphCfg["ClientId"]!, graphCfg["TenantId"]!, graphCfg["ClientSecret"]!, tokenStore, tc.Tenant.TenantId), Console.WriteLine)
            : new NoOpEmailSender();
    }

    var reloadedFactory = new ReceptionistFactory(
        promptBuilder, embeddingClient, embeddingCache, cfg,
        tenant => new SqlBookingStore(dbOptions, tenant.TenantId),
        tenant => reloadedProviders[tenant.TenantId],
        transferFactory: _ => new AmbientCallTransfer(),
        intakeStoreFactory: tenant => new SqlIntakeStore(dbOptions, tenant.TenantId),
        trainingStoreFactory: tenant => new SqlTrainingStore(dbOptions, tenant.TenantId),
        emailFactory: tenant => reloadedEmails.GetValueOrDefault(tenant.TenantId) ?? new NoOpEmailSender(),
        smsFactory: _ => smsSender,
        tenantEntryLookup: id => reloadedEntries.GetValueOrDefault(id));

    foreach (var tc in reloadedStore.All)
        reloadedAgents[tc.Tenant.TenantId] = await reloadedFactory.CreateAsync(tc.Tenant, tc.Faq, ct);

    store = reloadedStore;
    entriesByTenant = reloadedEntries;
    providersByTenant = reloadedProviders;
    emailSendersByTenant = reloadedEmails;
    agents = reloadedAgents;

    logger.LogInformation("Hot-reloaded {Count} tenant(s)", store.All.Count());
    return Results.Ok(new { reloaded = store.All.Count() });
});

app.MapGet("/health", () => "ok");

app.Run();