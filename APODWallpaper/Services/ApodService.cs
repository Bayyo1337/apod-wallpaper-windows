using System.Buffers;
using System.Drawing.Imaging;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace APODWallpaper;

/// <summary>
/// Fetches NASA Astronomy Picture of the Day feed entries, archive records, and image files.
/// </summary>
public sealed class ApodService
{
   private const string ApiBaseUrl = "https://science.nasa.gov/wp-json/wp/v2/apod-basic";
   private const int MaxFeedPages = 20;
   private const int FeedPageSize = 25;
   private const int MaxRandomAttempts = 5;
   private const int CopyBufferSize = 81920;
   private const long MaxFeedPageBytes = 8L * 1024 * 1024;
   private const long MaxSingleEntryBytes = 1L * 1024 * 1024;
   private const int MaxImageBytes = 60 * 1024 * 1024;
   private const long MaxImagePixels = 150_000_000L;
   private const long JpegQuality = 92L;

   private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromMinutes(2);
   private static readonly ImageCodecInfo? JpegCodec = FindJpegCodec();

   private readonly HttpClient client;
   private readonly TimeProvider timeProvider;
   private readonly Random? random;

   /// <summary>Gets the publication date of the first NASA APOD entry (1995-06-16).</summary>
   public static DateOnly FirstDate { get; } = new(1995, 6, 16);

   /// <summary>Initializes a new <see cref="ApodService"/> using the supplied HTTP client.</summary>
   public ApodService(HttpClient client)
      : this(client, TimeProvider.System, null)
   {
   }

   internal ApodService(HttpClient client, TimeProvider timeProvider, Random? random = null)
   {
      ArgumentNullException.ThrowIfNull(client);
      ArgumentNullException.ThrowIfNull(timeProvider);

      this.client = client;
      this.timeProvider = timeProvider;
      this.random = random;
   }

   /// <summary>Fetches and validates the APOD image entry published on a specific date.</summary>
   public async Task<ApodEntry> GetByDateAsync(DateOnly date, CancellationToken token)
   {
      var today = GetToday();

      if (date < FirstDate || date > today)
      {
         throw new ArgumentOutOfRangeException(nameof(date));
      }

      var id = date.ToString("yyMMdd", CultureInfo.InvariantCulture);
      var expectedDate = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

      using var deadline = CreateLinkedDeadline(token);
      var requestToken = deadline.Token;

      using var response = await client.GetAsync(
         $"{ApiBaseUrl}/{id}",
         HttpCompletionOption.ResponseHeadersRead,
         requestToken).ConfigureAwait(false);

      if (response.StatusCode == HttpStatusCode.NotFound)
      {
         throw new InvalidDataException("No APOD was published on this date.");
      }

      response.EnsureSuccessStatusCode();
      UrlValidation.EnsureHttpsResponse(response, "APOD API response did not use HTTPS.");

      if (response.Content.Headers.ContentLength > MaxSingleEntryBytes)
      {
         throw new InvalidDataException("APOD metadata response is too large.");
      }

      await using var stream = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
      await using var bounded = new BoundedReadStream(stream, MaxSingleEntryBytes, "APOD metadata response is too large.");

      var entry = await JsonSerializer.DeserializeAsync(
         bounded,
         AppJsonContext.Default.ApodEntry,
         requestToken).ConfigureAwait(false);

      if (entry is null || !string.Equals(entry.Date, expectedDate, StringComparison.Ordinal) || !IsImage(entry))
      {
         throw new InvalidDataException("No usable APOD image for this date.");
      }

      return Clean(entry);
   }

   /// <summary>Picks a random usable APOD image entry from the archive, retrying up to five dates on gaps or videos.</summary>
   public async Task<ApodEntry> GetRandomAsync(CancellationToken token)
   {
      var today = GetToday();
      var minDay = FirstDate.DayNumber;
      var maxExclusiveDay = today.DayNumber + 1;
      var totalDays = maxExclusiveDay - minDay;
      var tried0 = -1;
      var tried1 = -1;
      var tried2 = -1;
      var tried3 = -1;

      for (var attempt = 0; ; attempt++)
      {
         token.ThrowIfCancellationRequested();

         var dayNumber = PickDistinctDayNumber(minDay, maxExclusiveDay, totalDays, tried0, tried1, tried2, tried3);

         switch (attempt)
         {
            case 0:
               tried0 = dayNumber;
               break;
            case 1:
               tried1 = dayNumber;
               break;
            case 2:
               tried2 = dayNumber;
               break;
            case 3:
               tried3 = dayNumber;
               break;
         }

         var date = DateOnly.FromDayNumber(dayNumber);

         try
         {
            return await GetByDateAsync(date, token).ConfigureAwait(false);
         }
         catch (InvalidDataException) when (attempt < MaxRandomAttempts - 1)
         {
            // ignored
         }
      }
   }

