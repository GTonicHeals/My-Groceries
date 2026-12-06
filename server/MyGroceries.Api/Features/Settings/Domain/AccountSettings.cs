using MyGroceries.Data;

namespace MyGroceries.Features.Settings.Domain;

/// <summary>
/// One account's settings. An account that never saved any has no row and uses the defaults below.
/// </summary>
public class AccountSettings : IAccountOwned
{
    public const int CurrencySymbolMaxLength = 5;
    public const int MaxLookbackDays = 3650;
    public const int MaxDealMarginPercent = 99;
    public const int MyBudgetAddressMaxLength = 500;
    public const int MyBudgetCategoryMaxLength = 100;

    public string AccountId { get; set; } = "";

    /// <summary>Shown before prices; display only, never converted.</summary>
    public string CurrencySymbol { get; set; } = "$";

    /// <summary>How Unit prices are displayed. Storage is always metric base units (kg, L, each).</summary>
    public DisplayUnits DisplayUnits { get; set; } = DisplayUnits.Metric;

    /// <summary>How far back Sightings count towards a Verdict, in days.</summary>
    public int LookbackDays { get; set; } = 180;

    /// <summary>How far below the Typical price a Unit price must be to be a Deal, in percent.</summary>
    public int DealMarginPercent { get; set; } = 10;

    /// <summary>Where My Budget lives (an absolute http or https address); empty when the account doesn't use it.</summary>
    public string MyBudgetAddress { get; set; } = "";

    /// <summary>The My Budget category a Trip is sent to, by name; empty to leave it unselected.</summary>
    public string MyBudgetCategory { get; set; } = "";
}

public enum DisplayUnits
{
    /// <summary>Per kg and per L.</summary>
    Metric,

    /// <summary>Per lb and per gal.</summary>
    US,
}
