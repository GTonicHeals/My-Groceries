using MyGroceries.Features.Sightings.Domain;

namespace MyGroceries.Features.Sightings.Services;

/// <summary>
/// The one place a Sighting's Unit price is derived (before tax, per base unit: kg, L or each), from the
/// Sighting and its Item as they are now. Pure: nothing is stored. Per-weight tags and Conditions (a
/// MultiBuy's effective package price) extend this method; so do Item conversions, where a missing conversion
/// means no Unit price (null).
/// </summary>
public static class UnitPriceCalculator
{
    public static decimal? Derive(Sighting sighting)
    {
        var size = (decimal)sighting.Item.PackageSize;
        if (size <= 0) return null;
        return Math.Round(sighting.Price / size, 4, MidpointRounding.AwayFromZero);
    }
}
