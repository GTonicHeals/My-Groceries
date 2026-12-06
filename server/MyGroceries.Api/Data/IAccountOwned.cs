namespace MyGroceries.Data;

/// <summary>
/// A record that belongs to exactly one account. Nothing is shared between accounts.
/// <para>Implementing this is the whole convention: <see cref="AppDbContext"/> gives every such entity a required
/// foreign key to its account (deleted with the account, indexed). Reads and writes go through
/// <see cref="AccountOwnedQueries.OwnedBy{T}"/> with the caller's account id (<c>ApiEndpoints.AccountId</c>), never
/// an id taken from the request, and a record of another account is answered as not found.</para>
/// </summary>
public interface IAccountOwned
{
    string AccountId { get; set; }
}

public static class AccountOwnedQueries
{
    /// <summary>Only the records that belong to <paramref name="accountId"/>.</summary>
    public static IQueryable<T> OwnedBy<T>(this IQueryable<T> query, string accountId) where T : IAccountOwned =>
        query.Where(e => e.AccountId == accountId);
}