   /// <summary>Streams recent usable APOD image candidates in descending publication date order.</summary>
   public async IAsyncEnumerable<ApodEntry> GetImageCandidatesAsync(
      [EnumeratorCancellation] CancellationToken cancellationToken)
   {
      for (var page = 1; page <= MaxFeedPages; page++)
      {
         var entries = await FetchFeedPageAsync(page, cancellationToken).ConfigureAwait(false);

         entries.Sort(static (left, right) => string.CompareOrdinal(right.Date, left.Date));

         for (var i = 0; i < entries.Count; i++)
         {
            var entry = entries[i];

            if (IsImage(entry))
            {
               yield return Clean(entry);
            }
         }

         if (entries.Count < FeedPageSize)
         {
            break;
         }
      }
   }

   private async Task<List<ApodEntry>> FetchFeedPageAsync(int page, CancellationToken cancellationToken)
   {
      using var deadline = CreateLinkedDeadline(cancellationToken);
      var requestToken = deadline.Token;
      var url = string.Create(CultureInfo.InvariantCulture, $"{ApiBaseUrl}?page={page}&per_page={FeedPageSize}");

      using var response = await client.GetAsync(
         url,
         HttpCompletionOption.ResponseHeadersRead,
         requestToken).ConfigureAwait(false);

      response.EnsureSuccessStatusCode();
      UrlValidation.EnsureHttpsResponse(response, "APOD feed response did not use HTTPS.");

      if (response.Content.Headers.ContentLength > MaxFeedPageBytes)
      {
         throw new InvalidDataException("NASA feed response is too large.");
      }

      await using var stream = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
      await using var bounded = new BoundedReadStream(stream, MaxFeedPageBytes, "NASA feed response is too large.");

      return await JsonSerializer.DeserializeAsync(
         bounded,
         AppJsonContext.Default.ListApodEntry,
         requestToken).ConfigureAwait(false)
         ?? throw new InvalidDataException("NASA returned an empty response.");
   }

   /// <summary>Downloads and validates an APOD image and writes it as a JPEG file.</summary>
   public Task DownloadJpegAsync(ApodEntry entry, string destination, CancellationToken cancellationToken) =>
      DownloadAsync(entry, destination, preserveOriginal: false, cancellationToken);

   /// <summary>Downloads and validates an APOD image and saves the original file without overwriting existing files.</summary>
   public Task DownloadOriginalAsync(ApodEntry entry, string destination, CancellationToken token) =>
      DownloadAsync(entry, destination, preserveOriginal: true, token);

   private async Task DownloadAsync(
      ApodEntry entry,
      string destination,
      bool preserveOriginal,
      CancellationToken cancellationToken)
   {
      ArgumentNullException.ThrowIfNull(entry);
      ArgumentException.ThrowIfNullOrWhiteSpace(destination);

      if (!UrlValidation.IsHttpsUrl(entry.ImageUrl))
      {
         throw new InvalidDataException("APOD has no HTTPS image URL.");
      }

      using var deadline = CreateLinkedDeadline(cancellationToken);
      var requestToken = deadline.Token;

      using var response = await client.GetAsync(
         entry.ImageUrl,
         HttpCompletionOption.ResponseHeadersRead,
         requestToken).ConfigureAwait(false);

      response.EnsureSuccessStatusCode();
      UrlValidation.EnsureHttpsResponse(response, "APOD image redirect did not use HTTPS.");

      var contentLength = response.Content.Headers.ContentLength;

      if (contentLength > MaxImageBytes)
      {
         throw new InvalidDataException("APOD image exceeds 60 MB.");
      }

      var mediaType = response.Content.Headers.ContentType?.MediaType;

      if (mediaType is not null && !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
      {
         throw new InvalidDataException("APOD download is not an image.");
      }

      await using var source = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);

      var initialCapacity = contentLength is > 0 and <= MaxImageBytes ? (int)contentLength : 0;
      using var memory = initialCapacity > 0 ? new MemoryStream(initialCapacity) : new MemoryStream();
      var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);

