using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using MyGroceries.Data;

namespace MyGroceries.Components.Account;

/// <summary>
/// Sends the account emails with SMTP on: a link to confirm the email, a link to reset the password. Each link carries
/// an Identity token (the default token providers), Base64Url-encoded for the URL; <see cref="DecodeToken"/> reverses it.
/// Links are built on the configured <c>App:PublicUrl</c>, never on the request's Host header.
/// </summary>
internal sealed class AccountEmails(UserManager<AppUser> users, IEmailSender<AppUser> sender, IOptions<PublicUrlOptions> publicUrl)
{
    public const string ConfirmEmailPath = "Account/ConfirmEmail";
    public const string ResetPasswordPath = "Account/ResetPassword";

    public async Task SendConfirmationAsync(AppUser user)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = Link(ConfirmEmailPath, new() { ["userId"] = await users.GetUserIdAsync(user), ["code"] = EncodeToken(token) });
        await sender.SendConfirmationLinkAsync(user, (await users.GetEmailAsync(user))!, link);
    }

    public async Task SendPasswordResetAsync(AppUser user)
    {
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = Link(ResetPasswordPath, new() { ["code"] = EncodeToken(token) });
        await sender.SendPasswordResetLinkAsync(user, (await users.GetEmailAsync(user))!, link);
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

    private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private string Link(string path, Dictionary<string, string?> query) =>
        QueryHelpers.AddQueryString(new Uri(publicUrl.Value.BaseUri, path).AbsoluteUri, query);
}
