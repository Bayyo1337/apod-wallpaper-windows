using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace APODWallpaper.Tests;

internal static class UpdateServiceTests
{
   private const string InstallerName = "APODWallpaper-Setup-0.1.2-win-x64.exe";
   private const string InstallerUrl = $"https://github.com/Bayyo1337/apod-wallpaper-windows/releases/download/v0.1.2/{InstallerName}";

   internal static async Task RunAllAsync()
   {
      await DetectsNewReleaseAndIgnoresCurrentVersionAsync();
      await MissingReleaseNotesStillProvidesReleaseLinkAsync();
      await RejectsMalformedMetadataAndInvalidTagsAndUntrustedUrlsAndBadDigestsAsync();
      await DownloadsAndVerifiesChecksumWithMonotonicProgressAsync();
      await DownloadsUnknownLengthPayloadAndVerifiesChecksumAsync();
      await RejectsMismatchedChecksumAndCleansTempDirectoryAsync();
      await CancellationCleansTempDirectoryAsync();
      await RejectsHttpRedirectDowngradeOnDownloadAsync();
   }

   private static async Task DetectsNewReleaseAndIgnoresCurrentVersionAsync()
   {
      var installerBytes = "installer test payload"u8.ToArray();
      var releaseJson = BuildReleaseJson("v0.1.2", "## Changes\n- Improved updates", InstallerName, InstallerUrl, installerBytes);

      using var client = CreateUpdateClient(releaseJson, installerBytes);
      var service = new UpdateService(client);

      var available = await service.CheckAsync(new Version(0, 1, 1), CancellationToken.None);

      TestAssert.Equal("v0.1.2", available?.Tag, "new release detected");
      TestAssert.Equal("## Changes\n- Improved updates", available?.ReleaseNotes, "release notes retained");
      TestAssert.Equal(
         "https://github.com/Bayyo1337/apod-wallpaper-windows/releases/tag/v0.1.2",
         available?.ReleaseUrl,
         "release link points to repository");

      TestAssert.True(await service.CheckAsync(new Version(0, 1, 2), CancellationToken.None) is null, "current release ignored");
      TestAssert.True(await service.CheckAsync(new Version(0, 2, 0), CancellationToken.None) is null, "newer local version ignored");
   }

   private static async Task MissingReleaseNotesStillProvidesReleaseLinkAsync()
   {
      var installerBytes = "installer test payload"u8.ToArray();
      var hash = Convert.ToHexString(SHA256.HashData(installerBytes));
      var json = JsonSerializer.Serialize(new
      {
         tag_name = "v0.1.2",
         assets = new[]
         {
            new { name = InstallerName, browser_download_url = InstallerUrl, digest = "sha256:" + hash }
         }
      });

      using var client = new HttpClient(new FakeHttpHandler(_ => TestHttpResponses.Json(json)));
      var update = await new UpdateService(client).CheckAsync(new Version(0, 1, 1), CancellationToken.None);

      TestAssert.Equal(string.Empty, update?.ReleaseNotes, "missing notes default to empty string");
      TestAssert.Equal(
         "https://github.com/Bayyo1337/apod-wallpaper-windows/releases/tag/v0.1.2",
         update?.ReleaseUrl,
         "release link remains available without notes");
   }

