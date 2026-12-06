using MyGroceries.Features.Catalog.Domain;

namespace MyGroceries.Features.Sightings.Domain;

/// <summary>What a tag's price is for: the whole package, or one unit of weight or volume (a weighed good).</summary>
public enum PriceBasis
{
    Package,
    Kg,
    G,
    Lb,
    Oz,
    L,
    Ml,
    FlOz,
}

public static class PriceBasisInfo
{
    /// <summary>The Measure a basis counts in; null for <see cref="PriceBasis.Package"/>, which fits any.</summary>
    public static Measure? MeasureOf(this PriceBasis basis) => basis switch
    {
        PriceBasis.Package => null,
        PriceBasis.Kg or PriceBasis.G or PriceBasis.Lb or PriceBasis.Oz => Measure.Weight,
        _ => Measure.Volume,
    };

    /// <summary>The unit as people write it.</summary>
    public static string Label(this PriceBasis basis) => basis switch
    {
        PriceBasis.Package => "package",
        PriceBasis.Kg => "kg",
        PriceBasis.G => "g",
        PriceBasis.Lb => "lb",
        PriceBasis.Oz => "oz",
        PriceBasis.L => "L",
        PriceBasis.Ml => "mL",
        PriceBasis.FlOz => "fl oz",
        _ => throw new ArgumentOutOfRangeException(nameof(basis)),
    };

    /// <summary>How many base units (kg or L) one unit of the basis is; null for a package. Exact definitions.</summary>
    public static decimal? BaseUnitsPerUnit(this PriceBasis basis) => basis switch
    {
        PriceBasis.Package => null,
        PriceBasis.Kg or PriceBasis.L => 1m,
        PriceBasis.G or PriceBasis.Ml => 0.001m,
        PriceBasis.Lb => 0.45359237m,
        PriceBasis.Oz => 0.028349523125m,
        PriceBasis.FlOz => 0.0295735295625m,
        _ => throw new ArgumentOutOfRangeException(nameof(basis)),
    };
}
