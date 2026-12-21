using System.Diagnostics;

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

    public TrayContext()
    {
        state = store.Load();
        version = typeof(Program).Assembly.GetName().Version ?? new Version(0, 1, 2);
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"APODWallpaperForWindows/{version.ToString(3)}");
        pictureItem = new ToolStripMenuItem();
        pictureItem.Click += (_, _) => OpenApod();
        statusItem = new ToolStripMenuItem { Enabled = false };
        var menu = new ContextMenuStrip();
        menu.Items.Add(pictureItem);
        menu.Items.Add(statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Check now", null, async (_, _) => await CheckAsync());
        menu.Items.Add("Open APOD", null, (_, _) => OpenApod());
        menu.Items.Add("Settings", null, (_, _) => OpenSettings());
        checkUpdatesItem = new ToolStripMenuItem("Check for updates", null,
            async (_, _) => await CheckForUpdatesAsync(manual: true));
        installUpdateItem = new ToolStripMenuItem("Install update", null,
            async (_, _) => await InstallUpdateAsync()) { Visible = false };
        menu.Items.Add(checkUpdatesItem);
        menu.Items.Add(installUpdateItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        tray = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
            Text = "APOD Wallpaper",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => OpenSettings();
        UpdateStatus();
        timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += async (_, _) =>
        {
            timer.Interval = 60 * 60 * 1000;
            await CheckAsync();
        };
        timer.Start();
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

    private async Task CheckAsync()
    {
        if (checking) return;
        checking = true;
        statusItem.Text = "Checking NASA APOD…";
        string? downloadError = null;
        try
        {
            var service = new ApodService(http);
            var found = false;
            await foreach (var entry in service.GetImageCandidatesAsync(CancellationToken.None))
            {
                found = true;
                if (DateOnly.TryParse(state.Date, out var currentDate) &&
                    DateOnly.TryParse(entry.Date, out var candidateDate) &&
                    candidateDate <= currentDate && File.Exists(store.CurrentImage))
                    break;

                var temp = Path.Combine(store.DirectoryPath, "download.tmp");
                var promoted = false;
                try
                {
                    await service.DownloadJpegAsync(entry, temp, CancellationToken.None);
                    store.Promote(temp);
                    promoted = true;
                    DesktopWallpaper.Apply(store.CurrentImage, state.MonitorIds, state.Position);
                    state.Date = entry.Date;
                    state.Title = entry.Title;
                    state.PageUrl = entry.PageUrl;
                    downloadError = null;
                    break;
                }
                catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
                {
                    downloadError = ex.Message;
                }
                catch
                {
                    if (promoted) store.RestoreReserve();
                    throw;
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            if (!found) throw new InvalidDataException("No APOD image was found in the archive.");
            if (downloadError is not null) throw new InvalidDataException("No usable APOD image: " + downloadError);
            state.LastError = null;
        }
        catch (Exception ex)
        {
            state.LastError = ex.Message;
        }
        finally
        {
            state.LastChecked = DateTimeOffset.Now;
            try { store.Save(state); } catch (Exception ex) { state.LastError = ex.Message; }
            UpdateStatus();
            checking = false;
        }
    }

    private void UpdateStatus()
    {
        pictureItem.Text = ApodNavigation.PictureTitle(state, store.CurrentImage);
        pictureItem.Enabled = ApodNavigation.CurrentPageUrl(state, store.CurrentImage) is not null;
        var checkedAt = state.LastChecked?.ToString("g") ?? "never";
        statusItem.Text = state.LastError is null
            ? $"Checked {checkedAt}"
            : $"Error {checkedAt}: {state.LastError}";
        tray.Text = state.LastError is null ? "APOD Wallpaper" : "APOD Wallpaper – check failed";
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
            using var form = new SettingsForm(state);
            if (form.ShowDialog() != DialogResult.OK) return;
            AutoStart.SetEnabled(form.StartWithWindows);
            state.MonitorIds = form.SelectedMonitorIds;
            state.Position = form.SelectedPosition;
            store.Save(state);
            if (File.Exists(store.CurrentImage)) DesktopWallpaper.Apply(store.CurrentImage, state.MonitorIds, state.Position);
            UpdateStatus();
        }
        catch (Exception ex)
        {
            state.LastError = ex.Message;
            UpdateStatus();
            MessageBox.Show(ex.Message, "APOD Wallpaper", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (checkingUpdates || installingUpdate) return;
        checkingUpdates = true;
        checkUpdatesItem.Enabled = false;
        checkUpdatesItem.Text = "Checking for updates…";
        var installNow = false;
        try
        {
            var update = await new UpdateService(http).CheckAsync(version, CancellationToken.None);
            var newlyAvailable = update is not null && update.Tag != availableUpdate?.Tag;
            availableUpdate = update;
            installUpdateItem.Visible = update is not null;
            if (update is not null)
            {
                installUpdateItem.Text = $"Install update {update.Tag}";
                if (newlyAvailable) tray.ShowBalloonTip(5000, "APOD Wallpaper",
                    $"Update {update.Tag} is available. Open the tray menu to install it.", ToolTipIcon.Info);
                if (manual) installNow = MessageBox.Show(
                    $"Update {update.Tag} is available. Install it now?",
                    "APOD Wallpaper", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }
            else if (manual)
                MessageBox.Show("APOD Wallpaper is up to date.", "APOD Wallpaper",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            if (manual) MessageBox.Show($"Could not check for updates: {ex.Message}", "APOD Wallpaper",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            checkingUpdates = false;
            checkUpdatesItem.Enabled = true;
            checkUpdatesItem.Text = "Check for updates";
        }
        if (installNow) await InstallUpdateAsync();
    }

    private async Task InstallUpdateAsync()
    {
        if (installingUpdate || availableUpdate is null) return;
        installingUpdate = true;
        checkUpdatesItem.Enabled = false;
        installUpdateItem.Enabled = false;
        installUpdateItem.Text = $"Downloading {availableUpdate.Tag}…";
        string? installer = null;
        try
        {
            installer = await new UpdateService(http).DownloadAsync(availableUpdate, CancellationToken.None);
            if (Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true }) is null)
                throw new InvalidOperationException("Windows could not start the installer.");
            ExitThread();
        }
        catch (Exception ex)
        {
            if (installer is not null && File.Exists(installer)) File.Delete(installer);
            MessageBox.Show($"Could not install the update: {ex.Message}", "APOD Wallpaper",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            installingUpdate = false;
            checkUpdatesItem.Enabled = true;
            installUpdateItem.Enabled = true;
            if (availableUpdate is not null) installUpdateItem.Text = $"Install update {availableUpdate.Tag}";
        }
    }

    protected override void ExitThreadCore()
    {
        timer.Stop();
        timer.Dispose();
        updateTimer.Stop();
        updateTimer.Dispose();
        tray.Visible = false;
        tray.Dispose();
        http.Dispose();
        base.ExitThreadCore();
    }
}
