using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using MyGroceries.Data;

namespace MyGroceries.Components.Account;

/// <summary>
/// The host-side password reset, for a server without email: <c>dotnet MyGroceries.Api.dll reset-password &lt;email&gt;</c>
/// (with Docker Compose: <c>docker compose exec mygroceries dotnet MyGroceries.Api.dll reset-password &lt;email&gt;</c>).
/// It gives the account a new strong random password, prints it once, and lifts a lockout. The security stamp changes
/// with the password, so the account's existing sign-ins end at their next check (within 30 minutes).
/// </summary>
public static class HostPasswordReset
{
    public const string Verb = "reset-password";

    private const int PasswordLength = 20;
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";
    private const string Symbols = "!#%+-=?@_";

    /// <param name="arguments">The verb's arguments: exactly one email.</param>
    /// <returns>The process exit code: 0 on success.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> arguments, TextWriter output, TextWriter error)
    {
        if (arguments is not [var email])
        {
            await error.WriteLineAsync($"Usage: dotnet MyGroceries.Api.dll {Verb} <email>");
            return 2;
        }

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            await error.WriteLineAsync($"No account has the email {email}.");
            return 1;
        }

        var password = NewPassword();
        // A reset token for this very user, so the change goes through Identity's normal reset (new security stamp).
        var reset = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), password);
        if (!reset.Succeeded)
        {
            await error.WriteLineAsync($"The password was not changed: {string.Join(" ", reset.Errors.Select(e => e.Description))}");
            return 1;
        }

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);

        await output.WriteLineAsync($"Password reset for {email}.");
        await output.WriteLineAsync($"New password: {password}");
        await output.WriteLineAsync("It is not shown again: give it to the account's owner. Their existing sign-ins end within 30 minutes.");
        return 0;
    }

    /// <summary>20 random characters with at least one of each kind the password rules require (about 120 bits).</summary>
    private static string NewPassword()
    {
        const string all = Lower + Upper + Digits + Symbols;
        var chars = new char[PasswordLength];
        chars[0] = RandomNumberGenerator.GetItems<char>(Lower, 1)[0];
        chars[1] = RandomNumberGenerator.GetItems<char>(Upper, 1)[0];
        chars[2] = RandomNumberGenerator.GetItems<char>(Digits, 1)[0];
        chars[3] = RandomNumberGenerator.GetItems<char>(Symbols, 1)[0];
        RandomNumberGenerator.GetItems<char>(all, PasswordLength - 4).CopyTo(chars, 4);
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }
}
