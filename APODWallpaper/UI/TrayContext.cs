using System.Diagnostics;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace APODWallpaper;

internal sealed partial class TrayContext : ApplicationContext
{
   private const int InitialCheckDelayMs = 1_000;
   private const int InitialUpdateDelayMs = 5_000;
   private const int UpdateCheckIntervalMs = 6 * 60 * 60 * 1000;
   private const int MaxTrayTextLength = 63;

   private readonly StateStore store;
   private readonly AppState state;
   private readonly GalleryStore gallery;
   private readonly Version version;
   private readonly HttpClient http;
   private readonly bool ownsHttpClient;
   private readonly ApodService apodService;
   private readonly UpdateService updateService;
   private readonly Action<string, List<string>?, WallpaperPosition, Dictionary<string, string>> applyWallpaper;
   private readonly Action<string>? showErrorOverride;
   private readonly CheckSchedule schedule = new();
   private readonly CancellationTokenSource lifetime = new();
   private readonly ContextMenuStrip menu = new();
   private readonly ToolStripLabel preview = new()
   {
      AutoSize = false,
      Size = new Size(255, 104),
      ImageScaling = ToolStripItemImageScaling.None
   };

   private readonly ToolStripMenuItem pictureItem;
   private readonly ToolStripMenuItem statusItem;
   private readonly ToolStripMenuItem favoriteItem = new();
   private readonly ToolStripMenuItem pauseItem = new();
   private readonly ToolStripMenuItem checkUpdatesItem;
   private readonly ToolStripMenuItem installUpdateItem;
   private readonly List<Action> translations = [];
   private readonly NotifyIcon tray;
   private readonly Icon? ownedTrayIcon;
   private readonly WinFormsTimer timer;
   private readonly WinFormsTimer updateTimer;

   private AvailableUpdate? availableUpdate;
   private bool checking;
   private bool checkingUpdates;
   private bool installingUpdate;
   private bool exiting;

   private bool German => AppLocalization.IsGerman(state.Language);

   private bool Paused => state.PausedUntil > DateTimeOffset.Now;

   internal bool IsChecking => checking;

   internal bool IsCheckTimerEnabled => timer.Enabled;

   internal int CheckTimerIntervalMs => timer.Interval;

   internal string? LastError => state.LastError;

   private ApodEntry? Current => state.Date is null || !File.Exists(store.CurrentImage)
      ? null
      : state.CurrentEntry ?? new ApodEntry(state.Date, state.Title ?? state.Date, "image", null, state.PageUrl);

   internal TrayContext()
      : this(
         new StateStore(),
         httpClient: null,
         DesktopWallpaper.Apply,
         showErrorOverride: null,
         startTimers: true,
         showTrayIcon: true)
   {
   }

