using System.Globalization;
using System.Net;

namespace APODWallpaper.Tests;

internal static class ApodServiceTests
{
   internal static async Task RunAllAsync()
   {
      await FeedSkipsVideosAndMissingImagesAndSortsDescendingAsync();
      await FeedPaginatesUntilShortPageAsync();
      await FeedRejectsHttpRedirectDowngradeAsync();
      await OfflineFeedPropagatesHttpRequestExceptionAsync();
      await ArchiveEntryDecodesHtmlAndValidatesDatesAsync();
      await ArchiveDateOutOfRangeThrowsUsingInjectedClockAsync();
      await RandomSelectionSkipsGapsAndSucceedsDeterministicallyAsync();
      await DownloadOriginalPreservesBytesAndRefusesOverwriteAsync();
      await DownloadJpegRejectsNonImageAndCorruptAndOversizedPayloadsAsync();
      await DownloadBodyHonorsClientTimeoutAsync();
   }

   private static async Task FeedSkipsVideosAndMissingImagesAndSortsDescendingAsync()
   {
      var imageBytes = TestImages.CreateJpeg(2, 2);
      var requests = new List<string>();

      using var client = new HttpClient(new FakeHttpHandler(request =>
      {
         requests.Add(request.RequestUri!.ToString());

         if (request.RequestUri!.AbsolutePath.EndsWith("apod-basic", StringComparison.Ordinal))
         {
            return TestHttpResponses.Json("""
               [
                  {"date":"2026-12-18","title":"Older &amp; Photo","media_type":"image","hdurl":"https://example.test/older.jpg","url":"https://science.nasa.gov/older"},
                  {"date":"2026-12-21","title":"Video","media_type":"video","hdurl":"","url":"https://science.nasa.gov/video"},
                  {"date":"2026-12-20","title":"Missing","media_type":"image","hdurl":"","url":"https://science.nasa.gov/missing"},
                  {"date":"2026-12-19","title":"Photo","media_type":"image","hdurl":"https://example.test/photo.jpg","url":"https://science.nasa.gov/photo"}
               ]
               """);
         }

         if (string.Equals(request.RequestUri!.AbsolutePath, "/photo.jpg", StringComparison.Ordinal))
         {
            return TestHttpResponses.Bytes(imageBytes, "image/jpeg");
         }

         return new HttpResponseMessage(HttpStatusCode.NotFound);
      }));

      var service = new ApodService(client);
      var candidates = new List<ApodEntry>();

      await foreach (var entry in service.GetImageCandidatesAsync(CancellationToken.None))
      {
         candidates.Add(entry);
      }

      TestAssert.Equal(2, candidates.Count, "filtered candidate count");
      TestAssert.Equal("2026-12-19", candidates[0].Date, "newest image sorted first");
      TestAssert.Equal("2026-12-18", candidates[1].Date, "older image sorted second");
      TestAssert.Equal("Older & Photo", candidates[1].Title, "HTML title decoded");

      var temp = Path.Combine(
         Path.GetTempPath(),
         string.Create(CultureInfo.InvariantCulture, $"apod-wallpaper-test-{Guid.NewGuid():N}.jpg"));

      try
      {
         await service.DownloadJpegAsync(candidates[0], temp, CancellationToken.None);
         using var decoded = Image.FromFile(temp);
         TestAssert.True(decoded.Width == 2 && decoded.Height == 2, "image download and conversion");
      }
      finally
      {
         FileCleanup.TryDeleteFile(temp);
      }

      TestAssert.Equal(2, requests.Count, "only one feed and one image request");
   }

