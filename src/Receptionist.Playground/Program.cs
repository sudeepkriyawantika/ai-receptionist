using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Receptionist.Abstractions;
using Receptionist.Ai;
using Receptionist.Ai.Booking;
using Receptionist.Ai.CallControl;
using Receptionist.Ai.Evaluation;
using Receptionist.Ai.Voice;
using Receptionist.Ai.Voice.Local;
using Receptionist.Infrastructure;
using Receptionist.Playground;

// ── Configuration ────────────────────────────────────────────────────────────
IConfiguration configuration = new ConfigurationBuilder().AddUserSecrets<Program>().Build();
AzureOpenAiOptions cfg = configuration.GetSection("AzureOpenAI").Get<AzureOpenAiOptions>()
    ?? throw new InvalidOperationException("Missing AzureOpenAI configuration in user secrets.");

var graphCfg = configuration.GetSection("Graph");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };   // graceful Ctrl+C

var dbOptions = ReceptionistDatabase.BuildOptions(configuration);

// ── Build one isolated agent per tenant, all through the one factory ──────────
await using (var db = new BookingDbContext(dbOptions))
    await db.Database.MigrateAsync(cts.Token);

var store = new TenantStore(
    await new SqlTenantConfigStore(dbOptions).LoadAllAsync(cts.Token));

//await using (var db = new BookingDbContext(dbOptions))
//    await db.Database.MigrateAsync(cts.Token);

IPromptBuilder promptBuilder = new PromptBuilder(TimeProvider.System);
var embeddingClient = new AzureOpenAiEmbeddingClient(Options.Create(cfg));
var embeddingCache = new SqlEmbeddingCache(dbOptions);

var keyRing = new DirectoryInfo(ReceptionistPaths.DataProtectionKeyDir);
var protector = DataProtectionProvider.Create(keyRing).CreateProtector("Receptionist.CalendarTokens");
var tokenStore = new SqlCalendarTokenStore(dbOptions, protector);

//// ── Real Google Calendar for the pilot tenant (single-tenant MVP) ─────────────
//// Authorize ONCE (silent now — your token is cached from --google-auth), build the
//// provider, hand it to the factory for the pilot ONLY. Per-tenant calendar config is a later sub-step.

//var googleCred = await GoogleCalendarAuth.AuthorizeAsync(
//        "google_client_secret.json", "google_token_store", CancellationToken.None);   // or your startup token
//var googleProvider = new GoogleCalendarProvider(GoogleCalendarAuth.CreateService(googleCred), "primary");

//// TODO 1: return the REAL provider for the pilot, the fake for everyone else.
//Func<TenantPromptContext, ICalendarProvider> calendarFactory = tenant =>
//    tenant.TenantId == "victory-healthcare" ? googleProvider : new FakeCalendarProvider();

// ── Build each tenant's REAL calendar provider from its config + SQL-stored token ───────────────
// Onboarding (--onboard-calendar) already happened; here we ONLY read tokens silently. A tenant
// with Provider=None, or not yet onboarded, degrades to Fake — startup must NEVER block on a
// browser. This dict is where BOTH adapters converge behind the one ICalendarProvider port.
async Task<ICalendarProvider> BuildProviderAsync(TenantConfig tc)
{
    var tenantId = tc.Tenant.TenantId;
    switch (tc.Calendar.Provider)
    {
        case CalendarProviderKind.Google:
            // TODO 1: var ds = new SqlGoogleDataStore(tokenStore, tenantId);
            //   var svc = await GoogleCalendarAuth.TryCreateServiceFromStoreAsync(
            //                 "google_client_secret.json", ds, tenantId, cts.Token);
            //   svc is null -> Console.WriteLine($"[calendar] {tenantId}: Google not onboarded -> Fake");
            //                  return new FakeCalendarProvider();
            //   else         -> return new GoogleCalendarProvider(svc, tc.Calendar.CalendarId ?? "primary");
            var ds = new SqlGoogleDataStore(tokenStore, tenantId);
            var svc = await GoogleCalendarAuth.TryCreateServiceFromStoreAsync("google_client_secret.json", ds, tenantId, cts.Token);
            if (svc is null)
            {
                Console.WriteLine($"[calendar] {tenantId}: Google not onboarded -> Fake");
                return new FakeCalendarProvider();
            }
            return new GoogleCalendarProvider(svc, tc.Calendar.CalendarId ?? "primary");
        case CalendarProviderKind.Graph:
            // TODO 2: CreateClientFromStore is LAZY — no token until the first GetBusy (which fails
            //   loud if not onboarded), so it's safe to build unconditionally here:
            //   var client = GraphCalendarAuth.CreateClientFromStore(
            //                    graphCfg["ClientId"]!, graphCfg["TenantId"]!, tokenStore, tenantId);
            //   return new GraphCalendarProvider(client, tc.Calendar.CalendarId!);
            var client = GraphCalendarAuth.CreateClientFromStore(graphCfg["ClientId"]!, graphCfg["TenantId"]!, tokenStore, tenantId);
            return new GraphCalendarProvider(client, tc.Calendar.CalendarId!);
        default:
            return new FakeCalendarProvider();   // Provider=None
    }
}

