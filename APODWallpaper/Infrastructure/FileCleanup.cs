using System.Globalization;

namespace APODWallpaper;

internal static class FileCleanup
{
   internal static string CreateUniqueTempPath(string directory, string prefix, string extension = ".tmp") =>
      Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"{prefix}-{Guid.NewGuid():N}{extension}"));

   internal static void TryDeleteFile(string? path)
   {
      if (string.IsNullOrEmpty(path))
      {
         return;
      }

      try
      {
         File.Delete(path);
      }
      catch (IOException)
      {
         // ignored
      }
      catch (UnauthorizedAccessException)
      {
         // ignored
      }
   }

   internal static void TryDeleteDirectory(string? path)
   {
      if (string.IsNullOrEmpty(path))
      {
         return;
      }

      try
      {
         if (Directory.Exists(path))
         {
            Directory.Delete(path, recursive: true);
         }
      }
      catch (IOException)
      {
         // ignored
      }
      catch (UnauthorizedAccessException)
      {
         // ignored
      }
   }
}
