using System.Drawing.Imaging;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using APODWallpaper;

internal static class ArchiveChecks
{
    public static async Task RunAsync()
    {
        using var bitmap = new Bitmap(3, 2);
        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        var png = output.ToArray();
        var handler = new ArchiveHandler(png);
        using var client = new HttpClient(handler);
        var service = new ApodService(client);
        var date = new DateOnly(1995, 6, 16);
        var entry = await service.GetByDateAsync(date, default);
        if (entry.Date != "1995-06-16" || entry.Explanation != "A & B\nC" || entry.Copyright != "NASA")
            throw new Exception("Archive metadata mismatch.");
        await ExpectAsync<ArgumentOutOfRangeException>(() => service.GetByDateAsync(date.AddDays(-1), default));
        await ExpectAsync<InvalidDataException>(() => service.GetByDateAsync(date.AddDays(1), default));
        await ExpectAsync<InvalidDataException>(() => service.GetByDateAsync(date.AddDays(2), default));
        await ExpectAsync<InvalidDataException>(() => service.GetByDateAsync(date.AddDays(3), default));
        handler.SimulateGaps = false;
        await service.GetRandomAsync(default);

        var destination = Path.Combine(Path.GetTempPath(), $"apod-{Guid.NewGuid():N}.png");
        try
        {
            await service.DownloadOriginalAsync(entry, destination, default);
            await ExpectAsync<IOException>(() => service.DownloadOriginalAsync(entry, destination, default));
            if (!File.ReadAllBytes(destination).SequenceEqual(png))
                throw new Exception("Original image bytes changed.");
            using var slow = new HttpClient(new SlowHandler()) { Timeout = TimeSpan.FromMilliseconds(150) };
            await ExpectAsync<OperationCanceledException>(() =>
                new ApodService(slow).DownloadJpegAsync(entry, destination, default));
        }
        finally { File.Delete(destination); }
    }

    private static async Task ExpectAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private sealed class ArchiveHandler(byte[] png) : HttpMessageHandler
    {
        public bool SimulateGaps { get; set; } = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/image.png")
                return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(png) });
            var id = request.RequestUri.Segments.Last();
            if (SimulateGaps && id == "950617") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            var year = id.StartsWith('9') ? "19" : "20";
            var date = DateOnly.ParseExact(year + id, "yyyyMMdd", CultureInfo.InvariantCulture);
            return Task.FromResult(new HttpResponseMessage
            {
                Content = JsonContent.Create(new
                {
                    date, title = "Archive", media_type = SimulateGaps && id == "950618" ? "video" : "image",
                    hdurl = SimulateGaps && id == "950619" ? "http://example.test/image.png" : "https://example.test/image.png",
                    explanation = "<b>A</b> &amp; B<br>C", credit = "<a>NASA</a>"
                })
            });
        }
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage { Content = new StreamContent(new SlowStream()) });
    }

    private sealed class SlowStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), token);
            throw new Exception("Download body did not time out.");
        }
    }
}
