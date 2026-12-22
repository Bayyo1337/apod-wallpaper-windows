using System.Security.Cryptography;
using System.Text.Json;

namespace APODWallpaper;

internal sealed record AvailableUpdate(
    Version Version, string Tag, string DownloadUrl, string Sha256, string ReleaseUrl, string ReleaseNotes);

internal sealed record UpdateDownloadProgress(long BytesReceived, long? TotalBytes, bool Verifying = false);

internal sealed class UpdateService(HttpClient client)
{
    private const string LatestRelease = "https://api.github.com/repos/Bayyo1337/apod-wallpaper-windows/releases/latest";
    private const long MaxInstallerBytes = 200L * 1024 * 1024;

    internal async Task<AvailableUpdate?> CheckAsync(Version currentVersion, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(LatestRelease, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = json.RootElement;
        var tag = root.GetProperty("tag_name").GetString();
        if (tag is null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version))
            throw new InvalidDataException("The latest release has an invalid version.");
        if (version <= currentVersion) return null;

        // The tag has already been parsed as a Version, so it cannot change the path or host.
        var releaseUrl = $"https://github.com/Bayyo1337/apod-wallpaper-windows/releases/tag/{tag}";
        var releaseNotes = root.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String
            ? body.GetString() ?? string.Empty
            : string.Empty;

        var expectedName = $"APODWallpaper-Setup-{version}-win-x64.exe";
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != expectedName) continue;
            var url = asset.GetProperty("browser_download_url").GetString();
            var digest = asset.GetProperty("digest").GetString();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.Host != "github.com" ||
                uri.AbsolutePath != $"/Bayyo1337/apod-wallpaper-windows/releases/download/{tag}/{expectedName}" ||
                digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ||
                digest.Length != 71 || !digest[7..].All(Uri.IsHexDigit))
                throw new InvalidDataException("The release installer has no valid download URL or SHA-256 digest.");
            return new AvailableUpdate(version, tag, url, digest[7..], releaseUrl, releaseNotes);
        }
        throw new InvalidDataException("The latest release has no Windows installer.");
    }

    internal async Task<string> DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken,
        IProgress<UpdateDownloadProgress>? progress = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), "APODWallpaper-Update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"APODWallpaper-Setup-{update.Version}-win-x64.exe");
        try
        {
            using var response = await client.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxInstallerBytes)
                throw new InvalidDataException("The installer exceeds 200 MB.");
            var contentLength = response.Content.Headers.ContentLength is > 0
                ? response.Content.Headers.ContentLength : null;
            progress?.Report(new UpdateDownloadProgress(0, contentLength));
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += read;
                    if (total > MaxInstallerBytes) throw new InvalidDataException("The installer exceeds 200 MB.");
                    hash.AppendData(buffer, 0, read);
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    progress?.Report(new UpdateDownloadProgress(total, contentLength));
                }
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new UpdateDownloadProgress(total, contentLength, Verifying: true));
                if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The installer checksum does not match the GitHub release.");
            }
            return path;
        }
        catch
        {
            if (File.Exists(path)) File.Delete(path);
            Directory.Delete(directory);
            throw;
        }
    }
}
