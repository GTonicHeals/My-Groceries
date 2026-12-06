using MyGroceries.Features.Trips.Domain;

namespace MyGroceries.Api;

/// <summary>A Trip: the Store, the date, what was paid with taxes, and the receipt it was confirmed from.</summary>
public sealed record TripResponse(int Id, int StoreId, string StoreName, DateOnly Date, decimal Total, int ReceiptId)
{
    public static TripResponse From(Trip t) => new(t.Id, t.StoreId, t.Store.Name, t.Date, t.Total, t.ReceiptId);
}
