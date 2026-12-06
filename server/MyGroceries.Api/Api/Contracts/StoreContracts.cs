using MyGroceries.Features.Stores.Domain;

namespace MyGroceries.Api;

// Request/response records for the Store and Chain endpoints (camelCase JSON; must match src/api/types.ts).

public sealed record StoreResponse(int Id, string Name, double? Latitude, double? Longitude, int? ChainId)
{
    public static StoreResponse From(Store s) => new(s.Id, s.Name, s.Latitude, s.Longitude, s.ChainId);
}

/// <summary>Adds a Store by name; a position (both coordinates, or neither) is what GPS detection saves for a new Store.</summary>
public sealed record AddStoreRequest(string? Name, double? Latitude = null, double? Longitude = null);

/// <summary>Sets where an existing Store is.</summary>
public sealed record StorePositionRequest(double? Latitude, double? Longitude);

/// <summary>Renames a Store and sets its Chain (null for none). The position is not editable here.</summary>
public sealed record EditStoreRequest(string? Name, int? ChainId);

public sealed record ChainResponse(int Id, string Name)
{
    public static ChainResponse From(Chain c) => new(c.Id, c.Name);
}

public sealed record ChainRequest(string? Name);
