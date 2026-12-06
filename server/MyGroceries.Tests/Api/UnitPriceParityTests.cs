using System.Text.Json;
using FluentAssertions;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Features.Sightings.Domain;
using MyGroceries.Features.Sightings.Services;

namespace MyGroceries.Tests.Api;

/// <summary>
/// The Unit price derivation against the table shared with the client (shared/unit-price-cases.json), which
/// the phone's own derivation is tested against too, so the two cannot drift apart. A row may name a
/// <c>basis</c> (per weight or volume) or a MultiBuy <c>quantity</c>; otherwise it is a package price.
/// </summary>
public sealed class UnitPriceParityTests
{
    public static TheoryData<string, decimal, double, string?, int?, decimal?> Cases()
    {
        var data = new TheoryData<string, decimal, double, string?, int?, decimal?>();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "unit-price-cases.json")));
        foreach (var c in doc.RootElement.EnumerateArray())
            data.Add(
                c.GetProperty("name").GetString()!,
                c.GetProperty("price").GetDecimal(),
                c.GetProperty("packageSize").GetDouble(),
                c.TryGetProperty("basis", out var basis) ? basis.GetString() : null,
                c.TryGetProperty("quantity", out var quantity) ? quantity.GetInt32() : null,
                c.GetProperty("unitPrice") is { ValueKind: JsonValueKind.Number } u ? u.GetDecimal() : null);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_server_derives_the_Unit_price_in_the_shared_table(
        string name, decimal price, double packageSize, string? basis, int? quantity, decimal? expected)
    {
        var sighting = new Sighting
        {
            Price = price,
            Basis = basis is null ? PriceBasis.Package : Enum.Parse<PriceBasis>(basis),
            ConditionKind = quantity is null ? null : ConditionKind.MultiBuy,
            ConditionQuantity = quantity,
            Item = new Item { PackageSize = packageSize },
        };

        UnitPriceCalculator.Derive(sighting).Should().Be(expected, name);
    }
}
