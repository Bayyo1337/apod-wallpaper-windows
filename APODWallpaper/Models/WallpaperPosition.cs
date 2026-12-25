namespace APODWallpaper;

/// <summary>
/// Specifies how Windows scales and positions desktop wallpaper images.
/// </summary>
public enum WallpaperPosition
{
   /// <summary>Centers the image without scaling.</summary>
   Center = 0,

   /// <summary>Tiles the image across the desktop.</summary>
   Tile = 1,

   /// <summary>Stretches the image to fill the screen without preserving aspect ratio.</summary>
   Stretch = 2,

   /// <summary>Fits the entire image inside the screen while preserving aspect ratio.</summary>
   Fit = 3,

   /// <summary>Fills the screen while preserving aspect ratio, cropping excess edges.</summary>
   Fill = 4,

   /// <summary>Spans a single image across all monitors.</summary>
   Span = 5
}
