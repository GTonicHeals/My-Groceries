using System.Security.Claims;
using MyGroceries.Features.Stores.Services;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapStores(RouteGroupBuilder api)
    {
        var stores = api.MapGroup("/stores");

        stores.MapGet("", async (ClaimsPrincipal principal, StoreService storeService, CancellationToken ct) =>
            Results.Ok((await storeService.ListAsync(AccountId(principal), ct)).Select(StoreResponse.From)));

        stores.MapPost("", (AddStoreRequest req, ClaimsPrincipal principal, StoreService storeService, CancellationToken ct) =>
            Managing(async () =>
            {
                var store = await storeService.AddAsync(AccountId(principal), req.Name, req.Latitude, req.Longitude, ct);
                return Results.Created($"/api/stores/{store.Id}", StoreResponse.From(store));
            }));

        // 404 for an unknown Store, or a Chain that is not the caller's.
        stores.MapPut("/{id:int}", (int id, EditStoreRequest req, ClaimsPrincipal principal, StoreService storeService, CancellationToken ct) =>
            Managing(async () =>
                await storeService.UpdateAsync(AccountId(principal), id, req.Name, req.ChainId, ct) is { } store
                    ? Results.Ok(StoreResponse.From(store))
                    : Results.NotFound()));

        // 404 for an unknown Store. Never automatic: the client offers it when the user picks a Store with no position.
        stores.MapPut("/{id:int}/position", (int id, StorePositionRequest req, ClaimsPrincipal principal, StoreService storeService, CancellationToken ct) =>
            Managing(async () =>
                await storeService.SetPositionAsync(AccountId(principal), id, req.Latitude, req.Longitude, ct) is { } store
                    ? Results.Ok(StoreResponse.From(store))
                    : Results.NotFound()));

        stores.MapDelete("/{id:int}", (int id, ClaimsPrincipal principal, StoreService storeService, CancellationToken ct) =>
            Managing(async () =>
                await storeService.DeleteAsync(AccountId(principal), id, ct) ? Results.NoContent() : Results.NotFound()));

        var chains = api.MapGroup("/chains");

        chains.MapGet("", async (ClaimsPrincipal principal, ChainService chainService, CancellationToken ct) =>
            Results.Ok((await chainService.ListAsync(AccountId(principal), ct)).Select(ChainResponse.From)));

        chains.MapPost("", (ChainRequest req, ClaimsPrincipal principal, ChainService chainService, CancellationToken ct) =>
            Managing(async () =>
            {
                var chain = await chainService.AddAsync(AccountId(principal), req.Name, ct);
                return Results.Created($"/api/chains/{chain.Id}", ChainResponse.From(chain));
            }));

        chains.MapPut("/{id:int}", (int id, ChainRequest req, ClaimsPrincipal principal, ChainService chainService, CancellationToken ct) =>
            Managing(async () =>
                await chainService.RenameAsync(AccountId(principal), id, req.Name, ct) is { } chain
                    ? Results.Ok(ChainResponse.From(chain))
                    : Results.NotFound()));

        chains.MapDelete("/{id:int}", (int id, ClaimsPrincipal principal, ChainService chainService, CancellationToken ct) =>
            Managing(async () =>
                await chainService.DeleteAsync(AccountId(principal), id, ct) ? Results.NoContent() : Results.NotFound()));
    }

    /// <summary>Runs a Store or Chain action, answering a domain rejection as 400 and a refused change as 409.</summary>
    private static async Task<IResult> Managing(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (StoreException ex)
        {
            return BadInput(ex.Message);
        }
        catch (StoreConflictException ex)
        {
            return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
