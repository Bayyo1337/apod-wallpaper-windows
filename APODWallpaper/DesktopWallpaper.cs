using System.Runtime.InteropServices;

namespace APODWallpaper;

public enum WallpaperPosition { Center = 0, Tile = 1, Stretch = 2, Fit = 3, Fill = 4, Span = 5 }

public sealed record MonitorInfo(string Id, string Label);

public static class DesktopWallpaper
{
    private static IDesktopWallpaper Create() => (IDesktopWallpaper)new DesktopWallpaperCom();

    public static List<MonitorInfo> GetMonitors()
    {
        var desktop = Create();
        try
        {
            desktop.GetMonitorDevicePathCount(out var count);
            var result = new List<MonitorInfo>();
            for (uint i = 0; i < count; i++)
            {
                desktop.GetMonitorDevicePathAt(i, out var id);
                result.Add(new MonitorInfo(id, $"Monitor {i + 1}"));
            }
            return result;
        }
        finally { Marshal.ReleaseComObject(desktop); }
    }

    public static void Apply(string imagePath, List<string>? selectedIds, WallpaperPosition position)
    {
        var desktop = Create();
        try
        {
            desktop.SetPosition(position);
            if (selectedIds is null)
            {
                desktop.SetWallpaper(null, imagePath);
                return;
            }
            desktop.GetMonitorDevicePathCount(out var count);
            var matched = 0;
            for (uint i = 0; i < count; i++)
            {
                desktop.GetMonitorDevicePathAt(i, out var id);
                if (!selectedIds.Contains(id, StringComparer.OrdinalIgnoreCase)) continue;
                desktop.SetWallpaper(id, imagePath);
                matched++;
            }
            if (matched == 0) throw new InvalidOperationException("No selected monitor is connected.");
        }
        finally { Marshal.ReleaseComObject(desktop); }
    }
}

[ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
internal class DesktopWallpaperCom { }

[ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId,
        [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId,
        [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
    void GetMonitorDevicePathAt(uint monitorIndex,
        [MarshalAs(UnmanagedType.LPWStr)] out string monitorId);
    void GetMonitorDevicePathCount(out uint count);
    void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out System.Drawing.Rectangle rect);
    void SetBackgroundColor(uint color);
    void GetBackgroundColor(out uint color);
    void SetPosition(WallpaperPosition position);
    void GetPosition(out WallpaperPosition position);
}
