using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using MyGroceries.Data;

namespace MyGroceries.Components.Account;

/// <summary>
/// Turns a queued <see cref="AccountEmailRequest"/> into mail (run by <see cref="AccountEmailWorker"/>): a link to
/// confirm the email, or a link to reset the password. Each link carries an Identity token (the default token
/// providers), Base64Url-encoded for the URL; <see cref="DecodeToken"/> reverses it. Links are built on the configured
/// <c>App:PublicUrl</c>, never on the request's Host header.
/// </summary>
internal sealed class AccountEmails(UserManager<AppUser> users, IEmailSender<AppUser> sender, IOptions<PublicUrlOptions> publicUrl)
{
    public const string ConfirmEmailPath = "Account/ConfirmEmail";
    public const string ResetPasswordPath = "Account/ResetPassword";

    /// <summary>
    /// Sends the email if it applies: a confirmation only to an account whose email is unconfirmed, a reset link only
    /// to a confirmed one (the one address proven to belong to the account). An unknown email gets nothing.
    /// Returns whether an email was sent.
    /// </summary>
    public async Task<bool> SendAsync(AccountEmailRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null)
            return false;
        var confirmed = await users.IsEmailConfirmedAsync(user);

        if (request.Kind == AccountEmailKind.Confirmation && !confirmed)
            await SendConfirmationAsync(user);
        else if (request.Kind == AccountEmailKind.PasswordReset && confirmed)
            await SendPasswordResetAsync(user);
        else
            return false;
        return true;
    }

    /// <summary>The token a link carried, or null when the link was mangled.</summary>
    public static string? DecodeToken(string? code)
    {
        if (string.IsNullOrEmpty(code))
            return null;
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private async Task SendConfirmationAsync(AppUser user)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = Link(ConfirmEmailPath, new() { ["userId"] = await users.GetUserIdAsync(user), ["code"] = EncodeToken(token) });
        await sender.SendConfirmationLinkAsync(user, (await users.GetEmailAsync(user))!, link);
    }

    private async Task SendPasswordResetAsync(AppUser user)
    {
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = Link(ResetPasswordPath, new() { ["code"] = EncodeToken(token) });
        await sender.SendPasswordResetLinkAsync(user, (await users.GetEmailAsync(user))!, link);
    }

    private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private string Link(string path, Dictionary<string, string?> query) =>
        QueryHelpers.AddQueryString(new Uri(publicUrl.Value.BaseUri, path).AbsoluteUri, query);
}
