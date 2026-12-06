using System.Security.Claims;
using MyGroceries.Features.Sightings.Services;
using MyGroceries.Features.Stores.Services;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapSightings(RouteGroupBuilder api)
    {
        var stores = api.MapGroup("/stores");

        stores.MapGet("", async (ClaimsPrincipal principal, StoreService storeService, CancellationToken ct) =>
            Results.Ok((await storeService.ListAsync(AccountId(principal), ct)).Select(StoreResponse.From)));

        stores.MapPost("", (AddStoreRequest req, ClaimsPrincipal principal, StoreService storeService, CancellationToken ct) =>
            Rejecting(async () =>
            {
                var store = await storeService.AddAsync(AccountId(principal), req.Name, ct);
                return Results.Created($"/api/stores/{store.Id}", StoreResponse.From(store));
            }));

        api.MapGet("/products/{productId:int}/sightings",
            async (int productId, ClaimsPrincipal principal, SightingService sightings, CancellationToken ct) =>
                await sightings.ListForProductAsync(AccountId(principal), productId, ct) is { } list
                    ? Results.Ok(list.Select(SightingResponse.From))
                    : Results.NotFound());

        var group = api.MapGroup("/sightings");

        // 201 for a new Sighting; 200 with the existing one when the client sends an id it already used.
        group.MapPost("", (RecordSightingRequest req, ClaimsPrincipal principal, SightingService sightings, CancellationToken ct) =>
            Rejecting(async () =>
            {
                var (view, created) = await sightings.RecordAsync(
                    AccountId(principal), req.Id, new SightingInput(req.ItemId, req.StoreId, req.Date, req.Price, req.IsSpecial), ct);
                var body = SightingResponse.From(view);
                return created ? Results.Created($"/api/sightings/{body.Id}", body) : Results.Ok(body);
            }));

        group.MapPut("/{id:guid}", (Guid id, EditSightingRequest req, ClaimsPrincipal principal, SightingService sightings, CancellationToken ct) =>
            Rejecting(async () =>
                await sightings.UpdateAsync(
                    AccountId(principal), id, new SightingInput(req.ItemId, req.StoreId, req.Date, req.Price, req.IsSpecial), ct) is { } view
                    ? Results.Ok(SightingResponse.From(view))
                    : Results.NotFound()));

        group.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal principal, SightingService sightings, CancellationToken ct) =>
            await sightings.DeleteAsync(AccountId(principal), id, ct) ? Results.NoContent() : Results.NotFound());
    }

    /// <summary>Runs a Store or Sighting action, answering a domain rejection as 400.</summary>
    private static async Task<IResult> Rejecting(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is SightingException or StoreException)
        {
            return BadInput(ex.Message);
        }
    }
}
