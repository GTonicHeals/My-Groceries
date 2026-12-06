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
        string? myBudgetAddress, string? myBudgetCategory, CancellationToken ct = default)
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

        var address = myBudgetAddress?.Trim() ?? "";
        if (address.Length > AccountSettings.MyBudgetAddressMaxLength
            || (address.Length > 0 && !IsWebAddress(address)))
            throw new SettingsException("My Budget address must be a full web address starting with http:// or https://.");
        var category = myBudgetCategory?.Trim() ?? "";
        if (category.Length > AccountSettings.MyBudgetCategoryMaxLength)
            throw new SettingsException($"My Budget category is at most {AccountSettings.MyBudgetCategoryMaxLength} characters.");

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
        settings.MyBudgetAddress = address;
        settings.MyBudgetCategory = category;
        await db.SaveChangesAsync(ct);
        return settings;
    }

    /// <summary>An absolute http(s) address; anything else (such as <c>javascript:</c>) must never become a link.</summary>
    private static bool IsWebAddress(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.Host.Length > 0;
}