   private static async Task RejectsMalformedMetadataAndInvalidTagsAndUntrustedUrlsAndBadDigestsAsync()
   {
      var installerBytes = "payload"u8.ToArray();
      var validHash = Convert.ToHexString(SHA256.HashData(installerBytes));

      string[] invalidPayloads =
      [
         "[]",
         "{}",
         """{"tag_name":"0.1.2","assets":[]}""",
         """{"tag_name":"v0.1","assets":[]}""",
         """{"tag_name":"v0.1.2.3","assets":[]}""",
         """{"tag_name":"v00.1.2","assets":[]}""",
         """{"tag_name":"v0.1.2","assets":"invalid"}""",
         JsonSerializer.Serialize(new
         {
            tag_name = "v0.1.2",
            assets = new[]
            {
               new
               {
                  name = InstallerName,
                  browser_download_url = "https://evil.example/Bayyo1337/apod-wallpaper-windows/releases/download/v0.1.2/" + InstallerName,
                  digest = "sha256:" + validHash
               }
            }
         }),
         JsonSerializer.Serialize(new
         {
            tag_name = "v0.1.2",
            assets = new[]
            {
               new
               {
                  name = InstallerName,
                  browser_download_url = InstallerUrl + "?extra=1",
                  digest = "sha256:" + validHash
               }
            }
         }),
         JsonSerializer.Serialize(new
         {
            tag_name = "v0.1.2",
            assets = new[]
            {
               new
               {
                  name = InstallerName,
                  browser_download_url = InstallerUrl,
                  digest = "sha256:not-valid-hex"
               }
            }
         })
      ];

      for (var i = 0; i < invalidPayloads.Length; i++)
      {
         var payload = invalidPayloads[i];
         using var client = new HttpClient(new FakeHttpHandler(_ => TestHttpResponses.Json(payload)));

         await TestAssert.ExpectAsync<InvalidDataException>(
            () => new UpdateService(client).CheckAsync(new Version(0, 1, 1), CancellationToken.None),
            $"invalid update payload #{i} rejected");
      }
   }

   private static async Task DownloadsAndVerifiesChecksumWithMonotonicProgressAsync()
   {
      var installerBytes = "installer test payload"u8.ToArray();
      var releaseJson = BuildReleaseJson("v0.1.2", string.Empty, InstallerName, InstallerUrl, installerBytes);

      using var client = CreateUpdateClient(releaseJson, installerBytes);
      var service = new UpdateService(client);
      var update = await service.CheckAsync(new Version(0, 1, 1), CancellationToken.None);
      var reports = new List<UpdateDownloadProgress>();

      var installerPath = await service.DownloadAsync(update!, CancellationToken.None, new InlineProgress(reports.Add));

      try
      {
         TestAssert.True(File.ReadAllBytes(installerPath).SequenceEqual(installerBytes), "installer download verified");
      }
      finally
      {
         FileCleanup.TryDeleteDirectory(Path.GetDirectoryName(installerPath));
      }

      TestAssert.True(reports.Count >= 3 && reports[0].BytesReceived == 0, "download progress starts at zero");
      TestAssert.True(reports.All(p => p.TotalBytes == installerBytes.Length), "download progress reports known length");
      TestAssert.True(reports[^1].Verifying && reports[^1].BytesReceived == installerBytes.Length, "verification progress reported");

      for (var i = 1; i < reports.Count; i++)
      {
         TestAssert.True(reports[i - 1].BytesReceived <= reports[i].BytesReceived, "progress is monotonic");
      }
   }

   private static async Task DownloadsUnknownLengthPayloadAndVerifiesChecksumAsync()
   {
      var installerBytes = "installer test payload"u8.ToArray();
      var hash = Convert.ToHexString(SHA256.HashData(installerBytes)).ToLowerInvariant();
      var update = new AvailableUpdate(
         new Version(0, 1, 2),
         "v0.1.2",
         InstallerUrl,
         hash,
         "https://github.com/Bayyo1337/apod-wallpaper-windows/releases/tag/v0.1.2",
         string.Empty);

      using var client = new HttpClient(new FakeHttpHandler(_ =>
         new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(installerBytes) }));

      var reports = new List<UpdateDownloadProgress>();
      var path = await new UpdateService(client).DownloadAsync(update, CancellationToken.None, new InlineProgress(reports.Add));

