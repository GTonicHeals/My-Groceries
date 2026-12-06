using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using MyGroceries.Components.Account;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Account;

/// <summary>
/// The host-side password reset: <c>dotnet MyGroceries.Api.dll reset-password &lt;email&gt;</c>, run on the server.
/// The verb's handler runs in-process against the test host's real database.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class HostPasswordResetTests : IDisposable
{
    // One test moves the clock, so each gets its own host.
    private readonly ApiTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task The_printed_password_signs_in_and_the_old_one_does_not()
    {
        var email = ApiTestHost.NewEmail();
        await _host.CreateAccountAsync(email);

        var (exitCode, output, _) = await ResetPasswordAsync(email);

        exitCode.Should().Be(0);
        var newPassword = PrintedPassword(output);
        newPassword.Should().NotBe(AccountForms.Password);
        AccountForms.LocationPath(await AccountForms.SignInAsync(_host.CreateClient(), email, newPassword)).Should().Be("/");
        (await AccountForms.SignInAsync(_host.CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.OK,
            "the old password no longer signs in");
    }

    [Fact]
    public async Task Each_reset_prints_a_new_strong_password_once()
    {
        var email = ApiTestHost.NewEmail();
        await _host.CreateAccountAsync(email);

        var first = PrintedPassword((await ResetPasswordAsync(email)).Output);
        var (_, output, _) = await ResetPasswordAsync(email);
        var second = PrintedPassword(output);

        second.Should().NotBe(first);
        second.Length.Should().BeGreaterThanOrEqualTo(20);
        Regex.Matches(output, Regex.Escape(second)).Should().ContainSingle();
    }

    [Fact]
    public async Task Resetting_ends_the_accounts_existing_sessions()
    {
        var email = ApiTestHost.NewEmail();
        var session = await _host.SignedInClientAsync(email);

        await ResetPasswordAsync(email);
        // Sign-ins are re-checked against the account every 30 minutes.
        _host.Clock.Advance(TimeSpan.FromMinutes(31));

        (await session.GetAsync("/api/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Resetting_unlocks_a_locked_out_account()
    {
        var email = ApiTestHost.NewEmail();
        await _host.CreateAccountAsync(email);
        for (var i = 0; i < 5; i++)
            await AccountForms.SignInAsync(_host.CreateClient(), email, "Wr0ng!Passw0rd");

        var newPassword = PrintedPassword((await ResetPasswordAsync(email)).Output);

        AccountForms.LocationPath(await AccountForms.SignInAsync(_host.CreateClient(), email, newPassword)).Should().Be("/");
    }

    [Fact]
    public async Task An_unknown_email_fails_and_changes_nothing()
    {
        var email = ApiTestHost.NewEmail();

        var (exitCode, output, error) = await ResetPasswordAsync(email);

        exitCode.Should().NotBe(0);
        output.Should().BeEmpty();
        error.Should().Contain($"No account has the email {email}.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a@example.test b@example.test")]
    public async Task Anything_but_one_email_prints_the_usage(string arguments)
    {
        var (exitCode, output, error) = await RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        exitCode.Should().NotBe(0);
        output.Should().BeEmpty();
        error.Should().Contain("Usage: dotnet MyGroceries.Api.dll reset-password <email>");
    }

    private Task<(int ExitCode, string Output, string Error)> ResetPasswordAsync(string email) => RunAsync([email]);

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(string[] arguments)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await HostPasswordReset.RunAsync(_host.Services, arguments, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static string PrintedPassword(string output) =>
        Regex.Match(output, "New password: (\\S+)").Groups[1].Value is { Length: > 0 } password
            ? password
            : throw new InvalidOperationException($"No password in: {output}");
}
