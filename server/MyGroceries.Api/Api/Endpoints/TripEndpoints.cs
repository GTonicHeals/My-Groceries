using System.Security.Claims;
using MyGroceries.Features.Trips.Services;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapTrips(RouteGroupBuilder api)
    {
        // Newest first. A Trip is made by confirming a receipt (POST /api/receipts/{id}/confirm).
        api.MapGet("/trips", async (ClaimsPrincipal principal, TripService trips, CancellationToken ct) =>
            Results.Ok((await trips.ListAsync(AccountId(principal), ct)).Select(TripResponse.From)));
    }
}
