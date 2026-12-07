using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyGroceries.Components.Account;
using MyGroceries.Data;
using MyGroceries.Features.BarcodeLookup.Services;
using MyGroceries.Features.Receipts.Services;

namespace MyGroceries.Tests.Infrastructure;

/// <summary>
/// The API test seam: the real app (<c>Program</c>) in-process over a throwaway SQLite file, created by the
/// app's own startup migrations, with the clock replaced by <see cref="Clock"/>. Clients sign in through the
/// real account pages and carry the real Identity cookie, so authorization, the cookie's expiry and the
/// antiforgery rule all run for real.
/// <para>Typical use: <c>var client = await Host.SignedInClientAsync();</c> for one account, or
/// <c>var (alice, bob) = await Host.TwoAccountsAsync();</c> for an isolation test.</para>
/// </summary>
public sealed class ApiTestHost : IDisposable
{
    /// <summary>The public address the email settings name: every emailed link starts with it.</summary>
    public const string PublicUrl = "https://groceries.example.test";

    /// <summary>
    /// Settings that turn on email: an SMTP host (nothing connects to it; <see cref="Mail"/> captures the mail) and the
    /// public URL that emailed links are built on.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string?> SmtpSettings = new Dictionary<string, string?>
    {
        ["Email:Smtp:Host"] = "smtp.example.test",
        ["App:PublicUrl"] = PublicUrl,
    };

    private readonly string _dir;
    private readonly bool _ownsDir;
    private readonly WebApplicationFactory<Program> _factory;

    /// <param name="settings">Configuration values, e.g. <c>Registration:Mode</c> or <c>Cookies:RequireHttps</c>.</param>
    /// <param name="environment">The hosting environment (Production exercises the secure-by-default settings).</param>
    public ApiTestHost(IReadOnlyDictionary<string, string?>? settings = null, string environment = "Development")
        : this(Directory.CreateTempSubdirectory("mygroceries-api").FullName, ownsDir: true, settings, environment)
    {
    }

