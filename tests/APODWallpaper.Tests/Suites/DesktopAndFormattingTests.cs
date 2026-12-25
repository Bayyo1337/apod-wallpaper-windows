using System.Globalization;

namespace APODWallpaper.Tests;

internal static class DesktopAndFormattingTests
{
   internal static void RunAll()
   {
      ApodNavigationResolvesTitleAndHttpsLink();
      DesktopWallpaperAppliesToAllSelectedAndOverridesDeterministically();
      DesktopWallpaperSpanModeIgnoresOverridesAndMissingFilesFallBack();
      DesktopWallpaperRejectsWhenNoSelectedMonitorConnected();
      LiveMonitorEnumerationReportsAccessDeniedCleanly();
      TextFormattingStripsHtmlFormatsMarkdownAndShortensGraphemes();
   }

   private static void ApodNavigationResolvesTitleAndHttpsLink()
   {
      var currentImage = Path.Combine(
         Path.GetTempPath(),
         string.Create(CultureInfo.InvariantCulture, $"apod-nav-{Guid.NewGuid():N}.jpg"));

      var savedImage = new AppState
      {
         Date = "2026-12-19",
         Title = "Photo",
         PageUrl = "https://science.nasa.gov/photo"
      };

      TestAssert.Equal("No image set", ApodNavigation.PictureTitle(savedImage, currentImage), "no image title");
      TestAssert.True(ApodNavigation.CurrentPageUrl(savedImage, currentImage) is null, "no image link disabled");

      try
      {
         File.WriteAllBytes(currentImage, TestImages.CreateJpeg(2, 2));

         TestAssert.Equal("APOD 2026-12-19: Photo", ApodNavigation.PictureTitle(savedImage, currentImage), "saved image title");
         TestAssert.Equal(savedImage.PageUrl, ApodNavigation.CurrentPageUrl(savedImage, currentImage), "saved image page");

         savedImage.LastError = "offline";
         TestAssert.Equal(savedImage.PageUrl, ApodNavigation.CurrentPageUrl(savedImage, currentImage), "offline keeps image page");

         savedImage.Title = " ";
         TestAssert.Equal("APOD 2026-12-19", ApodNavigation.PictureTitle(savedImage, currentImage), "blank title falls back to date");

         savedImage.PageUrl = "http://science.nasa.gov/photo";
         TestAssert.True(ApodNavigation.CurrentPageUrl(savedImage, currentImage) is null, "non-HTTPS page link disabled");
      }
      finally
      {
         FileCleanup.TryDeleteFile(currentImage);
      }
   }

   private static void DesktopWallpaperAppliesToAllSelectedAndOverridesDeterministically()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-desktop-");

