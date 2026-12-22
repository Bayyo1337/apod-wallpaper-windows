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
    body = "## Changes\n- Improved updates",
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
Assert(available?.ReleaseNotes == "## Changes\n- Improved updates", "release notes retained");
Assert(available?.ReleaseUrl == "https://github.com/Bayyo1337/apod-wallpaper-windows/releases/tag/v0.1.2", "release link points to repository");
Assert(await updates.CheckAsync(new Version(0, 1, 2), CancellationToken.None) is null, "current release ignored");
using (var noNotesClient = new HttpClient(new FakeHandler(_ => Json(JsonSerializer.Serialize(new
{
    tag_name = "v0.1.2",
    assets = new[] { new { name = installerName, browser_download_url = installerUrl, digest = "sha256:" + installerHash } }
})))))
{
    var noNotes = await new UpdateService(noNotesClient).CheckAsync(new Version(0, 1, 1), CancellationToken.None);
    Assert(noNotes?.ReleaseNotes == string.Empty && noNotes.ReleaseUrl == available!.ReleaseUrl,
        "release link remains available without notes");
}
var reports = new List<UpdateDownloadProgress>();
var installerPath = await updates.DownloadAsync(available!, CancellationToken.None, new InlineProgress(reports.Add));
try { Assert(File.ReadAllBytes(installerPath).SequenceEqual(installerBytes), "installer download verified"); }
finally { Directory.Delete(Path.GetDirectoryName(installerPath)!, recursive: true); }
Assert(reports.Count >= 3 && reports[0].BytesReceived == 0 &&
    reports.All(p => p.TotalBytes == installerBytes.Length), "download progress reports known length");
Assert(reports[^1].Verifying && reports[^1].BytesReceived == installerBytes.Length, "verification progress reported");
Assert(reports.Zip(reports.Skip(1)).All(pair => pair.First.BytesReceived <= pair.Second.BytesReceived), "progress is monotonic");
var tempBefore = UpdateDirectories();
try
{
    await updates.DownloadAsync(available! with { Sha256 = new string('0', 64) }, CancellationToken.None);
    throw new Exception("invalid checksum accepted");
}
catch (InvalidDataException) { }
Assert(!UpdateDirectories().Except(tempBefore).Any(), "checksum failure removes temporary directory");

using var cancellation = new CancellationTokenSource();
var cancelProgress = new InlineProgress(p =>
{
    if (p.BytesReceived > 0) cancellation.Cancel();
});
tempBefore = UpdateDirectories();
try
{
    await updates.DownloadAsync(available!, cancellation.Token, cancelProgress);
    throw new Exception("cancelled download succeeded");
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
Assert(!UpdateDirectories().Except(tempBefore).Any(), "cancelled download removes temporary directory");

using var unknownLengthClient = new HttpClient(new FakeHandler(_ =>
    new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(installerBytes) }));
reports.Clear();
var unknownPath = await new UpdateService(unknownLengthClient).DownloadAsync(
    available!, CancellationToken.None, new InlineProgress(reports.Add));
try
{
    Assert(reports.Count > 0 && reports.All(p => p.TotalBytes is null), "unknown length reported");
    Assert(reports[^1].Verifying && reports[^1].BytesReceived == installerBytes.Length, "unknown length verified");
}
finally { Directory.Delete(Path.GetDirectoryName(unknownPath)!, recursive: true); }

