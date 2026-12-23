namespace APODWallpaper.Tests;

internal static class StateAndGalleryTests
{
   internal static void RunAll()
   {
      StateStoreSavesLoadsAndRecoversFromCorruptJson();
      StateStoreNormalizesInvalidFieldsOnLoad();
      StateStoreRollsBackImageOnApplyFailureAndRetainsReserve();
      GalleryStoreTracksFavoritesDeduplicatesAndMergesMetadata();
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
