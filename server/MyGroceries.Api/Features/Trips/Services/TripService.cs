using Microsoft.EntityFrameworkCore;
using MyGroceries.Data;
using MyGroceries.Features.Trips.Domain;

namespace MyGroceries.Features.Trips.Services;

/// <summary>One account's Trips. A Trip is made by confirming a receipt (<c>ReceiptConfirmationService</c>).</summary>
public sealed class TripService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>The account's Trips with their Store loaded, newest first.</summary>
    public async Task<List<Trip>> ListAsync(string accountId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Trips.AsNoTracking().OwnedBy(accountId).Include(t => t.Store)
            .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id)
            .ToListAsync(ct);
    }
}
