using System.Net;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Account;

/// <summary>The host's <c>Registration:Mode</c> setting: <c>Open</c> (the default) or <c>Closed</c>.</summary>
public sealed class ClosedRegistrationHostFixture : IDisposable
{
    public ApiTestHost Host { get; } = new(new Dictionary<string, string?> { ["Registration:Mode"] = "Closed" });

    public void Dispose() => Host.Dispose();
}

[Collection(ApiHostCollection.Name)]
public sealed class RegistrationModeTests(ClosedRegistrationHostFixture fixture) : IClassFixture<ClosedRegistrationHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    [Fact]
    public async Task With_registration_closed_the_sign_up_page_says_so_and_offers_no_form()
    {
        var res = await Host.CreateClient().GetAsync("/Account/Register");

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await res.Content.ReadAsStringAsync();
        html.Should().Contain("Registration is closed");
        html.Should().NotContain("Input.Password");
    }

    [Fact]
    public async Task With_registration_closed_the_sign_in_page_hides_the_sign_up_link()
    {
        var html = await Host.CreateClient().GetStringAsync("/Account/Login");

        html.Should().NotContain("Account/Register");
    }

    [Fact]
    public async Task With_registration_closed_a_posted_sign_up_creates_no_account()
    {
        var email = ApiTestHost.NewEmail();
        var client = Host.CreateClient();
        // The page has no form to copy, so post the sign-up fields with a token taken from the sign-in page.
        var fields = AccountForms.HiddenFields(await client.GetStringAsync("/Account/Login"));
        fields["_handler"] = "register";
        fields["Input.Email"] = email;
        fields["Input.Password"] = AccountForms.Password;
        fields["Input.ConfirmPassword"] = AccountForms.Password;

        var res = await client.PostAsync("/Account/Register", new FormUrlEncodedContent(fields));

        res.StatusCode.Should().NotBe(HttpStatusCode.Redirect);
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var signIn = await AccountForms.SignInAsync(Host.CreateClient(), email);
        signIn.StatusCode.Should().Be(HttpStatusCode.OK, "no account was created, so signing in fails");
    }

    [Fact]
    public void An_unknown_registration_mode_stops_the_app_at_startup()
    {
        using var host = new ApiTestHost(new Dictionary<string, string?> { ["Registration:Mode"] = "Sometimes" });

        var start = () => host.CreateClient();

        start.Should().Throw<InvalidOperationException>().WithMessage("*Sometimes*");
    }

    [Fact]
    public async Task With_registration_closed_existing_accounts_still_sign_in()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);

        var signIn = await AccountForms.SignInAsync(Host.CreateClient(), email);

        signIn.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(signIn).Should().Be("/");
    }
}
