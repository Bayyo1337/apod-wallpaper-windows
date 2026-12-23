using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace APODWallpaper;

internal sealed class UpdateService
{
   private const string RepositoryPath = "Bayyo1337/apod-wallpaper-windows";
   private const string LatestReleaseUrl = $"https://api.github.com/repos/{RepositoryPath}/releases/latest";
   private const long MaxReleaseMetadataBytes = 4L * 1024 * 1024;
   private const long MaxInstallerBytes = 200L * 1024 * 1024;
   private const int CopyBufferSize = 81920;
   private const long ProgressReportByteInterval = 65536;

   private static readonly TimeSpan DefaultMetadataTimeout = TimeSpan.FromSeconds(30);
   private static readonly TimeSpan DefaultIdleReadTimeout = TimeSpan.FromMinutes(2);

   private readonly HttpClient client;

   internal UpdateService(HttpClient client)
   {
      ArgumentNullException.ThrowIfNull(client);

      this.client = client;
   }

   internal async Task<AvailableUpdate?> CheckAsync(Version currentVersion, CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(currentVersion);

      using var deadline = CreateLinkedTimeout(DefaultMetadataTimeout, cancellationToken);
      var requestToken = deadline.Token;

      using var response = await client.GetAsync(
         LatestReleaseUrl,
         HttpCompletionOption.ResponseHeadersRead,
         requestToken).ConfigureAwait(false);

      response.EnsureSuccessStatusCode();
      UrlValidation.EnsureHttpsResponse(response, "Release check response did not use HTTPS.");

      if (response.Content.Headers.ContentLength > MaxReleaseMetadataBytes)
      {
         throw new InvalidDataException("The release metadata response is too large.");
      }

      await using var stream = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
      await using var bounded = new BoundedReadStream(
         stream,
         MaxReleaseMetadataBytes,
         "The release metadata response is too large.");

      using var json = await JsonDocument.ParseAsync(bounded, cancellationToken: requestToken).ConfigureAwait(false);
      var root = json.RootElement;

      if (root.ValueKind != JsonValueKind.Object)
      {
         throw new InvalidDataException("The latest release response is not a JSON object.");
      }

      if (!TryGetStringProperty(root, "tag_name", out var tag) || !TryParseReleaseTag(tag, out var version))
      {
         throw new InvalidDataException("The latest release has an invalid version.");
      }

      if (version <= currentVersion)
      {
         return null;
      }

      var releaseUrl = $"https://github.com/{RepositoryPath}/releases/tag/{tag}";
      var releaseNotes = TryGetStringProperty(root, "body", out var body) ? body : string.Empty;
      var expectedName = BuildExpectedInstallerName(version);

      if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
      {
         throw new InvalidDataException("The latest release has no Windows installer.");
      }

      foreach (var asset in assets.EnumerateArray())
      {
         if (asset.ValueKind != JsonValueKind.Object ||
            !TryGetStringProperty(asset, "name", out var assetName) ||
            !string.Equals(assetName, expectedName, StringComparison.Ordinal))
         {
            continue;
         }

         if (!TryGetStringProperty(asset, "browser_download_url", out var url) ||
            !TryGetStringProperty(asset, "digest", out var digest) ||
            !IsValidInstallerUrl(url, tag, expectedName) ||
            !TryExtractSha256Hex(digest, out var sha256Hex))
         {
            throw new InvalidDataException("The release installer has no valid download URL or SHA-256 digest.");
         }

         return new AvailableUpdate(version, tag, url, sha256Hex, releaseUrl, releaseNotes);
      }

      throw new InvalidDataException("The latest release has no Windows installer.");
   }