var providersByTenant = new Dictionary<string, ICalendarProvider>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
    providersByTenant[tc.Tenant.TenantId] = await BuildProviderAsync(tc);

// The factory's one-arg hook, now backed by the per-tenant dict (replaces the victory-only closure).
Func<TenantPromptContext, ICalendarProvider> calendarFactory = tenant => providersByTenant[tenant.TenantId];

// Call transfer factory
Func<TenantPromptContext, ICallTransfer> transferFactory = tenant =>
{
    var num = store.Get(tenant.TenantId).TransferNumber;
    return string.IsNullOrWhiteSpace(num) ? new NoOpCallTransfer() : new ConsoleCallTransfer(num);
};

var configStore = new SqlTenantConfigStore(dbOptions);
var entriesByTenant = new Dictionary<string, TenantEntry>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
{
    var e = await configStore.GetEntryAsync(tc.Tenant.TenantId, cts.Token);
    if (e is not null) entriesByTenant[tc.Tenant.TenantId] = e;
}

var factory = new ReceptionistFactory(promptBuilder, embeddingClient, embeddingCache, cfg,
       tenant => new SqlBookingStore(dbOptions, tenant.TenantId),
       calendarFactory, transferFactory,
       intakeStoreFactory: tenant => new SqlIntakeStore(dbOptions, tenant.TenantId),
       trainingStoreFactory: tenant => new SqlTrainingStore(dbOptions, tenant.TenantId),
       tenantEntryLookup: id => entriesByTenant.GetValueOrDefault(id));

var agents = new Dictionary<string, ReceptionistAgent>(StringComparer.OrdinalIgnoreCase);
foreach (var tc in store.All)
    agents[tc.Tenant.TenantId] = await factory.CreateAsync(tc.Tenant, tc.Faq, cts.Token);

// ── Command modes ─────────────────────────────────────────────────────────────

// --providers: prove each tenant resolved to its OWN provider (no booking needed).
if (args.Contains("--providers"))
{
    foreach (var tc in store.All)
        Console.WriteLine($"{tc.Tenant.TenantId,-20} {tc.Calendar.Provider,-7} -> {providersByTenant[tc.Tenant.TenantId].GetType().Name}");
    return;
}

// --isolation: ask every tenant the same question; each must answer from its OWN facts only.
if (args.Contains("--isolation"))
{
    const string question = "What are your opening hours, and is the first visit free?";
    foreach (var agent in agents.Values)
    {
        Console.WriteLine($"\n=== {agent.TenantId} ===");   // header FIRST
        var h = agent.NewConversation();
        h.AddUserMessage(question);
        var reply = await agent.Engine.RunTurnAsync(h, cts.Token);   // its traces now print under its own header
        Console.WriteLine(reply);
    }
    return;
}