   private static async Task FeedPaginatesUntilShortPageAsync()
   {
      var page1Entries = new List<string>(25);

      for (var i = 0; i < 25; i++)
      {
         var date = new DateOnly(2026, 11, 1).AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
         page1Entries.Add($$"""{"date":"{{date}}","title":"Video","media_type":"video","hdurl":"","url":"https://science.nasa.gov/v"}""");
      }

      var page1Json = "[" + string.Join(',', page1Entries) + "]";
      var page2Json = """[{"date":"2026-10-31","title":"Page Two","media_type":"image","hdurl":"https://example.test/p2.jpg","url":"https://science.nasa.gov/p2"}]""";
      var pagesRequested = new List<string>();

      using var client = new HttpClient(new FakeHttpHandler(request =>
      {
         pagesRequested.Add(request.RequestUri!.Query);

         return request.RequestUri.Query.Contains("page=1", StringComparison.Ordinal)
            ? TestHttpResponses.Json(page1Json)
            : TestHttpResponses.Json(page2Json);
      }));

      var service = new ApodService(client);
      var candidates = new List<ApodEntry>();

      await foreach (var entry in service.GetImageCandidatesAsync(CancellationToken.None))
      {
         candidates.Add(entry);
      }

      TestAssert.Equal(2, pagesRequested.Count, "two feed pages requested");
      TestAssert.Equal(1, candidates.Count, "second page candidate yielded");
      TestAssert.Equal("2026-10-31", candidates[0].Date, "second page date");
   }

   private static async Task FeedRejectsHttpRedirectDowngradeAsync()
   {
      using var client = new HttpClient(new FakeHttpHandler(_ =>
         TestHttpResponses.WithFinalRequestUri(
            TestHttpResponses.Json("[]"),
            new Uri("http://science.nasa.gov/wp-json/wp/v2/apod-basic"))));

      var service = new ApodService(client);

      await TestAssert.ExpectAsync<InvalidDataException>(async () =>
      {
         await foreach (var _ in service.GetImageCandidatesAsync(CancellationToken.None))
         {
         }
      }, "HTTP redirect downgrade rejected");
   }

   private static async Task OfflineFeedPropagatesHttpRequestExceptionAsync()
   {
      using var client = new HttpClient(new FakeHttpHandler(_ => throw new HttpRequestException("offline")));
      var service = new ApodService(client);

      await TestAssert.ExpectAsync<HttpRequestException>(async () =>
      {
         await foreach (var _ in service.GetImageCandidatesAsync(CancellationToken.None))
         {
         }
      }, "offline feed throws HttpRequestException");
   }

   private static async Task ArchiveEntryDecodesHtmlAndValidatesDatesAsync()
   {
      var png = TestImages.CreatePng(3, 2);
      using var handler = new ArchiveHandler(png);
      using var client = new HttpClient(handler);
      var service = new ApodService(client);
      var date = new DateOnly(1995, 6, 16);

      var entry = await service.GetByDateAsync(date, CancellationToken.None);

      TestAssert.Equal("1995-06-16", entry.Date, "archive entry date");
      TestAssert.Equal("A & B\nC", entry.Explanation, "archive entry HTML explanation");
      TestAssert.Equal("NASA", entry.Copyright, "archive entry credit fallback");

      await TestAssert.ExpectAsync<ArgumentOutOfRangeException>(
         () => service.GetByDateAsync(date.AddDays(-1), CancellationToken.None),
         "date before FirstDate rejected");

      await TestAssert.ExpectAsync<InvalidDataException>(
         () => service.GetByDateAsync(date.AddDays(1), CancellationToken.None),
         "404 archive gap rejected");

      await TestAssert.ExpectAsync<InvalidDataException>(
         () => service.GetByDateAsync(date.AddDays(2), CancellationToken.None),
         "video archive day rejected");

      await TestAssert.ExpectAsync<InvalidDataException>(
         () => service.GetByDateAsync(date.AddDays(3), CancellationToken.None),
         "non-HTTPS archive image rejected");
   }

   private static async Task ArchiveDateOutOfRangeThrowsUsingInjectedClockAsync()
   {
      var clock = new FakeTimeProvider(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero));
      using var client = new HttpClient(new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
      var service = new ApodService(client, clock);

      await TestAssert.ExpectAsync<ArgumentOutOfRangeException>(
         () => service.GetByDateAsync(new DateOnly(2026, 6, 11), CancellationToken.None),
         "future date rejected against injected clock");
   }

