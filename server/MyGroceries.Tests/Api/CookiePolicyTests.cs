using System.Net;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>Cookies are Secure-only unless the host turns that off (plain HTTP on localhost).</summary>
[Collection(ApiHostCollection.Name)]
public sealed class CookiePolicyTests
{
    private static async Task<string> SignInPageCookiesAsync(ApiTestHost host, bool https)
    {
        var res = await host.CreateClient(https).GetAsync("/Account/Login");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        return string.Join("\n", res.Headers.GetValues("Set-Cookie"));
    }

    [Fact]
    public async Task Cookies_require_https_when_configured()
    {
        using var host = new ApiTestHost(new Dictionary<string, string?> { ["Cookies:RequireHttps"] = "true" });

        var cookies = await SignInPageCookiesAsync(host, https: true);

        cookies.Should().Contain("__Host-MyGroceriesAntiforgery");
        cookies.Should().ContainEquivalentOf("secure");
    }

    [Fact]
    public async Task Cookies_are_not_secure_when_https_is_not_required()
    {
        using var host = new ApiTestHost(new Dictionary<string, string?> { ["Cookies:RequireHttps"] = "false" });

        var cookies = await SignInPageCookiesAsync(host, https: false);

        cookies.Should().Contain(".AspNetCore.Antiforgery.MyGroceries");
        cookies.Should().NotContainEquivalentOf("secure");
    }

    [Fact]
    public async Task Cookies_default_to_secure_in_production()
    {
        using var host = new ApiTestHost(environment: "Production");

        var cookies = await SignInPageCookiesAsync(host, https: true);

        cookies.Should().Contain("__Host-MyGroceriesAntiforgery");
        cookies.Should().ContainEquivalentOf("secure");
    }
}

/// <summary>Behind a TLS-terminating proxy the app sees plain HTTP and relies on X-Forwarded-Proto.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class ForwardedHeadersTests
{
    [Fact]
    public async Task Behind_a_tls_proxy_the_production_sign_in_page_renders_with_a_secure_cookie()
    {
        using var host = new ApiTestHost(environment: "Production");
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var res = await client.GetAsync("/Account/Login");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var cookies = string.Join(", ", res.Headers.GetValues("Set-Cookie"));
        cookies.Should().Contain("__Host-MyGroceriesAntiforgery");
        cookies.Should().ContainEquivalentOf("secure");
    }

    [Fact]
    public async Task Over_plain_http_without_the_proxy_header_the_production_sign_in_page_fails()
    {
        // Documents what the README warns about: Secure-only cookies need an HTTPS request.
        using var host = new ApiTestHost(environment: "Production");

        var res = await host.CreateClient().GetAsync("/Account/Login");

        res.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }
}
