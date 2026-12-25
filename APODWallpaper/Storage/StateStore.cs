using System.Text.Json;

namespace APODWallpaper;

/// <summary>
/// Persists application settings with atomic replacement, backup recovery, and wallpaper rollback.
/// </summary>
public sealed class StateStore
{
   private readonly Action<TimeSpan> retryWait;

   /// <summary>Gets the root data directory path used by the store.</summary>
   public string DirectoryPath { get; }

   /// <summary>Gets the file path of the active wallpaper JPEG.</summary>
   public string CurrentImage { get; }

   /// <summary>Gets the file path of the reserve wallpaper JPEG used for rollback.</summary>
   public string ReserveImage { get; }

   private string StatePath { get; }

   private string BackupPath { get; }

   /// <summary>Initializes a new <see cref="StateStore"/> targeting the specified or default local app data directory.</summary>
   public StateStore(string? directory = null)
      : this(directory, Thread.Sleep)
   {
   }

   internal StateStore(string? directory, Action<TimeSpan> retryWait)
   {
      ArgumentNullException.ThrowIfNull(retryWait);

      this.retryWait = retryWait;
      DirectoryPath = directory ?? Path.Combine(
         Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
         "APODWallpaper");

      CurrentImage = Path.Combine(DirectoryPath, "current.jpg");
      ReserveImage = Path.Combine(DirectoryPath, "reserve.jpg");
      StatePath = Path.Combine(DirectoryPath, "settings.json");
      BackupPath = StatePath + ".bak";
   }

   /// <summary>Loads persisted state, falling back to the backup copy or defaults if the primary file is unavailable.</summary>
   public AppState Load()
   {
      Directory.CreateDirectory(DirectoryPath);

      return Read(StatePath) ?? Read(BackupPath) ?? new AppState();
   }

   /// <summary>Saves application state atomically while preserving the previous valid file as a backup.</summary>
   public void Save(AppState state)
   {
      ArgumentNullException.ThrowIfNull(state);

      Directory.CreateDirectory(DirectoryPath);
      var temp = FileCleanup.CreateUniqueTempPath(DirectoryPath, "settings");

      try
      {
         var json = JsonSerializer.Serialize(state, AppJsonContext.Default.AppState);
         File.WriteAllText(temp, json);

         if (Read(StatePath) is not null)
         {
            File.Replace(temp, StatePath, BackupPath);
         }
         else
         {
            File.Move(temp, StatePath, overwrite: true);
         }
      }
      finally
      {
         FileCleanup.TryDeleteFile(temp);
      }
   }

   /// <summary>Promotes a staged wallpaper file and rolls back to the previous image if applying it fails.</summary>
   public void ApplyImage(string temp, Action<string> apply)
   {
      ArgumentException.ThrowIfNullOrWhiteSpace(temp);
      ArgumentNullException.ThrowIfNull(apply);

      Directory.CreateDirectory(DirectoryPath);
      var hadImage = File.Exists(CurrentImage);

      if (hadImage)
      {
         File.Replace(temp, CurrentImage, ReserveImage);
      }
      else
      {
         File.Move(temp, CurrentImage);
      }

      try
      {
         apply(CurrentImage);
      }
      catch
      {
         RollbackImage(hadImage);
         throw;
      }
   }

   private void RollbackImage(bool hadImage)
   {
      try
      {
         if (hadImage && File.Exists(ReserveImage))
         {
            File.Move(ReserveImage, CurrentImage, overwrite: true);
         }
         else if (!hadImage)
         {
            File.Delete(CurrentImage);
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

   private AppState? Read(string path) => FileReadRetry.Execute(() => ReadOnce(path), retryWait);

   private static AppState? ReadOnce(string path)
   {
      if (!File.Exists(path))
      {
         return null;
      }

      try
      {
         using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
         var state = JsonSerializer.Deserialize(stream, AppJsonContext.Default.AppState);

         if (state is null)
         {
            return null;
         }

         state.Normalize();

         return state;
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
   }
}