// --eval: run the evaluation suite (pinned to Victory — its FAQ, its cases) and exit with the failure count.
if (args.Contains("--eval"))
{
    var victory = agents["victory-healthcare"];
    var victoryConfig = store.Get("victory-healthcare");
    var chat = victory.Kernel.GetRequiredService<IChatCompletionService>();

    async Task<string> AskFreshAsync(string message, CancellationToken token)
    {
        var h = new ChatHistory(victory.SystemPrompt);
        h.AddUserMessage(message);
        return await new SkConversationEngine(victory.Kernel).RunTurnAsync(h, token);
    }

    var harness = ReceptionistEvals.Build(
        chat, victoryConfig.Tenant, AskFreshAsync, string.Join("\n", victoryConfig.Faq), victory.Recorder);
    Environment.Exit(await harness.RunAllAsync(cts.Token));
}

if (args.Contains("--mic-test"))
{
    await using var micx = new MicAudioInput();
    await using var speaker = new SpeakerAudioOutput();

    using var ctsx = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; ctsx.Cancel(); };

    Console.WriteLine("Loopback running — speak into the mic. Ctrl+C to stop.");
    await foreach (var frame in micx.ReadFramesAsync(ctsx.Token))
        await speaker.WriteFrameAsync(frame, ctsx.Token);
}

// ── Interactive session ────────────────────────────────────────────────────────
// Which tenant is this call for? A --tenant arg is a crude stand-in for real call routing
// (piece 3: dialed number -> tenant). Default to Victory.
//string tenantId = args.SkipWhile(a => a != "--tenant").Skip(1).FirstOrDefault() ?? "victory-healthcare";
//var active = agents[tenantId];
//var activeTenant = store.Get(tenantId).Tenant;

string dialed = args.SkipWhile(a => a != "--dialed").Skip(1).FirstOrDefault() ?? "+19735550100";
var activeConfig = store.ResolveByPhone(dialed);
var active = agents[activeConfig.Tenant.TenantId];
var activeTenant = activeConfig.Tenant;

MicAudioInput mic = null;
AzureSpeechToText stt = null;

// Run ONCE: browser consent, caches the refresh token.
if (args.Contains("--google-auth"))
{
    await GoogleCalendarAuth.AuthorizeAsync("google_client_secret.json", "google_token_store", CancellationToken.None);
    Console.WriteLine("Authorized. Token cached in ./google_token_store");
    return;
}

// Validate the adapter standalone: read today's busy windows.
if (args.Contains("--google-test"))
{
    var cred = await GoogleCalendarAuth.AuthorizeAsync("google_client_secret.json", "google_token_store", CancellationToken.None);
    ICalendarProvider calendar = new GoogleCalendarProvider(GoogleCalendarAuth.CreateService(cred), "primary");

    var from = new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero);
    var busy = await calendar.GetBusyAsync(from, from.AddDays(1), CancellationToken.None);
    Console.WriteLine($"Busy windows today: {busy.Count}");
    foreach (var b in busy) Console.WriteLine($"  {b.StartUtc:HH:mm}-{b.EndUtc:HH:mm} UTC");
    return;
}

if (args.Contains("--graph-auth"))
{
    await GraphCalendarAuth.AuthorizeAsync(
        graphCfg["ClientId"]!, graphCfg["TenantId"]!, "graph_auth_record.json", CancellationToken.None);
    Console.WriteLine("Authorized. Record cached in ./graph_auth_record.json");
    return;
}

// ── Validate the adapter standalone: read today's busy windows (same as --google-test) ──
if (args.Contains("--graph-test"))
{
    var client = await GraphCalendarAuth.AuthorizeAsync(
        graphCfg["ClientId"]!, graphCfg["TenantId"]!, "graph_auth_record.json", CancellationToken.None);
    ICalendarProvider calendar = new GraphCalendarProvider(client, graphCfg["Mailbox"]!);

    var from = new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero);
    var busy = await calendar.GetBusyAsync(from, from.AddDays(1), CancellationToken.None);
    Console.WriteLine($"Busy windows today: {busy.Count}");
    foreach (var b in busy) Console.WriteLine($"  {b.StartUtc:HH:mm}-{b.EndUtc:HH:mm} UTC");
    return;
}