      try
      {
         var customPath = Path.Combine(scratch.FullName, "custom.jpg");
         File.WriteAllBytes(customPath, TestImages.CreateJpeg(2, 2));

         var desktop = new FakeDesktopWallpaper();
         desktop.AddMonitor("mon-1", new Rectangle(0, 0, 1920, 1080));
         desktop.AddMonitor("mon-disconnected", Rectangle.Empty, rectHResult: 1);
         desktop.AddMonitor("mon-2", new Rectangle(1920, 0, 2560, 1440));

         var monitors = DesktopWallpaper.GetMonitors(desktop);
         TestAssert.Equal(2, monitors.Count, "disconnected monitors excluded");
         TestAssert.Equal("Monitor 1", monitors[0].Label, "first monitor label");
         TestAssert.Equal("Monitor 2", monitors[1].Label, "second monitor label");

         DesktopWallpaper.Apply(desktop, "daily.jpg", null, WallpaperPosition.Fill);
         TestAssert.Equal(WallpaperPosition.Fill, desktop.LastPosition, "position set");
         TestAssert.Equal(1, desktop.Applied.Count, "all monitors with no overrides use null target");
         TestAssert.True(desktop.Applied[0].MonitorId is null && desktop.Applied[0].Wallpaper == "daily.jpg", "broadcast wallpaper applied");

         desktop.Applied.Clear();
         var overrides = new Dictionary<string, string>(StringComparer.Ordinal) { ["MON-2"] = customPath };
         DesktopWallpaper.Apply(desktop, "daily.jpg", ["mon-1", "MON-2"], WallpaperPosition.Fit, overrides);

         TestAssert.Equal(WallpaperPosition.Fit, desktop.LastPosition, "fit position applied");
         TestAssert.Equal(2, desktop.Applied.Count, "both selected monitors updated");
         TestAssert.Equal("daily.jpg", desktop.Applied[0].Wallpaper, "first monitor gets APOD");
         TestAssert.Equal(customPath, desktop.Applied[1].Wallpaper, "second monitor gets case-insensitive override");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void DesktopWallpaperSpanModeIgnoresOverridesAndMissingFilesFallBack()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-span-");

      try
      {
         var customPath = Path.Combine(scratch.FullName, "custom.jpg");
         File.WriteAllBytes(customPath, TestImages.CreateJpeg(2, 2));

         var desktop = new FakeDesktopWallpaper();
         desktop.AddMonitor("mon-1", new Rectangle(0, 0, 1920, 1080));
         desktop.AddMonitor("mon-2", new Rectangle(1920, 0, 1920, 1080));

         var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
         {
            ["mon-1"] = customPath,
            ["mon-2"] = Path.Combine(scratch.FullName, "missing.jpg")
         };

         DesktopWallpaper.Apply(desktop, "daily.jpg", null, WallpaperPosition.Span, overrides);
         TestAssert.Equal(1, desktop.Applied.Count, "span mode uses shared wallpaper");
         TestAssert.True(desktop.Applied[0].MonitorId is null && desktop.Applied[0].Wallpaper == "daily.jpg", "span mode ignores overrides");

         desktop.Applied.Clear();
         DesktopWallpaper.Apply(desktop, "daily.jpg", null, WallpaperPosition.Fill, overrides);
         TestAssert.Equal(2, desktop.Applied.Count, "fill mode applies per monitor when overrides present");
         TestAssert.Equal(customPath, desktop.Applied[0].Wallpaper, "existing override used");
         TestAssert.Equal("daily.jpg", desktop.Applied[1].Wallpaper, "missing override falls back to APOD");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void DesktopWallpaperRejectsWhenNoSelectedMonitorConnected()
   {
      var desktop = new FakeDesktopWallpaper();
      desktop.AddMonitor("mon-1", new Rectangle(0, 0, 1920, 1080));

      TestAssert.Expect<InvalidOperationException>(
         () => DesktopWallpaper.Apply(desktop, "daily.jpg", ["mon-other"], WallpaperPosition.Fill),
         "disconnected selection throws InvalidOperationException");
   }

   private static void LiveMonitorEnumerationReportsAccessDeniedCleanly()
   {
      try
      {
         TestAssert.True(DesktopWallpaper.GetMonitors().Count > 0, "Windows monitor enumeration");
      }
      catch (UnauthorizedAccessException ex) when (ex.HResult == unchecked((int)0x80070005))
      {
         Console.WriteLine("Monitor enumeration skipped: desktop COM access is denied in this session.");
      }
   }

   private static void TextFormattingStripsHtmlFormatsMarkdownAndShortensGraphemes()
   {
      TestAssert.Equal("A & B\nC", TextFormatting.StripHtml("<b>A</b> &amp; B<br>C"), "HTML strip with br and entity");
      TestAssert.Equal("Line1\nLine2", TextFormatting.StripHtml("Line1<BR />Line2"), "HTML strip uppercase br");
      TestAssert.True(TextFormatting.StripHtml("  <b> </b> ") is null, "whitespace-only HTML returns null");

      var formatted = TextFormatting.FormatReleaseNotes(
         "## Changes\r\n- Added **gallery** with [docs](https://example.test) and `code`",
         "Empty");

      TestAssert.Equal(
         "Changes" + Environment.NewLine + "• Added gallery with docs and code",
         formatted,
         "Markdown release notes formatted linearly");

      TestAssert.Equal("Empty", TextFormatting.FormatReleaseNotes("   ", "Empty"), "blank notes use fallback");
      TestAssert.Equal("Short", TextFormatting.ShortenMenuText("Short", 10), "short text unchanged");
      TestAssert.Equal("ABCD…", TextFormatting.ShortenMenuText("ABCDEFG", 5), "long text truncated with ellipsis");
      TestAssert.Equal("🌌🌠…", TextFormatting.ShortenMenuText("🌌🌠⭐🪐", 3), "surrogate pairs truncated cleanly");
   }
}