   internal TrayContext(
      StateStore store,
      HttpClient? httpClient,
      Action<string, List<string>?, WallpaperPosition, Dictionary<string, string>> applyWallpaper,
      Action<string>? showErrorOverride = null,
      bool startTimers = false,
      bool showTrayIcon = false)
   {
      ArgumentNullException.ThrowIfNull(store);
      ArgumentNullException.ThrowIfNull(applyWallpaper);

      this.store = store;
      this.applyWallpaper = applyWallpaper;
      this.showErrorOverride = showErrorOverride;

      state = store.Load();
      gallery = new GalleryStore(store.DirectoryPath);
      version = typeof(Program).Assembly.GetName().Version ?? Program.FallbackVersion;
      ownsHttpClient = httpClient is null;
      http = httpClient ?? HttpClientFactory.Create(version);
      apodService = new ApodService(http);
      updateService = new UpdateService(http);

      menu.Items.Add(preview);
      pictureItem = AddCommand(string.Empty, string.Empty, (_, _) => Guard(OpenApod));
      statusItem = new ToolStripMenuItem { Enabled = false };
      menu.Items.Add(statusItem);
      menu.Items.Add(new ToolStripSeparator());

      var checkItem = AddCommand("Check now", "Jetzt prüfen", (_, _) => RunAsync(() => CheckAsync(manual: true)));
      var randomItem = AddCommand("Random APOD", "Zufälliges APOD", (_, _) => RunAsync(() => CheckAsync(random: true)));
      var chooseItem = AddCommand("Choose date…", "Datum wählen…", (_, _) => RunAsync(ChooseAndCheckDateAsync));

      pauseItem.Click += (_, _) => RunAsync(TogglePauseAsync);
      menu.Items.Add(pauseItem);
      menu.Items.Add(new ToolStripSeparator());

      favoriteItem.Click += (_, _) => Guard(ToggleCurrentFavorite);
      menu.Items.Add(favoriteItem);

      var historyItem = AddCommand("History and favorites…", "Verlauf und Favoriten…", (_, _) => Guard(OpenGallery));
      var detailsItem = AddCommand("Image details…", "Bildinformationen…", (_, _) => Guard(ShowDetails));
      var saveItem = AddCommand("Save image…", "Bild speichern…", (_, _) => RunAsync(ExportAsync));

      ToolStripMenuItem[] imageCommands = [checkItem, randomItem, chooseItem, historyItem];

      menu.Opening += (_, _) =>
      {
         RefreshFavoriteItem();
         detailsItem.Enabled = Current is not null;
         saveItem.Enabled = Current is not null;
         pauseItem.Enabled = !checking;

         for (var i = 0; i < imageCommands.Length; i++)
         {
            imageCommands[i].Enabled = !checking;
         }
      };

      AddCommand("Open APOD", "APOD öffnen", (_, _) => Guard(OpenApod));
      menu.Items.Add(new ToolStripSeparator());
      AddCommand("Settings", "Einstellungen", (_, _) => OpenSettings());

      checkUpdatesItem = AddCommand(
         "Check for updates",
         "Nach Updates suchen",
         (_, _) => RunAsync(() => CheckForUpdatesAsync(manual: true)));

      installUpdateItem = AddCommand("Install update", "Update installieren", (_, _) => OpenUpdateWindow());
      installUpdateItem.Visible = false;

      menu.Items.Add(new ToolStripSeparator());
      AddCommand("Exit", "Beenden", (_, _) => ExitThread());

      ApodTrayMenu.Configure(menu, installUpdateItem);

      ownedTrayIcon = showTrayIcon ? Icon.ExtractAssociatedIcon(Application.ExecutablePath) : null;
      tray = new NotifyIcon
      {
         Icon = ownedTrayIcon ?? SystemIcons.Application,
         Text = "APOD Wallpaper",
         ContextMenuStrip = menu,
         Visible = showTrayIcon
      };

      tray.DoubleClick += (_, _) => OpenSettings();

      timer = new WinFormsTimer { Interval = InitialCheckDelayMs };
      timer.Tick += (_, _) => RunAsync(() => CheckAsync());

      if (startTimers)
      {
         timer.Start();
      }

      InitializeExistingGalleryState();
      RefreshPreview();
      UpdateStatus();

      updateTimer = new WinFormsTimer { Interval = InitialUpdateDelayMs };
      updateTimer.Tick += (_, _) => RunAsync(RunScheduledUpdateCheckAsync);

      if (startTimers)
      {
         updateTimer.Start();
      }
   }

   private string T(string english, string germanText) => AppLocalization.Text(German, english, germanText);

   private ToolStripMenuItem AddCommand(string english, string germanText, EventHandler click)
   {
      var item = new ToolStripMenuItem();
      item.Click += click;
      translations.Add(() => item.Text = T(english, germanText));
      menu.Items.Add(item);

      return item;
   }

   private void InitializeExistingGalleryState()
   {
      try
      {
         if (state.CurrentEntry is null && Current is { } entry)
         {
            state.CurrentEntry = entry;

            if (state.HistoryDays > 0)
            {
               gallery.Add(entry, store.CurrentImage);
            }

            store.Save(state);
         }

         gallery.Trim(state.HistoryDays);
      }
      catch (Exception ex)
      {
         state.LastError = ex.Message;
      }
   }

   private void Schedule(TimeSpan delay)
   {
      if (exiting)
      {
         return;
      }

      timer.Stop();
      timer.Interval = (int)Math.Clamp(delay.TotalMilliseconds, InitialCheckDelayMs, int.MaxValue);
      timer.Start();
   }