      try
      {
         TestAssert.True(reports.Count >= 3 && reports.All(p => p.TotalBytes is null), "unknown length reported");
         TestAssert.True(reports[^1].Verifying && reports[^1].BytesReceived == installerBytes.Length, "unknown length verified");
      }
      finally
      {
         FileCleanup.TryDeleteDirectory(Path.GetDirectoryName(path));
      }
   }

   private static async Task RejectsMismatchedChecksumAndCleansTempDirectoryAsync()
   {
      var installerBytes = "installer test payload"u8.ToArray();
      var releaseJson = BuildReleaseJson("v0.1.2", string.Empty, InstallerName, InstallerUrl, installerBytes);

      using var client = CreateUpdateClient(releaseJson, installerBytes);
      var service = new UpdateService(client);
      var update = (await service.CheckAsync(new Version(0, 1, 1), CancellationToken.None))! with
      {
         Sha256 = new string('0', 64)
      };

      var tempBefore = GetUpdateDirectories();

      await TestAssert.ExpectAsync<InvalidDataException>(
         () => service.DownloadAsync(update, CancellationToken.None),
         "invalid checksum rejected");

      TestAssert.True(!GetUpdateDirectories().Except(tempBefore).Any(), "checksum failure removes temporary directory");
   }

   private static async Task CancellationCleansTempDirectoryAsync()
   {
      var installerBytes = "installer test payload"u8.ToArray();
      var releaseJson = BuildReleaseJson("v0.1.2", string.Empty, InstallerName, InstallerUrl, installerBytes);

      using var client = CreateUpdateClient(releaseJson, installerBytes);
      var service = new UpdateService(client);
      var update = (await service.CheckAsync(new Version(0, 1, 1), CancellationToken.None))!;

      using var cancellation = new CancellationTokenSource();
      var progress = new InlineProgress(p =>
      {
         if (p.BytesReceived > 0)
         {
            cancellation.Cancel();
         }
      });

      var tempBefore = GetUpdateDirectories();

      await TestAssert.ExpectAsync<OperationCanceledException>(
         () => service.DownloadAsync(update, cancellation.Token, progress),
         "cancelled download throws OperationCanceledException");

      TestAssert.True(!GetUpdateDirectories().Except(tempBefore).Any(), "cancelled download removes temporary directory");
   }

   private static async Task RejectsHttpRedirectDowngradeOnDownloadAsync()
   {
      var installerBytes = "installer test payload"u8.ToArray();
      var hash = Convert.ToHexString(SHA256.HashData(installerBytes));
      var update = new AvailableUpdate(
         new Version(0, 1, 2),
         "v0.1.2",
         InstallerUrl,
         hash,
         "https://github.com/Bayyo1337/apod-wallpaper-windows/releases/tag/v0.1.2",
         string.Empty);

      using var client = new HttpClient(new FakeHttpHandler(_ =>
         TestHttpResponses.WithFinalRequestUri(
            TestHttpResponses.Bytes(installerBytes),
            new Uri("http://objects.githubusercontent.com/installer.exe"))));

      var tempBefore = GetUpdateDirectories();

      await TestAssert.ExpectAsync<InvalidDataException>(
         () => new UpdateService(client).DownloadAsync(update, CancellationToken.None),
         "HTTP redirect downgrade rejected on installer download");

      TestAssert.True(!GetUpdateDirectories().Except(tempBefore).Any(), "redirect failure removes temporary directory");
   }

   private static string BuildReleaseJson(
      string tag,
      string body,
      string installerName,
      string installerUrl,
      byte[] installerBytes)
   {
      var hash = Convert.ToHexString(SHA256.HashData(installerBytes));

      return JsonSerializer.Serialize(new
      {
         tag_name = tag,
         body,
         assets = new[]
         {
            new { name = installerName, browser_download_url = installerUrl, digest = "sha256:" + hash }
         }
      });
   }

   private static HttpClient CreateUpdateClient(string releaseJson, byte[] installerBytes) =>
      new(new FakeHttpHandler(request =>
         request.RequestUri!.AbsolutePath.EndsWith("/releases/latest", StringComparison.Ordinal)
            ? TestHttpResponses.Json(releaseJson)
            : string.Equals(request.RequestUri.ToString(), InstallerUrl, StringComparison.Ordinal)
               ? TestHttpResponses.Bytes(installerBytes)
               : new HttpResponseMessage(HttpStatusCode.NotFound)));

   private static HashSet<string> GetUpdateDirectories() =>
      Directory.GetDirectories(Path.GetTempPath(), "APODWallpaper-Update-*").ToHashSet(StringComparer.OrdinalIgnoreCase);
}
