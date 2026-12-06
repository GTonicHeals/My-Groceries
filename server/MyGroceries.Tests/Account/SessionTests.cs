using System.Net;
using FluentAssertions;
using Microsoft.Net.Http.Headers;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Account;

/// <summary>The sign-in cookie lasts 30 days and slides: each use renews it. Driven by the fake clock.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class SessionTests : IDisposable
{
    private const string AuthCookie = ".AspNetCore.Identity.Application";

    // Each test moves the clock, so each gets its own host.
    private readonly ApiTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static DateTimeOffset? AuthCookieExpiry(HttpResponseMessage res) =>
        res.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Select(c => SetCookieHeaderValue.Parse(c)).SingleOrDefault(c => c.Name == AuthCookie)?.Expires
            : null;

    [Fact]
    public async Task Signing_in_issues_a_cookie_that_lasts_30_days()
    {
        var email = ApiTestHost.NewEmail();
        await _host.CreateAccountAsync(email);

        var signIn = await AccountForms.SignInAsync(_host.CreateClient(), email);

        AuthCookieExpiry(signIn).Should().Be(_host.Clock.Now.AddDays(30));
    }

    [Fact]
    public async Task Using_the_app_renews_the_session_for_another_30_days()
    {
        var client = await _host.SignedInClientAsync();
        _host.Clock.Advance(TimeSpan.FromDays(20));

        var res = await client.GetAsync("/api/me");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        AuthCookieExpiry(res).Should().Be(_host.Clock.Now.AddDays(30));
        _host.Clock.Advance(TimeSpan.FromDays(20));
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.OK,
            "40 days after signing in, but only 20 after last using the app");
    }

    [Fact]
    public async Task A_session_unused_for_more_than_30_days_has_expired()
    {
        var client = await _host.SignedInClientAsync();
        _host.Clock.Advance(TimeSpan.FromDays(31));

        var res = await client.GetAsync("/api/me");

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
