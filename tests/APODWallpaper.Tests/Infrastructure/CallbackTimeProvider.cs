namespace APODWallpaper.Tests;

internal sealed class CallbackTimeProvider(DateTimeOffset utcNow, Action onGetUtcNow) : TimeProvider
{
   public override DateTimeOffset GetUtcNow()
   {
      onGetUtcNow();
      return utcNow;
   }

   public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
