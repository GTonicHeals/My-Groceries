using System.Net;
using FluentAssertions;
using MyGroceries.Tests.Infrastructure;

namespace MyGroceries.Tests.Api;

/// <summary>
/// The installable app's files (the service worker and the web app manifest the client build writes into
/// wwwroot) are served to anyone, and always revalidated so a new build reaches installed apps.
/// </summary>
[Collection(ApiHostCollection.Name)]
public sealed class InstallableAppTests(ApiTestHostFixture fixture) : IClassFixture<ApiTestHostFixture>
{
    private ApiTestHost Host => fixture.Host;

    [Theory]
    [InlineData("sw.js", "text/javascript")]
    [InlineData("manifest.webmanifest", "application/manifest+json")]
    public async Task The_service_worker_and_manifest_are_served_and_always_revalidated(string file, string mediaType)
    {
        await File.WriteAllTextAsync(Path.Combine(Host.WebRoot, file), "{}");

        var res = await Host.CreateClient().GetAsync("/" + file);

        res.StatusCode.Should().Be(HttpStatusCode.OK);
        res.Content.Headers.ContentType!.MediaType.Should().Be(mediaType);
        res.Headers.CacheControl!.NoCache.Should().BeTrue();
        res.Headers.CacheControl.MaxAge.Should().BeNull();
    }
}
