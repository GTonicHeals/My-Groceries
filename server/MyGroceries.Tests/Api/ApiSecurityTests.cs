using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

[Collection(ApiHostCollection.Name)]
public sealed class ApiSecurityTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    // Every API route. Later tickets add theirs here so each is proven closed to anonymous callers.
    public static TheoryData<string, string> ApiRoutes => new()
    {
        { "GET", "/api/antiforgery/token" },
        { "GET", "/api/me" },
        { "GET", "/api/settings" },
        { "PUT", "/api/settings" },
        { "GET", "/api/products" },
        { "POST", "/api/products" },
        { "GET", "/api/products/1" },
        { "PUT", "/api/products/1" },
        { "DELETE", "/api/products/1" },
        { "POST", "/api/products/1/items" },
        { "GET", "/api/items/1" },
        { "GET", "/api/items/by-barcode/0059749893133" },
        { "GET", "/api/barcode-lookup/0059749893133" },
        { "PUT", "/api/items/1" },
        { "DELETE", "/api/items/1" },
        { "POST", "/api/items/1/move" },
        { "GET", "/api/stores" },
        { "POST", "/api/stores" },
        { "PUT", "/api/stores/1" },
        { "DELETE", "/api/stores/1" },
        { "GET", "/api/chains" },
        { "POST", "/api/chains" },
        { "PUT", "/api/chains/1" },
        { "DELETE", "/api/chains/1" },
        { "GET", "/api/products/1/sightings" },
        { "GET", "/api/products/1/cut-offs" },
        { "GET", "/api/cut-offs" },
        { "POST", "/api/sightings" },
        { "PUT", "/api/sightings/00000000-0000-0000-0000-000000000001" },
        { "DELETE", "/api/sightings/00000000-0000-0000-0000-000000000001" },
        { "GET", "/api/receipts/availability" },
        { "GET", "/api/receipts" },
        { "POST", "/api/receipts" },
        { "GET", "/api/receipts/1" },
        { "GET", "/api/receipts/1/photo" },
        { "POST", "/api/receipts/1/try-again" },
        { "DELETE", "/api/receipts/1" },
    };

    [Theory]
    [MemberData(nameof(ApiRoutes))]
    public async Task Anonymous_api_calls_get_401_not_a_redirect(string method, string path)
    {
        var res = await Host.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method == "GET" ? null : JsonContent.Create(new { }),
        });

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        res.Headers.Location.Should().BeNull();
    }

    [Fact]
    public async Task A_write_without_the_antiforgery_header_is_rejected()
    {
        var client = await Host.SignedInClientAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); // the antiforgery cookie stays

        var res = await client.PutAsJsonAsync("/api/settings", SettingsApiTests.ValidSettings);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_stale_antiforgery_token_is_refused_with_its_own_problem_type_so_the_client_can_fetch_a_fresh_one()
    {
        var client = await Host.SignedInClientAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", "a-token-from-an-earlier-session");

        var res = await client.PutAsJsonAsync("/api/settings", SettingsApiTests.ValidSettings);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await res.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        problem.GetProperty("type").GetString().Should().Be("urn:my-groceries:antiforgery");
    }

    [Fact]
    public async Task Every_write_route_refuses_a_call_without_the_antiforgery_header()
    {
        var client = await Host.SignedInClientAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); // the antiforgery cookie stays
        var writes = Host.Services.GetRequiredService<IEnumerable<EndpointDataSource>>()
            .SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/"))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Where(m => m is not ("GET" or "HEAD" or "OPTIONS"))
                .Select(m => (Method: m, Path: Regex.Replace(e.RoutePattern.RawText!, @"\{[^}]+\}", "1").TrimEnd('/'))))
            .Distinct().ToList();

        writes.Should().Contain([("POST", "/api/products"), ("PUT", "/api/settings"), ("DELETE", "/api/items/1")]);
        foreach (var (method, path) in writes)
        {
            var res = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { }) });

            res.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"{method} {path} must validate the antiforgery token");
        }
    }

    [Fact]
    public async Task An_unknown_api_route_is_404_not_the_client_app()
    {
        var client = await Host.SignedInClientAsync();

        var res = await client.GetAsync("/api/no-such-thing");

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/products/12")]
    public async Task An_anonymous_visit_to_the_app_goes_to_sign_in(string path)
    {
        var res = await Host.CreateClient().GetAsync(path);

        res.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(res).Should().Be("/Account/Login");
        res.Headers.Location!.ToString().Should().EndWith("?ReturnUrl=" + Uri.EscapeDataString(path));
    }

    [Fact]
    public async Task A_signed_in_visit_to_any_app_path_gets_the_client_app()
    {
        await File.WriteAllTextAsync(Path.Combine(Host.WebRoot, "index.html"), "<!doctype html><title>My Groceries</title>");
        var client = await Host.SignedInClientAsync();

        foreach (var path in new[] { "/", "/products/12" })
        {
            var res = await client.GetAsync(path);

            res.StatusCode.Should().Be(HttpStatusCode.OK);
            res.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
            (await res.Content.ReadAsStringAsync()).Should().Contain("<title>My Groceries</title>");
        }
    }
}
