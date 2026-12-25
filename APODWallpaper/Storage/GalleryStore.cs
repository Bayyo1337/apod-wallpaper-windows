using System.Globalization;
using System.Text.Json;

namespace APODWallpaper;

internal sealed class GalleryStore
{
   private readonly string folder;
   private readonly TimeProvider timeProvider;
   private readonly Action<TimeSpan> retryWait;

   internal GalleryStore(string directoryPath)
      : this(directoryPath, TimeProvider.System, Thread.Sleep)
   {
   }

   internal GalleryStore(string directoryPath, TimeProvider timeProvider)
      : this(directoryPath, timeProvider, Thread.Sleep)
   {
   }

   internal GalleryStore(string directoryPath, TimeProvider timeProvider, Action<TimeSpan> retryWait)
   {
      ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
      ArgumentNullException.ThrowIfNull(timeProvider);
      ArgumentNullException.ThrowIfNull(retryWait);

      folder = Path.GetFullPath(Path.Combine(directoryPath, "gallery"));
      this.timeProvider = timeProvider;
      this.retryWait = retryWait;
   }

   internal string ImagePath(ApodEntry entry) => PathFor(entry, ".jpg");

   internal IReadOnlyList<GalleryItem> Items()
   {
      if (!Directory.Exists(folder))
      {
         return [];
      }

      var items = new List<GalleryItem>();

      foreach (var metadataPath in Directory.EnumerateFiles(folder, "*.json"))
      {
         var item = Read(metadataPath, ignoreIoErrors: true);

         if (item is not null && File.Exists(ImagePath(item.Entry)))
         {
            items.Add(item);
         }
      }

      items.Sort(static (left, right) => right.AddedUtc.CompareTo(left.AddedUtc));

      return items;
   }

   internal bool IsFavorite(ApodEntry entry) => Read(PathFor(entry, ".json"), ignoreIoErrors: false)?.Favorite == true;

   internal void Add(ApodEntry entry, string imagePath) => Store(entry, imagePath, toggle: false);

   internal bool ToggleFavorite(ApodEntry entry, string imagePath) => Store(entry, imagePath, toggle: true);

   internal void Delete(ApodEntry entry)
   {
      var imagePath = ImagePath(entry);
      var metadataPath = PathFor(entry, ".json");

      File.Delete(imagePath);
      File.Delete(metadataPath);
   }

   internal void Trim(int days)
   {
      ArgumentOutOfRangeException.ThrowIfNegative(days);

      var cutoff = timeProvider.GetUtcNow().AddDays(-days);
      var items = Items();

      for (var i = 0; i < items.Count; i++)
      {
         var item = items[i];

         if (!item.Favorite && item.AddedUtc <= cutoff)
         {
            Delete(item.Entry);
         }
      }
   }

   private string PathFor(ApodEntry entry, string extension)
   {
      ArgumentNullException.ThrowIfNull(entry);

      if (!DateOnly.TryParseExact(
         entry.Date,
         "yyyy-MM-dd",
         CultureInfo.InvariantCulture,
         DateTimeStyles.None,
         out var date))
      {
         throw new InvalidDataException("Invalid APOD date.");
      }

      return Path.Combine(folder, string.Concat(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), extension));
   }

   private GalleryItem? Read(string path, bool ignoreIoErrors)
   {
      if (ignoreIoErrors)
      {
         try
         {
            return ReadOnce(path);
         }
         catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
         {
            return null;
         }
      }

      return FileReadRetry.Execute(() => ReadOnce(path), retryWait);
   }

   private GalleryItem? ReadOnce(string path)
   {
      if (!File.Exists(path))
      {
         return null;
      }

      try
      {
         using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
         var item = JsonSerializer.Deserialize(stream, AppJsonContext.Default.GalleryItem);

         if (item?.Entry is null)
         {
            return null;
         }

         var expectedPath = PathFor(item.Entry, ".json");

         return string.Equals(Path.GetFullPath(expectedPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
            ? item
            : null;
      }
      catch (FileNotFoundException)
      {
         return null;
      }
      catch (DirectoryNotFoundException)
      {
         return null;
      }
      catch (JsonException)
      {
         return null;
      }
      catch (InvalidDataException)
      {
         return null;
      }
   }

   private bool Store(ApodEntry entry, string imagePath, bool toggle)
   {
      ArgumentNullException.ThrowIfNull(entry);
      ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

      var target = ImagePath(entry);
      var metadata = PathFor(entry, ".json");
      Directory.CreateDirectory(folder);

      var prior = Read(metadata, ignoreIoErrors: false);
      var favorite = toggle ^ (prior?.Favorite ?? false);
      var added = toggle && prior is not null ? prior.AddedUtc : timeProvider.GetUtcNow();

      var mergedEntry = entry with
      {
         Explanation = entry.Explanation ?? prior?.Entry.Explanation,
         Copyright = entry.Copyright ?? prior?.Entry.Copyright
      };

      var item = new GalleryItem(mergedEntry, favorite, added);
      var temp = FileCleanup.CreateUniqueTempPath(folder, "gallery");

      try
      {
         if (!string.Equals(Path.GetFullPath(imagePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
         {
            File.Copy(imagePath, temp);
            File.Move(temp, target, overwrite: true);
         }
         else if (!File.Exists(target))
         {
            throw new FileNotFoundException(null, target);
         }

         var json = JsonSerializer.Serialize(item, AppJsonContext.Default.GalleryItem);
         File.WriteAllText(temp, json);
         File.Move(temp, metadata, overwrite: true);
      }
      finally
      {
         FileCleanup.TryDeleteFile(temp);
      }

      return favorite;
   }
}
