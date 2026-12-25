namespace APODWallpaper;

/// <summary>
/// Describes a connected Windows display monitor and its virtual desktop bounds.
/// </summary>
public sealed record MonitorInfo(string Id, string Label, Rectangle Bounds = default);
