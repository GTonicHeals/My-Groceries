using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Account;

/// <summary>A host with SMTP configured (<c>Email:Smtp:Host</c>); <see cref="ApiTestHost.Mail"/> captures the mail.</summary>
public sealed class SmtpHostFixture : IDisposable
{
    public ApiTestHost Host { get; } = new(ApiTestHost.SmtpSettings);

    public void Dispose() => Host.Dispose();
}

/// <summary>
/// With SMTP configured: a new account confirms its email before it can sign in, and a forgotten password is reset
/// through a link sent by email.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class EmailWithSmtpTests(SmtpHostFixture fixture) : IClassFixture<SmtpHostFixture>
{
    private const string NewPassword = "N3w!Passw0rd-x";

    private ApiTestHost Host => fixture.Host;

    // --- Confirming the email --------------------------------------------------------------------------

    [Fact]
    public async Task Registering_sends_a_confirmation_link_and_does_not_sign_in()
    {
        var email = ApiTestHost.NewEmail();
        var client = Host.CreateClient();

        var register = await AccountForms.RegisterAsync(client, email);

        register.StatusCode.Should().Be(HttpStatusCode.OK);
        (await register.Content.ReadAsStringAsync()).Should().Contain("Check your email");
        (await Host.Mail.SentToAsync(email)).Should().ContainSingle().Which.Kind.Should().Be(EmailKind.Confirmation);
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_unconfirmed_account_cannot_sign_in_and_is_told_to_confirm()
    {
        var email = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(Host.CreateClient(), email);
        var client = Host.CreateClient();

        var signIn = await AccountForms.SignInAsync(client, email);

        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        (await signIn.Content.ReadAsStringAsync()).Should().Contain("Error: Confirm your email before signing in.");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Following_the_confirmation_link_lets_the_account_sign_in()
    {
        var email = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(Host.CreateClient(), email);
        var client = Host.CreateClient();

        var confirm = await client.GetAsync(OnThisHost(await Host.Mail.LatestLinkAsync(email, EmailKind.Confirmation)));

        confirm.StatusCode.Should().Be(HttpStatusCode.OK);
        (await confirm.Content.ReadAsStringAsync()).Should().Contain("Email confirmed");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized,
            "the link confirms the email but does not sign anyone in");
        var signIn = await AccountForms.SignInAsync(client, email);
        AccountForms.LocationPath(signIn).Should().Be("/");
        (await client.GetFromJsonAsync<MeResponse>("/api/me"))!.Email.Should().Be(email);
    }

    [Fact]
    public async Task A_tampered_confirmation_link_confirms_nothing()
    {
        var email = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(Host.CreateClient(), email);
        var link = await Host.Mail.LatestLinkAsync(email, EmailKind.Confirmation);

        var confirm = await Host.CreateClient().GetAsync(OnThisHost(link.Replace("code=", "code=AAAA")));

        (await confirm.Content.ReadAsStringAsync()).Should().Contain("Error: This confirmation link is not valid.");
        var signIn = await AccountForms.SignInAsync(Host.CreateClient(), email);
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Resending_the_confirmation_sends_a_new_link_that_works()
    {
        var email = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(Host.CreateClient(), email);

        await Host.Mail.SentToAsync(email);
        Host.Clock.Advance(MailCooldown);

        var resend = await ResendConfirmationAsync(Host.CreateClient(), email);

        (await resend.Content.ReadAsStringAsync()).Should().Contain(ResendReply);
        (await Host.Mail.SentToAsync(email)).Should().HaveCount(2).And.OnlyContain(m => m.Kind == EmailKind.Confirmation);
        await Host.CreateClient().GetAsync(OnThisHost(await Host.Mail.LatestLinkAsync(email, EmailKind.Confirmation)));
        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), email)).Should().Be("/");
    }

    [Fact]
    public async Task Resending_to_an_unknown_email_gives_the_same_reply_and_sends_nothing()
    {
        var known = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(known, emailConfirmed: false);
        var unknown = ApiTestHost.NewEmail();

        var forKnown = await ResendConfirmationAsync(Host.CreateClient(), known);
        var forUnknown = await ResendConfirmationAsync(Host.CreateClient(), unknown);

        forUnknown.StatusCode.Should().Be(HttpStatusCode.OK).And.Be(forKnown.StatusCode);
        (await forUnknown.Content.ReadAsStringAsync()).Should().Contain(ResendReply);
        Reply(await forUnknown.Content.ReadAsStringAsync()).Should().Be(Reply(await forKnown.Content.ReadAsStringAsync()));
        (await Host.Mail.SentToAsync(unknown)).Should().BeEmpty();
        (await Host.Mail.SentToAsync(known)).Should().ContainSingle();
    }

    [Fact]
    public async Task The_sign_in_page_links_to_password_reset_and_resending_the_confirmation()
    {
        var html = await Host.CreateClient().GetStringAsync("/Account/Login");

        html.Should().Contain("href=\"Account/ForgotPassword\"");
        html.Should().Contain("href=\"Account/ResendEmailConfirmation\"");
    }

    // --- Resetting a forgotten password ----------------------------------------------------------------

    [Fact]
    public async Task A_password_can_be_reset_through_the_emailed_link()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);

        var forgot = await ForgotPasswordAsync(Host.CreateClient(), email);
        (await forgot.Content.ReadAsStringAsync()).Should().Contain(ForgotReply);
        var reset = await ResetPasswordAsync(Host.CreateClient(), await Host.Mail.LatestLinkAsync(email, EmailKind.PasswordReset), email);

        reset.StatusCode.Should().Be(HttpStatusCode.OK);
        (await reset.Content.ReadAsStringAsync()).Should().Contain("Your password has been reset.");
        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), email, NewPassword)).Should().Be("/");
        (await AccountForms.SignInAsync(Host.CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.OK,
            "the old password no longer signs in");
    }

    [Fact]
    public async Task Resetting_by_email_unlocks_a_locked_out_account()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);
        for (var i = 0; i < 5; i++)
            await AccountForms.SignInAsync(Host.CreateClient(), email, "Wr0ng!Passw0rd");
        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), email)).Should().Be("/Account/Lockout");
        await ForgotPasswordAsync(Host.CreateClient(), email);

        await ResetPasswordAsync(Host.CreateClient(), await Host.Mail.LatestLinkAsync(email, EmailKind.PasswordReset), email);

        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), email, NewPassword)).Should().Be("/");
    }

    [Fact]
    public async Task Resetting_by_email_clears_earlier_failed_password_attempts()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);
        for (var i = 0; i < 4; i++)
            await AccountForms.SignInAsync(Host.CreateClient(), email, "Wr0ng!Passw0rd");
        await ForgotPasswordAsync(Host.CreateClient(), email);

        await ResetPasswordAsync(Host.CreateClient(), await Host.Mail.LatestLinkAsync(email, EmailKind.PasswordReset), email);
        var oneMoreWrong = await AccountForms.SignInAsync(Host.CreateClient(), email, "Wr0ng!Passw0rd");

        oneMoreWrong.StatusCode.Should().Be(HttpStatusCode.OK, "a fifth wrong password in a row would lock the account");
        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), email, NewPassword)).Should().Be("/");
    }

    [Fact]
    public async Task Forgot_password_for_an_unknown_email_gives_the_same_reply_and_sends_nothing()
    {
        var known = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(known);
        var unknown = ApiTestHost.NewEmail();

        var forKnown = await ForgotPasswordAsync(Host.CreateClient(), known);
        var forUnknown = await ForgotPasswordAsync(Host.CreateClient(), unknown);

        forUnknown.StatusCode.Should().Be(HttpStatusCode.OK).And.Be(forKnown.StatusCode);
        Reply(await forUnknown.Content.ReadAsStringAsync()).Should().Be(Reply(await forKnown.Content.ReadAsStringAsync()));
        (await Host.Mail.SentToAsync(unknown)).Should().BeEmpty();
        (await Host.Mail.SentToAsync(known)).Should().ContainSingle();
    }

    [Fact]
    public async Task When_sending_fails_forgot_password_still_gives_the_neutral_reply_and_later_mail_goes_out()
    {
        using var host = new ApiTestHost(ApiTestHost.SmtpSettings);
        var email = ApiTestHost.NewEmail();
        await host.CreateAccountAsync(email);
        host.Mail.Fail = true;

        var forgot = await ForgotPasswordAsync(host.CreateClient(), email);

        forgot.StatusCode.Should().Be(HttpStatusCode.OK);
        (await forgot.Content.ReadAsStringAsync()).Should().Contain(ForgotReply);
        (await host.Mail.SentToAsync(email)).Should().BeEmpty();
        host.Mail.Fail = false;
        await ForgotPasswordAsync(host.CreateClient(), email);
        (await host.Mail.SentToAsync(email)).Should().ContainSingle("the queue keeps sending after a failure");
    }

    [Fact]
    public async Task When_sending_fails_registering_still_asks_to_check_the_email()
    {
        using var host = new ApiTestHost(ApiTestHost.SmtpSettings);
        host.Mail.Fail = true;

        var register = await AccountForms.RegisterAsync(host.CreateClient(), ApiTestHost.NewEmail());

        register.StatusCode.Should().Be(HttpStatusCode.OK);
        (await register.Content.ReadAsStringAsync()).Should().Contain("Check your email");
    }

    [Fact]
    public async Task A_reset_link_works_only_once()
    {
        var email = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(email);
        await ForgotPasswordAsync(Host.CreateClient(), email);
        var link = await Host.Mail.LatestLinkAsync(email, EmailKind.PasswordReset);
        await ResetPasswordAsync(Host.CreateClient(), link, email);

        var again = await ResetPasswordAsync(Host.CreateClient(), link, email, "An0ther!Passw0rd");

        (await again.Content.ReadAsStringAsync()).Should().Contain("Error: This password reset link is not valid.");
        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), email, NewPassword)).Should().Be("/");
    }

    [Fact]
    public async Task A_reset_link_resets_only_the_account_it_was_sent_to()
    {
        var alice = ApiTestHost.NewEmail();
        var bob = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(alice);
        await Host.CreateAccountAsync(bob);
        await ForgotPasswordAsync(Host.CreateClient(), alice);

        var reset = await ResetPasswordAsync(Host.CreateClient(), await Host.Mail.LatestLinkAsync(alice, EmailKind.PasswordReset), bob);

        (await reset.Content.ReadAsStringAsync()).Should().Contain("Error: This password reset link is not valid.");
        AccountForms.LocationPath(await AccountForms.SignInAsync(Host.CreateClient(), bob)).Should().Be("/");
    }

    // --- At most one mail of a kind per address every five minutes ------------------------------------

    private static readonly TimeSpan MailCooldown = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task Asking_for_a_reset_again_within_five_minutes_sends_no_second_mail_and_replies_the_same()
    {
        using var host = new ApiTestHost(ApiTestHost.SmtpSettings);
        var email = ApiTestHost.NewEmail();
        await host.CreateAccountAsync(email);
        await ForgotPasswordAsync(host.CreateClient(), email);
        (await host.Mail.SentToAsync(email)).Should().ContainSingle();
        host.Clock.Advance(MailCooldown - TimeSpan.FromSeconds(1));

        var again = await ForgotPasswordAsync(host.CreateClient(), email.ToUpperInvariant());

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadAsStringAsync()).Should().Contain(ForgotReply);
        (await host.Mail.SentToAsync(email)).Should().ContainSingle("the same address was mailed under five minutes ago");
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await ForgotPasswordAsync(host.CreateClient(), email);
        (await host.Mail.SentToAsync(email)).Should().HaveCount(2);
    }

    [Fact]
    public async Task Resending_the_confirmation_right_after_registering_sends_no_second_mail()
    {
        using var host = new ApiTestHost(ApiTestHost.SmtpSettings);
        var email = ApiTestHost.NewEmail();
        var other = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(host.CreateClient(), email);
        await AccountForms.RegisterAsync(host.CreateClient(), other);

        var resend = await ResendConfirmationAsync(host.CreateClient(), email);

        (await resend.Content.ReadAsStringAsync()).Should().Contain(ResendReply);
        (await host.Mail.SentToAsync(email)).Should().ContainSingle();
        (await host.Mail.SentToAsync(other)).Should().ContainSingle("another address has its own five minutes");
    }

    [Fact]
    public async Task A_reset_mail_and_a_confirmation_mail_to_one_address_each_have_their_own_five_minutes()
    {
        using var host = new ApiTestHost(ApiTestHost.SmtpSettings);
        var email = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(host.CreateClient(), email);
        await host.Mail.SentToAsync(email);
        await host.SetEmailConfirmedAsync(email, true);

        await ForgotPasswordAsync(host.CreateClient(), email);

        (await host.Mail.SentToAsync(email)).Select(m => m.Kind).Should().Equal(EmailKind.Confirmation, EmailKind.PasswordReset);
    }

    // --- Links point at the configured public URL ------------------------------------------------------

    [Fact]
    public async Task A_forged_host_header_does_not_change_where_emailed_links_point()
    {
        var registered = ApiTestHost.NewEmail();
        var existing = ApiTestHost.NewEmail();
        await Host.CreateAccountAsync(existing);
        var forged = Host.CreateClient();
        forged.DefaultRequestHeaders.Host = "attacker.example";

        await AccountForms.RegisterAsync(forged, registered);
        await Host.Mail.SentToAsync(registered);
        Host.Clock.Advance(MailCooldown);
        await ForgotPasswordAsync(forged, existing);
        await ResendConfirmationAsync(forged, registered);

        var links = (await Host.Mail.SentToAsync(registered)).Concat((await Host.Mail.SentToAsync(existing))).Select(m => m.Link).ToList();
        links.Should().HaveCount(3);
        links.Should().OnlyContain(link => link.StartsWith(ApiTestHost.PublicUrl + "/Account/"));
        links.Should().NotContain(link => link.Contains("attacker"));
    }

    // --- Helpers ---------------------------------------------------------------------------------------

    private const string ResendReply = "If an unconfirmed account has this email, a new confirmation link is on its way.";
    private const string ForgotReply = "If an account has this email, a password reset link is on its way.";

    private static Task<HttpResponseMessage> ResendConfirmationAsync(HttpClient client, string email) =>
        AccountForms.SubmitAsync(client, "/Account/ResendEmailConfirmation", "resend-email-confirmation",
            new() { ["Input.Email"] = email });

    private static Task<HttpResponseMessage> ForgotPasswordAsync(HttpClient client, string email) =>
        AccountForms.SubmitAsync(client, "/Account/ForgotPassword", "forgot-password", new() { ["Input.Email"] = email });

    /// <summary>Opens the emailed link and submits the reset form on it.</summary>
    private static Task<HttpResponseMessage> ResetPasswordAsync(
        HttpClient client, string link, string email, string password = NewPassword) =>
        AccountForms.SubmitAsync(client, OnThisHost(link), "reset-password", new()
        {
            ["Input.Email"] = email,
            ["Input.Password"] = password,
            ["Input.ConfirmPassword"] = password,
        });

    /// <summary>
    /// An emailed link, opened on the test server: checks it is on the configured public URL and returns its path and
    /// query (the test client talks to the in-process server, not to that hostname).
    /// </summary>
    private static string OnThisHost(string link)
    {
        link.Should().StartWith(ApiTestHost.PublicUrl + "/Account/");
        return new Uri(link).PathAndQuery;
    }

    /// <summary>The page's main reply, without the per-request antiforgery token.</summary>
    private static string Reply(string html) =>
        System.Text.RegularExpressions.Regex.Match(html, "<main.*</main>", System.Text.RegularExpressions.RegexOptions.Singleline)
            .Value.Split("__RequestVerificationToken")[0];

    private sealed record MeResponse(string Email);
}

