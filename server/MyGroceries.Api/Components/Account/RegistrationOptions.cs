namespace MyGroceries.Components.Account;

/// <summary>Whether visitors can create accounts: the host's <c>Registration:Mode</c> setting.</summary>
public enum RegistrationMode
{
    Open,
    Closed,
}

public sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    public RegistrationMode Mode { get; set; } = RegistrationMode.Open;

    public bool IsOpen => Mode == RegistrationMode.Open;
}
