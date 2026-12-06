using MyGroceries.Features.Stores.Domain;

namespace MyGroceries.Api;

// Request/response records for the Store and Chain endpoints (camelCase JSON; must match src/api/types.ts).

public sealed record StoreResponse(int Id, string Name, double? Latitude, double? Longitude, int? ChainId)
{
    public static StoreResponse From(Store s) => new(s.Id, s.Name, s.Latitude, s.Longitude, s.ChainId);
}

public sealed record AddStoreRequest(string? Name);

/// <summary>Renames a Store and sets its Chain (null for none). The position is not editable here.</summary>
public sealed record EditStoreRequest(string? Name, int? ChainId);

public sealed record ChainResponse(int Id, string Name)
{
    public static ChainResponse From(Chain c) => new(c.Id, c.Name);
}

public sealed record ChainRequest(string? Name);
