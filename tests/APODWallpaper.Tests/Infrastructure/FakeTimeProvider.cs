namespace APODWallpaper.Tests;

internal sealed class FakeTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
{
   private DateTimeOffset utcNow = initialUtcNow;

   public override DateTimeOffset GetUtcNow() => utcNow;

   public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

   internal void Advance(TimeSpan delta) => utcNow = utcNow.Add(delta);

   internal void SetUtcNow(DateTimeOffset value) => utcNow = value;
}