      try
      {
         int read;

         while ((read = await source.ReadAsync(buffer.AsMemory(0, CopyBufferSize), requestToken).ConfigureAwait(false)) > 0)
         {
            if (memory.Length + read > MaxImageBytes)
            {
               throw new InvalidDataException("APOD image exceeds 60 MB.");
            }

            memory.Write(buffer, 0, read);
         }
      }
      finally
      {
         ArrayPool<byte>.Shared.Return(buffer);
      }

      requestToken.ThrowIfCancellationRequested();
      memory.Position = 0;

      using var image = Image.FromStream(memory, useEmbeddedColorManagement: true, validateImageData: true);

      ValidateImageDimensions(image);

      if (preserveOriginal)
      {
         await SaveOriginalBytesAsync(memory, destination, requestToken).ConfigureAwait(false);
         return;
      }

      SaveJpegImage(image, destination);
   }

   private static void ValidateImageDimensions(Image image)
   {
      if (image.Width <= 0 || image.Height <= 0 || (long)image.Width * image.Height > MaxImagePixels)
      {
         throw new InvalidDataException("APOD image dimensions are not supported.");
      }
   }

   private static async Task SaveOriginalBytesAsync(MemoryStream memory, string destination, CancellationToken token)
   {
      var createdFile = false;

      try
      {
         memory.Position = 0;

         await using var output = new FileStream(
            destination,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            CopyBufferSize,
            useAsync: true);

         createdFile = true;

         if (memory.TryGetBuffer(out var segment))
         {
            await output.WriteAsync(segment.AsMemory(), token).ConfigureAwait(false);
         }
         else
         {
            await memory.CopyToAsync(output, CopyBufferSize, token).ConfigureAwait(false);
         }

         await output.FlushAsync(token).ConfigureAwait(false);
      }
      catch
      {
         if (createdFile)
         {
            FileCleanup.TryDeleteFile(destination);
         }

         throw;
      }
   }

   private static void SaveJpegImage(Image image, string destination)
   {
      try
      {
         using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, CopyBufferSize);

         if (JpegCodec is not null)
         {
            using var parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(Encoder.Quality, JpegQuality);
            image.Save(output, JpegCodec, parameters);
         }
         else
         {
            image.Save(output, ImageFormat.Jpeg);
         }
      }
      catch
      {
         FileCleanup.TryDeleteFile(destination);
         throw;
      }
   }

   private static ImageCodecInfo? FindJpegCodec()
   {
      var encoders = ImageCodecInfo.GetImageEncoders();

      for (var i = 0; i < encoders.Length; i++)
      {
         if (encoders[i].FormatID == ImageFormat.Jpeg.Guid)
         {
            return encoders[i];
         }
      }

      return null;
   }

   private int PickDistinctDayNumber(
      int minDay,
      int maxExclusiveDay,
      int totalDays,
      int tried0,
      int tried1,
      int tried2,
      int tried3)
   {
      var generator = random ?? Random.Shared;

      for (var draw = 0; draw < 8; draw++)
      {
         var candidate = generator.Next(minDay, maxExclusiveDay);

         if (totalDays <= MaxRandomAttempts ||
            (candidate != tried0 && candidate != tried1 && candidate != tried2 && candidate != tried3))
         {
            return candidate;
         }
      }

      return generator.Next(minDay, maxExclusiveDay);
   }

   private DateOnly GetToday() => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

   private CancellationTokenSource CreateLinkedDeadline(CancellationToken cancellationToken)
   {
      var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      var timeout = client.Timeout == Timeout.InfiniteTimeSpan ? DefaultRequestTimeout : client.Timeout;
      deadline.CancelAfter(timeout);

      return deadline;
   }

   private static bool IsImage(ApodEntry entry) =>
      string.Equals(entry.MediaType, "image", StringComparison.Ordinal) &&
      UrlValidation.IsHttpsUrl(entry.ImageUrl) &&
      DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

   private static ApodEntry Clean(ApodEntry entry) => entry with
   {
      Title = WebUtility.HtmlDecode(entry.Title ?? entry.Date),
      Explanation = TextFormatting.StripHtml(entry.Explanation),
      Copyright = TextFormatting.StripHtml(string.IsNullOrWhiteSpace(entry.Copyright) ? entry.Credit : entry.Copyright),
      Credit = null,
      PageUrl = UrlValidation.IsHttpsUrl(entry.PageUrl) ? entry.PageUrl : null
   };
}
