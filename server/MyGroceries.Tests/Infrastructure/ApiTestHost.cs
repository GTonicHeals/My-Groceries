using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyGroceries.Data;
using MyGroceries.Features.BarcodeLookup.Services;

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
    private readonly string _dir = Directory.CreateTempSubdirectory("mygroceries-api").FullName;
    private readonly WebApplicationFactory<Program> _factory;

    /// <param name="settings">Configuration values, e.g. <c>Registration:Mode</c> or <c>Cookies:RequireHttps</c>.</param>
    /// <param name="environment">The hosting environment (Production exercises the secure-by-default settings).</param>
    public ApiTestHost(IReadOnlyDictionary<string, string?>? settings = null, string environment = "Development")
    {
        var contentRoot = Path.Combine(_dir, "content");
        Directory.CreateDirectory(contentRoot);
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
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
                b.UseSetting(key, value);
            b.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
                services.RemoveAll<IBarcodeLookup>();
                services.AddSingleton<IBarcodeLookup>(Barcodes);
            });
        });
    }

    /// <summary>
    /// The app's clock. It starts at the real current time (to the second) so the test client's cookie jar,
    /// which judges cookie expiry by the real clock, keeps the cookies the app issues; move it with
    /// <see cref="FixedTimeProvider.Advance"/>.
    /// </summary>
    public FixedTimeProvider Clock { get; } = new(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    /// <summary>The fake barcode lookup standing in for Open Food Facts: teach it barcodes with <see cref="FakeBarcodeLookup.Know"/>.</summary>
    public FakeBarcodeLookup Barcodes { get; } = new();

    /// <summary>The app's services (for inspecting what the app registered, such as its routes).</summary>
    public IServiceProvider Services => _factory.Services;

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

    /// <summary>Creates an account directly (works whatever the registration mode).</summary>
    public async Task CreateAccountAsync(string email, string password = AccountForms.Password)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var result = await users.CreateAsync(new AppUser { UserName = email, Email = email }, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Description)));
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
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed record TokenResponse(string Token);
}
