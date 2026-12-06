namespace MyGroceries.Tests.Infrastructure;

/// <summary>A controllable <see cref="TimeProvider"/>: the fake clock of the API test seam.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    // Pin the local zone to UTC so date-granular logic is deterministic on any machine.
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void Advance(TimeSpan by) => Now += by;
}
