using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Stores.Domain;

namespace MyGroceries.Features.Stores.Services;

/// <summary>One account's Chains. A Chain of another account is never found.</summary>
public sealed class ChainService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>The account's Chains by name, ignoring case.</summary>
    public async Task<List<Chain>> ListAsync(string accountId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await db.Chains.AsNoTracking().OwnedBy(accountId).ToListAsync(ct))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id).ToList();
    }

    public async Task<Chain> AddAsync(string accountId, string? name, CancellationToken ct = default)
    {
        var trimmed = Validated(name);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await RefuseDuplicateAsync(db, accountId, trimmed, exceptId: null, ct);
        var chain = new Chain { AccountId = accountId, Name = trimmed };
        db.Chains.Add(chain);
        await db.SaveChangesAsync(ct);
        return chain;
    }

    /// <summary>Renames a Chain; null when it is not the account's.</summary>
    public async Task<Chain?> RenameAsync(string accountId, int id, string? name, CancellationToken ct = default)
    {
        var trimmed = Validated(name);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var chain = await db.Chains.OwnedBy(accountId).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chain is null) return null;
        await RefuseDuplicateAsync(db, accountId, trimmed, exceptId: id, ct);
        chain.Name = trimmed;
        await db.SaveChangesAsync(ct);
        return chain;
    }

    /// <summary>Removes a Chain, always: its Stores stay, without a Chain. False when it is not the account's.</summary>
    public async Task<bool> DeleteAsync(string accountId, int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var chain = await db.Chains.OwnedBy(accountId).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chain is null) return false;
        await db.Stores.OwnedBy(accountId).Where(s => s.ChainId == id)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.ChainId, (int?)null), ct);
        db.Chains.Remove(chain);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string Validated(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) throw new StoreException("Name is required.");
        if (trimmed.Length > Chain.NameMaxLength) throw new StoreException($"Name is at most {Chain.NameMaxLength} characters.");
        return trimmed;
    }

    private static async Task RefuseDuplicateAsync(AppDbContext db, string accountId, string name, int? exceptId, CancellationToken ct)
    {
        var names = await db.Chains.OwnedBy(accountId).Where(c => c.Id != exceptId).Select(c => c.Name).ToListAsync(ct);
        if (names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            throw new StoreConflictException($"You already have a Chain named {name}.");
    }
}
