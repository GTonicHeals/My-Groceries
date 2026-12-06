using System.Security.Claims;
using MyGroceries.Features.Verdict.Services;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapVerdict(RouteGroupBuilder api)
    {
        api.MapGet("/products/{productId:int}/cut-offs",
            async (int productId, ClaimsPrincipal principal, VerdictService verdicts, CancellationToken ct) =>
                await verdicts.ForProductAsync(AccountId(principal), productId, ct) is { } cutOffs
                    ? Results.Ok(cutOffs)
                    : Results.NotFound());

        // The same cut-offs for every Product of the account (the offline copy is built from this).
        api.MapGet("/cut-offs", async (ClaimsPrincipal principal, VerdictService verdicts, CancellationToken ct) =>
            Results.Ok(await verdicts.ForAllProductsAsync(AccountId(principal), ct)));
    }
}
