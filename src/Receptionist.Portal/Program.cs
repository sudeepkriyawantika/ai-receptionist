using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Receptionist.Ai;
using Receptionist.Ai.Booking;
using Receptionist.Ai.CallLog;
using Receptionist.Ai.Intake;
using Receptionist.Infrastructure;
using Receptionist.Portal.Auth;
using Receptionist.Portal.OAuth;

var builder = WebApplication.CreateBuilder(args);

// ── Shared Azure SQL Database (single source of truth) ──
var connStr = ReceptionistDatabase.GetConnectionString(builder.Configuration);
var dbOptions = ReceptionistDatabase.BuildSqlServerOptions(connStr);

builder.Services.AddSingleton(dbOptions);
builder.Services.AddDbContext<BookingDbContext>(o =>
    o.UseSqlServer(connStr, sql => sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)));
builder.Services.AddDbContext<PortalIdentityDbContext>(o =>
    o.UseSqlServer(connStr, sql => sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)));

// ── ASP.NET Core Identity + Multi-Tenant RBAC ──
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<PortalIdentityDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
    options.SlidingExpiration = true;
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IPortalAccessStore>(_ => new SqlPortalAccessStore(dbOptions));
builder.Services.AddScoped<IAuthorizationHandler, TenantAccessHandler>();

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy(PortalPolicies.PlatformAdminOnly, p =>
        p.RequireRole(PortalRoles.PlatformAdmin));

    options.AddPolicy(PortalPolicies.TenantViewer, p =>
        p.AddRequirements(new TenantAccessRequirement(requireOwnerOrAdmin: false)));

    options.AddPolicy(PortalPolicies.TenantOwnerOrAdmin, p =>
        p.AddRequirements(new TenantAccessRequirement(requireOwnerOrAdmin: true)));
});

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AllowAnonymousToPage("/Account/Login");
    options.Conventions.AllowAnonymousToPage("/Account/ForgotPassword");
    options.Conventions.AllowAnonymousToPage("/Account/ResetPassword");
    options.Conventions.AllowAnonymousToPage("/Account/AccessDenied");
    options.Conventions.AllowAnonymousToPage("/Apply/Upload");
    options.Conventions.AllowAnonymousToPage("/Error");
    options.Conventions.AuthorizePage("/Onboard", PortalPolicies.PlatformAdminOnly);
});

// ── Domain stores ──
builder.Services.AddSingleton<ICallLogStore>(_ => new SqlCallLogStore(dbOptions));
builder.Services.AddSingleton<ITenantConfigStore>(_ => new SqlTenantConfigStore(dbOptions));
builder.Services.AddSingleton<ICallCostReportStore>(_ => new SqlCallCostReportStore(dbOptions));
builder.Services.Configure<CostRates>(builder.Configuration.GetSection("CostRates"));
builder.Services.AddSingleton<IResumeStorage>(sp =>
{
    var storage = sp.GetRequiredService<IConfiguration>().GetSection("AzureStorage");
    var blobConn = storage["ConnectionString"];
    var blobUri = storage["BlobServiceUri"];
    var container = storage["ResumesContainer"];
    if (!string.IsNullOrWhiteSpace(blobConn) || !string.IsNullOrWhiteSpace(blobUri))
        return new AzureBlobResumeStorage(blobConn, blobUri, container);
    return new LocalResumeStorage();
});
builder.Services.AddSingleton<OAuthStateStore>();

builder.Services.AddDataProtection()
    .SetApplicationName("Receptionist")              // MUST equal the voice host's → same key scope
    .PersistKeysToDbContext<BookingDbContext>();

builder.Services.AddSingleton<ICalendarTokenStore>(sp =>
{
    var protector = sp.GetRequiredService<IDataProtectionProvider>()
        .CreateProtector("Receptionist.CalendarTokens");
    return new SqlCalendarTokenStore(dbOptions, protector);
});

var app = builder.Build();

// Ensure Identity + Domain schemas exist in dev and seed roles / optional initial admin
if (app.Environment.IsDevelopment())
{
    // Dev convenience: the Portal also migrates the domain schema locally.
    await using var db = new BookingDbContext(dbOptions);
    await db.Database.MigrateAsync();
}

// Identity tables are created idempotently in ALL environments (no-op once they exist). The domain
// schema is owned by the voice host's migration / the deploy-time `dotnet ef database update`.
using (var scope = app.Services.CreateScope())
{
    var idDb = scope.ServiceProvider.GetRequiredService<PortalIdentityDbContext>();
    await PortalIdentityDbInitializer.EnsureSchemaAsync(idDb);
}

await PortalIdentitySeeder.SeedAsync(app.Services, app.Configuration);

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();

var googleSecretPath = Path.Combine(AppContext.BaseDirectory, "google_client_secret.json");

app.MapGet("/portal/{tenantId}/calendar/google/connect",
    async (string tenantId, HttpContext ctx, ICalendarTokenStore tokens, OAuthStateStore states, CancellationToken ct) =>
    {
        var redirectUri = $"{ctx.Request.Scheme}://{ctx.Request.Host}/oauth/google/callback";
        var state = states.Issue(tenantId);
        var ds = new SqlGoogleDataStore(tokens, tenantId);
        var url = await GoogleCalendarAuth.BuildAuthorizationUrlAsync(googleSecretPath, ds, redirectUri, state, ct);
        return Results.Redirect(url);
    }).RequireAuthorization(PortalPolicies.TenantOwnerOrAdmin);

app.MapGet("/oauth/google/callback",
    async (string? code, string? state, string? error, HttpContext ctx,
           ICalendarTokenStore tokens, ITenantConfigStore configs, OAuthStateStore states, CancellationToken ct) =>
    {
        if (error is not null || code is null || state is null)
            return Results.Redirect("/?calendar=failed");
        if (!states.TryConsume(state, out var tenantId, out _))
            return Results.BadRequest("Invalid or expired OAuth state.");

        var redirectUri = $"{ctx.Request.Scheme}://{ctx.Request.Host}/oauth/google/callback";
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
    }).RequireAuthorization(PortalPolicies.TenantOwnerOrAdmin);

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

app.MapGet("/health", () => "ok").AllowAnonymous();

app.Run();
