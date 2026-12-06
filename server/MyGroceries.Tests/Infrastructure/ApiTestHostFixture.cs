namespace MyGroceries.Tests.Infrastructure;

/// <summary>
/// One <see cref="ApiTestHost"/> per test class (xUnit class fixture). Tests in the class share its
/// database, so each one works in fresh accounts (<see cref="ApiTestHost.SignedInClientAsync"/>).
/// </summary>
public sealed class ApiTestHostFixture : IDisposable
{
    public ApiTestHost Host { get; } = new();

    public void Dispose() => Host.Dispose();
}