   private void RefreshPreview()
   {
      preview.Image?.Dispose();
      preview.Image = null;
      preview.Available = false;

      if (Current is null)
      {
         return;
      }

      try
      {
         using var stream = File.Open(
            store.CurrentImage,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read | FileShare.Delete);

         using var image = Image.FromStream(stream);
         var ratio = Math.Min(250d / image.Width, 100d / image.Height);
         var width = Math.Max(1, (int)(ratio * image.Width));
         var height = Math.Max(1, (int)(ratio * image.Height));

         preview.Image = new Bitmap(image, width, height);
         preview.Available = true;
      }
      catch (Exception ex)
      {
         state.LastError = ex.Message;
      }
   }

   private void UpdateStatus()
   {
      if (exiting)
      {
         return;
      }

      for (var i = 0; i < translations.Count; i++)
      {
         translations[i]();
      }

      if (availableUpdate is not null)
      {
         installUpdateItem.Text += " " + availableUpdate.Tag;
      }

      var pictureTitle = Current is null
         ? T("No image set", "Kein Bild gesetzt")
         : ApodNavigation.PictureTitle(state, store.CurrentImage);

      pictureItem.Text = TextFormatting.ShortenMenuText(pictureTitle, 52).Replace("&", "&&", StringComparison.Ordinal);
      pictureItem.ToolTipText = pictureTitle;
      pictureItem.Enabled = ApodNavigation.CurrentPageUrl(state, store.CurrentImage) is not null;

      RefreshFavoriteItem();

      pauseItem.Text = Paused
         ? T("Resume now", "Jetzt fortsetzen")
         : T("Pause for 24 hours", "Für 24 Stunden pausieren");

      var culture = AppLocalization.ResolveCulture(state.Language);
      var checkedAt = state.LastChecked?.ToString("g", culture) ?? T("never", "nie");

      var status = state.LastError is not null
         ? T("Error", "Fehler") + " · " + state.LastError
         : Paused
            ? T("Paused until ", "Pausiert bis ") + state.PausedUntil?.ToString("g", culture)
            : T("Checked ", "Geprüft ") + checkedAt;

      statusItem.Text = TextFormatting.ShortenMenuText(status, 58).Replace("&", "&&", StringComparison.Ordinal);
      statusItem.ToolTipText = status;

      var trayTooltip = state.LastError is null
         ? "APOD Wallpaper"
         : T("APOD Wallpaper - check failed", "APOD Wallpaper - Fehler");

      tray.Text = TextFormatting.ShortenMenuText(trayTooltip, MaxTrayTextLength);
   }

   private void ShowError(string message)
   {
      if (showErrorOverride is not null)
      {
         showErrorOverride(message);
         return;
      }

      ApodMessageDialog.Show(null, message, T("Error", "Fehler"), MessageBoxIcon.Error);
   }

   private void Guard(Action action)
   {
      try
      {
         action();
      }
      catch (Exception ex)
      {
         if (!exiting)
         {
            ShowError(ex.Message);
         }
      }
   }

   private async void RunAsync(Func<Task> action)
   {
      try
      {
         await action();
      }
      catch (Exception ex)
      {
         if (!exiting)
         {
            ShowError(ex.Message);
         }
      }
   }

