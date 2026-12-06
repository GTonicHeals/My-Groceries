using MyGroceries.Features.Sightings.Domain;

namespace MyGroceries.Features.Sightings.Services;

/// <summary>
/// The one place a Sighting's Unit price is derived (before tax, per base unit: kg, L or each), from the
/// Sighting and its Item as they are now. Pure: nothing is stored. The effective price is the price as
/// printed, or a MultiBuy's total divided by its quantity. A per-package price is divided by the Item's size;
/// a per-weight or per-volume price by the size of its unit in base units (the Item's size is not used).
/// An Item sold by a different Measure than its Product (sold-as) is priced through its conversion: a package
/// price is divided by size × conversion, and a per-weight price in the sold-as Measure by its unit × conversion.
/// A needed conversion that is missing, or a basis that fits neither Measure, means no Unit price (null).
/// </summary>
public static class UnitPriceCalculator
{
    public static decimal? Derive(Sighting sighting)
    {
        if (Divisor(sighting) is not { } divisor || divisor <= 0) return null;
        return Math.Round(EffectivePrice(sighting) / divisor, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>How many of the Product's base units the price is for; null when that cannot be known.</summary>
    private static decimal? Divisor(Sighting sighting)
    {
        var item = sighting.Item;
        var productMeasure = item.Product.Measure;
        var sizeOrUnit = sighting.Basis.BaseUnitsPerUnit() ?? (decimal)item.PackageSize;
        // A per-weight tag in the Product's own Measure needs no conversion; nor does an Item sold as its Product.
        if (sighting.Basis.MeasureOf() == productMeasure
            || (sighting.Basis == PriceBasis.Package && item.SoldAs == productMeasure))
            return sizeOrUnit;
        if (sighting.Basis.MeasureOf() is { } basisMeasure && basisMeasure != item.SoldAs) return null;
        return item.Conversion is { } conversion ? sizeOrUnit * conversion : null;
    }

    /// <summary>The price for one package (or one unit of the basis): a MultiBuy's total ÷ quantity, else the price.</summary>
    public static decimal EffectivePrice(Sighting sighting) =>
        sighting is { ConditionKind: ConditionKind.MultiBuy, ConditionQuantity: > 0 and var quantity }
            ? sighting.Price / quantity
            : sighting.Price;
}
