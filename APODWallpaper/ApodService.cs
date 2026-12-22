using System.Drawing.Imaging;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace APODWallpaper;

public sealed record ApodEntry(
    [property: JsonPropertyName("date")] string Date,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("media_type")] string MediaType,
    [property: JsonPropertyName("hdurl")] string? ImageUrl,
    [property: JsonPropertyName("url")] string? PageUrl,
    [property: JsonPropertyName("explanation")] string? Explanation = null,
    [property: JsonPropertyName("copyright")] string? Copyright = null)
{
    [JsonInclude, JsonPropertyName("credit")]
    internal string? Credit { get; init; }
}

public sealed class ApodService(HttpClient client)
{
    private const string Api = "https://science.nasa.gov/wp-json/wp/v2/apod-basic";
    private const int MaxImageBytes = 60 * 1024 * 1024;
    public static DateOnly FirstDate { get; } = new(1995, 6, 16);

    public async Task<ApodEntry> GetByDateAsync(DateOnly date, CancellationToken token)
    {
        if (date < FirstDate || date > DateOnly.FromDateTime(DateTime.Today))
            throw new ArgumentOutOfRangeException(nameof(date));
        var id = date.ToString("yyMMdd", CultureInfo.InvariantCulture);
        using var response = await client.GetAsync($"{Api}/{id}", token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException("No APOD was published on this date.");
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        var entry = await JsonSerializer.DeserializeAsync<ApodEntry>(stream, cancellationToken: token);
        if (entry?.Date != date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) || !IsImage(entry))
            throw new InvalidDataException("No usable APOD image for this date.");
        return Clean(entry);
    }

    public async Task<ApodEntry> GetRandomAsync(CancellationToken token)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            var date = DateOnly.FromDayNumber(Random.Shared.Next(FirstDate.DayNumber, today.DayNumber + 1));
            try { return await GetByDateAsync(date, token); }
            catch (InvalidDataException) when (attempt < 4) { } // Video day or archive gap.
        }
    }

    private static bool IsImage(ApodEntry entry) =>
        entry.MediaType == "image" && IsHttps(entry.ImageUrl) &&
        DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static ApodEntry Clean(ApodEntry entry) => entry with
    {
        Title = WebUtility.HtmlDecode(entry.Title ?? entry.Date),
        Explanation = PlainText(entry.Explanation),
        Copyright = PlainText(string.IsNullOrWhiteSpace(entry.Copyright) ? entry.Credit : entry.Copyright),
        Credit = null,
        PageUrl = IsHttps(entry.PageUrl) ? entry.PageUrl : null
    };

    private static string? PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var lines = Regex.Replace(html, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
        return WebUtility.HtmlDecode(Regex.Replace(lines, "<[^>]*>", "", RegexOptions.NonBacktracking)).Trim();
    }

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
                if (IsImage(entry)) yield return Clean(entry);
            }
            if (entries.Count < 25) break;
        }
    }

    public Task DownloadJpegAsync(ApodEntry entry, string destination, CancellationToken cancellationToken) =>
        DownloadAsync(entry, destination, false, cancellationToken);

    public Task DownloadOriginalAsync(ApodEntry entry, string destination, CancellationToken token) =>
        DownloadAsync(entry, destination, true, token);

    private async Task DownloadAsync(ApodEntry entry, string destination, bool original, CancellationToken cancellationToken)
    {
        if (!IsHttps(entry.ImageUrl)) throw new InvalidDataException("APOD has no HTTPS image URL.");
        // ResponseHeadersRead ends HttpClient's timeout before the image body arrives.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(client.Timeout == Timeout.InfiniteTimeSpan ? TimeSpan.FromMinutes(2) : client.Timeout);
        cancellationToken = deadline.Token;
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
        cancellationToken.ThrowIfCancellationRequested();
        memory.Position = 0;
        using var image = Image.FromStream(memory, useEmbeddedColorManagement: true, validateImageData: true);
        if (original)
        {
            memory.Position = 0;
            await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await memory.CopyToAsync(output, cancellationToken);
        }
        else image.Save(destination, ImageFormat.Jpeg);
    }

    private static bool IsHttps(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
