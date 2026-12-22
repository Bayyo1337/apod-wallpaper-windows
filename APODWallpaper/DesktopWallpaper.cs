using System.Runtime.InteropServices;

namespace APODWallpaper;

public enum WallpaperPosition { Center = 0, Tile = 1, Stretch = 2, Fit = 3, Fill = 4, Span = 5 }

public sealed record MonitorInfo(string Id, string Label, Rectangle Bounds = default);

public static class DesktopWallpaper
{
    private static IDesktopWallpaper Create() => (IDesktopWallpaper)new DesktopWallpaperCom();

    public static List<MonitorInfo> GetMonitors()
    {
        var desktop = Create();
        try
        {
            return ConnectedMonitors(desktop);
        }
        finally { Marshal.ReleaseComObject(desktop); }
    }

    private static List<MonitorInfo> ConnectedMonitors(IDesktopWallpaper desktop)
    {
        desktop.GetMonitorDevicePathCount(out var count);
        var result = new List<MonitorInfo>();
        for (uint i = 0; i < count; i++)
        {
            desktop.GetMonitorDevicePathAt(i, out var id);
            // GetMonitorRECT returns S_FALSE for a previously connected screen.
            if (desktop.GetMonitorRECT(id, out var rect) != 0) continue;
            var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            result.Add(new MonitorInfo(id, $"Monitor {result.Count + 1}", bounds));
        }
        return result;
    }

    public static void Apply(string imagePath, List<string>? selectedIds, WallpaperPosition position,
        Dictionary<string, string>? monitorImages = null)
    {
        var desktop = Create();
        try
        {
            var targets = ConnectedMonitors(desktop)
                .Where(m => selectedIds is null || selectedIds.Contains(m.Id, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (targets.Count == 0) throw new InvalidOperationException("No selected monitor is connected.");
            var overrides = new Dictionary<string, string>(monitorImages ?? [], StringComparer.OrdinalIgnoreCase);
            desktop.SetPosition(position);
            if (selectedIds is null && (overrides.Count == 0 || position == WallpaperPosition.Span))
            {
                desktop.SetWallpaper(null, imagePath);
                return;
            }
            foreach (var target in targets)
            {
                var fixedImage = overrides.GetValueOrDefault(target.Id);
                desktop.SetWallpaper(target.Id, position != WallpaperPosition.Span && File.Exists(fixedImage)
                    ? fixedImage : imagePath);
            }
        }
        finally { Marshal.ReleaseComObject(desktop); }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct MonitorRect
{
    public int Left, Top, Right, Bottom;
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
    [PreserveSig]
    int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out MonitorRect rect);
    void SetBackgroundColor(uint color);
    void GetBackgroundColor(out uint color);
    void SetPosition(WallpaperPosition position);
    void GetPosition(out WallpaperPosition position);
}
