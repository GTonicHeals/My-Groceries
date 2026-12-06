using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyGroceries;
using MyGroceries.Api;
using MyGroceries.ClientApp;
using MyGroceries.Components;
using MyGroceries.Components.Account;
using MyGroceries.Data;
using MyGroceries.Features.Receipts.Services;

// The reset-password verb's arguments (an email) are not configuration: keep them away from the builder.
var resetPasswordVerb = args is [HostPasswordReset.Verb, ..];
var builder = WebApplication.CreateBuilder(resetPasswordVerb ? [] : args);
if (resetPasswordVerb)
    // Only the verb's own output: no startup or SQL logging around the printed password.
    builder.Logging.ClearProviders();

// Behind a TLS-terminating reverse proxy (tailscale serve, Funnel, Caddy...) the app sees plain HTTP; honour
// X-Forwarded-For/-Proto so the request scheme is https (Secure cookies, antiforgery, https redirects and links).
// Proxies are not pinned: the app must only be reachable through the proxy, otherwise a client could spoof these.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();

// Cookies are Secure-only by default outside Development. A deployment that serves plain HTTP (for example
// the Docker image tried on localhost) sets Cookies:RequireHttps=false, otherwise the browser would drop the
// sign-in and antiforgery cookies. The "__Host-" cookie-name prefix requires Secure, so the plain name is used
// whenever Secure is not enforced.
var requireHttpsCookies = builder.Configuration.GetValue<bool?>("Cookies:RequireHttps")
    ?? !builder.Environment.IsDevelopment();
var secureCookiePolicy = requireHttpsCookies
    ? CookieSecurePolicy.Always
    : CookieSecurePolicy.SameAsRequest;
var antiforgeryCookieName = requireHttpsCookies
    ? "__Host-MyGroceriesAntiforgery"
    : ".AspNetCore.Antiforgery.MyGroceries";

// SameSite=Lax (not Strict): following a link or launching the installed app is a cross-site top-level
// navigation, on which a Strict cookie is withheld. Lax still withholds it on cross-site POSTs/fetches,
// and every mutation is antiforgery-validated.
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = secureCookiePolicy;
    o.Cookie.SameSite = SameSiteMode.Lax;
    // Signed in for 30 days, renewed as the app is used, so nobody has to sign in in an aisle with no signal.
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
    // Client-friendly: an unauthenticated/forbidden call under /api gets a status code, not a 302 to the
    // sign-in page (which a fetch() can't act on). Other routes keep the normal redirect.
    o.Events.OnRedirectToLogin = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api"))
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else
            ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api"))
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        else
            ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});
builder.Services.ConfigureExternalCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = secureCookiePolicy;
    o.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = antiforgeryCookieName;
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = secureCookiePolicy;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.HeaderName = "X-CSRF-TOKEN";
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

// Ensure the directory backing the SQLite file exists before EF tries to open it.
var sqliteDataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString).DataSource;
if (!string.IsNullOrEmpty(sqliteDataSource))
{
    var dbDirectory = Path.GetDirectoryName(Path.Combine(builder.Environment.ContentRootPath, sqliteDataSource));
    if (!string.IsNullOrEmpty(dbDirectory))
        Directory.CreateDirectory(dbDirectory);
}

// Data Protection keys (sign-in cookies, antiforgery tokens) live next to the database, in App_Data/keys.
var dataProtection = builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")))
    .SetApplicationName("MyGroceries");
// DPAPI is Windows-only; elsewhere protect App_Data/keys with filesystem permissions instead.
if (OperatingSystem.IsWindows())
    dataProtection.ProtectKeysWithDpapi();

// Injectable clock: the fake clock of the API tests replaces it.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<MyGroceries.Features.Settings.Services.AccountSettingsService>();
builder.Services.AddScoped<MyGroceries.Features.Catalog.Services.CatalogService>();
builder.Services.AddScoped<MyGroceries.Features.Stores.Services.StoreService>();
builder.Services.AddScoped<MyGroceries.Features.Stores.Services.ChainService>();
builder.Services.AddScoped<MyGroceries.Features.Sightings.Services.SightingService>();
builder.Services.AddScoped<MyGroceries.Features.Verdict.Services.VerdictService>();

// Barcode suggestions come from Open Food Facts; the API tests replace IBarcodeLookup with a fake.
builder.Services.AddHttpClient<MyGroceries.Features.BarcodeLookup.Services.IBarcodeLookup, MyGroceries.Features.BarcodeLookup.Services.OpenFoodFactsBarcodeLookup>(c =>
{
    c.BaseAddress = new Uri("https://world.openfoodfacts.org/");
    c.Timeout = TimeSpan.FromSeconds(3);
    // Names only the app: no personal contact details go to a third party.
    c.DefaultRequestHeaders.UserAgent.ParseAdd("MyGroceries/1.0 (self-hosted)");
});