   internal async Task<string> DownloadAsync(
      AvailableUpdate update,
      CancellationToken cancellationToken,
      IProgress<UpdateDownloadProgress>? progress = null)
   {
      ArgumentNullException.ThrowIfNull(update);

      var expectedName = BuildExpectedInstallerName(update.Version);

      if (!IsValidInstallerUrl(update.DownloadUrl, update.Tag, expectedName) || !IsValidSha256Hex(update.Sha256))
      {
         throw new InvalidDataException("The release installer has no valid download URL or SHA-256 digest.");
      }

      var directory = Path.Combine(
         Path.GetTempPath(),
         string.Create(CultureInfo.InvariantCulture, $"APODWallpaper-Update-{Guid.NewGuid():N}"));

      Directory.CreateDirectory(directory);
      var path = Path.Combine(directory, expectedName);

      try
      {
         using var response = await client.GetAsync(
            update.DownloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

         response.EnsureSuccessStatusCode();
         UrlValidation.EnsureHttpsResponse(response, "Installer download redirect did not use HTTPS.");

         if (response.Content.Headers.ContentLength > MaxInstallerBytes)
         {
            throw new InvalidDataException("The installer exceeds 200 MB.");
         }

         var contentLength = response.Content.Headers.ContentLength is > 0
            ? response.Content.Headers.ContentLength
            : null;

         progress?.Report(new UpdateDownloadProgress(0, contentLength));

         await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
         var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);

         try
         {
            await using var destination = new FileStream(
               path,
               FileMode.CreateNew,
               FileAccess.Write,
               FileShare.None,
               CopyBufferSize,
               useAsync: true);

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            long total = 0;
            long lastReported = 0;
            var idleTimeout = ResolveTimeout(DefaultIdleReadTimeout);

            while (true)
            {
               int read;

               using (var readDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
               {
                  readDeadline.CancelAfter(idleTimeout);
                  read = await source.ReadAsync(buffer.AsMemory(0, CopyBufferSize), readDeadline.Token).ConfigureAwait(false);
               }

               if (read == 0)
               {
                  break;
               }

               total += read;

               if (total > MaxInstallerBytes)
               {
                  throw new InvalidDataException("The installer exceeds 200 MB.");
               }

               hash.AppendData(buffer, 0, read);
               await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);

               if (lastReported == 0 ||
                  total - lastReported >= ProgressReportByteInterval ||
                  (contentLength.HasValue && total >= contentLength.Value))
               {
                  lastReported = total;
                  progress?.Report(new UpdateDownloadProgress(total, contentLength));
               }
            }

            cancellationToken.ThrowIfCancellationRequested();
            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);

            progress?.Report(new UpdateDownloadProgress(total, contentLength, Verifying: true));

            if (!VerifySha256FixedTime(hash, update.Sha256))
            {
               throw new InvalidDataException("The installer checksum does not match the GitHub release.");
            }
         }
         finally
         {
            ArrayPool<byte>.Shared.Return(buffer);
         }

         return path;
      }
      catch
      {
         FileCleanup.TryDeleteFile(path);
         FileCleanup.TryDeleteDirectory(directory);
         throw;
      }
   }

   private static string BuildExpectedInstallerName(Version version) =>
      $"APODWallpaper-Setup-{version.ToDisplayString()}-win-x64.exe";

   private static bool TryGetStringProperty(JsonElement element, string propertyName, out string value)
   {
      if (element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String)
      {
         var text = property.GetString();

         if (text is not null)
         {
            value = text;
            return true;
         }
      }

      value = string.Empty;
      return false;
   }

   private static bool TryParseReleaseTag(string tag, out Version version)
   {
      version = default!;

      if (tag.Length < 6 || tag[0] != 'v')
      {
         return false;
      }

      var body = tag.AsSpan(1);
      var firstDot = body.IndexOf('.');

      if (firstDot <= 0)
      {
         return false;
      }

      var rest = body[(firstDot + 1)..];
      var secondDot = rest.IndexOf('.');

      if (secondDot <= 0 || secondDot == rest.Length - 1)
      {
         return false;
      }

      var majorSpan = body[..firstDot];
      var minorSpan = rest[..secondDot];
      var patchSpan = rest[(secondDot + 1)..];

      if (!TryParseCanonicalNonNegativeInt(majorSpan, out var major) ||
         !TryParseCanonicalNonNegativeInt(minorSpan, out var minor) ||
         !TryParseCanonicalNonNegativeInt(patchSpan, out var patch))
      {
         return false;
      }

      version = new Version(major, minor, patch);
      return true;
   }

   private static bool TryParseCanonicalNonNegativeInt(ReadOnlySpan<char> span, out int value)
   {
      value = 0;

      if (span.IsEmpty || (span.Length > 1 && span[0] == '0'))
      {
         return false;
      }

      for (var i = 0; i < span.Length; i++)
      {
         if (!char.IsAsciiDigit(span[i]))
         {
            return false;
         }
      }

      return int.TryParse(span, NumberStyles.None, CultureInfo.InvariantCulture, out value);
   }

   private static bool IsValidInstallerUrl(string url, string tag, string expectedName)
   {
      if (!UrlValidation.TryCreateHttpsUri(url, out var uri))
      {
         return false;
      }

      var expectedPath = $"/{RepositoryPath}/releases/download/{tag}/{expectedName}";

      return string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
         uri.IsDefaultPort &&
         string.IsNullOrEmpty(uri.UserInfo) &&
         string.IsNullOrEmpty(uri.Query) &&
         string.IsNullOrEmpty(uri.Fragment) &&
         string.Equals(uri.AbsolutePath, expectedPath, StringComparison.Ordinal);
   }

   private static bool TryExtractSha256Hex(string digest, out string sha256Hex)
   {
      const string Prefix = "sha256:";

      if (digest.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
      {
         var hexSpan = digest.AsSpan(Prefix.Length);
         Span<byte> scratch = stackalloc byte[SHA256.HashSizeInBytes];

         if (TextFormatting.TryDecodeSha256Hex(hexSpan, scratch))
         {
            sha256Hex = digest[Prefix.Length..];
            return true;
         }
      }

      sha256Hex = string.Empty;
      return false;
   }

   private static bool IsValidSha256Hex(string sha256Hex)
   {
      Span<byte> scratch = stackalloc byte[SHA256.HashSizeInBytes];

      return TextFormatting.TryDecodeSha256Hex(sha256Hex.AsSpan(), scratch);
   }

   private static bool VerifySha256FixedTime(IncrementalHash hash, string expectedHex)
   {
      Span<byte> expectedHash = stackalloc byte[SHA256.HashSizeInBytes];
      Span<byte> actualHash = stackalloc byte[SHA256.HashSizeInBytes];

      if (!TextFormatting.TryDecodeSha256Hex(expectedHex.AsSpan(), expectedHash))
      {
         return false;
      }

      var written = hash.GetHashAndReset(actualHash);

      return written == SHA256.HashSizeInBytes && CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
   }

   private CancellationTokenSource CreateLinkedTimeout(TimeSpan fallbackTimeout, CancellationToken cancellationToken)
   {
      var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      linked.CancelAfter(ResolveTimeout(fallbackTimeout));

      return linked;
   }

   private TimeSpan ResolveTimeout(TimeSpan fallbackTimeout)
   {
      if (client.Timeout == Timeout.InfiniteTimeSpan)
      {
         return fallbackTimeout;
      }

      return client.Timeout < fallbackTimeout ? client.Timeout : fallbackTimeout;
   }
}
