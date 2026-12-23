using System.Runtime.InteropServices;

namespace APODWallpaper;

[ComImport]
[Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDesktopWallpaper
{
   public void SetWallpaper(
      [MarshalAs(UnmanagedType.LPWStr)] string? monitorId,
      [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);

   public void GetWallpaper(
      [MarshalAs(UnmanagedType.LPWStr)] string? monitorId,
      [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);

   public void GetMonitorDevicePathAt(
      uint monitorIndex,
      [MarshalAs(UnmanagedType.LPWStr)] out string monitorId);

   public void GetMonitorDevicePathCount(out uint count);

   [PreserveSig]
   public int GetMonitorRECT(
      [MarshalAs(UnmanagedType.LPWStr)] string monitorId,
      out MonitorRect rect);

   public void SetBackgroundColor(uint color);

   public void GetBackgroundColor(out uint color);

   public void SetPosition(WallpaperPosition position);

   public void GetPosition(out WallpaperPosition position);
}
