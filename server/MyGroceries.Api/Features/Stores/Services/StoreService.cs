using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Stores.Domain;

namespace MyGroceries.Features.Stores.Services;

/// <summary>Domain rejection of a Store change. The message is user-facing: the client shows it verbatim.</summary>
public sealed class StoreException(string message) : Exception(message);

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

    /// <summary>Adds a Store by name, with no position.</summary>
    public async Task<Store> AddAsync(string accountId, string? name, CancellationToken ct = default)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) throw new StoreException("Name is required.");
        if (trimmed.Length > Store.NameMaxLength) throw new StoreException($"Name is at most {Store.NameMaxLength} characters.");
        var store = new Store { AccountId = accountId, Name = trimmed };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Stores.Add(store);
        await db.SaveChangesAsync(ct);
        return store;
    }
}
