using System.Security.Claims;
using MyGroceries.Features.Catalog.Services;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapCatalog(RouteGroupBuilder api)
    {
        var products = api.MapGroup("/products");

        products.MapGet("", async (string? q, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Results.Ok((await catalog.ListProductsAsync(AccountId(principal), q, ct)).Select(ProductResponse.From)));

        products.MapGet("/{id:int}", async (int id, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            await catalog.GetProductAsync(AccountId(principal), id, ct) is { } p
                ? Results.Ok(ProductResponse.From(p))
                : Results.NotFound());

        products.MapPost("", (CreateProductRequest req, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Catalog(async () =>
            {
                var p = await catalog.CreateProductAsync(AccountId(principal), req.Name, req.Measure, ct);
                return Results.Created($"/api/products/{p.Id}", ProductResponse.From(p));
            }));

        products.MapPut("/{id:int}", (int id, RenameProductRequest req, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Catalog(async () =>
                await catalog.RenameProductAsync(AccountId(principal), id, req.Name, req.Measure, ct) is { } p
                    ? Results.Ok(ProductResponse.From(p))
                    : Results.NotFound()));

        products.MapDelete("/{id:int}", (int id, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Catalog(async () =>
                await catalog.DeleteProductAsync(AccountId(principal), id, ct) ? Results.NoContent() : Results.NotFound()));

        products.MapPost("/{productId:int}/items", (int productId, SaveItemRequest req, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Catalog(async () =>
            {
                var item = await catalog.AddItemAsync(AccountId(principal), productId, req.Name, req.Brand, req.PackageSize, req.SoldAs, req.Conversion, req.Barcode, ct);
                return item is null ? Results.NotFound() : Results.Created($"/api/items/{item.Id}", ItemResponse.From(item));
            }));

        var items = api.MapGroup("/items");

        items.MapGet("/by-barcode/{barcode}", async (string barcode, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            await catalog.FindItemByBarcodeAsync(AccountId(principal), barcode, ct) is { } i
                ? Results.Ok(ItemLookupResponse.From(i))
                : Results.NotFound());

        items.MapGet("/{id:int}", async (int id, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            await catalog.GetItemAsync(AccountId(principal), id, ct) is { } i
                ? Results.Ok(ItemResponse.From(i))
                : Results.NotFound());

        items.MapPut("/{id:int}", (int id, SaveItemRequest req, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Catalog(async () =>
                await catalog.UpdateItemAsync(AccountId(principal), id, req.Name, req.Brand, req.PackageSize, req.SoldAs, req.Conversion, req.Barcode, ct) is { } i
                    ? Results.Ok(ItemResponse.From(i))
                    : Results.NotFound()));

        items.MapPost("/{id:int}/move", (int id, MoveItemRequest req, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Catalog(async () =>
                await catalog.MoveItemAsync(AccountId(principal), id, req.ProductId, ct) is { } i
                    ? Results.Ok(ItemResponse.From(i))
                    : Results.NotFound()));

        items.MapDelete("/{id:int}", (int id, ClaimsPrincipal principal, CatalogService catalog, CancellationToken ct) =>
            Catalog(async () =>
                await catalog.DeleteItemAsync(AccountId(principal), id, ct) ? Results.NoContent() : Results.NotFound()));
    }

    /// <summary>Runs a catalog action, answering a domain rejection as 400 and a refused delete as 409.</summary>
    private static async Task<IResult> Catalog(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (CatalogException ex)
        {
            return BadInput(ex.Message);
        }
        catch (CatalogConflictException ex)
        {
            return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
