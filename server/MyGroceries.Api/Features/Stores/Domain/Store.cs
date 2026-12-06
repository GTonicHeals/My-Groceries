using MyGroceries.Data;

namespace MyGroceries.Features.Stores.Domain;

/// <summary>
/// One grocery store location. Position is optional: a Store added by name has none until GPS detection
/// (which saves the position of a Store it has not seen before).
/// </summary>
public class Store : IAccountOwned
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }
    public string AccountId { get; set; } = "";
    public string Name { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    /// <summary>The Chain this Store belongs to, if any. Branches of one Chain stay separate Stores.</summary>
    public int? ChainId { get; set; }
}
