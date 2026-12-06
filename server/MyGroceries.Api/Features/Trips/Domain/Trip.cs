using MyGroceries.Data;
using MyGroceries.Features.Stores.Domain;

namespace MyGroceries.Features.Trips.Domain;

/// <summary>
/// One shopping visit to one Store, ending in one receipt. Its <see cref="Total"/>, taxes included, is what was
/// spent. Made by confirming a read receipt; the Receipt Sightings read from it carry its id.
/// </summary>
public class Trip : IAccountOwned
{
    public const decimal MaxTotal = 1_000_000m;

    public int Id { get; set; }
    public string AccountId { get; set; } = "";
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;

    /// <summary>The day of the visit (the receipt's date unless the user changed it).</summary>
    public DateOnly Date { get; set; }

    /// <summary>What was paid, taxes included.</summary>
    public decimal Total { get; set; }

    /// <summary>The receipt confirmed into this Trip.</summary>
    public int ReceiptId { get; set; }
}
