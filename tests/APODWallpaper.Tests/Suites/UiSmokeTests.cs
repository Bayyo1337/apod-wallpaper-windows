using System.Net;

namespace APODWallpaper.Tests;

internal static class UiSmokeTests
{
   private static readonly string[] TestLanguages = ["de", "en"];

   internal static void RunAll()
   {
      FormsInitializeInGermanAndEnglishOnStaThread();
      GalleryFormDisposeIsIdempotentOnStaThread();
      TrayContextRecoversFromTemporaryDirectoryFailureOnStaThread();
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
                  LockedFavoriteCannotBeRemoved(Path.Combine(scratch.FullName, language), http, language);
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

   private static void LockedFavoriteCannotBeRemoved(string directory, HttpClient http, string language)
   {
      var store = new StateStore(directory);
      var gallery = new GalleryStore(directory);
      var entry = new ApodEntry("2026-12-19", "Nebula", "image", null, null);
      store.Save(new AppState { Date = entry.Date, CurrentEntry = entry, Language = language, HistoryDays = 0 });
      File.WriteAllBytes(store.CurrentImage, TestImages.CreateJpeg(2, 2));
      gallery.ToggleFavorite(entry, store.CurrentImage);
      using var tray = new TrayContext(store, http, static (_, _, _, _) => { });
      try
      {
         var german = string.Equals(language, "de", StringComparison.Ordinal);
         ToolStripMenuItem item;
         using (File.Open(Path.ChangeExtension(gallery.ImagePath(entry), ".json"), FileMode.Open, FileAccess.Read, FileShare.None))
         {
            item = tray.RefreshFavoriteItem();
            TestAssert.True(!item.Enabled, "locked favorite action disabled");
            TestAssert.Equal(german ? "Favoritenstatus nicht verfügbar" : "Favorite status unavailable", item.Text, "unknown favorite status");
         }

         item.PerformClick();
         TestAssert.True(gallery.IsFavorite(entry) && File.Exists(gallery.ImagePath(entry)), "stale click preserves favorite and image");
         tray.RefreshFavoriteItem();
         TestAssert.True(item.Enabled, "favorite action recovers after unlocking");
         TestAssert.Equal(german ? "Aus Favoriten entfernen" : "Remove from favorites", item.Text, "favorite action restored");
      }
      finally
      {
         tray.ExitThread();
      }
   }

   private static void GalleryFormDisposeIsIdempotentOnStaThread()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-gallery-dispose-");

      try
      {
         var gallery = new GalleryStore(scratch.FullName);
         Exception? failure = null;

         var thread = new Thread(() =>
         {
            try
            {
               using var galleryForm = new GalleryForm(gallery, german: false);
               galleryForm.Dispose();
               TestAssert.True(galleryForm.IsDisposed, "gallery form disposed on first call");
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
            throw new TestAssertionException("Repeated GalleryForm disposal failed", failure);
         }
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void TrayContextRecoversFromTemporaryDirectoryFailureOnStaThread()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-tray-recovery-");

      try
      {
         var dataDir = Path.Combine(scratch.FullName, "data");
         var store = new StateStore(dataDir, static _ => { });
         var imageBytes = TestImages.CreateJpeg(2, 2);
         var appliedPaths = new List<string>();
         var shownErrors = new List<string>();
         Exception? failure = null;

         var thread = new Thread(() =>
         {
            try
            {
               SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

               using var http = new HttpClient(new FakeHttpHandler(request =>
               {
                  if (request.RequestUri!.AbsolutePath.EndsWith("apod-basic", StringComparison.Ordinal))
                  {
                     return TestHttpResponses.Json("""
                        [
                           {"date":"2026-12-20","title":"Recovered Starfield","media_type":"image","hdurl":"https://example.test/starfield.jpg","url":"https://science.nasa.gov/starfield"}
                        ]
                        """);
                  }

                  if (string.Equals(request.RequestUri!.AbsolutePath, "/starfield.jpg", StringComparison.Ordinal))
                  {
                     return TestHttpResponses.Bytes(imageBytes, "image/jpeg");
                  }

                  return new HttpResponseMessage(HttpStatusCode.NotFound);
               }));

               using var trayContext = new TrayContext(
                  store,
                  http,
                  (path, _, _, _) => appliedPaths.Add(path),
                  shownErrors.Add,
                  startTimers: false,
                  showTrayIcon: false);

               async void RunScenarioAsync()
               {
                  try
                  {
                     Directory.Delete(dataDir, recursive: true);
                     File.WriteAllText(dataDir, "block-directory-creation");

                     await trayContext.CheckAsync();

                     TestAssert.True(!trayContext.IsChecking, "checking flag cleared after directory failure");
                     TestAssert.True(trayContext.IsCheckTimerEnabled, "retry timer scheduled after directory failure");
                     TestAssert.Equal(5 * 60 * 1000, trayContext.CheckTimerIntervalMs, "first retry backoff is 5 minutes");
                     TestAssert.True(trayContext.LastError is not null, "directory failure recorded in last error");
                     TestAssert.Equal(0, shownErrors.Count, "background check error does not show modal dialog");
                     TestAssert.Equal(0, appliedPaths.Count, "no wallpaper applied during directory failure");

                     await trayContext.CheckAsync(manual: true);

                     TestAssert.True(!trayContext.IsChecking, "checking flag cleared after manual directory failure");
                     TestAssert.True(trayContext.IsCheckTimerEnabled, "retry timer rescheduled after manual directory failure");
                     TestAssert.Equal(15 * 60 * 1000, trayContext.CheckTimerIntervalMs, "second retry backoff is 15 minutes");
                     TestAssert.Equal(1, shownErrors.Count, "manual check error reported");

                     File.Delete(dataDir);

                     await trayContext.CheckAsync();

                     TestAssert.True(!trayContext.IsChecking, "checking flag cleared after recovery check");
                     TestAssert.True(trayContext.LastError is null, "last error cleared after recovery check");
                     TestAssert.True(trayContext.IsCheckTimerEnabled, "hourly timer scheduled after recovery");
                     TestAssert.Equal(60 * 60 * 1000, trayContext.CheckTimerIntervalMs, "schedule reset to 60 minutes");
                     TestAssert.Equal(1, appliedPaths.Count, "subsequent check applied wallpaper");
                     TestAssert.True(File.Exists(store.CurrentImage), "current wallpaper written after recovery");
                     TestAssert.Equal("2026-12-20", store.Load().Date, "recovered APOD date persisted");
                  }
                  catch (Exception ex)
                  {
                     failure = ex;
                  }
                  finally
                  {
                     trayContext.ExitThread();
                  }
               }

               SynchronizationContext.Current!.Post(_ => RunScenarioAsync(), null);
               Application.Run(trayContext);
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
            throw new TestAssertionException("TrayContext directory recovery test failed", failure);
         }
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }
}
