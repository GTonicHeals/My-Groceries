namespace MyGroceries.Features.Sightings.Domain;

/// <summary>What a Special's price depends on.</summary>
public enum ConditionKind
{
    /// <summary>"2 for $5": the entered price is the total for a quantity of packages.</summary>
    MultiBuy,

    /// <summary>Only with a store membership: the entered price is the member price.</summary>
    Member,
}