   private static async Task RandomSelectionSkipsGapsAndSucceedsDeterministicallyAsync()
   {
      var png = TestImages.CreatePng(3, 2);
      var clock = new FakeTimeProvider(new DateTimeOffset(1995, 6, 20, 12, 0, 0, TimeSpan.Zero));
      using var handler = new ArchiveHandler(png) { SimulateGaps = true };
      using var client = new HttpClient(handler);
      var service = new ApodService(client, clock, new Random(42));

      var entry = await service.GetRandomAsync(CancellationToken.None);

      TestAssert.True(entry.Date is "1995-06-16" or "1995-06-20", "random archive skips gaps");
   }

   private static async Task DownloadOriginalPreservesBytesAndRefusesOverwriteAsync()
   {
      var png = TestImages.CreatePng(3, 2);
      using var handler = new ArchiveHandler(png);
      using var client = new HttpClient(handler);
      var service = new ApodService(client);
      var entry = await service.GetByDateAsync(ApodService.FirstDate, CancellationToken.None);

      var destination = Path.Combine(
         Path.GetTempPath(),
         string.Create(CultureInfo.InvariantCulture, $"apod-orig-{Guid.NewGuid():N}.png"));

      try
      {
         await service.DownloadOriginalAsync(entry, destination, CancellationToken.None);

         await TestAssert.ExpectAsync<IOException>(
            () => service.DownloadOriginalAsync(entry, destination, CancellationToken.None),
            "existing original file is not overwritten");

         TestAssert.True(File.ReadAllBytes(destination).SequenceEqual(png), "original image bytes preserved");
      }
      finally
      {
         FileCleanup.TryDeleteFile(destination);
      }
   }

   private static async Task DownloadJpegRejectsNonImageAndCorruptAndOversizedPayloadsAsync()
   {
      var entry = new ApodEntry("2026-12-19", "Test", "image", "https://example.test/asset", "https://science.nasa.gov/a");
      var destination = Path.Combine(
         Path.GetTempPath(),
         string.Create(CultureInfo.InvariantCulture, $"apod-invalid-{Guid.NewGuid():N}.jpg"));

      try
      {
         using var htmlClient = new HttpClient(new FakeHttpHandler(_ => TestHttpResponses.Bytes("<html></html>"u8.ToArray(), "text/html")));

         await TestAssert.ExpectAsync<InvalidDataException>(
            () => new ApodService(htmlClient).DownloadJpegAsync(entry, destination, CancellationToken.None),
            "non-image media type rejected");

         using var oversizedClient = new HttpClient(new FakeHttpHandler(_ =>
         {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
            response.Content.Headers.ContentLength = 61 * 1024 * 1024;
            return response;
         }));

         await TestAssert.ExpectAsync<InvalidDataException>(
            () => new ApodService(oversizedClient).DownloadJpegAsync(entry, destination, CancellationToken.None),
            "oversized content-length rejected");

         using var downgradeClient = new HttpClient(new FakeHttpHandler(_ =>
            TestHttpResponses.WithFinalRequestUri(
               TestHttpResponses.Bytes(TestImages.CreateJpeg(), "image/jpeg"),
               new Uri("http://example.test/asset"))));

         await TestAssert.ExpectAsync<InvalidDataException>(
            () => new ApodService(downgradeClient).DownloadJpegAsync(entry, destination, CancellationToken.None),
            "image redirect downgrade rejected");

         TestAssert.True(!File.Exists(destination), "failed downloads leave no partial file");
      }
      finally
      {
         FileCleanup.TryDeleteFile(destination);
      }
   }

   private static async Task DownloadBodyHonorsClientTimeoutAsync()
   {
      var entry = new ApodEntry("2026-12-19", "Slow", "image", "https://example.test/slow.jpg", "https://science.nasa.gov/slow");
      var destination = Path.Combine(
         Path.GetTempPath(),
         string.Create(CultureInfo.InvariantCulture, $"apod-slow-{Guid.NewGuid():N}.jpg"));

      try
      {
         using var slowClient = new HttpClient(new SlowHandler()) { Timeout = TimeSpan.FromMilliseconds(150) };

         await TestAssert.ExpectAsync<OperationCanceledException>(
            () => new ApodService(slowClient).DownloadJpegAsync(entry, destination, CancellationToken.None),
            "stalled image body triggers timeout");
      }
      finally
      {
         FileCleanup.TryDeleteFile(destination);
      }
   }
}
