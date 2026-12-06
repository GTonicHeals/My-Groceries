using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Settings.Domain;

namespace MyGroceries.Features.Settings.Services;

/// <summary>Domain rejection of a settings change. The message is user-facing: the client shows it verbatim.</summary>
public sealed class SettingsException(string message) : Exception(message);

/// <summary>Reads and saves one account's <see cref="AccountSettings"/>.</summary>
public sealed class AccountSettingsService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>The account's saved settings, or the defaults when it never saved any.</summary>
    public async Task<AccountSettings> GetAsync(string accountId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.AccountSettings.AsNoTracking().OwnedBy(accountId).SingleOrDefaultAsync(ct)
               ?? new AccountSettings { AccountId = accountId };
    }

    /// <summary>Replaces the account's settings. Throws <see cref="SettingsException"/> when a value is out of range.</summary>
    public async Task<AccountSettings> SaveAsync(
        string accountId, string? currencySymbol, DisplayUnits displayUnits, int lookbackDays, int dealMarginPercent,
        CancellationToken ct = default)
    {
        var symbol = currencySymbol?.Trim() ?? "";
        if (symbol.Length == 0)
            throw new SettingsException("Currency symbol is required.");
        if (symbol.Length > AccountSettings.CurrencySymbolMaxLength)
            throw new SettingsException($"Currency symbol is at most {AccountSettings.CurrencySymbolMaxLength} characters.");
        if (lookbackDays is < 1 or > AccountSettings.MaxLookbackDays)
            throw new SettingsException($"Lookback window is 1 to {AccountSettings.MaxLookbackDays} days.");
        if (dealMarginPercent is < 0 or > AccountSettings.MaxDealMarginPercent)
            throw new SettingsException($"Deal margin is 0 to {AccountSettings.MaxDealMarginPercent} percent.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var settings = await db.AccountSettings.OwnedBy(accountId).SingleOrDefaultAsync(ct);
        if (settings is null)
        {
            settings = new AccountSettings { AccountId = accountId };
            db.AccountSettings.Add(settings);
        }
        settings.CurrencySymbol = symbol;
        settings.DisplayUnits = displayUnits;
        settings.LookbackDays = lookbackDays;
        settings.DealMarginPercent = dealMarginPercent;
        await db.SaveChangesAsync(ct);
        return settings;
    }
}
