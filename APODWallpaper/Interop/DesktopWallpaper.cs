using System.Globalization;
using System.Runtime.InteropServices;

namespace APODWallpaper;

/// <summary>
/// Queries connected monitors and applies wallpapers via the Windows <c>IDesktopWallpaper</c> COM API.
/// </summary>
public static class DesktopWallpaper
{
   /// <summary>Returns all currently connected desktop monitors and their virtual screen bounds.</summary>
   public static List<MonitorInfo> GetMonitors()
   {
      var desktop = Create();

      try
      {
         return GetMonitors(desktop);
      }
      finally
      {
         Marshal.ReleaseComObject(desktop);
      }
   }

   /// <summary>Applies a wallpaper image and display position to the selected monitors, honoring per-monitor overrides.</summary>
   public static void Apply(
      string imagePath,
      List<string>? selectedIds,
      WallpaperPosition position,
      Dictionary<string, string>? monitorImages = null)
   {
      ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

      var desktop = Create();

      try
      {
         Apply(desktop, imagePath, selectedIds, position, monitorImages);
      }
      finally
      {
         Marshal.ReleaseComObject(desktop);
      }
   }

   internal static List<MonitorInfo> GetMonitors(IDesktopWallpaper desktop)
   {
      ArgumentNullException.ThrowIfNull(desktop);

      desktop.GetMonitorDevicePathCount(out var count);
      var result = new List<MonitorInfo>((int)Math.Min(count, 16));

      for (uint i = 0; i < count; i++)
      {
         desktop.GetMonitorDevicePathAt(i, out var id);

         if (string.IsNullOrEmpty(id) || desktop.GetMonitorRECT(id, out var rect) != 0)
         {
            continue;
         }

         var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
         var label = string.Create(CultureInfo.InvariantCulture, $"Monitor {result.Count + 1}");
         result.Add(new MonitorInfo(id, label, bounds));
      }

      return result;
   }

   internal static void Apply(
      IDesktopWallpaper desktop,
      string imagePath,
      List<string>? selectedIds,
      WallpaperPosition position,
      Dictionary<string, string>? monitorImages = null)
   {
      ArgumentNullException.ThrowIfNull(desktop);
      ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);

      var connected = GetMonitors(desktop);
      var targets = FilterTargets(connected, selectedIds);

      if (targets.Count == 0)
      {
         throw new InvalidOperationException("No selected monitor is connected.");
      }

      var overrides = CreateOverrideLookup(monitorImages);

      desktop.SetPosition(position);

      if (selectedIds is null && (overrides is null || position == WallpaperPosition.Span))
      {
         desktop.SetWallpaper(null, imagePath);
         return;
      }

      for (var i = 0; i < targets.Count; i++)
      {
         var target = targets[i];
         var resolvedImage = ResolveMonitorImage(target.Id, imagePath, position, overrides);
         desktop.SetWallpaper(target.Id, resolvedImage);
      }
   }

   private static IDesktopWallpaper Create() => (IDesktopWallpaper)new DesktopWallpaperCom();

   private static List<MonitorInfo> FilterTargets(List<MonitorInfo> connected, List<string>? selectedIds)
   {
      if (selectedIds is null)
      {
         return connected;
      }

      var selectedSet = new HashSet<string>(selectedIds, StringComparer.OrdinalIgnoreCase);
      var targets = new List<MonitorInfo>(connected.Count);

      for (var i = 0; i < connected.Count; i++)
      {
         if (selectedSet.Contains(connected[i].Id))
         {
            targets.Add(connected[i]);
         }
      }

      return targets;
   }

   private static Dictionary<string, string>? CreateOverrideLookup(Dictionary<string, string>? monitorImages)
   {
      if (monitorImages is null || monitorImages.Count == 0)
      {
         return null;
      }

      if (monitorImages.Comparer == StringComparer.OrdinalIgnoreCase)
      {
         return monitorImages;
      }

      return new Dictionary<string, string>(monitorImages, StringComparer.OrdinalIgnoreCase);
   }

   private static string ResolveMonitorImage(
      string monitorId,
      string fallbackImagePath,
      WallpaperPosition position,
      Dictionary<string, string>? overrides)
   {
      if (position == WallpaperPosition.Span || overrides is null)
      {
         return fallbackImagePath;
      }

      return overrides.TryGetValue(monitorId, out var fixedImage) && File.Exists(fixedImage)
         ? fixedImage
         : fallbackImagePath;
   }
}
