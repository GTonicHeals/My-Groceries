using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Stores.Domain;

namespace MyGroceries.Features.Stores.Services;

/// <summary>Domain rejection of a Store or Chain change. The message is user-facing: the client shows it verbatim.</summary>
public sealed class StoreException(string message) : Exception(message);

/// <summary>A refused Store or Chain change (409): the message says why, and the client shows it verbatim.</summary>
public sealed class StoreConflictException(string message) : Exception(message);

/// <summary>One account's Stores. A Store of another account is never found.</summary>
public sealed class StoreService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>The account's Stores by name, ignoring case.</summary>
    public async Task<List<Store>> ListAsync(string accountId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        // Sorted here, not in SQL: SQLite's default collation is case-sensitive.
        return (await db.Stores.AsNoTracking().OwnedBy(accountId).ToListAsync(ct))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id).ToList();
    }

    /// <summary>Adds a Store by name, with no Chain, and with a position when one is given (both coordinates or neither).</summary>
    public async Task<Store> AddAsync(string accountId, string? name, double? latitude = null, double? longitude = null, CancellationToken ct = default)
    {
        var trimmed = ValidName(name);
        var position = ValidPosition(latitude, longitude, required: false);
        var store = new Store { AccountId = accountId, Name = trimmed, Latitude = position?.Lat, Longitude = position?.Lng };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Stores.Add(store);
        await db.SaveChangesAsync(ct);
        return store;
    }

    /// <summary>
    /// Renames a Store and sets its Chain (null for none); the position is left alone. Null when the Store, or the
    /// Chain given, is not the account's.
    /// </summary>
    public async Task<Store?> UpdateAsync(string accountId, int id, string? name, int? chainId, CancellationToken ct = default)
    {
        var trimmed = ValidName(name);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var store = await db.Stores.OwnedBy(accountId).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (store is null) return null;
        if (chainId is { } cid && !await db.Chains.OwnedBy(accountId).AnyAsync(c => c.Id == cid, ct)) return null;
        store.Name = trimmed;
        store.ChainId = chainId;
        await db.SaveChangesAsync(ct);
        return store;
    }

    /// <summary>Sets where a Store is. Null when it is not the account's.</summary>
    public async Task<Store?> SetPositionAsync(string accountId, int id, double? latitude, double? longitude, CancellationToken ct = default)
    {
        var position = ValidPosition(latitude, longitude, required: true)!.Value;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var store = await db.Stores.OwnedBy(accountId).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (store is null) return null;
        store.Latitude = position.Lat;
        store.Longitude = position.Lng;
        await db.SaveChangesAsync(ct);
        return store;
    }

    /// <summary>
    /// Removes a Store, unless it has Sightings or Trips (409), so a Verdict's "seen cheapest at" or a Trip never
    /// names a missing Store.
    /// False when it is not the account's.
    /// </summary>
    public async Task<bool> DeleteAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var store = await db.Stores.OwnedBy(accountId).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (store is null) return false;
        var sightings = await db.Sightings.OwnedBy(accountId).CountAsync(s => s.StoreId == id, ct);
        var trips = await db.Trips.OwnedBy(accountId).CountAsync(t => t.StoreId == id, ct);
        if (sightings > 0 || trips > 0)
        {
            var has = string.Join(" and ", new[] { Counted(sightings, "Sighting"), Counted(trips, "Trip") }.Where(c => c is not null));
            throw new StoreConflictException(
                $"This Store has {has}, so it cannot be removed." + (sightings > 0 ? " Delete or move its Sightings first." : ""));
        }
        db.Stores.Remove(store);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string? Counted(int count, string noun) => count == 0 ? null : $"{count} {noun}{(count == 1 ? "" : "s")}";

    private static (double Lat, double Lng)? ValidPosition(double? latitude, double? longitude, bool required)
    {
        if (latitude is null && longitude is null)
            return required ? throw new StoreException("Latitude and longitude are required.") : null;
        if (latitude is not { } lat || longitude is not { } lng)
            throw new StoreException("Give both latitude and longitude, or neither.");
        if (!double.IsFinite(lat) || lat is < -90 or > 90) throw new StoreException("Latitude must be between -90 and 90.");
        if (!double.IsFinite(lng) || lng is < -180 or > 180) throw new StoreException("Longitude must be between -180 and 180.");
        return (lat, lng);
    }

    private static string ValidName(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) throw new StoreException("Name is required.");
        if (trimmed.Length > Store.NameMaxLength) throw new StoreException($"Name is at most {Store.NameMaxLength} characters.");
        return trimmed;
    }
}
