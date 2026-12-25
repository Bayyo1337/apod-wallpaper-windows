namespace APODWallpaper.Tests;

internal static class StateAndGalleryTests
{
   internal static void RunAll()
   {
      StateStoreSavesLoadsAndRecoversFromCorruptJson();
      StateStoreRetriesTransientLockAndThrowsOnPersistentLock();
      StateStoreNormalizesInvalidFieldsOnLoad();
      StateStoreRollsBackImageOnApplyFailureAndRetainsReserve();
      GalleryStoreTracksFavoritesDeduplicatesAndMergesMetadata();
      GalleryStorePreservesFavoriteOnLockedMetadataAndSkipsUnreadableItems();
      GalleryStoreTrimsDeterministicallyWithInjectedClock();
      GalleryStoreIgnoresCorruptMetadataAndRejectsInvalidDates();
      CheckScheduleBacksOffAndResetsOnSuccess();
   }

   private static void StateStoreSavesLoadsAndRecoversFromCorruptJson()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-state-");

      try
      {
         var store = new StateStore(scratch.FullName);
         var settings = new AppState
         {
            Language = "de",
            HistoryDays = 14,
            MonitorImages = { ["left"] = "image.jpg" }
         };

         store.Save(settings);
         settings.Language = "en";
         store.Save(settings);

         TestAssert.Equal("en", store.Load().Language, "latest settings loaded");

         File.WriteAllText(Path.Combine(scratch.FullName, "settings.json"), "{");
         var recovered = store.Load();

         TestAssert.Equal("de", recovered.Language, "backup language recovered");
         TestAssert.Equal(14, recovered.HistoryDays, "backup retention recovered");
         TestAssert.Equal("image.jpg", recovered.MonitorImages["LEFT"], "backup monitor overrides case-insensitive");

         store.Save(settings);
         TestAssert.Equal("en", store.Load().Language, "save after backup recovery");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void StateStoreRetriesTransientLockAndThrowsOnPersistentLock()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-state-lock-");

      try
      {
         var settingsPath = Path.Combine(scratch.FullName, "settings.json");
         var backupPath = settingsPath + ".bak";
         var store = new StateStore(scratch.FullName, static _ => { });
         var settings = new AppState
         {
            Language = "de",
            HistoryDays = 14,
            MonitorIds = ["monitor-1"]
         };

         store.Save(settings);

         var transientRetries = 0;
         FileStream? transientLock = File.Open(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

         try
         {
            var retryingStore = new StateStore(scratch.FullName, _ =>
            {
               transientRetries++;

               if (transientRetries == 2)
               {
                  transientLock?.Dispose();
                  transientLock = null;
               }
            });

            var recoveredAfterRetry = retryingStore.Load();

            TestAssert.Equal(2, transientRetries, "transient lock retried until unlocked");
            TestAssert.Equal("de", recoveredAfterRetry.Language, "language preserved after transient lock");
            TestAssert.True(
               recoveredAfterRetry.MonitorIds is ["monitor-1"],
               "single monitor preserved after transient lock");
         }
         finally
         {
            transientLock?.Dispose();
         }

         var persistentRetries = 0;
         var persistentStore = new StateStore(scratch.FullName, _ => persistentRetries++);

         using (File.Open(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
         {
            TestAssert.Expect<IOException>(
               () => persistentStore.Load(),
               "persistent lock throws instead of returning defaults");

            TestAssert.Equal(3, persistentRetries, "persistent lock exhausted retries");

            TestAssert.Expect<IOException>(
               () => persistentStore.Save(new AppState { Language = "en" }),
               "save aborts when existing settings are locked");
         }

         var afterUnlock = store.Load();
         TestAssert.Equal("de", afterUnlock.Language, "language preserved after persistent lock release");
         TestAssert.True(
            afterUnlock.MonitorIds is ["monitor-1"],
            "single monitor preserved after persistent lock release");

         store.Save(new AppState
         {
            Language = "en",
            HistoryDays = 30,
            MonitorIds = ["monitor-2"]
         });

         File.WriteAllText(settingsPath, "{");

         using (File.Open(backupPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
         {
            TestAssert.Expect<IOException>(
               () => persistentStore.Load(),
               "locked backup throws when primary is malformed");
         }

         var recoveredFromBackup = store.Load();
         TestAssert.Equal("de", recoveredFromBackup.Language, "backup still recovered for malformed JSON");
         TestAssert.True(
            recoveredFromBackup.MonitorIds is ["monitor-1"],
            "backup monitor selection recovered for malformed JSON");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void StateStoreNormalizesInvalidFieldsOnLoad()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-normalize-");

      try
      {
         File.WriteAllText(
            Path.Combine(scratch.FullName, "settings.json"),
            """{"Language":"fr","HistoryDays":999,"Position":99,"MonitorImages":{"":"x","m1":"ok.jpg"}}""");

         var loaded = new StateStore(scratch.FullName).Load();

         TestAssert.Equal("auto", loaded.Language, "invalid language normalized to auto");
         TestAssert.Equal(7, loaded.HistoryDays, "invalid history days normalized to 7");
         TestAssert.Equal(WallpaperPosition.Fill, loaded.Position, "invalid position normalized to Fill");
         TestAssert.Equal(1, loaded.MonitorImages.Count, "blank monitor override keys removed");
         TestAssert.Equal("ok.jpg", loaded.MonitorImages["M1"], "valid monitor override preserved");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void StateStoreRollsBackImageOnApplyFailureAndRetainsReserve()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-rollback-");

      try
      {
         var store = new StateStore(scratch.FullName);
         var imageBytes = TestImages.CreateJpeg(2, 2);
         var staging = Path.Combine(scratch.FullName, "stage.jpg");
         bool[] scenarios = [false, true];

         for (var i = 0; i < scenarios.Length; i++)
         {
            var hadPrevious = scenarios[i];

            if (hadPrevious)
            {
               File.WriteAllText(store.CurrentImage, "previous");
            }

            File.WriteAllBytes(staging, imageBytes);

            TestAssert.Expect<InvalidOperationException>(
               () => store.ApplyImage(staging, _ => throw new InvalidOperationException("desktop failed")),
               "desktop failure propagated");

            var rolledBack = hadPrevious
               ? string.Equals(File.ReadAllText(store.CurrentImage), "previous", StringComparison.Ordinal)
               : !File.Exists(store.CurrentImage);

            TestAssert.True(rolledBack, "image rolled back on desktop error");
         }

         File.WriteAllBytes(staging, imageBytes);
         store.ApplyImage(staging, path =>
            TestAssert.True(File.ReadAllBytes(path).SequenceEqual(imageBytes), "new image promoted"));

         TestAssert.Equal("previous", File.ReadAllText(store.ReserveImage), "reserve retained after promotion");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void GalleryStoreTracksFavoritesDeduplicatesAndMergesMetadata()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-gallery-");

      try
      {
         var imagePath = Path.Combine(scratch.FullName, "current.jpg");
         File.WriteAllBytes(imagePath, TestImages.CreateJpeg(2, 2));

         var gallery = new GalleryStore(scratch.FullName);
         var entry = new ApodEntry(
            "2026-12-19",
            "Nebula",
            "image",
            "https://example.test/photo.jpg",
            "https://science.nasa.gov/photo",
            Explanation: "Rich details",
            Copyright: "ESA/NASA");

         gallery.Add(entry, imagePath);
         TestAssert.True(gallery.ToggleFavorite(entry, imagePath), "favorite added");

         gallery.Add(entry with { Explanation = null, Copyright = null }, imagePath);
         gallery.Add(entry with { Date = "2021-01-01" }, imagePath);

         var items = gallery.Items();
         TestAssert.Equal(2, items.Count, "one record per date");

         var preserved = items.Single(i => string.Equals(i.Entry.Date, "2026-12-19", StringComparison.Ordinal));
         TestAssert.Equal("Rich details", preserved.Entry.Explanation, "prior explanation preserved on re-add");
         TestAssert.Equal("ESA/NASA", preserved.Entry.Copyright, "prior copyright preserved on re-add");

         gallery.Trim(0);
         TestAssert.True(gallery.Items().Single().Favorite, "favorites survive history cleanup");
         TestAssert.True(!gallery.ToggleFavorite(entry, gallery.ImagePath(entry)), "unfavorite");

         gallery.Trim(0);
         TestAssert.Equal(0, gallery.Items().Count, "favorites-only mode clears non-favorites");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void GalleryStorePreservesFavoriteOnLockedMetadataAndSkipsUnreadableItems()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-gallery-lock-");

      try
      {
         var imagePath = Path.Combine(scratch.FullName, "current.jpg");
         File.WriteAllBytes(imagePath, TestImages.CreateJpeg(2, 2));

         var baseTime = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
         var clock = new FakeTimeProvider(baseTime);
         var gallery = new GalleryStore(scratch.FullName, clock, static _ => { });
         var favoriteEntry = new ApodEntry(
            "2026-12-19",
            "Nebula",
            "image",
            "https://example.test/photo.jpg",
            "https://science.nasa.gov/photo",
            Explanation: "Rich details",
            Copyright: "ESA/NASA");

         var secondEntry = new ApodEntry(
            "2026-12-18",
            "Galaxy",
            "image",
            "https://example.test/galaxy.jpg",
            "https://science.nasa.gov/galaxy");

         gallery.Add(favoriteEntry, imagePath);
         TestAssert.True(gallery.ToggleFavorite(favoriteEntry, imagePath), "favorite enabled");
         gallery.Add(secondEntry, imagePath);

         var metadataPath = Path.Combine(scratch.FullName, "gallery", "2026-12-19.json");
         var clockCalled = false;
         var persistentRetries = 0;
         FileStream? persistentLock = File.Open(metadataPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

         try
         {
            var unlockOnClock = new CallbackTimeProvider(baseTime.AddHours(1), () =>
            {
               clockCalled = true;
               persistentLock?.Dispose();
               persistentLock = null;
            });

            var lockedGallery = new GalleryStore(scratch.FullName, unlockOnClock, _ => persistentRetries++);

            TestAssert.Expect<IOException>(
               () => lockedGallery.Add(favoriteEntry with { Explanation = null, Copyright = null }, imagePath),
               "add aborts on locked metadata instead of clearing favorite");

            TestAssert.True(!clockCalled, "write timestamp not reached after locked metadata read failure");
            TestAssert.Equal(3, persistentRetries, "locked metadata retried before aborting");

            TestAssert.Expect<IOException>(
               () => lockedGallery.ToggleFavorite(favoriteEntry, imagePath),
               "toggle favorite aborts on locked metadata");

            var visibleWhileLocked = lockedGallery.Items();
            TestAssert.Equal(1, visibleWhileLocked.Count, "gallery list skips locked metadata entry");
            TestAssert.Equal("2026-12-18", visibleWhileLocked[0].Entry.Date, "readable gallery entry still listed");
         }
         finally
         {
            persistentLock?.Dispose();
         }

         TestAssert.True(gallery.IsFavorite(favoriteEntry), "favorite preserved after locked add abort");

         var transientRetries = 0;
         FileStream? transientLock = File.Open(metadataPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

         try
         {
            var retryingGallery = new GalleryStore(scratch.FullName, clock, _ =>
            {
               transientRetries++;

               if (transientRetries == 2)
               {
                  transientLock?.Dispose();
                  transientLock = null;
               }
            });

            retryingGallery.Add(favoriteEntry with { Explanation = null, Copyright = null }, imagePath);
            TestAssert.Equal(2, transientRetries, "transient metadata lock retried until unlocked");
         }
         finally
         {
            transientLock?.Dispose();
         }

         TestAssert.True(gallery.IsFavorite(favoriteEntry), "favorite preserved after transient retry add");

         var updated = gallery.Items().Single(i => string.Equals(i.Entry.Date, "2026-12-19", StringComparison.Ordinal));
         TestAssert.Equal("Rich details", updated.Entry.Explanation, "explanation preserved after transient retry add");
         TestAssert.Equal("ESA/NASA", updated.Entry.Copyright, "copyright preserved after transient retry add");

         gallery.Trim(0);
         TestAssert.True(gallery.Items().Single().Favorite, "favorite still survives trim");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void GalleryStoreTrimsDeterministicallyWithInjectedClock()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-trim-");

      try
      {
         var imagePath = Path.Combine(scratch.FullName, "current.jpg");
         File.WriteAllBytes(imagePath, TestImages.CreateJpeg(2, 2));

         var clock = new FakeTimeProvider(new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero));
         var gallery = new GalleryStore(scratch.FullName, clock);

         var day1 = new ApodEntry("2026-05-01", "Day 1", "image", "https://example.test/1.jpg", null);
         var day2 = new ApodEntry("2026-05-02", "Day 2", "image", "https://example.test/2.jpg", null);
         var day3 = new ApodEntry("2026-05-03", "Day 3", "image", "https://example.test/3.jpg", null);

         gallery.Add(day1, imagePath);
         gallery.ToggleFavorite(day1, imagePath);

         clock.Advance(TimeSpan.FromDays(1));
         gallery.Add(day2, imagePath);

         clock.Advance(TimeSpan.FromDays(5));
         gallery.Add(day3, imagePath);

         clock.Advance(TimeSpan.FromDays(3));
         gallery.Trim(7);

         var remaining = gallery.Items();
         TestAssert.Equal(2, remaining.Count, "expired non-favorite trimmed while favorite and recent kept");
         TestAssert.Equal("2026-05-03", remaining[0].Entry.Date, "newest remaining item ordered first");
         TestAssert.Equal("2026-05-01", remaining[1].Entry.Date, "favorite retained past cutoff");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void GalleryStoreIgnoresCorruptMetadataAndRejectsInvalidDates()
   {
      var scratch = Directory.CreateTempSubdirectory("APOD-gallery-corrupt-");

      try
      {
         var galleryFolder = Path.Combine(scratch.FullName, "gallery");
         Directory.CreateDirectory(galleryFolder);
         File.WriteAllText(Path.Combine(galleryFolder, "2026-01-01.json"), "{broken");
         File.WriteAllBytes(Path.Combine(galleryFolder, "2026-01-01.jpg"), TestImages.CreateJpeg(2, 2));

         var gallery = new GalleryStore(scratch.FullName);
         TestAssert.Equal(0, gallery.Items().Count, "corrupt metadata ignored");

         var traversalEntry = new ApodEntry("..\\evil", "Bad", "image", "https://example.test/a.jpg", null);
         TestAssert.Expect<InvalidDataException>(() => gallery.ImagePath(traversalEntry), "path traversal date rejected");
      }
      finally
      {
         scratch.Delete(recursive: true);
      }
   }

   private static void CheckScheduleBacksOffAndResetsOnSuccess()
   {
      var schedule = new CheckSchedule();
      int[] expectedMinutes = [5, 15, 30, 60, 60];

      for (var i = 0; i < expectedMinutes.Length; i++)
      {
         TestAssert.Equal(expectedMinutes[i], (int)schedule.Next(failed: true).TotalMinutes, "retry backoff interval");
      }

      TestAssert.Equal(60, (int)schedule.Next(failed: false).TotalMinutes, "success resets to hourly");
      TestAssert.Equal(5, (int)schedule.Next(failed: true).TotalMinutes, "failure after reset starts at 5 minutes");
   }
}
