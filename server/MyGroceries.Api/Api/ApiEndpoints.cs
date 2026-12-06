using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;

namespace MyGroceries.Api;

/// <summary>
/// The JSON API behind the client. Every endpoint sits behind the Identity cookie
/// (<c>RequireAuthorization</c>: 401/403, never a sign-in redirect) and works on the caller's own account,
/// whose id comes from the authenticated principal (<see cref="AccountId"/>), never from the request.
/// Every non-GET/HEAD request additionally validates antiforgery, once for the whole group (<see cref="AntiforgeryFilter"/>). Feature areas are mapped
/// one <c>Map&lt;Area&gt;</c> call each, in <c>Api/Endpoints/&lt;Area&gt;Endpoints.cs</c>.
/// </summary>
public static partial class ApiEndpoints
{
    public static void MapApi(this WebApplication app)
    {
        // The antiforgery check is on the group, not on each endpoint, so no write endpoint can forget it.
        var api = app.MapGroup("/api").RequireAuthorization().AddEndpointFilter<AntiforgeryFilter>();

        // Hands the client a request token (and sets the antiforgery cookie); it echoes the token in the
        // X-CSRF-TOKEN header on every mutation. Safe GET, no state change.
        api.MapGet("/antiforgery/token", (HttpContext http, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(http);
            return Results.Ok(new { token = tokens.RequestToken });
        });

        MapAccount(api);
        MapSettings(api);
        MapCatalog(api);
        MapStores(api);
        MapSightings(api);
        MapVerdict(api);
        MapBarcodeLookup(api);
        MapReceipts(api);
        MapTrips(api);

        // An unknown /api path is a 404, not the client app's fallback page.
        api.MapFallback("{**path}", () => Results.NotFound());
    }

    /// <summary>The caller's account id, from the authenticated principal.</summary>
    internal static string AccountId(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Authenticated principal has no NameIdentifier claim.");

    /// <summary>A 400 whose <c>detail</c> the client shows verbatim.</summary>
    internal static IResult BadInput(string detail) =>
        Results.Problem(detail: detail, statusCode: StatusCodes.Status400BadRequest);
}
