using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MyGroceries.Data;

namespace MyGroceries.Components.Account;

/// <summary>Endpoints under /Account that go with the account pages but are not pages themselves.</summary>
internal static class AccountPageEndpoints
{
    public static IEndpointConventionBuilder MapAccountPageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var accountGroup = endpoints.MapGroup("/Account");

        // Sign out. A form post, so UseAntiforgery validates the __RequestVerificationToken field (or the
        // X-CSRF-TOKEN header) before this runs. Only local return URLs are honoured.
        accountGroup.MapPost("/Logout", async (
            [FromServices] SignInManager<AppUser> signInManager,
            [FromForm] string? returnUrl) =>
        {
            await signInManager.SignOutAsync();
            return TypedResults.LocalRedirect(
                IdentityRedirectManager.IsLocalUrl(returnUrl) ? returnUrl! : IdentityRedirectManager.SignInPath);
        });

        accountGroup.MapPasskeyEndpoints();

        return accountGroup;
    }
}