// Receipts are read in the background by a local Ollama vision model (ADR 0001). With no Ollama:Url, receipt reading
// is turned off and the rest of the app works. The API tests replace IReceiptReader with a fake.
var ollama = builder.Configuration.GetSection(OllamaOptions.SectionName).Get<OllamaOptions>() ?? new();
var ollamaUri = ollama.IsConfigured ? OllamaOptions.BaseUri(ollama.Url!) : null;
if (ollama.IsConfigured) ollama.EnsureValid();
builder.Services.Configure<OllamaOptions>(builder.Configuration.GetSection(OllamaOptions.SectionName));
builder.Services.Configure<ReceiptOptions>(builder.Configuration.GetSection(ReceiptOptions.SectionName));
builder.Services.AddHttpClient<IReceiptReader, OllamaReceiptReader>(c =>
{
    if (ollamaUri is not null) c.BaseAddress = ollamaUri;
    // The worker's read timeout (Receipts:ReadTimeout) ends a read, not the client.
    c.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddSingleton<ReceiptPhotoStore>();
builder.Services.AddSingleton<ReceiptQueue>();
builder.Services.AddScoped<ReceiptService>();
builder.Services.AddScoped<ReceiptConfirmationService>();
builder.Services.AddScoped<MyGroceries.Features.Trips.Services.TripService>();
builder.Services.AddHostedService<ReceiptReadingWorker>();

// Bound at startup, so a misspelt Registration:Mode stops the app instead of failing the first sign-in page.
builder.Services.AddOptions<RegistrationOptions>()
    .Bind(builder.Configuration.GetSection(RegistrationOptions.SectionName))
    .ValidateOnStart();

// API JSON: camelCase (the default for web) with enums as their names.
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: false)));

builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();

// Factory-based registration: services create a short-lived context per operation.
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite(connectionString));
// Identity expects a scoped AppDbContext; resolve it from the factory so there is a single configuration.
builder.Services.AddScoped<AppDbContext>(sp =>
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

// Email is optional (same settings as My Budget). With an SMTP host, new accounts confirm their email before signing
// in and passwords are reset by email; without one, nothing could deliver a link, so neither happens and the host
// resets passwords on the server (the reset-password verb below).
var emailConfigured = builder.Configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>()?.IsConfigured ?? false;
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
builder.Services.Configure<PublicUrlOptions>(builder.Configuration.GetSection(PublicUrlOptions.SectionName));
// Emailed links are built on App:PublicUrl, never on the request's (forgeable) Host: required with SMTP, checked now.
if (emailConfigured)
{
    PublicUrlOptions.Validate(builder.Configuration[$"{PublicUrlOptions.SectionName}:PublicUrl"]);
    builder.Services.AddSingleton<IEmailSender<AppUser>, SmtpEmailSender>();
}
else
    builder.Services.AddSingleton<IEmailSender<AppUser>, IdentityNoOpEmailSender>();
builder.Services.AddScoped<AccountEmails>();
// Account emails go out in the background, so a page's reply never depends on the address or on the relay.
builder.Services.AddSingleton<AccountEmailQueue>();
builder.Services.AddHostedService<AccountEmailWorker>();
// And a client may post the pages that mail someone only a few times per window.
builder.Services.AddAccountRateLimit(builder.Configuration);

builder.Services.AddIdentityCore<AppUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = emailConfigured;
        // Version3 includes the passkeys table (AspNetUserPasskeys, in the Initial migration).
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;

        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequiredUniqueChars = 4;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// Re-check each sign-in against the account every minute, so a password reset (which changes the security stamp)
// ends the account's other sessions within a minute. At household scale the extra lookups cost nothing.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

// Passkeys (.NET Identity's built-in WebAuthn support). The relying party is the request's host unless
// Passkeys:ServerDomain names one; either way a passkey only works on the hostname it was added on.
builder.Services.Configure<IdentityPasskeyOptions>(o =>
{
    var serverDomain = builder.Configuration["Passkeys:ServerDomain"];
    o.ServerDomain = string.IsNullOrWhiteSpace(serverDomain) ? null : serverDomain.Trim();
    // The browser must have run the ceremony on this very site (scheme and host, as the proxy forwards them),
    // not in a frame and not on a look-alike. Stricter than the default, which trusts the request's Origin header.
    o.ValidateOrigin = ctx =>
    {
        var request = ctx.HttpContext.Request;
        return ValueTask.FromResult(!ctx.CrossOrigin
            && string.Equals(ctx.Origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase));
    };
});

// Server-rendered account pages (static SSR; the rest of the interface is the separate client).
builder.Services.AddRazorComponents();
builder.Services.AddScoped<IdentityRedirectManager>();

var app = builder.Build();

// Apply pending migrations at startup (the SQLite directory was created above).
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();

// Host-side password reset: `dotnet MyGroceries.Api.dll reset-password <email>` runs this and exits (no web server).
if (resetPasswordVerb)
{
    Environment.ExitCode = await HostPasswordReset.RunAsync(app.Services, args[1..], Console.Out, Console.Error);
    return;
}

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error", createScopeForErrors: true);

// After the exception handler, which clears headers before rendering its error page.
app.UseNoReferrer();

// After the forwarded headers, so each client is limited by its own IP rather than the proxy's.
app.UseRateLimiter();

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
        ctx.Context.Response.Headers.CacheControl = ClientAppEndpoints.AssetCacheControl(ctx.Context.Request.Path),
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.UseEmailPagesOnlyWithSmtp();

app.MapApi();
app.MapRazorComponents<App>();
app.MapAccountPageEndpoints();
app.MapClientApp();

app.Run();

// Exposed so integration tests can host the app with WebApplicationFactory<Program>.
public partial class Program;
