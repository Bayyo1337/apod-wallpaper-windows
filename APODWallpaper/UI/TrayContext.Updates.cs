namespace APODWallpaper;

internal sealed partial class TrayContext
{
   private async Task RunScheduledUpdateCheckAsync()
   {
      if (exiting)
      {
         return;
      }

      updateTimer.Stop();
      await CheckForUpdatesAsync(manual: false);

      if (exiting)
      {
         return;
      }

      updateTimer.Interval = UpdateCheckIntervalMs;
      updateTimer.Start();
   }

   private async Task CheckForUpdatesAsync(bool manual)
   {
      if (checkingUpdates || installingUpdate || exiting)
      {
         return;
      }

      checkingUpdates = true;
      checkUpdatesItem.Enabled = false;
      checkUpdatesItem.Text = T("Checking for updates…", "Suche nach Updates…");
      installUpdateItem.Enabled = false;
      var showWindow = false;

      try
      {
         var update = await updateService.CheckAsync(version, lifetime.Token);

         if (exiting)
         {
            return;
         }

         var newlyAvailable = update is not null && !string.Equals(update.Tag, availableUpdate?.Tag, StringComparison.Ordinal);
         availableUpdate = update;
         installUpdateItem.Visible = update is not null;

         if (update is not null)
         {
            installUpdateItem.Text = T($"Install update {update.Tag}", $"Update installieren {update.Tag}");

            if (newlyAvailable)
            {
               tray.ShowBalloonTip(
                  5000,
                  "APOD Wallpaper",
                  T(
                     $"Update {update.Tag} is available. Open the tray menu to install it.",
                     $"Update {update.Tag} ist verfügbar. Öffne das Tray-Menü zur Installation."),
                  ToolTipIcon.Info);
            }

            if (manual)
            {
               showWindow = true;
            }
         }
         else if (manual)
         {
            ApodMessageDialog.Show(
               null,
               T("APOD Wallpaper is up to date.", "APOD Wallpaper ist aktuell."),
               "APOD Wallpaper",
               MessageBoxIcon.Information);
         }
      }
      catch (OperationCanceledException) when (exiting)
      {
         // ignored
      }
      catch (Exception ex)
      {
         if (manual && !exiting)
         {
            ApodMessageDialog.Show(
               null,
               T($"Could not check for updates: {ex.Message}", $"Update-Prüfung fehlgeschlagen: {ex.Message}"),
               T("Error", "Fehler"),
               MessageBoxIcon.Error);
         }
      }
      finally
      {
         checkingUpdates = false;

         if (!exiting)
         {
            checkUpdatesItem.Enabled = true;
            checkUpdatesItem.Text = T("Check for updates", "Nach Updates suchen");
            installUpdateItem.Enabled = true;
         }
      }

      if (showWindow && !exiting)
      {
         OpenUpdateWindow();
      }
   }

   private void OpenUpdateWindow()
   {
      if (checkingUpdates || installingUpdate || exiting || availableUpdate is null)
      {
         return;
      }

      installingUpdate = true;
      checkUpdatesItem.Enabled = false;
      installUpdateItem.Enabled = false;
      var started = false;

      try
      {
         using var form = new UpdateForm(version, availableUpdate, updateService, German);
         form.ShowDialog();
         started = form.InstallerStarted;
      }
      catch (Exception ex)
      {
         if (!exiting)
         {
            ApodMessageDialog.Show(
               null,
               T($"Could not open the update window: {ex.Message}", $"Update-Fenster konnte nicht geöffnet werden: {ex.Message}"),
               T("Error", "Fehler"),
               MessageBoxIcon.Error);
         }
      }
      finally
      {
         installingUpdate = false;

         if (!started && !exiting)
         {
            checkUpdatesItem.Enabled = true;
            installUpdateItem.Enabled = true;
         }
      }

      if (started && !exiting)
      {
         ExitThread();
      }
   }
}
