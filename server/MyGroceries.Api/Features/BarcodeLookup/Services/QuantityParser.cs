using System.Globalization;
using System.Text.RegularExpressions;
using MyGroceries.Features.Catalog.Domain;

namespace MyGroceries.Features.BarcodeLookup.Services;

/// <summary>A package size in the base unit of its Measure (kg or L).</summary>
public sealed record ParsedSize(double Size, Measure Measure);

/// <summary>
/// Reads a package's quantity text ("500 g", "1,5 L", "12 oz"). Only one number followed by one known unit is
/// understood; anything else ("2 x 100 g", "6 pack") is left as text for the user to read.
/// </summary>
public static partial class QuantityParser
{
    private static readonly Dictionary<string, (Measure Measure, double ToBase)> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mg"] = (Measure.Weight, 0.000001),
        ["g"] = (Measure.Weight, 0.001),
        ["kg"] = (Measure.Weight, 1),
        ["oz"] = (Measure.Weight, 0.028349523125),
        ["lb"] = (Measure.Weight, 0.45359237),
        ["ml"] = (Measure.Volume, 0.001),
        ["cl"] = (Measure.Volume, 0.01),
        ["l"] = (Measure.Volume, 1),
        ["fl oz"] = (Measure.Volume, 0.0295735295625),
    };

    public static ParsedSize? Parse(string? text)
    {
        if (text is null) return null;
        var m = Quantity().Match(text);
        if (!m.Success) return null;
        var unit = Whitespace().Replace(m.Groups["unit"].Value.Replace(".", ""), " ");
        if (!Units.TryGetValue(unit, out var u)) return null;
        // "1,000 g" may be a thousand grams or one: a comma before exactly three digits is left for the user.
        if (ThousandsOrDecimal().IsMatch(m.Groups["amount"].Value)) return null;
        var amount = double.Parse(m.Groups["amount"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        var size = Math.Round(amount * u.ToBase, 6);
        return size > 0 ? new ParsedSize(size, u.Measure) : null;
    }

    [GeneratedRegex(@"^\s*(?<amount>\d+(?:[.,]\d+)?)\s*(?<unit>fl\.?\s*oz|[a-z]+)\.?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Quantity();

    [GeneratedRegex(@"^\d{1,3},\d{3}$")]
    private static partial Regex ThousandsOrDecimal();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
