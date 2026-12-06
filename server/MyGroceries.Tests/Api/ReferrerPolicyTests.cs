using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>
/// Every response tells the browser to send no Referer: a reset link carries its token in the address
/// (<c>/Account/ResetPassword?code=…</c>), which must never reach another site through a link or an asset.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class ReferrerPolicyTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/ResetPassword?code=abc")]
    [InlineData("/api/me")]
    [InlineData("/api/antiforgery/token")]
    [InlineData("/receipts")]
    [InlineData("/no-such-file.png")]
    public async Task Every_response_sends_no_referrer(string path)
    {
        var res = await fixture.Host.CreateClient().GetAsync(path);

        res.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
    }

    [Fact]
    public async Task A_reset_link_page_sends_no_referrer_with_email_on()
    {
        using var host = new ApiTestHost(ApiTestHost.SmtpSettings);

        var res = await host.CreateClient().GetAsync("/Account/ResetPassword?code=abc");

        res.EnsureSuccessStatusCode();
        res.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
    }
}