   internal ToolStripMenuItem RefreshFavoriteItem()
   {
      var entry = Current;
      favoriteItem.Enabled = false;
      try
      {
         favoriteItem.Text = entry is not null && gallery.IsFavorite(entry)
            ? T("Remove from favorites", "Aus Favoriten entfernen")
            : T("Add to favorites", "Zu Favoriten hinzufügen");
         favoriteItem.Enabled = entry is not null;
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
      {
         favoriteItem.Text = T("Favorite status unavailable", "Favoritenstatus nicht verfügbar");
      }

      return favoriteItem;
   }

   private void ToggleCurrentFavorite()
   {
      if (!favoriteItem.Enabled || Current is not { } entry)
      {
         return;
      }

      gallery.ToggleFavorite(entry, store.CurrentImage);
      gallery.Trim(state.HistoryDays);
      UpdateStatus();
   }

   private void ShowDetails()
   {
      if (Current is not { } entry)
      {
         return;
      }

      var sections = new List<string>(3);

      if (!string.IsNullOrWhiteSpace(entry.Title))
      {
         sections.Add(entry.Title);
      }

      if (!string.IsNullOrWhiteSpace(entry.Copyright))
      {
         sections.Add(entry.Copyright);
      }

      if (!string.IsNullOrWhiteSpace(entry.Explanation))
      {
         sections.Add(entry.Explanation);
      }

      var text = string.Join(Environment.NewLine + Environment.NewLine, sections);
      ApodMessageDialog.Show(null, text, "APOD · " + entry.Date, MessageBoxIcon.Information);
   }

   private DateOnly? ChooseDate()
   {
      using var dialog = new DatePickerDialog(German, DateOnly.FromDateTime(DateTime.Today));

      return dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedDate : null;
   }

   private void OpenGallery()
   {
      if (checking || exiting)
      {
         return;
      }

      gallery.Trim(state.HistoryDays);
      using var form = new GalleryForm(gallery, German);

      timer.Stop();
      DialogResult result;

      try
      {
         result = form.ShowDialog();

         if (exiting)
         {
            return;
         }

         if (result != DialogResult.OK || form.SelectedEntry is not { } entry || form.SelectedImagePath is not { } path)
         {
            gallery.Trim(state.HistoryDays);
            UpdateStatus();
            timer.Start();
            return;
         }

         Directory.CreateDirectory(store.DirectoryPath);
         var temp = FileCleanup.CreateUniqueTempPath(store.DirectoryPath, "gallery");

         try
         {
            File.Copy(path, temp, overwrite: true);
            Apply(entry, temp, pauseDaily: true);
         }
         finally
         {
            FileCleanup.TryDeleteFile(temp);
            SaveStateSafely();
            UpdateStatus();
         }

         Schedule(TimeSpan.FromDays(1));
      }
      catch
      {
         if (!exiting)
         {
            timer.Start();
         }

         throw;
      }
   }

   private void OpenApod()
   {
      var target = ApodNavigation.CurrentPageUrl(state, store.CurrentImage) ?? "https://science.nasa.gov/apod/";
      Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
   }

   private void OpenSettings()
   {
      try
      {
         using var form = new SettingsForm(state, version);
         form.CheckUpdatesRequested += (_, _) => RunAsync(() => CheckForUpdatesAsync(manual: true));

         if (form.ShowDialog() != DialogResult.OK || exiting)
         {
            return;
         }

         AutoStart.SetEnabled(form.StartWithWindows);
         state.Language = form.Language;
         state.Notifications = form.Notifications;
         state.HistoryDays = form.HistoryDays;

         if (form.CanEditWallpaper)
         {
            state.MonitorIds = form.SelectedMonitorIds;
            state.Position = form.SelectedPosition;
            state.MonitorImages = form.MonitorImages;
         }

         store.Save(state);
         gallery.Trim(state.HistoryDays);

         if (form.CanEditWallpaper && File.Exists(store.CurrentImage))
         {
            applyWallpaper(store.CurrentImage, state.MonitorIds, state.Position, state.MonitorImages);
         }

         UpdateStatus();
      }
      catch (Exception ex)
      {
         state.LastError = ex.Message;
         UpdateStatus();

         if (!exiting)
         {
            ShowError(ex.Message);
         }
      }
   }

   private void SaveStateSafely()
   {
      try
      {
         store.Save(state);
      }
      catch (Exception ex)
      {
         state.LastError = ex.Message;
      }
   }

   protected override void ExitThreadCore()
   {
      if (exiting)
      {
         base.ExitThreadCore();
         return;
      }

      exiting = true;

      lifetime.Cancel();
      lifetime.Dispose();

      preview.Image?.Dispose();
      preview.Image = null;

      timer.Stop();
      timer.Dispose();

      updateTimer.Stop();
      updateTimer.Dispose();

      tray.Visible = false;
      tray.Dispose();
      ownedTrayIcon?.Dispose();

      menu.Dispose();

      if (ownsHttpClient)
      {
         http.Dispose();
      }

      base.ExitThreadCore();
   }
}
