using MyGroceries.Data;

namespace MyGroceries.Features.Catalog.Domain;

/// <summary>A generic grocery good such as "2% milk", however specific the account chose to make it.</summary>
public class Product : IAccountOwned
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }
    public string AccountId { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Set at creation, never changed.</summary>
    public Measure Measure { get; set; }

    public List<Item> Items { get; set; } = [];
}
