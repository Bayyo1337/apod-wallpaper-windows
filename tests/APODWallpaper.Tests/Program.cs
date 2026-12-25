namespace APODWallpaper.Tests;

internal static class Program
{
   private static async Task Main(string[] args)
   {
      await ApodServiceTests.RunAllAsync();
      await UpdateServiceTests.RunAllAsync();
      StateAndGalleryTests.RunAll();
      DesktopAndFormattingTests.RunAll();
      UiSmokeTests.RunAll();

      if (HasFlag(args, "--update-live"))
      {
         await LiveChecks.RunUpdateLiveAsync();
      }

      if (HasFlag(args, "--live"))
      {
         await LiveChecks.RunApodLiveAsync();
      }

      Console.WriteLine("All APOD service checks passed.");
   }

   private static bool HasFlag(string[] args, string flag)
   {
      for (var i = 0; i < args.Length; i++)
      {
         if (string.Equals(args[i], flag, StringComparison.Ordinal))
         {
            return true;
         }
      }

      return false;
   }
}
