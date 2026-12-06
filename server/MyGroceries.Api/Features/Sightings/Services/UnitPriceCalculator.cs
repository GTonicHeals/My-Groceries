using MyGroceries.Features.Sightings.Domain;

namespace MyGroceries.Features.Sightings.Services;

/// <summary>
/// The one place a Sighting's Unit price is derived (before tax, per base unit: kg, L or each), from the
/// Sighting and its Item as they are now. Pure: nothing is stored. The effective price is the price as
/// printed, or a MultiBuy's total divided by its quantity. A per-package price is divided by the Item's size;
/// a per-weight or per-volume price by the size of its unit in base units (the Item's size is not used).
/// Item conversions extend this method; a missing conversion means no Unit price (null).
/// </summary>
public static class UnitPriceCalculator
{
    public static decimal? Derive(Sighting sighting)
    {
        var divisor = sighting.Basis.BaseUnitsPerUnit() ?? (decimal)sighting.Item.PackageSize;
        if (divisor <= 0) return null;
        return Math.Round(EffectivePrice(sighting) / divisor, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>The price for one package (or one unit of the basis): a MultiBuy's total ÷ quantity, else the price.</summary>
    public static decimal EffectivePrice(Sighting sighting) =>
        sighting is { ConditionKind: ConditionKind.MultiBuy, ConditionQuantity: > 0 and var quantity }
            ? sighting.Price / quantity
            : sighting.Price;
}