/// <summary>With SMTP, <c>App:PublicUrl</c> is required: the server refuses to start without a valid one.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class PublicUrlSettingTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("groceries.example.com")]
    [InlineData("ftp://groceries.example.com")]
    [InlineData("https://groceries.example.com/?next=evil")]
    public void With_smtp_the_server_does_not_start_without_a_valid_public_url(string? publicUrl)
    {
        using var host = new ApiTestHost(new Dictionary<string, string?>
        {
            ["Email:Smtp:Host"] = "smtp.example.test",
            ["App:PublicUrl"] = publicUrl,
        });

        var start = () => host.CreateClient();

        start.Should().Throw<InvalidOperationException>().WithMessage("*App:PublicUrl*");
    }

    [Fact]
    public async Task Without_smtp_no_public_url_is_needed()
    {
        using var host = new ApiTestHost();

        (await host.CreateClient().GetAsync("/Account/Login")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

/// <summary>Without SMTP (the default): no confirmation, no reset by email, and the email pages do not exist.</summary>
[Collection(ApiHostCollection.Name)]
public sealed class EmailWithoutSmtpTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    [Theory]
    [InlineData("/Account/ConfirmEmail?userId=x&code=y")]
    [InlineData("/Account/ResendEmailConfirmation")]
    [InlineData("/Account/ForgotPassword")]
    [InlineData("/Account/ResetPassword?code=y")]
    public async Task The_email_pages_are_not_found(string path)
    {
        var get = await Host.CreateClient().GetAsync(path);
        var post = await Host.CreateClient().PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Email"] = "someone@example.test",
        }));

        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        post.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_sign_in_page_offers_no_reset_by_email()
    {
        var html = await Host.CreateClient().GetStringAsync("/Account/Login");

        html.Should().NotContain("ForgotPassword").And.NotContain("ResendEmailConfirmation");
    }

    [Fact]
    public async Task Registering_signs_in_straight_away_and_sends_no_mail()
    {
        var email = ApiTestHost.NewEmail();
        var client = Host.CreateClient();

        var register = await AccountForms.RegisterAsync(client, email);

        AccountForms.LocationPath(register).Should().Be("/");
        (await client.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Host.Mail.SentToAsync(email)).Should().BeEmpty();
    }

    [Fact]
    public async Task An_account_registered_without_smtp_still_signs_in_once_smtp_is_configured()
    {
        using var host = new ApiTestHost();
        var email = ApiTestHost.NewEmail();
        await AccountForms.RegisterAsync(host.CreateClient(), email);

        using var withSmtp = host.Restart(ApiTestHost.SmtpSettings);
        var signIn = await AccountForms.SignInAsync(withSmtp.CreateClient(), email);

        AccountForms.LocationPath(signIn).Should().Be("/");
    }
}
