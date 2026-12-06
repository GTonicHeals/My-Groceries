using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using MyGroceries.Data;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapAccount(RouteGroupBuilder api)
    {
        // The signed-in account. Signing in, signing up and signing out are the server-rendered /Account pages.
        api.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(AccountId(principal));
            return user?.Email is { } email ? Results.Ok(new MeResponse(user.Id, email)) : Results.Unauthorized();
        });
    }
}
