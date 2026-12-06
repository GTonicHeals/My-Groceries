using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Net.Http.Headers;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Account;

/// <summary>
/// Passkeys: adding, renaming and removing them on the passkeys page, and signing in with one. The WebAuthn
/// ceremony runs for real against <see cref="FakeAuthenticator"/>, standing in for the browser and the device.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class PasskeyTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private const string PasskeysPage = "/Account/Manage/Passkeys";
    private const string CreationOptions = "/Account/Manage/Passkeys/CreationOptions";
    private const string RequestOptions = "/Account/PasskeyRequestOptions";

    private ApiTestHost Host => fixture.Host;

    // --- Management page -------------------------------------------------------------------------------

    [Fact]
    public async Task The_passkeys_page_needs_a_signed_in_user()
    {
        var res = await Host.CreateClient().GetAsync(PasskeysPage);

        res.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(res).Should().Be("/Account/Login");
    }

    [Fact]
    public async Task A_new_account_has_no_passkeys_and_can_add_one()
    {
        var client = await Host.SignedInClientAsync();

        var html = await client.GetStringAsync(PasskeysPage);

        html.Should().Contain("You have no passkeys yet");
        html.Should().Contain("action=\"/Account/Manage/Passkeys/Add\"");
    }

    [Fact]
    public async Task Adding_a_passkey_lists_it_with_its_name_and_creation_date()
    {
        var client = await Host.SignedInClientAsync();
        using var device = new FakeAuthenticator();

        var add = await AddPasskeyAsync(client, device, "Kitchen phone");

        add.StatusCode.Should().Be(HttpStatusCode.Redirect);
        add.Headers.Location!.OriginalString.Should().Be(PasskeysPage + "?status=Added");
        var html = await client.GetStringAsync(add.Headers.Location.OriginalString);
        html.Should().Contain("Passkey added.");
        html.Should().Contain("Kitchen phone");
        html.Should().Contain(Host.Clock.Now.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture));
        html.Should().Contain($"/Account/Manage/Passkeys/{device.Id}/Rename");
    }

    [Fact]
    public async Task The_add_form_suggests_a_name_from_the_browser_and_device()
    {
        var client = await Host.SignedInClientAsync();
        var page = new HttpRequestMessage(HttpMethod.Get, PasskeysPage);
        page.Headers.UserAgent.ParseAdd(
            "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1");

        var html = await (await client.SendAsync(page)).Content.ReadAsStringAsync();

        Regex.Match(html, "<input[^>]*name=\"Name\"[^>]*>").Value.Should().Contain("value=\"Safari on iPhone\"");
    }

    [Fact]
    public async Task A_passkey_added_without_a_name_gets_the_suggested_one()
    {
        var client = await Host.SignedInClientAsync();
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        using var device = new FakeAuthenticator();

        await AddPasskeyAsync(client, device, "  ");

        (await client.GetStringAsync(PasskeysPage)).Should().Contain("Chrome on Windows");
    }

    [Fact]
    public async Task Each_device_can_add_its_own_passkey()
    {
        var client = await Host.SignedInClientAsync();
        using var phone = new FakeAuthenticator();
        using var laptop = new FakeAuthenticator();

        await AddPasskeyAsync(client, phone, "Phone");
        await AddPasskeyAsync(client, laptop, "Laptop");

        var html = await client.GetStringAsync(PasskeysPage);
        html.Should().Contain("Phone").And.Contain("Laptop");
        html.Should().Contain(phone.Id).And.Contain(laptop.Id);
    }

    [Fact]
    public async Task A_credential_that_fails_the_ceremony_is_not_added()
    {
        var client = await Host.SignedInClientAsync();
        using var device = new FakeAuthenticator(origin: "https://elsewhere.example");

        var add = await AddPasskeyAsync(client, device, "Phishing victim");

        add.Headers.Location!.OriginalString.Should().Be(PasskeysPage + "?status=AddFailed");
        var html = await client.GetStringAsync(add.Headers.Location.OriginalString);
        html.Should().Contain("Error: The passkey could not be added.");
        html.Should().NotContain("Phishing victim");
    }

    [Fact]
    public async Task Renaming_a_passkey_shows_the_new_name()
    {
        var client = await Host.SignedInClientAsync();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(client, device, "Old name");

        var rename = await PostPageFormAsync(client, $"/Account/Manage/Passkeys/{device.Id}/Rename", new() { ["Name"] = "Work laptop" });

        rename.Headers.Location!.OriginalString.Should().Be(PasskeysPage + "?status=Renamed");
        var html = await client.GetStringAsync(PasskeysPage);
        html.Should().Contain("Work laptop").And.NotContain("Old name");
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("This name is far too long to be a sensible passkey name because it goes on and on and on past the limit")]
    public async Task A_passkey_name_must_be_1_to_100_characters(string name)
    {
        var client = await Host.SignedInClientAsync();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(client, device, "Phone");

        var rename = await PostPageFormAsync(client, $"/Account/Manage/Passkeys/{device.Id}/Rename", new() { ["Name"] = name });

        rename.Headers.Location!.OriginalString.Should().Be(PasskeysPage + "?status=InvalidName");
        var html = await client.GetStringAsync(rename.Headers.Location.OriginalString);
        html.Should().Contain("Error: A passkey name must be 1 to 100 characters.");
        html.Should().Contain("Phone");
    }

    [Fact]
    public async Task Removing_the_last_passkey_is_allowed_and_the_password_still_signs_in()
    {
        var email = ApiTestHost.NewEmail();
        var client = await Host.SignedInClientAsync(email);
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(client, device, "Only passkey");

        var remove = await PostPageFormAsync(client, $"/Account/Manage/Passkeys/{device.Id}/Remove", []);

        remove.Headers.Location!.OriginalString.Should().Be(PasskeysPage + "?status=Removed");
        var html = await client.GetStringAsync(PasskeysPage);
        html.Should().Contain("You have no passkeys yet").And.NotContain("Only passkey");
        var signIn = await AccountForms.SignInAsync(Host.CreateClient(), email);
        AccountForms.LocationPath(signIn).Should().Be("/");
    }

    [Fact]
    public async Task An_unknown_passkey_id_is_not_found()
    {
        var client = await Host.SignedInClientAsync();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(client, device, "Phone");

        var rename = await PostPageFormAsync(client, "/Account/Manage/Passkeys/not-base64!/Rename", new() { ["Name"] = "X" });
        var remove = await PostPageFormAsync(client, "/Account/Manage/Passkeys/AAAAAAAAAAAAAAAAAAAAAA/Remove", []);

        rename.StatusCode.Should().Be(HttpStatusCode.NotFound);
        remove.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // --- Isolation -------------------------------------------------------------------------------------

    [Fact]
    public async Task Another_accounts_passkey_cannot_be_seen_renamed_or_removed()
    {
        var (alice, bob) = await Host.TwoAccountsAsync();
        using var alicesPhone = new FakeAuthenticator();
        await AddPasskeyAsync(alice, alicesPhone, "Alice phone");

        var bobsPage = await bob.GetStringAsync(PasskeysPage);
        var rename = await PostPageFormAsync(bob, $"/Account/Manage/Passkeys/{alicesPhone.Id}/Rename", new() { ["Name"] = "Bob's now" });
        var remove = await PostPageFormAsync(bob, $"/Account/Manage/Passkeys/{alicesPhone.Id}/Remove", []);

        bobsPage.Should().NotContain("Alice phone").And.NotContain(alicesPhone.Id);
        rename.StatusCode.Should().Be(HttpStatusCode.NotFound);
        remove.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await alice.GetStringAsync(PasskeysPage)).Should().Contain("Alice phone");
    }

    // --- Auth and antiforgery on every passkey endpoint ------------------------------------------------

    [Fact]
    public async Task Creation_options_need_a_signed_in_user()
    {
        var anonymous = Host.CreateClient();
        var token = FormToken(await anonymous.GetStringAsync("/Account/Login"));

        var res = await anonymous.SendAsync(WithToken(new HttpRequestMessage(HttpMethod.Post, CreationOptions), token));

        res.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(res).Should().Be("/Account/Login");
    }

    [Fact]
    public async Task Creation_options_need_the_antiforgery_token()
    {
        var client = await Host.SignedInClientAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        var res = await client.PostAsync(CreationOptions, null);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Creation_options_name_the_signed_in_user_and_this_host()
    {
        var email = ApiTestHost.NewEmail();
        var client = await Host.SignedInClientAsync(email);

        var res = await client.PostAsync(CreationOptions, null);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var options = await res.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonNode>();
        ((string?)options!["user"]!["name"]).Should().Be(email);
        ((string?)options["rp"]!["id"]).Should().Be("localhost");
    }

    [Fact]
    public async Task The_relying_party_can_be_set_in_configuration()
    {
        using var host = new ApiTestHost(new Dictionary<string, string?> { ["Passkeys:ServerDomain"] = "groceries.example.ts.net" });
        var client = await host.SignedInClientAsync();

        var options = await (await client.PostAsync(CreationOptions, null)).Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonNode>();

        ((string?)options!["rp"]!["id"]).Should().Be("groceries.example.ts.net");
    }

    [Fact]
    public async Task Adding_a_passkey_needs_a_signed_in_user()
    {
        var anonymous = Host.CreateClient();
        var token = FormToken(await anonymous.GetStringAsync("/Account/Login"));

        var res = await anonymous.PostAsync("/Account/Manage/Passkeys/Add", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["CredentialJson"] = "{}",
            ["Name"] = "X",
        }));

        res.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(res).Should().Be("/Account/Login");
    }

    [Theory]
    [InlineData("/Account/Manage/Passkeys/Add")]
    [InlineData("/Account/Manage/Passkeys/{id}/Rename")]
    [InlineData("/Account/Manage/Passkeys/{id}/Remove")]
    public async Task Passkey_changes_need_the_antiforgery_token(string path)
    {
        var client = await Host.SignedInClientAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var device = new FakeAuthenticator();

        var res = await client.PostAsync(path.Replace("{id}", device.Id), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["CredentialJson"] = "{}",
            ["Name"] = "X",
        }));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Request_options_need_the_antiforgery_token()
    {
        var res = await Host.CreateClient().PostAsync(RequestOptions, null);

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // --- Signing in ------------------------------------------------------------------------------------

    [Fact]
    public async Task The_sign_in_page_offers_a_passkey_and_a_password()
    {
        var html = await Host.CreateClient().GetStringAsync("/Account/Login");

        html.Should().Contain("type=\"password\"");
        html.Should().Contain("Sign in with a passkey");
        html.Should().Contain("passkeys.js");
    }

    [Fact]
    public async Task Signing_in_with_a_passkey_lands_on_home_for_30_days()
    {
        var email = ApiTestHost.NewEmail();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(await Host.SignedInClientAsync(email), device, "Phone");
        var client = Host.CreateClient();

        var signIn = await PasskeySignInAsync(client, device);

        signIn.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(signIn).Should().Be("/");
        signIn.Headers.GetValues("Set-Cookie").Select(c => SetCookieHeaderValue.Parse(c))
            .Single(c => c.Name == ".AspNetCore.Identity.Application").Expires
            .Should().Be(Host.Clock.Now.AddDays(30));
        (await client.GetFromJsonAsync<MeResponse>("/api/me"))!.Email.Should().Be(email);
    }

    [Fact]
    public async Task A_removed_passkey_no_longer_signs_in()
    {
        var owner = await Host.SignedInClientAsync();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(owner, device, "Lost phone");
        await PostPageFormAsync(owner, $"/Account/Manage/Passkeys/{device.Id}/Remove", []);
        var client = Host.CreateClient();

        var signIn = await PasskeySignInAsync(client, device);

        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        (await signIn.Content.ReadAsStringAsync()).Should().Contain("Error: Invalid sign-in attempt.");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Request_options_for_an_anonymous_visitor_name_no_credentials()
    {
        var client = Host.CreateClient();
        var token = FormToken(await client.GetStringAsync("/Account/Login"));

        var options = System.Text.Json.Nodes.JsonNode.Parse(await PostOptionsAsync(client, RequestOptions, token))!;

        (options["allowCredentials"]?.AsArray() ?? []).Should().BeEmpty(
            "listing credentials would reveal which passkeys exist");
    }

    [Fact]
    public async Task A_passkey_signed_for_another_origin_does_not_sign_in()
    {
        var email = ApiTestHost.NewEmail();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(await Host.SignedInClientAsync(email), device, "Phone");
        device.Origin = "https://groceries.example.evil";
        var client = Host.CreateClient();

        var signIn = await PasskeySignInAsync(client, device);

        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        (await signIn.Content.ReadAsStringAsync()).Should().Contain("Error: Invalid sign-in attempt.");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_locked_out_account_signing_in_with_a_passkey_goes_to_the_lockout_page()
    {
        var email = ApiTestHost.NewEmail();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(await Host.SignedInClientAsync(email), device, "Phone");
        for (var i = 0; i < 5; i++)
            await AccountForms.SignInAsync(Host.CreateClient(), email, "Wr0ng!Passw0rd");
        var client = Host.CreateClient();

        var signIn = await PasskeySignInAsync(client, device);

        signIn.StatusCode.Should().Be(HttpStatusCode.Redirect);
        AccountForms.LocationPath(signIn).Should().Be("/Account/Lockout");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_in_with_a_passkey_clears_earlier_failed_password_attempts()
    {
        var email = ApiTestHost.NewEmail();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(await Host.SignedInClientAsync(email), device, "Phone");
        for (var i = 0; i < 4; i++)
            await AccountForms.SignInAsync(Host.CreateClient(), email, "Wr0ng!Passw0rd");

        await PasskeySignInAsync(Host.CreateClient(), device);
        var oneMoreWrong = await AccountForms.SignInAsync(Host.CreateClient(), email, "Wr0ng!Passw0rd");

        oneMoreWrong.StatusCode.Should().Be(HttpStatusCode.OK, "a fifth wrong password in a row would lock the account");
        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), email)).Should().Be("/");
    }

    [Fact]
    public async Task With_smtp_an_unconfirmed_account_cannot_sign_in_with_a_passkey()
    {
        using var host = new ApiTestHost(ApiTestHost.SmtpSettings);
        var email = ApiTestHost.NewEmail();
        using var device = new FakeAuthenticator();
        await AddPasskeyAsync(await host.SignedInClientAsync(email), device, "Phone");
        await host.SetEmailConfirmedAsync(email, false);
        var client = host.CreateClient();

        var signIn = await PasskeySignInAsync(client, device);

        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        (await signIn.Content.ReadAsStringAsync()).Should().Contain("Error: Confirm your email before signing in.");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // --- Helpers: what the browser and passkeys.js do -------------------------------------------------

    /// <summary>
    /// The add ceremony: open the passkeys page, fetch creation options, let the device create the passkey and
    /// post it with the add form.
    /// </summary>
    private static async Task<HttpResponseMessage> AddPasskeyAsync(HttpClient client, FakeAuthenticator device, string name)
    {
        var html = await client.GetStringAsync(PasskeysPage);
        var options = await PostOptionsAsync(client, CreationOptions, FormToken(html));
        return await PostFormAsync(client, html, "/Account/Manage/Passkeys/Add", new()
        {
            ["CredentialJson"] = device.Create(options),
            ["Name"] = name,
        });
    }

    /// <summary>The sign-in ceremony: open the sign-in page, fetch request options, let the device sign them and
    /// post the result with the sign-in form.</summary>
    private static async Task<HttpResponseMessage> PasskeySignInAsync(HttpClient client, FakeAuthenticator device)
    {
        var html = await client.GetStringAsync("/Account/Login");
        var options = await PostOptionsAsync(client, RequestOptions, FormToken(html));
        var form = AccountForms.FormHiddenFields(html, "login");
        form["Input.PasskeyCredentialJson"] = device.Get(options);
        return await client.PostAsync("/Account/Login", new FormUrlEncodedContent(form));
    }

    private static async Task<string> PostOptionsAsync(HttpClient client, string path, string token)
    {
        var res = await client.SendAsync(WithToken(new HttpRequestMessage(HttpMethod.Post, path), token));
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadAsStringAsync();
    }

    /// <summary>Opens the passkeys page and submits its form whose action is <paramref name="action"/>.</summary>
    private static async Task<HttpResponseMessage> PostPageFormAsync(HttpClient client, string action, Dictionary<string, string> fields)
    {
        var html = await client.GetStringAsync(PasskeysPage);
        // A form for another account's (or an unknown) passkey is not on the page: post with the add form's token.
        return await PostFormAsync(client, html, action, fields);
    }

    private static Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string html, string action, Dictionary<string, string> fields)
    {
        var body = new Dictionary<string, string> { ["__RequestVerificationToken"] = FormToken(html) };
        foreach (var (k, v) in fields)
            body[k] = v;
        return client.PostAsync(action, new FormUrlEncodedContent(body));
    }

    /// <summary>The page's request token in the header, as passkeys.js sends it (it wins over a client default).</summary>
    private static HttpRequestMessage WithToken(HttpRequestMessage request, string token)
    {
        request.Headers.Add("X-CSRF-TOKEN", token);
        return request;
    }

    private static string FormToken(string html) =>
        AccountForms.HiddenFields(html)["__RequestVerificationToken"];

    private sealed record MeResponse(string Email);
}
