using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Account;

/// <summary>Signing up, signing in and signing out through the server-rendered account pages.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class AccountPagesTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    [InlineData("/Account/Lockout")]
    [InlineData("/Account/AccessDenied")]
    [InlineData("/Error")]
    public async Task Anonymous_account_pages_render(string path)
    {
        var res = await Host.CreateClient().GetAsync(path);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Registering_signs_the_new_account_in_and_lands_on_home()
    {
        var email = ApiTestHost.NewEmail();
        var client = Host.CreateClient();

        var register = await AccountForms.RegisterAsync(client, email);

        register.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(register).Should().Be("/");
        var me = await client.GetFromJsonAsync<MeResponse>("/api/me");
        me!.Email.Should().Be(email);
    }

    [Fact]
    public async Task Signing_in_with_the_password_lands_on_home()
    {
        var email = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(Host.CreateClient(), email);
        // A fresh client has no cookie, so this proves the sign-in form itself works.
        var client = Host.CreateClient();

        var signIn = await AccountForms.SignInAsync(client, email);

        signIn.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(signIn).Should().Be("/");
        (await client.GetFromJsonAsync<MeResponse>("/api/me"))!.Email.Should().Be(email);
    }

    [Fact]
    public async Task A_wrong_password_is_refused()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);
        var client = Host.CreateClient();

        var signIn = await AccountForms.SignInAsync(client, email, "Wr0ng!Passw0rd");

        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        (await signIn.Content.ReadAsStringAsync()).Should().Contain("Invalid sign-in attempt");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Registering_an_email_that_already_has_an_account_is_refused()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);

        var register = await AccountForms.RegisterAsync(Host.CreateClient(), email);

        register.StatusCode.Should().Be(HttpStatusCode.OK);
        (await register.Content.ReadAsStringAsync()).Should().Contain("is already taken");
    }

    [Theory]
    [InlineData("//evil.com")]
    [InlineData("https://evil.com")]
    [InlineData("/\\evil.com")]
    [InlineData("\\evil.com")]
    [InlineData("http:evil.com")]
    public async Task Sign_in_ignores_an_off_site_return_url(string returnUrl)
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);

        var signIn = await AccountForms.SignInAsync(Host.CreateClient(), email,
            path: "/Account/Login?ReturnUrl=" + Uri.EscapeDataString(returnUrl));

        signIn.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = signIn.Headers.Location!;
        if (location.IsAbsoluteUri)
            location.Host.Should().Be("localhost", "a sign-in redirect must stay on this site");
        AccountForms.LocationPath(signIn).Should().Be("/");
    }

    [Fact]
    public async Task Sign_in_honours_a_local_return_url()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);

        var signIn = await AccountForms.SignInAsync(Host.CreateClient(), email,
            path: "/Account/Login?ReturnUrl=" + Uri.EscapeDataString("/products"));

        AccountForms.LocationPath(signIn).Should().Be("/products");
    }

    [Fact]
    public async Task Signing_out_ends_the_session()
    {
        var client = await Host.SignedInClientAsync();
        // The same call the client makes: the antiforgery token as a form field, back to the sign-in page.
        var token = await ApiTestHost.GetCsrfTokenAsync(client);

        var res = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["returnUrl"] = "/Account/Login",
        }));

        res.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(res).Should().Be("/Account/Login");
        res.Headers.GetValues("Set-Cookie").Should().Contain(c =>
            c.StartsWith(".AspNetCore.Identity.Application=;") && c.Contains("expires=Thu, 01 Jan 1970"));
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_out_without_the_antiforgery_token_is_refused()
    {
        var client = await Host.SignedInClientAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); // the antiforgery cookie stays

        var res = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["returnUrl"] = "/Account/Login",
        }));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_sign_in_page_offers_sign_up_while_registration_is_open()
    {
        var html = await Host.CreateClient().GetStringAsync("/Account/Login");

        html.Should().Contain("Account/Register");
    }

    private sealed record MeResponse(string Email);
}