    private ApiTestHost(string dir, bool ownsDir, IReadOnlyDictionary<string, string?>? settings, string environment)
    {
        _dir = dir;
        _ownsDir = ownsDir;
        var contentRoot = Path.Combine(_dir, "content");
        Directory.CreateDirectory(contentRoot);
        ContentRoot = contentRoot;
        WebRoot = Path.Combine(_dir, "wwwroot");
        Directory.CreateDirectory(WebRoot);
        var dbPath = Path.Combine(_dir, "api.db");

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment(environment);
            // Isolated content root: Data Protection keys resolve under it.
            b.UseContentRoot(contentRoot);
            b.UseWebRoot(WebRoot);
            // UseSetting (not ConfigureAppConfiguration): Program.cs reads some values eagerly while wiring
            // services, before late-added configuration sources are applied.
            b.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={dbPath}");
            // Receipt reading is on (the fake reader answers); a test turns it off with Ollama:Url = "".
            b.UseSetting("Ollama:Url", "http://ollama.test:11434");
            // Every test client is one client to the account rate limit (no forwarded IP): lift it, unless a test
            // sets AccountRateLimit:PermitLimit to try it.
            b.UseSetting("AccountRateLimit:PermitLimit", "100000");
            // No email unless a test asks for it (SmtpSettings): a developer's user secrets may hold a real relay.
            b.UseSetting("Email:Smtp:Host", "");
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
                b.UseSetting(key, value);
            b.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
                services.RemoveAll<IBarcodeLookup>();
                services.AddSingleton<IBarcodeLookup>(Barcodes);
                services.RemoveAll<IReceiptReader>();
                services.AddSingleton<IReceiptReader>(Receipts);
                services.RemoveAll<IEmailSender<AppUser>>();
                services.AddSingleton<IEmailSender<AppUser>>(Mail);
            });
        });
        Mail.WaitForQueue = () => Services.GetRequiredService<AccountEmailQueue>().WhenIdleAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// The app's clock. It starts at the real current time (to the second) so the test client's cookie jar,
    /// which judges cookie expiry by the real clock, keeps the cookies the app issues; move it with
    /// <see cref="FixedTimeProvider.Advance"/>.
    /// </summary>
    public FixedTimeProvider Clock { get; } = new(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    /// <summary>The fake barcode lookup standing in for Open Food Facts: teach it barcodes with <see cref="FakeBarcodeLookup.Know"/>.</summary>
    public FakeBarcodeLookup Barcodes { get; } = new();

    /// <summary>The fake Receipt reader standing in for Ollama: script what it reads off each photo.</summary>
    public FakeReceiptReader Receipts { get; } = new();

    /// <summary>
    /// Captures the account emails (confirmation, password reset) instead of sending them. Only a host started with
    /// an SMTP host (<see cref="SmtpSettings"/>) sends any.
    /// </summary>
    public FakeEmailSender Mail { get; } = new();

    /// <summary>
    /// The same server restarted with other settings: a second host over this one's database and keys (an account
    /// and its sign-in cookie carry over). Dispose it before this one, which deletes the files.
    /// </summary>
    public ApiTestHost Restart(IReadOnlyDictionary<string, string?>? settings = null, string environment = "Development") =>
        new(_dir, ownsDir: false, settings, environment);

    /// <summary>The app's services (for inspecting what the app registered, such as its routes).</summary>
    public IServiceProvider Services => _factory.Services;

    /// <summary>The app's content root, where it keeps its files (such as receipt photos under App_Data).</summary>
    public string ContentRoot { get; }

    /// <summary>The app's web root (empty: the client is not built). Write an index.html here to serve one.</summary>
    public string WebRoot { get; }

    /// <summary>An anonymous client that keeps cookies and does not follow redirects.</summary>
    public HttpClient CreateClient(bool https = false) => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri(https ? "https://localhost" : "http://localhost"),
    });

    /// <summary>
    /// Creates an account (a fresh email unless one is given) and returns a client signed in to it through the
    /// real sign-in page, with a valid <c>X-CSRF-TOKEN</c> default header for writes.
    /// </summary>
    public async Task<HttpClient> SignedInClientAsync(string? email = null)
    {
        email ??= NewEmail();
        await CreateAccountAsync(email);
        var client = CreateClient();
        var signIn = await AccountForms.SignInAsync(client, email);
        if (signIn.StatusCode != HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Signing in as {email} failed ({signIn.StatusCode}).");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", await GetCsrfTokenAsync(client));
        return client;
    }

    /// <summary>Two separate signed-in accounts, for proving one cannot see or change the other's data.</summary>
    public async Task<(HttpClient Alice, HttpClient Bob)> TwoAccountsAsync() =>
        (await SignedInClientAsync(), await SignedInClientAsync());

    /// <summary>
    /// Creates an account directly (works whatever the registration mode). Its email counts as confirmed unless
    /// <paramref name="emailConfirmed"/> is false, so it can sign in whether or not email is configured.
    /// </summary>
    public async Task CreateAccountAsync(string email, string password = AccountForms.Password, bool emailConfirmed = true)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var result = await users.CreateAsync(
            new AppUser { UserName = email, Email = email, EmailConfirmed = emailConfirmed }, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Description)));
    }

    /// <summary>Marks an account's email as confirmed or not, as if it had (not) followed a confirmation link.</summary>
    public async Task SetEmailConfirmedAsync(string email, bool confirmed)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException($"No account {email}.");
        user.EmailConfirmed = confirmed;
        await users.UpdateAsync(user);
    }

    public static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    /// <summary>Fetches a request token for the client (which also stores the antiforgery cookie on it).</summary>
    public static async Task<string> GetCsrfTokenAsync(HttpClient client)
    {
        var res = await client.GetFromJsonAsync<TokenResponse>("/api/antiforgery/token");
        return res!.Token;
    }

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (!_ownsDir)
            return;
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed record TokenResponse(string Token);
}
