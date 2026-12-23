using System.Runtime.InteropServices;

namespace APODWallpaper;

[StructLayout(LayoutKind.Sequential)]
internal struct MonitorRect
{
   public int Left;
   public int Top;
   public int Right;
   public int Bottom;
}
