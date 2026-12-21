using System.Drawing.Imaging;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using APODWallpaper;

var requests = new List<string>();
using var image = new Bitmap(2, 2);
using var jpeg = new MemoryStream();
image.Save(jpeg, ImageFormat.Jpeg);
var imageBytes = jpeg.ToArray();

using var client = new HttpClient(new FakeHandler(request =>
{
    requests.Add(request.RequestUri!.ToString());
    if (request.RequestUri!.AbsolutePath.EndsWith("apod-basic"))
        return Json("""
            [
              {"date":"2026-12-21","title":"Video","media_type":"video","hdurl":"","url":"https://science.nasa.gov/video"},
              {"date":"2026-12-20","title":"Missing","media_type":"image","hdurl":"","url":"https://science.nasa.gov/missing"},
              {"date":"2026-12-19","title":"Photo","media_type":"image","hdurl":"https://example.test/photo.jpg","url":"https://science.nasa.gov/photo"}
            ]
            """);
    if (request.RequestUri!.AbsolutePath == "/photo.jpg")
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(imageBytes) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return response;
    }
    return new HttpResponseMessage(HttpStatusCode.NotFound);
}));

var service = new ApodService(client);
var candidates = new List<ApodEntry>();
await foreach (var entry in service.GetImageCandidatesAsync(CancellationToken.None)) candidates.Add(entry);
Assert(candidates.Count == 1 && candidates[0].Date == "2026-12-19", "video and missing-image fallback");
var temp = Path.Combine(Path.GetTempPath(), "apod-wallpaper-test-" + Guid.NewGuid() + ".jpg");
try
{
    await service.DownloadJpegAsync(candidates[0], temp, CancellationToken.None);
    using var decoded = Image.FromFile(temp);
    Assert(decoded.Width == 2 && decoded.Height == 2, "image download and conversion");
}
finally { if (File.Exists(temp)) File.Delete(temp); }
Assert(requests.Count == 2, "only one feed and one image request");
try { Assert(DesktopWallpaper.GetMonitors().Count > 0, "Windows monitor enumeration"); }
catch (UnauthorizedAccessException ex) when (ex.HResult == unchecked((int)0x80070005))
{
    Console.WriteLine("Monitor enumeration skipped: desktop COM access is denied in this session.");
}

var currentImage = Path.Combine(Path.GetTempPath(), "apod-navigation-test-" + Guid.NewGuid() + ".jpg");
var savedImage = new AppState { Date = "2026-12-19", Title = "Photo", PageUrl = "https://science.nasa.gov/photo" };
Assert(ApodNavigation.PictureTitle(savedImage, currentImage) == "No image set", "no image title");
Assert(ApodNavigation.CurrentPageUrl(savedImage, currentImage) is null, "no image link disabled");
try
{
    File.WriteAllBytes(currentImage, imageBytes);
    Assert(ApodNavigation.PictureTitle(savedImage, currentImage) == "APOD 2026-12-19: Photo", "saved image title");
    Assert(ApodNavigation.CurrentPageUrl(savedImage, currentImage) == savedImage.PageUrl, "saved image page");
    savedImage.LastError = "offline";
    Assert(ApodNavigation.CurrentPageUrl(savedImage, currentImage) == savedImage.PageUrl, "offline keeps image page");
    savedImage.PageUrl = "http://science.nasa.gov/photo";
    Assert(ApodNavigation.CurrentPageUrl(savedImage, currentImage) is null, "invalid page link disabled");
}
finally { if (File.Exists(currentImage)) File.Delete(currentImage); }

using var offlineClient = new HttpClient(new FakeHandler(_ => throw new HttpRequestException("offline")));
var offline = new ApodService(offlineClient);
try
{
    await foreach (var _ in offline.GetImageCandidatesAsync(CancellationToken.None)) { }
    throw new Exception("offline case did not fail");
}
catch (HttpRequestException) { }

var installerBytes = "installer test payload"u8.ToArray();
var installerName = "APODWallpaper-Setup-0.1.2-win-x64.exe";
var installerUrl = $"https://github.com/Bayyo1337/apod-wallpaper-windows/releases/download/v0.1.2/{installerName}";
var installerHash = Convert.ToHexString(SHA256.HashData(installerBytes));
var releaseJson = JsonSerializer.Serialize(new
{
    tag_name = "v0.1.2",
    assets = new[] { new { name = installerName, browser_download_url = installerUrl, digest = "sha256:" + installerHash } }
});
using var updateClient = new HttpClient(new FakeHandler(request =>
    request.RequestUri!.AbsolutePath.EndsWith("/releases/latest") ? Json(releaseJson) :
    request.RequestUri.ToString() == installerUrl
        ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(installerBytes) }
        : new HttpResponseMessage(HttpStatusCode.NotFound)));
var updates = new UpdateService(updateClient);
var available = await updates.CheckAsync(new Version(0, 1, 1), CancellationToken.None);
Assert(available?.Tag == "v0.1.2", "new release detected");
Assert(await updates.CheckAsync(new Version(0, 1, 2), CancellationToken.None) is null, "current release ignored");
var installerPath = await updates.DownloadAsync(available!, CancellationToken.None);
try { Assert(File.ReadAllBytes(installerPath).SequenceEqual(installerBytes), "installer download verified"); }
finally { Directory.Delete(Path.GetDirectoryName(installerPath)!, recursive: true); }
try
{
    await updates.DownloadAsync(available! with { Sha256 = new string('0', 64) }, CancellationToken.None);
    throw new Exception("invalid checksum accepted");
}
catch (InvalidDataException) { }

if (args.Contains("--update-live"))
{
    using var liveUpdates = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
    liveUpdates.DefaultRequestHeaders.UserAgent.ParseAdd("APODWallpaperForWindows-Tests/0.1.2");
    var update = await new UpdateService(liveUpdates).CheckAsync(new Version(0, 1, 0), CancellationToken.None);
    Assert(update is not null, "live GitHub release found");
    var downloaded = await new UpdateService(liveUpdates).DownloadAsync(update!, CancellationToken.None);
    try { Assert(new FileInfo(downloaded).Length > 1_000_000, "live installer downloaded and verified"); }
    finally { Directory.Delete(Path.GetDirectoryName(downloaded)!, recursive: true); }
    Console.WriteLine($"Live update {update!.Tag} downloaded and verified.");
}

if (args.Contains("--live"))
{
    using var liveHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
    await using var enumerator = new ApodService(liveHttp).GetImageCandidatesAsync(CancellationToken.None).GetAsyncEnumerator();
    Assert(await enumerator.MoveNextAsync(), "live NASA feed has a usable image");
    var liveTemp = Path.Combine(Path.GetTempPath(), "apod-wallpaper-live-" + Guid.NewGuid() + ".jpg");
    try
    {
        await new ApodService(liveHttp).DownloadJpegAsync(enumerator.Current, liveTemp, CancellationToken.None);
        using var decoded = Image.FromFile(liveTemp);
        Assert(decoded.Width > 100 && decoded.Height > 100, "live NASA image download");
        Console.WriteLine($"Live APOD {enumerator.Current.Date}: {decoded.Width}x{decoded.Height}.");
    }
    finally { if (File.Exists(liveTemp)) File.Delete(liveTemp); }
}
Console.WriteLine("All APOD service checks passed.");

static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK)
{
    Content = new StringContent(value, System.Text.Encoding.UTF8, "application/json")
};

static void Assert(bool condition, string name)
{
    if (!condition) throw new Exception("Failed: " + name);
}

sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}
