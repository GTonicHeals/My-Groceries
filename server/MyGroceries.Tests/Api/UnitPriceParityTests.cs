using System.Text.Json;
using FluentAssertions;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Features.Sightings.Domain;
using MyGroceries.Features.Sightings.Services;

namespace MyGroceries.Tests.Api;

/// <summary>
/// The Unit price derivation against the table shared with the client (shared/unit-price-cases.json), which
/// the phone's own derivation is tested against too, so the two cannot drift apart. A row may name a
/// <c>basis</c> (per weight or volume) or a MultiBuy <c>quantity</c>; otherwise it is a package price. A converted row names <c>soldAs</c>, <c>conversion</c> and <c>productMeasure</c>.
/// </summary>
public sealed class UnitPriceParityTests
{
    public static TheoryData<string, decimal, double, string?, int?, string?, decimal?, string?, decimal?> Cases()
    {
        var data = new TheoryData<string, decimal, double, string?, int?, string?, decimal?, string?, decimal?>();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "unit-price-cases.json")));
        foreach (var c in doc.RootElement.EnumerateArray())
            data.Add(
                c.GetProperty("name").GetString()!,
                c.GetProperty("price").GetDecimal(),
                c.GetProperty("packageSize").GetDouble(),
                c.TryGetProperty("basis", out var basis) ? basis.GetString() : null,
                c.TryGetProperty("quantity", out var quantity) ? quantity.GetInt32() : null,
                c.TryGetProperty("soldAs", out var soldAs) ? soldAs.GetString() : null,
                c.TryGetProperty("conversion", out var conversion) ? conversion.GetDecimal() : null,
                c.TryGetProperty("productMeasure", out var productMeasure) ? productMeasure.GetString() : null,
                c.GetProperty("unitPrice") is { ValueKind: JsonValueKind.Number } u ? u.GetDecimal() : null);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_server_derives_the_Unit_price_in_the_shared_table(
        string name, decimal price, double packageSize, string? basis, int? quantity,
        string? soldAs, decimal? conversion, string? productMeasure, decimal? expected)
    {
        var basisValue = basis is null ? PriceBasis.Package : Enum.Parse<PriceBasis>(basis);
        // Rows that name no Measure are plain: the Product is measured by what the basis counts (volume for a package).
        var product = productMeasure is null ? basisValue.MeasureOf() ?? Measure.Volume : Enum.Parse<Measure>(productMeasure);
        var sighting = new Sighting
        {
            Price = price,
            Basis = basisValue,
            ConditionKind = quantity is null ? null : ConditionKind.MultiBuy,
            ConditionQuantity = quantity,
            Item = new Item
            {
                PackageSize = packageSize,
                SoldAs = soldAs is null ? product : Enum.Parse<Measure>(soldAs),
                Conversion = conversion,
                Product = new Product { Measure = product },
            },
        };

        UnitPriceCalculator.Derive(sighting).Should().Be(expected, name);
    }
}
