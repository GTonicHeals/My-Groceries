using Microsoft.AspNetCore.Identity;

namespace MyGroceries.Data;

/// <summary>An account. Everything else in the database belongs to exactly one account (<see cref="IAccountOwned"/>).</summary>
public class AppUser : IdentityUser
{
}
