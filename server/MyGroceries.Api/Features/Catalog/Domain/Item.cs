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

    /// <summary>In the Product's base unit: kg for Weight, L for Volume, each for Count.</summary>
    public double PackageSize { get; set; }
}
