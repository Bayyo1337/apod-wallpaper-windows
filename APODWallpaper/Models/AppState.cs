namespace APODWallpaper;

/// <summary>
/// Stores persisted application preferences and latest wallpaper state.
/// </summary>
public sealed class AppState
{
   /// <summary>Gets or sets the selected UI language code (<c>auto</c>, <c>de</c>, or <c>en</c>).</summary>
   public string Language { get; set; } = "auto";

   /// <summary>Gets or sets whether desktop notifications are shown when the wallpaper changes.</summary>
   public bool Notifications { get; set; }

   /// <summary>Gets or sets the gallery retention period in days, or <c>0</c> for favorites only.</summary>
   public int HistoryDays { get; set; } = 7;

   /// <summary>Gets or sets per-monitor fixed image overrides keyed by monitor device path.</summary>
   public Dictionary<string, string> MonitorImages { get; set; } = new(StringComparer.OrdinalIgnoreCase);

   /// <summary>Gets or sets the timestamp until automatic daily checks remain paused.</summary>
   public DateTimeOffset? PausedUntil { get; set; }

   /// <summary>Gets or sets the metadata entry for the active APOD wallpaper.</summary>
   public ApodEntry? CurrentEntry { get; set; }

   /// <summary>Gets or sets the ISO publication date of the active wallpaper.</summary>
   public string? Date { get; set; }

   /// <summary>Gets or sets the title of the active wallpaper.</summary>
   public string? Title { get; set; }

   /// <summary>Gets or sets the NASA APOD page URL of the active wallpaper.</summary>
   public string? PageUrl { get; set; }

   /// <summary>Gets or sets the timestamp of the last completed APOD check.</summary>
   public DateTimeOffset? LastChecked { get; set; }

   /// <summary>Gets or sets the latest error message, if the most recent operation failed.</summary>
   public string? LastError { get; set; }

   /// <summary>Gets or sets the selected monitor IDs, or <see langword="null"/> to manage all monitors.</summary>
   public List<string>? MonitorIds { get; set; }

   /// <summary>Gets or sets the system-wide wallpaper display position.</summary>
   public WallpaperPosition Position { get; set; } = WallpaperPosition.Fill;

   internal void Normalize()
   {
      if (Language is not ("auto" or "de" or "en"))
      {
         Language = "auto";
      }

      if (HistoryDays is not (0 or 7 or 14 or 30))
      {
         HistoryDays = 7;
      }

      if (!Enum.IsDefined(Position))
      {
         Position = WallpaperPosition.Fill;
      }

      var normalizedOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

      if (MonitorImages is not null)
      {
         foreach (var (monitorId, imagePath) in MonitorImages)
         {
            if (!string.IsNullOrWhiteSpace(monitorId) && !string.IsNullOrWhiteSpace(imagePath))
            {
               normalizedOverrides[monitorId] = imagePath;
            }
         }
      }

      MonitorImages = normalizedOverrides;
   }
}