// ── Prove the Graph WRITE path: create one event, print its id, you verify in Outlook ──
if (args.Contains("--graph-write-test"))
{
    var client = await GraphCalendarAuth.AuthorizeAsync(
        graphCfg["ClientId"]!, graphCfg["TenantId"]!, "graph_auth_record.json", CancellationToken.None);
    ICalendarProvider calendar = new GraphCalendarProvider(client, graphCfg["Mailbox"]!);

    // TODO 2: pick a slot about an hour out, as UTC instants. CalendarEvent takes DateTimeOffset UTC.
    var startUtc = DateTimeOffset.UtcNow.AddHours(1);   // optional: round to a tidy :00/:30
    var endUtc = startUtc.AddMinutes(30);

    // TODO 3: build the CalendarEvent (ServiceName, StartUtc, EndUtc, CallerName, CallerPhone) with
    //   OBVIOUS test values so it's easy to spot/delete, e.g. "Graph write test" / "Test Caller" / "+15555550123".
    var calEvent = new CalendarEvent("Graph write test", startUtc, endUtc, "Test Caller", "+15555550123");
    var result = await calendar.CreateEventAsync(calEvent, CancellationToken.None);
    // TODO 4: call CreateEventAsync, print the returned provider event id (this is what you'd later
    //   store on the Booking to cancel/reconcile):
    Console.WriteLine($"Created event id: {result}");

    return;
}

if (args.Contains("--token-test"))
{
    const string secret = "FAKE-REFRESH-TOKEN-12345";
    await tokenStore.SetAsync("victory-healthcare", CalendarProviderKind.Google, "probe", secret, CancellationToken.None);

    var round = await tokenStore.GetAsync("victory-healthcare", CalendarProviderKind.Google, "probe", CancellationToken.None);
    Console.WriteLine($"round-trip ok: {round == secret}");   // decrypt works

    await using (var db = new BookingDbContext(dbOptions))
    {
        var raw = await db.CalendarTokens.FirstAsync(r => r.DataKey == "probe");
        Console.WriteLine($"stored ciphertext: {raw.Ciphertext}");   // must be gibberish, NOT the secret
    }
    return;
}

if (args.Contains("--onboard-calendar"))
{
    string tenantId = args.SkipWhile(a => a != "--onboard-calendar").Skip(1).First();
    var calCfg = store.Get(tenantId).Calendar;

    switch (calCfg.Provider)
    {
        case CalendarProviderKind.Google:
            var ds = new SqlGoogleDataStore(tokenStore, tenantId);
            await GoogleCalendarAuth.AuthorizeAsync("google_client_secret.json", ds, tenantId, cts.Token);
            Console.WriteLine($"Onboarded Google for {tenantId}. Refresh token stored (encrypted) in SQL.");
            break;
        case CalendarProviderKind.Graph:
            // TODO: await GraphCalendarAuth.OnboardAsync(graphCfg["ClientId"]!, graphCfg["TenantId"]!,
            //           tokenStore, tenantId, cts.Token);  then Console.WriteLine a confirmation.
            //   The Entra app (ClientId/TenantId) is shared via secrets; the ACCOUNT/token is what's
            //   per-tenant — scoped by the tenantId key into the SQL cache.
            await GraphCalendarAuth.OnboardAsync(graphCfg["ClientId"]!, graphCfg["TenantId"]!, tokenStore, tenantId, cts.Token);
            Console.WriteLine($"Onboarded Graph for {tenantId}. Refresh token stored (encrypted) in SQL.");
            break;
        default:
            Console.WriteLine($"{tenantId} has no calendar provider configured (Provider=None).");
            break;
    }
    return;
}

// --google-sql-test <tenantId>: prove the SILENT read — authorize PURELY from SQL (no browser),
// build the provider, read today's busy. Run AFTER --onboard-calendar with the FileDataStore deleted.
if (args.Contains("--google-sql-test"))
{
    string tenantId = args.SkipWhile(a => a != "--google-sql-test").Skip(1).First();
    var calCfg = store.Get(tenantId).Calendar;

    var ds = new SqlGoogleDataStore(tokenStore, tenantId);
    var cred = await GoogleCalendarAuth.AuthorizeAsync("google_client_secret.json", ds, tenantId, cts.Token);
    ICalendarProvider calendar = new GoogleCalendarProvider(
        GoogleCalendarAuth.CreateService(cred), calCfg.CalendarId ?? "primary");

    var from = new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero);
    var busy = await calendar.GetBusyAsync(from, from.AddDays(1), cts.Token);
    Console.WriteLine($"Busy windows today: {busy.Count}");
    foreach (var b in busy) Console.WriteLine($"  {b.StartUtc:HH:mm}-{b.EndUtc:HH:mm} UTC");
    return;
}

