namespace APODWallpaper.Tests;

internal static class UiSmokeTests
{
   private static readonly string[] TestLanguages = ["de", "en"];

   internal static void RunAll()
   {
      FormsInitializeInGermanAndEnglishOnStaThread();
   }

   private static void FormsInitializeInGermanAndEnglishOnStaThread()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-ui-");

      try
      {
         var gallery = new GalleryStore(scratch.FullName);
         var settings = new AppState
         {
            Language = "en",
            HistoryDays = 14,
            MonitorImages = { ["left"] = "image.jpg" }
         };

         var update = new AvailableUpdate(
            new Version(0, 2, 1),
            "v0.2.1",
            "https://github.com/Bayyo1337/apod-wallpaper-windows/releases/download/v0.2.1/APODWallpaper-Setup-0.2.1-win-x64.exe",
            new string('A', 64),
            "https://github.com/Bayyo1337/apod-wallpaper-windows/releases/tag/v0.2.1",
            "## Changes\n- Hardening");

         Exception? failure = null;

         var thread = new Thread(() =>
         {
            try
            {
               using var http = new HttpClient(new FakeHttpHandler(_ => TestHttpResponses.Json("{}")));
               var updateService = new UpdateService(http);

               for (var i = 0; i < TestLanguages.Length; i++)
               {
                  var language = TestLanguages[i];
                  var german = string.Equals(language, "de", StringComparison.Ordinal);
                  settings.Language = language;

                  using var settingsForm = new SettingsForm(
                     settings,
                     new Version(0, 2, 0),
                     [
                        new MonitorInfo("left", "Monitor 1", new Rectangle(-1920, 0, 1920, 1080)),
                        new MonitorInfo("right", "Monitor 2", new Rectangle(0, 0, 2560, 1440))
                     ],
                     autostartEnabled: false);

                  TestAssert.Equal(language, settingsForm.Language, "settings language initialized");
                  TestAssert.True(settingsForm.CanEditWallpaper, "settings editable with connected monitors");
                  TestAssert.Equal(14, settingsForm.HistoryDays, "settings retention initialized");
                  TestAssert.Equal("image.jpg", settingsForm.MonitorImages["left"], "settings monitor override initialized");

                  using var disconnectedForm = new SettingsForm(settings, new Version(0, 2, 0), [], autostartEnabled: true);
                  TestAssert.True(!disconnectedForm.CanEditWallpaper && disconnectedForm.StartWithWindows, "disconnected settings form");

                  using var galleryForm = new GalleryForm(gallery, german);
                  TestAssert.True(
                     galleryForm.Text.Contains(german ? "Verlauf" : "History", StringComparison.Ordinal),
                     "gallery localized title");

                  using var updateForm = new UpdateForm(new Version(0, 2, 0), update, updateService, german);
                  TestAssert.Equal("APOD Wallpaper - Update", updateForm.Text, "update form title");

                  using var messageDialog = new ApodMessageDialog("Details", "APOD Wallpaper", MessageBoxIcon.Information);
                  TestAssert.Equal("APOD Wallpaper", messageDialog.Text, "message dialog title");

                  using var dateDialog = new DatePickerDialog(german, new DateOnly(2026, 12, 23));
                  TestAssert.Equal(new DateOnly(2026, 12, 23), dateDialog.SelectedDate, "date picker default selection");

                  using var menu = new ContextMenuStrip();
                  var installItem = new ToolStripMenuItem("Install");
                  menu.Items.Add(installItem);
                  ApodTrayMenu.Configure(menu, installItem);
                  TestAssert.True(menu.Items.Count == 2, "tray menu configured with brand header");
               }
            }
            catch (Exception ex)
            {
               failure = ex;
            }
         });

         thread.SetApartmentState(ApartmentState.STA);
         thread.Start();
         thread.Join();

         if (failure is not null)
         {
            throw new TestAssertionException("Form initialization failed", failure);
         }
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }
}
