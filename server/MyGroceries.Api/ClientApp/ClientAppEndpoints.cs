namespace MyGroceries.ClientApp;

/// <summary>
/// Serves the React client (built into wwwroot) at the site root, with a history-API fallback so any app
/// path (<c>/products/12</c>) gets the client, which then routes. Signed-out visitors go to the sign-in page.
/// </summary>
public static class ClientAppEndpoints
{
    /// <summary>
    /// Fallback route. The <c>nonfile</c> constraint means file-like paths (/assets/index-abc.js) match no
    /// endpoint, so UseStaticFiles serves them (or they 404) instead of the client. As a fallback it loses to
    /// every other route (/api, /Account).
    /// </summary>
    public const string FallbackPattern = "{**path:nonfile}";

    public static IResult ServeClient(string indexPath, HttpContext http)
    {
        if (!File.Exists(indexPath))
            return Results.Text(
                "The client hasn't been built. Run npm run build at the repo root.",
                "text/plain", statusCode: StatusCodes.Status503ServiceUnavailable);

        // Always revalidate the client's page so a new build's fingerprinted assets are picked up immediately.
        http.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
        return Results.File(indexPath, "text/html; charset=utf-8");
    }

    /// <summary>Fingerprinted build assets are immutable; other static files revalidate.</summary>
    public static string AssetCacheControl(PathString path) =>
        path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache";

    public static WebApplication MapClientApp(this WebApplication app)
    {
        var index = Path.Combine(
            app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html");

        app.MapGet("/", (HttpContext http) => ServeClient(index, http)).RequireAuthorization();
        app.MapFallback(FallbackPattern, (HttpContext http) => ServeClient(index, http)).RequireAuthorization();
        return app;
    }
}
