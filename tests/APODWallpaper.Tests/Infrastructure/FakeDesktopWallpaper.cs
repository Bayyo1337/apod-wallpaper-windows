namespace APODWallpaper.Tests;

internal sealed class FakeDesktopWallpaper : IDesktopWallpaper
{
   private readonly List<(string Id, MonitorRect Rect, int RectHResult)> monitors = [];

   internal WallpaperPosition? LastPosition { get; private set; }

   internal List<(string? MonitorId, string Wallpaper)> Applied { get; } = [];

   internal void AddMonitor(string id, Rectangle bounds, int rectHResult = 0) =>
      monitors.Add((id, new MonitorRect
      {
         Left = bounds.Left,
         Top = bounds.Top,
         Right = bounds.Right,
         Bottom = bounds.Bottom
      }, rectHResult));

   public void SetWallpaper(string? monitorId, string wallpaper) =>
      Applied.Add((monitorId, wallpaper));

   public void GetWallpaper(string? monitorId, out string wallpaper) =>
      wallpaper = string.Empty;

   public void GetMonitorDevicePathAt(uint monitorIndex, out string monitorId) =>
      monitorId = monitors[(int)monitorIndex].Id;

   public void GetMonitorDevicePathCount(out uint count) =>
      count = (uint)monitors.Count;

   public int GetMonitorRECT(string monitorId, out MonitorRect rect)
   {
      for (var i = 0; i < monitors.Count; i++)
      {
         if (string.Equals(monitors[i].Id, monitorId, StringComparison.OrdinalIgnoreCase))
         {
            rect = monitors[i].Rect;
            return monitors[i].RectHResult;
         }
      }

      rect = default;
      return 1;
   }

   public void SetBackgroundColor(uint color)
   {
   }

   public void GetBackgroundColor(out uint color) => color = 0;

   public void SetPosition(WallpaperPosition position) => LastPosition = position;

   public void GetPosition(out WallpaperPosition position) => position = LastPosition ?? WallpaperPosition.Fill;
}
