using System.Diagnostics;
using System.Globalization;

namespace APODWallpaper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "Local\\APODWallpaperForWindows", out var firstInstance);
        if (!firstInstance) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
    }
}

internal sealed class TrayContext : ApplicationContext
{
    private readonly StateStore store = new();
    private readonly AppState state;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(2) };
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem pictureItem;
    private readonly ToolStripMenuItem statusItem;
    private readonly ToolStripMenuItem checkUpdatesItem;
    private readonly ToolStripMenuItem installUpdateItem;
    private readonly System.Windows.Forms.Timer timer;
    private readonly System.Windows.Forms.Timer updateTimer;
    private readonly Version version;
    private AvailableUpdate? availableUpdate;
    private bool checkingUpdates;
    private bool installingUpdate;
    private bool checking;

    private readonly GalleryStore gallery;
    private readonly CheckSchedule schedule = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly ToolStripLabel preview = new() { AutoSize = false, Size = new Size(255, 104), ImageScaling = ToolStripItemImageScaling.None };
    private readonly ToolStripMenuItem favorite = new();
    private readonly ToolStripMenuItem pause = new();
    private readonly ContextMenuStrip menu = new();
    private readonly List<Action> translations = new();
    private bool exiting;
    private bool German => state.Language == "de" ||
        (state.Language == "auto" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de");
    private string T(string en, string de) => German ? de : en;
    private bool Paused => state.PausedUntil > DateTimeOffset.Now;
    private ApodEntry? Current => state.Date is null || !File.Exists(store.CurrentImage) ? null :
        state.CurrentEntry ?? new(state.Date, state.Title ?? state.Date, "image", null, state.PageUrl);

    public TrayContext()
    {
        state = store.Load();
        gallery = new GalleryStore(store.DirectoryPath);
        version = typeof(Program).Assembly.GetName().Version ?? new Version(0, 2, 0);
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"APODWallpaperForWindows/{version.ToString(3)}");
        ToolStripMenuItem Command(string en, string de, EventHandler click)
        {
            var item = new ToolStripMenuItem();
            item.Click += click;
            translations.Add(() => item.Text = T(en, de));
            menu.Items.Add(item);
            return item;
        }
        menu.Items.Add(preview);
        pictureItem = Command("", "", (_, _) => Guard(OpenApod));
        statusItem = new ToolStripMenuItem { Enabled = false };
        menu.Items.Add(statusItem);
        menu.Items.Add(new ToolStripSeparator());
        var check = Command("Check now", "Jetzt prüfen", async (_, _) => await CheckAsync(manual: true));
        var random = Command("Random APOD", "Zufälliges APOD", async (_, _) => await CheckAsync(random: true));
        var choose = Command("Choose date…", "Datum wählen…", async (_, _) =>
        {
            if (ChooseDate() is DateOnly date) await CheckAsync(date: date);
        });
        pause.Click += async (_, _) =>
        {
            if (checking) return;
            if (Paused) await CheckAsync(manual: true);
            else Guard(() =>
            {
                state.PausedUntil = DateTimeOffset.Now.AddDays(1);
                store.Save(state);
                Schedule(TimeSpan.FromDays(1));
                UpdateStatus();
            });
        };
        menu.Items.Add(pause);
        menu.Items.Add(new ToolStripSeparator());
        favorite.Click += (_, _) => Guard(() =>
        {
            if (Current is not { } entry) return;
            gallery.ToggleFavorite(entry, store.CurrentImage);
            gallery.Trim(state.HistoryDays);
            UpdateStatus();
        });
        menu.Items.Add(favorite);
        var history = Command("History and favorites…", "Verlauf und Favoriten…", (_, _) => Guard(OpenGallery));
        var details = Command("Image details…", "Bildinformationen…", (_, _) => Guard(ShowDetails));
        var save = Command("Save image…", "Bild speichern…", async (_, _) => await ExportAsync());
        var imageCommands = new[] { check, random, choose, history };
        menu.Opening += (_, _) =>
        {
            details.Enabled = save.Enabled = Current is not null;
            pause.Enabled = !checking;
            foreach (var item in imageCommands) item.Enabled = !checking;
        };
        Command("Open APOD", "APOD öffnen", (_, _) => Guard(OpenApod));
        menu.Items.Add(new ToolStripSeparator());
        Command("Settings", "Einstellungen", (_, _) => OpenSettings());
        checkUpdatesItem = Command("Check for updates", "Nach Updates suchen",
            async (_, _) => await CheckForUpdatesAsync(manual: true));
        installUpdateItem = Command("Install update", "Update installieren", (_, _) => OpenUpdateWindow());
        installUpdateItem.Visible = false;
        menu.Items.Add(new ToolStripSeparator());
        Command("Exit", "Beenden", (_, _) => ExitThread());
        ApodTrayMenu.Configure(menu, installUpdateItem);
        tray = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
            Text = "APOD Wallpaper",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => OpenSettings();
        timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += async (_, _) => await CheckAsync();
        timer.Start();
        try
        {
            if (state.CurrentEntry is null && Current is { } entry)
            {
                state.CurrentEntry = entry;
                if (state.HistoryDays > 0) gallery.Add(entry, store.CurrentImage);
                store.Save(state);
            }
            gallery.Trim(state.HistoryDays);
        }
        catch (Exception ex) { state.LastError = ex.Message; }
        RefreshPreview();
        UpdateStatus();
        updateTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        updateTimer.Tick += async (_, _) =>
        {
            updateTimer.Stop();
            await CheckForUpdatesAsync(manual: false);
            if (!tray.Visible) return;
            updateTimer.Interval = 6 * 60 * 60 * 1000;
            updateTimer.Start();
        };
        updateTimer.Start();
    }

    private void Schedule(TimeSpan delay)
    {
        timer.Stop();
        timer.Interval = (int)Math.Clamp(delay.TotalMilliseconds, 1000, int.MaxValue);
        timer.Start();
    }

    private async Task CheckAsync(bool manual = false, bool random = false, DateOnly? date = null)
    {
        if (checking || exiting) return;
        var archive = random || date.HasValue;
        if (!manual && !archive && Paused)
        {
            Schedule(state.PausedUntil!.Value - DateTimeOffset.Now);
            return;
        }
        timer.Stop();
        checking = true;
        if (manual) state.PausedUntil = null;
        statusItem.Text = T("Checking NASA APOD…", "NASA APOD wird geprüft…");
        var temp = Path.Combine(store.DirectoryPath, "download.tmp");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        var token = timeout.Token;
        try
        {
            var service = new ApodService(http);
            state.LastError = null;
            if (archive)
            {
                var entry = random ? await service.GetRandomAsync(token) : await service.GetByDateAsync(date!.Value, token);
                await service.DownloadJpegAsync(entry, temp, token);
                token.ThrowIfCancellationRequested();
                Apply(entry, temp, true);
            }
            else
            {
                Exception? failure = null;
                var found = false;
                await foreach (var entry in service.GetImageCandidatesAsync(token))
                {
                    found = true;
                    if (Current is not null && string.CompareOrdinal(entry.Date, state.Date) <= 0)
                    {
                        if (entry.Date == state.Date && state.CurrentEntry?.ImageUrl is null)
                        {
                            state.CurrentEntry = entry;
                            if (File.Exists(gallery.ImagePath(entry))) gallery.Add(entry, store.CurrentImage);
                        }
                        gallery.Trim(state.HistoryDays);
                        break;
                    }
                    try { await service.DownloadJpegAsync(entry, temp, token); }
                    catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or
                        ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
                    {
                        failure = ex;
                        continue;
                    }
                    token.ThrowIfCancellationRequested();
                    Apply(entry, temp, false);
                    failure = null;
                    break;
                }
                if (!found) throw new InvalidDataException(T("No image found.", "Kein Bild gefunden."));
                if (failure is not null) throw new InvalidDataException(failure.Message, failure);
            }
        }
        catch (Exception ex)
        {
            state.LastError = ex is OperationCanceledException ? T("Download timed out.", "Zeitüberschreitung beim Download.") : ex.Message;
            if (!exiting && (archive || manual)) Error(state.LastError);
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            checking = false;
            if (!exiting)
            {
                state.LastChecked = DateTimeOffset.Now;
                try { store.Save(state); } catch (Exception ex) { state.LastError = ex.Message; }
                Schedule(Paused ? state.PausedUntil!.Value - DateTimeOffset.Now : schedule.Next(state.LastError != null));
                UpdateStatus();
            }
        }
    }

    private void Apply(ApodEntry entry, string temp, bool pauseDaily)
    {
        store.ApplyImage(temp, path => DesktopWallpaper.Apply(path, state.MonitorIds, state.Position, state.MonitorImages));
        state.CurrentEntry = entry;
        state.Date = entry.Date;
        state.Title = entry.Title;
        state.PageUrl = entry.PageUrl;
        state.PausedUntil = pauseDaily ? DateTimeOffset.Now.AddDays(1) : null;
        state.LastError = null;
        RefreshPreview();
        if (state.Notifications) tray.ShowBalloonTip(4000, "APOD Wallpaper", $"{entry.Date} · {entry.Title}", ToolTipIcon.Info);
        if (state.HistoryDays > 0) gallery.Add(entry, store.CurrentImage);
        gallery.Trim(state.HistoryDays);
    }

    private void RefreshPreview()
    {
        preview.Image?.Dispose();
        preview.Image = null;
        preview.Available = false;
        if (Current is null) return;
        try
        {
            using var image = Image.FromFile(store.CurrentImage);
            var ratio = Math.Min(250d / image.Width, 100d / image.Height);
            preview.Image = new Bitmap(image, Math.Max(1, (int)(ratio * image.Width)), Math.Max(1, (int)(ratio * image.Height)));
            preview.Available = true;
        }
        catch (Exception ex) { state.LastError = ex.Message; }
    }

    private void UpdateStatus()
    {
        foreach (var translate in translations) translate();
        if (availableUpdate != null) installUpdateItem.Text += " " + availableUpdate.Tag;
        var pictureTitle = Current is null ? T("No image set", "Kein Bild gesetzt") : ApodNavigation.PictureTitle(state, store.CurrentImage);
        pictureItem.Text = ShortenMenuText(pictureTitle, 52).Replace("&", "&&");
        pictureItem.ToolTipText = pictureTitle;
        pictureItem.Enabled = ApodNavigation.CurrentPageUrl(state, store.CurrentImage) is not null;
        favorite.Enabled = Current != null;
        bool saved = false;
        try { saved = Current is { } entry && gallery.IsFavorite(entry); }
        catch (Exception ex) { state.LastError = ex.Message; }
        favorite.Text = saved ? T("Remove from favorites", "Aus Favoriten entfernen") : T("Add to favorites", "Zu Favoriten hinzufügen");
        pause.Text = Paused ? T("Resume now", "Jetzt fortsetzen") : T("Pause for 24 hours", "Für 24 Stunden pausieren");
        var checkedAt = state.LastChecked?.ToString("g") ?? T("never", "nie");
        var status = state.LastError != null ? T("Error", "Fehler") + " · " + state.LastError :
            Paused ? T("Paused until ", "Pausiert bis ") + state.PausedUntil?.ToString("g") :
            T("Checked ", "Geprüft ") + checkedAt;
        statusItem.Text = ShortenMenuText(status, 58).Replace("&", "&&");
        statusItem.ToolTipText = status;
        tray.Text = state.LastError is null ? "APOD Wallpaper" : T("APOD Wallpaper – check failed", "APOD Wallpaper – Fehler");
    }

    private void Error(string message) =>
        ApodMessageDialog.Show(null, message, T("Error", "Fehler"), MessageBoxIcon.Error);

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { Error(ex.Message); }
    }

    private void ShowDetails()
    {
        if (Current is not { } entry) return;
        var text = string.Join(Environment.NewLine + Environment.NewLine,
            new[] { entry.Title, entry.Copyright, entry.Explanation }.Where(x => !string.IsNullOrWhiteSpace(x)));
        ApodMessageDialog.Show(null, text, "APOD · " + entry.Date, MessageBoxIcon.Information);
    }

    private DateOnly? ChooseDate()
    {
        using var form = new Form { Text = T("Choose APOD date", "APOD-Datum wählen"), ClientSize = new Size(365, 115),
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterScreen,
            MaximizeBox = false, MinimizeBox = false };
        ApodTheme.ConfigureForm(form);
        var date = new DateTimePicker { MinDate = ApodService.FirstDate.ToDateTime(TimeOnly.MinValue),
            MaxDate = DateTime.Today, Location = new Point(15, 15), Width = 335 };
        var ok = new Button { Text = T("Apply", "Übernehmen"), DialogResult = DialogResult.OK, Bounds = new Rectangle(225, 62, 125, 34) };
        var cancel = new Button { Text = T("Cancel", "Abbrechen"), DialogResult = DialogResult.Cancel, Bounds = new Rectangle(90, 62, 125, 34) };
        form.Controls.AddRange([date, ok, cancel]);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog() == DialogResult.OK ? DateOnly.FromDateTime(date.Value) : null;
    }

    private void OpenGallery()
    {
        if (checking) return;
        gallery.Trim(state.HistoryDays);
        using var form = new GalleryForm(gallery, German);
        timer.Stop();
        DialogResult result;
        try { result = form.ShowDialog(); }
        finally { timer.Start(); }
        if (result != DialogResult.OK || form.SelectedEntry is not { } entry || form.SelectedImagePath is not { } path)
        {
            gallery.Trim(state.HistoryDays);
            UpdateStatus();
            return;
        }
        var temp = Path.Combine(store.DirectoryPath, "gallery.tmp");
        File.Copy(path, temp, true);
        try { Apply(entry, temp, true); }
        finally
        {
            File.Delete(temp);
            store.Save(state);
            UpdateStatus();
        }
        Schedule(TimeSpan.FromDays(1));
    }

    private async Task ExportAsync()
    {
        if (Current is not { } entry) return;
        try
        {
            var ext = Uri.TryCreate(entry.ImageUrl, UriKind.Absolute, out var uri)
                ? Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() : "";
            var original = ext is ".jpg" or ".jpeg" or ".png" or ".gif" or ".tiff" or ".bmp";
            using var save = new SaveFileDialog { FileName = "APOD-" + entry.Date,
                Filter = T("Wallpaper", "Hintergrundbild") + " (*.jpg)|*.jpg" +
                    (original ? $"|Original (*{ext})|*{ext}" : "") };
            if (save.ShowDialog() != DialogResult.OK) return;
            if (save.FilterIndex == 1) File.Copy(store.CurrentImage, save.FileName, true);
            else
            {
                var temp = save.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await new ApodService(http).DownloadOriginalAsync(entry, temp, lifetime.Token);
                    File.Move(temp, save.FileName, true);
                }
                finally { File.Delete(temp); }
            }
        }
        catch (Exception ex) { if (!exiting) Error(ex.Message); }
    }

    private static string ShortenMenuText(string value, int maxTextElements)
    {
        var text = new StringInfo(value);
        return text.LengthInTextElements <= maxTextElements
            ? value
            : text.SubstringByTextElements(0, maxTextElements - 1) + "…";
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
            form.CheckUpdatesRequested += async (_, _) => await CheckForUpdatesAsync(manual: true);
            if (form.ShowDialog() != DialogResult.OK) return;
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
                DesktopWallpaper.Apply(store.CurrentImage, state.MonitorIds, state.Position, state.MonitorImages);
            UpdateStatus();
        }
        catch (Exception ex)
        {
            state.LastError = ex.Message;
            UpdateStatus();
            Error(ex.Message);
        }
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (checkingUpdates || installingUpdate) return;
        checkingUpdates = true;
        checkUpdatesItem.Enabled = false;
        checkUpdatesItem.Text = T("Checking for updates…", "Suche nach Updates…");
        installUpdateItem.Enabled = false;
        var showWindow = false;
        try
        {
            var update = await new UpdateService(http).CheckAsync(version, CancellationToken.None);
            var newlyAvailable = update is not null && update.Tag != availableUpdate?.Tag;
            availableUpdate = update;
            installUpdateItem.Visible = update is not null;
            if (update is not null)
            {
                installUpdateItem.Text = T($"Install update {update.Tag}", $"Update installieren {update.Tag}");
                if (newlyAvailable) tray.ShowBalloonTip(5000, "APOD Wallpaper",
                    T($"Update {update.Tag} is available. Open the tray menu to install it.", $"Update {update.Tag} ist verfügbar. Öffne das Tray-Menü zur Installation."), ToolTipIcon.Info);
                if (manual) showWindow = true;
            }
            else if (manual)
                ApodMessageDialog.Show(null, T("APOD Wallpaper is up to date.", "APOD Wallpaper ist aktuell."), "APOD Wallpaper",
                    MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            if (manual) ApodMessageDialog.Show(null, T($"Could not check for updates: {ex.Message}", $"Update-Prüfung fehlgeschlagen: {ex.Message}"),
                T("Error", "Fehler"), MessageBoxIcon.Error);
        }
        finally
        {
            checkingUpdates = false;
            checkUpdatesItem.Enabled = true;
            checkUpdatesItem.Text = T("Check for updates", "Nach Updates suchen");
            installUpdateItem.Enabled = true;
        }
        if (showWindow) OpenUpdateWindow();
    }

    private void OpenUpdateWindow()
    {
        if (checkingUpdates || installingUpdate || availableUpdate is null) return;
        installingUpdate = true;
        checkUpdatesItem.Enabled = false;
        installUpdateItem.Enabled = false;
        var started = false;
        try
        {
            using var form = new UpdateForm(version, availableUpdate, new UpdateService(http), German);
            form.ShowDialog();
            started = form.InstallerStarted;
        }
        catch (Exception ex)
        {
            ApodMessageDialog.Show(null, T($"Could not open the update window: {ex.Message}", $"Update-Fenster konnte nicht geöffnet werden: {ex.Message}"),
                T("Error", "Fehler"), MessageBoxIcon.Error);
        }
        finally
        {
            installingUpdate = false;
            if (!started)
            {
                checkUpdatesItem.Enabled = true;
                installUpdateItem.Enabled = true;
            }
        }
        if (started) ExitThread();
    }

    protected override void ExitThreadCore()
    {
        exiting = true;
        lifetime.Cancel();
        preview.Image?.Dispose();
        timer.Stop();
        timer.Dispose();
        updateTimer.Stop();
        updateTimer.Dispose();
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        http.Dispose();
        base.ExitThreadCore();
    }
}
