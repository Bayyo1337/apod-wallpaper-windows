using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace APODWallpaper;

public sealed record ApodEntry(
    [property: JsonPropertyName("date")] string Date,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("media_type")] string MediaType,
    [property: JsonPropertyName("hdurl")] string? ImageUrl,
    [property: JsonPropertyName("url")] string? PageUrl);

public sealed class ApodService(HttpClient client)
{
    private const string Api = "https://science.nasa.gov/wp-json/wp/v2/apod-basic";
    private const int MaxImageBytes = 60 * 1024 * 1024;

    public async IAsyncEnumerable<ApodEntry> GetImageCandidatesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The published list is newest first. Scan the archive when recent days are videos.
        for (var page = 1; page <= 20; page++)
        {
            using var response = await client.GetAsync($"{Api}?page={page}&per_page=25", cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var entries = await JsonSerializer.DeserializeAsync<List<ApodEntry>>(stream, cancellationToken: cancellationToken)
                ?? throw new InvalidDataException("NASA returned an empty response.");
            foreach (var entry in entries.OrderByDescending(e => e.Date))
            {
                if (entry.MediaType != "image" || !DateOnly.TryParse(entry.Date, out _) ||
                    !IsHttps(entry.ImageUrl)) continue;
                yield return entry;
            }
            if (entries.Count < 25) break;
        }
    }

    public async Task DownloadJpegAsync(ApodEntry entry, string destination, CancellationToken cancellationToken)
    {
        if (!IsHttps(entry.ImageUrl)) throw new InvalidDataException("APOD has no HTTPS image URL.");
        using var response = await client.GetAsync(entry.ImageUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxImageBytes)
            throw new InvalidDataException("APOD image exceeds 60 MB.");
        var type = response.Content.Headers.ContentType?.MediaType;
        if (type is not null && !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("APOD download is not an image.");

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (memory.Length + read > MaxImageBytes) throw new InvalidDataException("APOD image exceeds 60 MB.");
            memory.Write(buffer, 0, read);
        }
        memory.Position = 0;
        using var image = Image.FromStream(memory, useEmbeddedColorManagement: true, validateImageData: true);
        image.Save(destination, ImageFormat.Jpeg);
    }

    private static bool IsHttps(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
