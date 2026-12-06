using System.Buffers.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MyGroceries.Api;
using MyGroceries.Data;

namespace MyGroceries.Components.Account;

/// <summary>What a passkey change did, shown as a message on the passkeys page after the redirect.</summary>
internal enum PasskeyStatus { Added, AddFailed, Renamed, Removed, InvalidName }

/// <summary>
/// The passkey endpoints behind the account pages, on .NET Identity's built-in passkey support: the WebAuthn
/// options the browser asks for (<c>passkeys.js</c>), and the form posts that add, rename and remove passkeys on
/// the passkeys page. Every one validates the antiforgery token; the management ones need a signed-in user and only
/// ever touch that user's passkeys (another account's passkey id is simply not found). Credential JSON is never logged.
/// </summary>
internal static class PasskeyEndpoints
{
    public const string PagePath = "/Account/Manage/Passkeys";

    public static void MapPasskeyEndpoints(this RouteGroupBuilder accountGroup)
    {
        // Anonymous: the sign-in page asks for a challenge before navigator.credentials.get(). No user is named,
        // so any of the device's passkeys for this site can answer (and nothing reveals whether an email exists).
        accountGroup.MapPost("/PasskeyRequestOptions", async ([FromServices] SignInManager<AppUser> signInManager) =>
                TypedResults.Content(await signInManager.MakePasskeyRequestOptionsAsync(user: null), "application/json"))
            .AddEndpointFilter<AntiforgeryFilter>();

        var manage = accountGroup.MapGroup("/Manage/Passkeys")
            .RequireAuthorization()
            .AddEndpointFilter<AntiforgeryFilter>();

        // Signed in: a challenge for navigator.credentials.create(), naming this account.
        manage.MapPost("/CreationOptions", async (
            HttpContext context,
            [FromServices] UserManager<AppUser> userManager,
            [FromServices] SignInManager<AppUser> signInManager) =>
        {
            var user = await userManager.GetUserAsync(context.User);
            if (user is null)
                return Results.NotFound();

            var userName = await userManager.GetUserNameAsync(user) ?? "";
            var optionsJson = await signInManager.MakePasskeyCreationOptionsAsync(new()
            {
                Id = await userManager.GetUserIdAsync(user),
                Name = userName,
                DisplayName = userName,
            });
            return TypedResults.Content(optionsJson, "application/json");
        });

        // The add form, posted by passkeys.js with the new credential from navigator.credentials.create().
        manage.MapPost("/Add", async (
            HttpContext context,
            [FromForm] string? credentialJson,
            [FromForm] string? name,
            [FromServices] UserManager<AppUser> userManager,
            [FromServices] SignInManager<AppUser> signInManager,
            [FromServices] ILoggerFactory loggers) =>
        {
            var logger = loggers.CreateLogger(typeof(PasskeyEndpoints));
            var user = await userManager.GetUserAsync(context.User);
            if (user is null)
                return Results.NotFound();
            if (!TryName(name, out var passkeyName))
                passkeyName = PasskeyDeviceName.FromUserAgent(context.Request.Headers.UserAgent);
            if (passkeyName.Length > PasskeyDeviceName.MaxLength)
                return Back(PasskeyStatus.InvalidName);
            if (string.IsNullOrEmpty(credentialJson))
                return Back(PasskeyStatus.AddFailed);

            var attestation = await signInManager.PerformPasskeyAttestationAsync(credentialJson);
            if (!attestation.Succeeded)
            {
                logger.LogWarning("Adding a passkey failed: {Reason}", attestation.Failure.Message);
                return Back(PasskeyStatus.AddFailed);
            }

            attestation.Passkey.Name = passkeyName;
            var added = await userManager.AddOrUpdatePasskeyAsync(user, attestation.Passkey);
            if (!added.Succeeded)
            {
                logger.LogWarning("Storing a passkey failed: {Errors}", string.Join(", ", added.Errors.Select(e => e.Code)));
                return Back(PasskeyStatus.AddFailed);
            }

            logger.LogInformation("Passkey added.");
            return Back(PasskeyStatus.Added);
        });

        manage.MapPost("/{id}/Rename", async (
            HttpContext context,
            string id,
            [FromForm] string? name,
            [FromServices] UserManager<AppUser> userManager) =>
        {
            var (user, passkey) = await FindOwnPasskeyAsync(context, userManager, id);
            if (user is null || passkey is null)
                return Results.NotFound();
            if (!TryName(name, out var passkeyName) || passkeyName.Length > PasskeyDeviceName.MaxLength)
                return Back(PasskeyStatus.InvalidName);

            passkey.Name = passkeyName;
            var renamed = await userManager.AddOrUpdatePasskeyAsync(user, passkey);
            return renamed.Succeeded ? Back(PasskeyStatus.Renamed) : Results.Problem("The passkey could not be renamed.");
        });

        // Removing the last passkey is fine: the password still signs in.
        manage.MapPost("/{id}/Remove", async (
            HttpContext context,
            string id,
            [FromServices] UserManager<AppUser> userManager) =>
        {
            var (user, passkey) = await FindOwnPasskeyAsync(context, userManager, id);
            if (user is null || passkey is null)
                return Results.NotFound();

            var removed = await userManager.RemovePasskeyAsync(user, passkey.CredentialId);
            return removed.Succeeded ? Back(PasskeyStatus.Removed) : Results.Problem("The passkey could not be removed.");
        });
    }

    /// <summary>The signed-in user and their passkey with this (base64url) credential id; null when it is not theirs.</summary>
    private static async Task<(AppUser? User, UserPasskeyInfo? Passkey)> FindOwnPasskeyAsync(
        HttpContext context, UserManager<AppUser> userManager, string id)
    {
        var user = await userManager.GetUserAsync(context.User);
        if (user is null || !Base64Url.IsValid(id))
            return (user, null);
        return (user, await userManager.GetPasskeyAsync(user, Base64Url.DecodeFromChars(id)));
    }

    private static bool TryName(string? name, out string trimmed)
    {
        trimmed = name?.Trim() ?? "";
        return trimmed.Length > 0;
    }

    private static IResult Back(PasskeyStatus status) => TypedResults.LocalRedirect($"{PagePath}?status={status}");
}
