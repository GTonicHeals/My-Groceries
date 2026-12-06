namespace MyGroceries.Features.Catalog.Domain;

/// <summary>How a Product's Unit price is counted. Fixed when the Product is created.</summary>
public enum Measure
{
    /// <summary>Counted in kg.</summary>
    Weight,

    /// <summary>Counted in L.</summary>
    Volume,

    /// <summary>Counted in each.</summary>
    Count,
}
