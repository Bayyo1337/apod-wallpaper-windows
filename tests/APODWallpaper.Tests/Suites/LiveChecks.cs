using System.Globalization;

namespace APODWallpaper.Tests;

internal static class LiveChecks
{
   internal static async Task RunUpdateLiveAsync()
   {
      using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
      client.DefaultRequestHeaders.UserAgent.ParseAdd("APODWallpaperForWindows-Tests/0.2.0");

      var service = new UpdateService(client);
      var update = await service.CheckAsync(new Version(0, 1, 0), CancellationToken.None);
      TestAssert.True(update is not null, "live GitHub release found");

      var downloaded = await service.DownloadAsync(update!, CancellationToken.None);

      try
      {
         TestAssert.True(new FileInfo(downloaded).Length > 1_000_000, "live installer downloaded and verified");
      }
      finally
      {
         FileCleanup.TryDeleteDirectory(Path.GetDirectoryName(downloaded));
      }

      Console.WriteLine($"Live update {update!.Tag} downloaded and verified.");
   }

   internal static async Task RunApodLiveAsync()
   {
      using var client = HttpClientFactory.Create(new Version(0, 2, 0));
      var service = new ApodService(client);

      await using var enumerator = service.GetImageCandidatesAsync(CancellationToken.None).GetAsyncEnumerator();
      TestAssert.True(await enumerator.MoveNextAsync(), "live NASA feed has a usable image");

      var archiveEntry = await service.GetByDateAsync(ApodService.FirstDate, CancellationToken.None);
      TestAssert.True(
         string.Equals(archiveEntry.Date, "1995-06-16", StringComparison.Ordinal) &&
         !string.IsNullOrWhiteSpace(archiveEntry.Explanation),
         "live archive metadata");

      var liveTemp = Path.Combine(
         Path.GetTempPath(),
         string.Create(CultureInfo.InvariantCulture, $"apod-wallpaper-live-{Guid.NewGuid():N}.jpg"));

      try
      {
         await service.DownloadJpegAsync(enumerator.Current, liveTemp, CancellationToken.None);
         using var decoded = Image.FromFile(liveTemp);

         TestAssert.True(decoded.Width > 100 && decoded.Height > 100, "live NASA image download");
         Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Live APOD {enumerator.Current.Date}: {decoded.Width}x{decoded.Height}."));
      }
      finally
      {
         FileCleanup.TryDeleteFile(liveTemp);
      }
   }
}
