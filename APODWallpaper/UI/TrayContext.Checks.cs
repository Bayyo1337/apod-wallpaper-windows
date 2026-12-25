using System.Runtime.InteropServices;

namespace APODWallpaper;

internal sealed partial class TrayContext
{
   private async Task ChooseAndCheckDateAsync()
   {
      if (ChooseDate() is DateOnly date)
      {
         await CheckAsync(date: date);
      }
   }

   private async Task TogglePauseAsync()
   {
      if (checking || exiting)
      {
         return;
      }

      if (Paused)
      {
         await CheckAsync(manual: true);
         return;
      }

      Guard(() =>
      {
         state.PausedUntil = DateTimeOffset.Now.AddDays(1);
         store.Save(state);
         Schedule(TimeSpan.FromDays(1));
         UpdateStatus();
      });
   }

   internal async Task CheckAsync(bool manual = false, bool random = false, DateOnly? date = null)
   {
      if (checking || exiting)
      {
         return;
      }

      var archive = random || date.HasValue;

      if (!manual && !archive && Paused)
      {
         Schedule(state.PausedUntil!.Value - DateTimeOffset.Now);
         return;
      }

      timer.Stop();
      checking = true;
      string? temp = null;

      try
      {
         if (manual)
         {
            state.PausedUntil = null;
         }

         statusItem.Text = T("Checking NASA APOD…", "NASA APOD wird geprüft…");
         state.LastError = null;

         Directory.CreateDirectory(store.DirectoryPath);
         temp = FileCleanup.CreateUniqueTempPath(store.DirectoryPath, "download");

         using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
         timeout.CancelAfter(TimeSpan.FromMinutes(3));
         var token = timeout.Token;

         if (archive)
         {
            var entry = random
               ? await apodService.GetRandomAsync(token)
               : await apodService.GetByDateAsync(date!.Value, token);

            await apodService.DownloadJpegAsync(entry, temp, token);
            token.ThrowIfCancellationRequested();
            Apply(entry, temp, pauseDaily: true);
         }
         else
         {
            await CheckDailyFeedAsync(temp, token);
         }
      }
      catch (Exception ex)
      {
         state.LastError = ex is OperationCanceledException
            ? T("Download timed out.", "Zeitüberschreitung beim Download.")
            : ex.Message;

         if (!exiting && (archive || manual))
         {
            ShowError(state.LastError);
         }
      }
      finally
      {
         FileCleanup.TryDeleteFile(temp);
         checking = false;

         if (!exiting)
         {
            state.LastChecked = DateTimeOffset.Now;
            SaveStateSafely();

            var nextDelay = Paused
               ? state.PausedUntil!.Value - DateTimeOffset.Now
               : schedule.Next(state.LastError is not null);

            Schedule(nextDelay);
            UpdateStatus();
         }
      }
   }

   private async Task CheckDailyFeedAsync(string temp, CancellationToken token)
   {
      Exception? failure = null;
      var found = false;

      await foreach (var entry in apodService.GetImageCandidatesAsync(token))
      {
         found = true;

         if (Current is not null && string.CompareOrdinal(entry.Date, state.Date) <= 0)
         {
            if (string.Equals(entry.Date, state.Date, StringComparison.Ordinal) &&
               state.CurrentEntry?.ImageUrl is null)
            {
               state.CurrentEntry = entry;

               if (File.Exists(gallery.ImagePath(entry)))
               {
                  gallery.Add(entry, store.CurrentImage);
               }
            }

            gallery.Trim(state.HistoryDays);
            break;
         }

         try
         {
            await apodService.DownloadJpegAsync(entry, temp, token);
         }
         catch (Exception ex) when (ex is HttpRequestException or InvalidDataException
            or ArgumentException or OutOfMemoryException or ExternalException)
         {
            failure = ex;
            continue;
         }

         token.ThrowIfCancellationRequested();
         Apply(entry, temp, pauseDaily: false);
         failure = null;
         break;
      }

      if (!found)
      {
         throw new InvalidDataException(T("No image found.", "Kein Bild gefunden."));
      }

      if (failure is not null)
      {
         throw new InvalidDataException(failure.Message, failure);
      }
   }

   private void Apply(ApodEntry entry, string temp, bool pauseDaily)
   {
      store.ApplyImage(
         temp,
         path => applyWallpaper(path, state.MonitorIds, state.Position, state.MonitorImages));

      state.CurrentEntry = entry;
      state.Date = entry.Date;
      state.Title = entry.Title;
      state.PageUrl = entry.PageUrl;
      state.PausedUntil = pauseDaily ? DateTimeOffset.Now.AddDays(1) : null;
      state.LastError = null;

      RefreshPreview();

      if (state.Notifications)
      {
         tray.ShowBalloonTip(4000, "APOD Wallpaper", $"{entry.Date} · {entry.Title}", ToolTipIcon.Info);
      }

      if (state.HistoryDays > 0)
      {
         gallery.Add(entry, store.CurrentImage);
      }

      gallery.Trim(state.HistoryDays);
   }

   private async Task ExportAsync()
   {
      if (exiting || Current is not { } entry)
      {
         return;
      }

      try
      {
         var extension = UrlValidation.TryCreateHttpsUri(entry.ImageUrl, out var uri)
            ? Path.GetExtension(uri.AbsolutePath).ToLowerInvariant()
            : string.Empty;

         var supportsOriginal = extension is ".jpg" or ".jpeg" or ".png" or ".gif" or ".tiff" or ".bmp";

         using var dialog = new SaveFileDialog
         {
            FileName = "APOD-" + entry.Date,
            Filter = T("Wallpaper", "Hintergrundbild") + " (*.jpg)|*.jpg" +
               (supportsOriginal ? $"|Original (*{extension})|*{extension}" : string.Empty)
         };

         if (dialog.ShowDialog() != DialogResult.OK || exiting)
         {
            return;
         }

         if (dialog.FilterIndex == 1)
         {
            File.Copy(store.CurrentImage, dialog.FileName, overwrite: true);
            return;
         }

         var targetDirectory = Path.GetDirectoryName(dialog.FileName) ?? store.DirectoryPath;
         var temp = FileCleanup.CreateUniqueTempPath(targetDirectory, "apod-export");

         try
         {
            await apodService.DownloadOriginalAsync(entry, temp, lifetime.Token);
            File.Move(temp, dialog.FileName, overwrite: true);
         }
         finally
         {
            FileCleanup.TryDeleteFile(temp);
         }
      }
      catch (Exception ex)
      {
         if (!exiting)
         {
            ShowError(ex.Message);
         }
      }
   }
}
