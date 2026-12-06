namespace MyGroceries.Components.Account;

/// <summary>
/// <c>App:PublicUrl</c>: the address people open the app at, e.g. <c>https://groceries.example.com</c>. Every emailed
/// link (confirmation, password reset) is built from it, never from the request's Host header, which a client can
/// forge. Required when SMTP is configured; startup fails without a valid one (<see cref="Validate"/>).
/// </summary>
public sealed class PublicUrlOptions
{
    public const string SectionName = "App";

    public string? PublicUrl { get; set; }

    /// <summary>The validated base URL, always ending in a slash so relative paths resolve under it.</summary>
    public Uri BaseUri => Parse(PublicUrl) ?? throw new InvalidOperationException(Problem);

    /// <summary>Throws at startup when <c>App:PublicUrl</c> is missing or not an absolute http(s) URL.</summary>
    public static void Validate(string? publicUrl)
    {
        if (Parse(publicUrl) is null)
            throw new InvalidOperationException(Problem);
    }

    private const string Problem =
        "Email:Smtp:Host is set, so App:PublicUrl (env App__PublicUrl) must be the absolute http(s) address people open " +
        "the app at, e.g. https://groceries.example.com. Links in emails are built from it.";

    private static Uri? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return null;
        return uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");
    }
}