await ArchiveChecks.RunAsync();
var scratch = Directory.CreateTempSubdirectory("APOD-state-");
try
{
    var store = new StateStore(scratch.FullName);
    var settings = new AppState { Language = "de", HistoryDays = 14, MonitorImages = { ["left"] = "image.jpg" } };
    store.Save(settings);
    settings.Language = "en";
    store.Save(settings);
    Assert(store.Load().Language == "en", "latest settings");
    File.WriteAllText(Path.Combine(scratch.FullName, "settings.json"), "{");
    Assert(store.Load() is { Language: "de", HistoryDays: 14 } recovered && recovered.MonitorImages["left"] == "image.jpg",
        "recover last valid settings");
    store.Save(settings);
    Assert(store.Load().Language == "en", "save after recovery");

    var staging = Path.Combine(scratch.FullName, "stage.jpg");
    foreach (var existing in new[] { false, true })
    {
        if (existing) File.WriteAllText(store.CurrentImage, "previous");
        File.WriteAllBytes(staging, imageBytes);
        try
        {
            store.ApplyImage(staging, _ => throw new System.Runtime.InteropServices.COMException());
            throw new Exception("Desktop error ignored");
        }
        catch (System.Runtime.InteropServices.COMException) { }
        Assert(existing ? File.ReadAllText(store.CurrentImage) == "previous" : !File.Exists(store.CurrentImage),
            "image rollback on desktop error");
    }
    File.WriteAllBytes(staging, imageBytes);
    store.ApplyImage(staging, path => Assert(File.ReadAllBytes(path).SequenceEqual(imageBytes), "new image promoted"));
    Assert(File.ReadAllText(store.ReserveImage) == "previous", "reserve retained");
    var gallery = new GalleryStore(scratch.FullName);
    var first = candidates.Single();
    gallery.Add(first, store.CurrentImage);
    Assert(gallery.ToggleFavorite(first, store.CurrentImage), "favorite added");
    gallery.Add(first, store.CurrentImage);
    gallery.Add(first with { Date = "2021-01-01" }, store.CurrentImage);
    Assert(gallery.Items().Count == 2, "one record per date");
    gallery.Trim(0);
    Assert(gallery.Items().Single().Favorite, "favorites survive history cleanup");
    Assert(!gallery.ToggleFavorite(first, gallery.ImagePath(first)), "unfavorite");
    gallery.Trim(0);
    Assert(gallery.Items().Count == 0, "favorites-only mode");
    Exception? formFailure = null;
    var ui = new Thread(() =>
    {
        try
        {
            foreach (var language in new[] { "de", "en" })
            {
                settings.Language = language;
                using var form = new SettingsForm(settings, new Version(0, 2, 0),
                    [new("left", "Monitor 1", new Rectangle(-1920, 0, 1920, 1080)),
                     new("right", "Monitor 2", new Rectangle(0, 0, 2560, 1440))], false);
                Assert(form.Language == language && form.CanEditWallpaper && form.HistoryDays == 14 &&
                    form.MonitorImages["left"] == "image.jpg", "settings form with two displays");
                using var disconnected = new SettingsForm(settings, new Version(0, 2, 0), [], true);
                Assert(!disconnected.CanEditWallpaper && disconnected.StartWithWindows, "no monitors");
                using var galleryForm = new GalleryForm(gallery, language == "de");
                using var updateForm = new UpdateForm(new Version(0, 2, 0), available!, updates, language == "de");
                Assert(galleryForm.Text.Contains(language == "de" ? "Verlauf" : "History"), "gallery language");
            }
        }
        catch (Exception ex) { formFailure = ex; }
    });
    ui.SetApartmentState(ApartmentState.STA);
    ui.Start();
    ui.Join();
    if (formFailure != null) throw new Exception("Form initialization failed", formFailure);

    var schedule = new CheckSchedule();
    foreach (var minutes in new[] { 5, 15, 30, 60, 60 })
        Assert(schedule.Next(true).TotalMinutes == minutes, "retry interval");
    Assert(schedule.Next(false).TotalMinutes == 60 && schedule.Next(true).TotalMinutes == 5, "retry reset");
}
finally { scratch.Delete(true); }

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
    var archiveEntry = await new ApodService(liveHttp).GetByDateAsync(ApodService.FirstDate, CancellationToken.None);
    Assert(archiveEntry.Date == "1995-06-16" && !string.IsNullOrWhiteSpace(archiveEntry.Explanation), "live archive metadata");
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

static HashSet<string> UpdateDirectories() =>
    Directory.GetDirectories(Path.GetTempPath(), "APODWallpaper-Update-*").ToHashSet();

sealed class InlineProgress(Action<UpdateDownloadProgress> report) : IProgress<UpdateDownloadProgress>
{
    public void Report(UpdateDownloadProgress value) => report(value);
}

sealed class UnknownLengthContent(byte[] bytes) : HttpContent
{
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        stream.WriteAsync(bytes).AsTask();

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}

sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}
