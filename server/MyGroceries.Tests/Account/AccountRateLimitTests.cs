using System.Net;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Account;

/// <summary>
/// Sign-up, Forgot password and Resend confirmation each mail someone, so one client (by IP, as the reverse proxy
/// forwards it) may post them only a few times per window. Past that it gets a friendly "try again later" page that
/// says nothing about any account.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class AccountRateLimitTests
{
    private const string TooMany = "Too many attempts from this device";

    private static ApiTestHost LimitedHost() => new(new Dictionary<string, string?>(ApiTestHost.SmtpSettings)
    {
        ["AccountRateLimit:PermitLimit"] = "5",
    });

    private static HttpClient From(ApiTestHost host, string ip)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", ip);
        return client;
    }

    private static Task<HttpResponseMessage> ForgotPasswordAsync(HttpClient client, string email) =>
        AccountForms.SubmitAsync(client, "/Account/ForgotPassword", "forgot-password", new() { ["Input.Email"] = email });

    private static Task<HttpResponseMessage> ResendConfirmationAsync(HttpClient client, string email) =>
        AccountForms.SubmitAsync(client, "/Account/ResendEmailConfirmation", "resend-email-confirmation", new() { ["Input.Email"] = email });

    [Fact]
    public async Task A_sixth_post_from_one_client_within_ten_minutes_gets_a_friendly_429_whatever_the_email()
    {
        using var host = LimitedHost();
        var known = ApiTestHost.NewEmail();
        await host.CreateAccountAsync(known);
        var client = From(host, "203.0.113.7");

        for (var i = 0; i < 5; i++)
            (await ForgotPasswordAsync(client, ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.OK);
        var forKnown = await ForgotPasswordAsync(client, known);
        var forUnknown = await ForgotPasswordAsync(client, ApiTestHost.NewEmail());

        forKnown.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        forUnknown.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        var page = await forKnown.Content.ReadAsStringAsync();
        page.Should().Contain(TooMany);
        page.Should().Be(await forUnknown.Content.ReadAsStringAsync());
        (await host.Mail.SentToAsync(known)).Should().BeEmpty();
    }

    [Fact]
    public async Task Register_Forgot_password_and_Resend_share_one_clients_budget_and_the_pages_still_open()
    {
        using var host = LimitedHost();
        var client = From(host, "203.0.113.8");

        for (var i = 0; i < 2; i++)
            (await AccountForms.RegisterAsync(client, ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.OK);
        for (var i = 0; i < 2; i++)
            (await ForgotPasswordAsync(client, ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ResendConfirmationAsync(client, ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.OK);

        (await AccountForms.RegisterAsync(client, ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await ResendConfirmationAsync(client, ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await client.GetAsync("/Account/ForgotPassword")).StatusCode.Should().Be(HttpStatusCode.OK, "only the posts are limited");
        AccountForms.LocationPath(await AccountForms.SignInAsync(client, await AccountAsync(host))).Should().Be("/", "signing in is not limited");
    }

    [Fact]
    public async Task Each_client_behind_the_proxy_has_its_own_budget()
    {
        using var host = LimitedHost();
        var first = From(host, "203.0.113.9");
        for (var i = 0; i < 5; i++)
            await ForgotPasswordAsync(first, ApiTestHost.NewEmail());
        (await ForgotPasswordAsync(first, ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        (await ForgotPasswordAsync(From(host, "198.51.100.4"), ApiTestHost.NewEmail())).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<string> AccountAsync(ApiTestHost host)
    {
        var email = ApiTestHost.NewEmail();
        await host.CreateAccountAsync(email);
        return email;
    }
}
