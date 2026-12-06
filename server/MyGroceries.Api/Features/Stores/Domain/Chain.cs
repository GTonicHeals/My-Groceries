using MyGroceries.Data;

namespace MyGroceries.Features.Stores.Domain;

/// <summary>A grocery brand (Maxi, IGA) that Stores optionally belong to. Names are unique per account, ignoring case.</summary>
public class Chain : IAccountOwned
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }
    public string AccountId { get; set; } = "";
    public string Name { get; set; } = "";
}
