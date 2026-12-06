using System.Text.Json;
using FluentAssertions;
using MyGroceries.Features.Catalog.Domain;
using MyGroceries.Features.Sightings.Domain;
using MyGroceries.Features.Sightings.Services;

namespace MyGroceries.Tests.Api;

/// <summary>
/// The Unit price derivation against the table shared with the client (shared/unit-price-cases.json), which
/// the phone's own derivation is tested against too, so the two cannot drift apart.
/// </summary>
public sealed class UnitPriceParityTests
{
    public static TheoryData<string, decimal, double, decimal?> Cases()
    {
        var data = new TheoryData<string, decimal, double, decimal?>();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "unit-price-cases.json")));
        foreach (var c in doc.RootElement.EnumerateArray())
            data.Add(
                c.GetProperty("name").GetString()!,
                c.GetProperty("price").GetDecimal(),
                c.GetProperty("packageSize").GetDouble(),
                c.GetProperty("unitPrice") is { ValueKind: JsonValueKind.Number } u ? u.GetDecimal() : null);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_server_derives_the_Unit_price_in_the_shared_table(string name, decimal price, double packageSize, decimal? expected)
    {
        var sighting = new Sighting { Price = price, Item = new Item { PackageSize = packageSize } };

        UnitPriceCalculator.Derive(sighting).Should().Be(expected, name);
    }
}
