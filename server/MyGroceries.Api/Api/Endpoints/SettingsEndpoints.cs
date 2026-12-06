using System.Security.Claims;
using MyGroceries.Features.Settings.Services;

namespace MyGroceries.Api;

public static partial class ApiEndpoints
{
    private static void MapSettings(RouteGroupBuilder api)
    {
        var settings = api.MapGroup("/settings");

        settings.MapGet("", async (ClaimsPrincipal principal, AccountSettingsService service, CancellationToken ct) =>
            Results.Ok(SettingsResponse.From(await service.GetAsync(AccountId(principal), ct))));

        settings.MapPut("", async (SaveSettingsRequest req, ClaimsPrincipal principal,
            AccountSettingsService service, CancellationToken ct) =>
        {
            try
            {
                var saved = await service.SaveAsync(AccountId(principal),
                    req.CurrencySymbol, req.DisplayUnits, req.LookbackDays, req.DealMarginPercent,
                    req.MyBudgetAddress, req.MyBudgetCategory, ct);
                return Results.Ok(SettingsResponse.From(saved));
            }
            catch (SettingsException ex)
            {
                return BadInput(ex.Message);
            }
        });
    }
}
