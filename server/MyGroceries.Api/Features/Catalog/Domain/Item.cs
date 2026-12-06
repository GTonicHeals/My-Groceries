using MyGroceries.Data;

namespace MyGroceries.Features.Catalog.Domain;

/// <summary>One specific brand and size of a Product. Belongs to exactly one Product.</summary>
public class Item : IAccountOwned
{
    public const int NameMaxLength = 150;
    public const int BrandMaxLength = 100;
    public const double MaxPackageSize = 100_000;

    public int Id { get; set; }
    public string AccountId { get; set; } = "";
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? Brand { get; set; }

    /// <summary>The Measure this Item is sold by. Usually its Product's; a banana is sold by Count on a Product measured by Weight.</summary>
    public Measure SoldAs { get; set; }

    /// <summary>In the base unit of <see cref="SoldAs"/>: kg for Weight, L for Volume, each for Count.</summary>
    public double PackageSize { get; set; }

    /// <summary>
    /// How many of the Product's base units one <see cref="SoldAs"/> base unit is (1 each is 0.12 kg).
    /// Only for an Item sold differently from its Product; null when not needed or not yet known.
    /// </summary>
    public decimal? Conversion { get; set; }

    /// <summary>The barcode on the package, as normalized by the catalog (UPC-A becomes EAN-13). Unique per account.</summary>
    public string? Barcode { get; set; }

    public const int BarcodeMaxLength = 32;

    public const decimal MaxConversion = 1_000_000m;
}
