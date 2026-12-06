namespace MyGroceries.Components.Account;

/// <summary>
/// The name suggested for a new passkey, such as "Safari on iPhone", read from the browser's User-Agent so each
/// device's passkey is told apart without typing. Only a suggestion: the user can change it before adding.
/// </summary>
internal static class PasskeyDeviceName
{
    public const int MaxLength = 100;

    private const string Fallback = "Passkey";

    // Order matters: Edge and Opera also say "Chrome", Chrome also says "Safari"; iOS and Android also say "Mac"/"Linux".
    private static readonly (string Token, string Name)[] Browsers =
    [
        ("Edg/", "Edge"), ("EdgiOS/", "Edge"), ("OPR/", "Opera"), ("SamsungBrowser/", "Samsung Internet"),
        ("Firefox/", "Firefox"), ("FxiOS/", "Firefox"), ("CriOS/", "Chrome"), ("Chrome/", "Chrome"), ("Safari/", "Safari"),
    ];

    private static readonly (string Token, string Name)[] Devices =
    [
        ("iPhone", "iPhone"), ("iPad", "iPad"), ("Android", "Android"), ("Windows", "Windows"),
        ("Macintosh", "Mac"), ("CrOS", "ChromeOS"), ("Linux", "Linux"),
    ];

    public static string FromUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            return Fallback;

        var browser = Browsers.FirstOrDefault(b => userAgent.Contains(b.Token, StringComparison.Ordinal)).Name;
        var device = Devices.FirstOrDefault(d => userAgent.Contains(d.Token, StringComparison.Ordinal)).Name;
        return (browser, device) switch
        {
            (not null, not null) => $"{browser} on {device}",
            (not null, null) => browser,
            (null, not null) => device,
            _ => Fallback,
        };
    }
}
