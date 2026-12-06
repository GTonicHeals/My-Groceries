using MyGroceries.Features.Settings.Domain;

namespace MyGroceries.Api;

// Request/response records for the account and settings endpoints. Property names are the wire contract
// (camelCase JSON, enums as strings) and must match src/api/types.ts.

/// <summary>Who is signed in.</summary>
public sealed record MeResponse(string Email);

public sealed record SettingsResponse(string CurrencySymbol, DisplayUnits DisplayUnits, int LookbackDays, int DealMarginPercent)
{
    public static SettingsResponse From(AccountSettings s) =>
        new(s.CurrencySymbol, s.DisplayUnits, s.LookbackDays, s.DealMarginPercent);
}

/// <summary>Replaces all of the account's settings.</summary>
public sealed record SaveSettingsRequest(string? CurrencySymbol, DisplayUnits DisplayUnits, int LookbackDays, int DealMarginPercent);
