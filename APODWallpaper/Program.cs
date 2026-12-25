namespace APODWallpaper;

internal static class Program
{
   internal static Version FallbackVersion { get; } = new(0, 2, 0);

   [STAThread]
   private static void Main()
   {
      using var mutex = new Mutex(initiallyOwned: true, "Local\\APODWallpaperForWindows", out var firstInstance);

      if (!firstInstance)
      {
         return;
      }

      ApplicationConfiguration.Initialize();
      Application.Run(new TrayContext());
   }
}