if (args.Contains("--graph-sql-test"))
{
    string tenantId = args.SkipWhile(a => a != "--graph-sql-test").Skip(1).First();
    var calCfg = store.Get(tenantId).Calendar;

    var client = GraphCalendarAuth.CreateClientFromStore(
        graphCfg["ClientId"]!, graphCfg["TenantId"]!, tokenStore, tenantId);
    ICalendarProvider calendar = new GraphCalendarProvider(client, calCfg.CalendarId!);   // mailbox

    var from = new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero);
    var busy = await calendar.GetBusyAsync(from, from.AddDays(1), cts.Token);
    Console.WriteLine($"Busy windows today: {busy.Count}");
    foreach (var b in busy) Console.WriteLine($"  {b.StartUtc:HH:mm}-{b.EndUtc:HH:mm} UTC");
    return;
}

if (args.Contains("--seed-tenants"))
{
    var cfgStore = new SqlTenantConfigStore(dbOptions);
    foreach (var entry in JsonTenantLoader.ReadEntries("tenants.json"))
    {
        await cfgStore.UpsertAsync(entry, cts.Token);
        Console.WriteLine($"[seed] {entry.TenantId}");
    }
    return;   // seed-and-exit; don't also boot the host
}


if (args.Contains("--voice"))
{
    // Load the speech config from user secrets (mirrors the AzureOpenAI load up top):    
    AzureSpeechOptions speechCfg = configuration.GetSection("AzureSpeech").Get<AzureSpeechOptions>()
        ?? throw new InvalidOperationException("Missing AzureSpeech configuration in user secrets.");
    var speechOptions = Options.Create(speechCfg);

    //var stt = new AzureSpeechToText(speechOptions);

    //var vad = new EnergyVoiceActivityDetector(thresholdRms: 500);   // tune against your mic
    var modelPath = Path.Combine(AppContext.BaseDirectory, "models", "silero_vad.onnx");
    //var vad = new SileroVoiceActivityDetector(modelPath, AudioFormat.Telephony);
    IVoiceActivityDetector vad = new WebRtcVoiceActivityDetector(aggressiveness: 3);
    var turnTaker = new TurnTaker(startFrames: 6, endSilenceFrames: 35);
    mic = new MicAudioInput();
    //var vadTap = new VadTappingAudioInput(mic, vad, turnTaker);


    stt = new AzureSpeechToText(speechOptions, mic, vad, turnTaker);

    await using var speaker = new SpeakerAudioOutput();
    var tts = new AzureSpeechTextToSpeech(speechOptions, speaker);

    var bargeIn = new BargeInPolicy();
    var loop = new VoiceLoop(stt, tts);

    // TODO 3: Greet with the tenant's own identity, then run:
    string greeting = $"Hello, you've reached {activeTenant.BusinessName}. " +
                         $"This is {activeTenant.AgentName}. How can I help?";
    Console.WriteLine($"[voice call to {dialed}] Speak into your mic. Say 'goodbye' or press Ctrl+C to hang up.\n");
    try 
    {
        Console.WriteLine($"[{DateTime.Now}]: Receptionist:" + greeting);
        await loop.RunAsync(active, greeting, cts.Token);
    }
    finally { await stt.DisposeAsync(); await mic.DisposeAsync(); }
    return;
}

var history = active.NewConversation();
Console.WriteLine($"[call to {dialed}] {activeTenant.BusinessName} — {activeTenant.AgentName} speaking (type 'exit' to quit)\n");

while (!cts.Token.IsCancellationRequested)
{
    Console.Write("Caller: ");
    string? input = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(input) || input.Equals("exit", StringComparison.OrdinalIgnoreCase))
    {

        if (stt is not null) await stt.DisposeAsync();
        if (mic is not null) await mic.DisposeAsync();
        break;
    }

    history.AddUserMessage(input);
    Console.WriteLine($"{activeTenant.AgentName}: {await active.Engine.RunTurnAsync(history, cts.Token)}\n");
}