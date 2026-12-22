using System.Diagnostics;
using System.Text.RegularExpressions;

namespace APODWallpaper;

internal sealed class UpdateForm : Form
{
    private readonly AvailableUpdate update;
    private readonly UpdateService service;
    private readonly Label status = new() { AutoSize = true, Dock = DockStyle.Fill };
    private readonly ProgressBar progressBar = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Button installButton = new() { AutoSize = true };
    private readonly Button cancelButton = new() { AutoSize = true };
    private CancellationTokenSource? downloadCancellation;
    private bool downloading;
    private readonly bool german;
    private string T(string en, string de) => german ? de : en;

    internal bool InstallerStarted { get; private set; }

    internal UpdateForm(Version currentVersion, AvailableUpdate update, UpdateService service, bool german = false)
    {
        this.german = german;
        installButton.Text = T("Install update", "Update installieren");
        cancelButton.Text = T("Later", "Später");
        this.update = update;
        this.service = service;
        ApodTheme.ConfigureForm(this);
        Text = "APOD Wallpaper – Update";
        Width = 580;
        Height = 550;
        MinimumSize = new Size(480, 440);
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;

        var current = currentVersion.Build >= 0 ? currentVersion.ToString(3) : currentVersion.ToString();
        var heading = new Label
        {
            Text = T($"Update available: {current}  →  {update.Version}", $"Update verfügbar: {current}  →  {update.Version}"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            ForeColor = ApodTheme.Accent
        };
        var notesHeading = ApodTheme.SectionLabel(T("What's changed", "Änderungen"));
        var notes = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Text = FormatReleaseNotes(update.ReleaseNotes),
            AccessibleName = T("Release notes", "Versionshinweise")
        };
        var releaseLink = new LinkLabel
        {
            Text = T("View full release notes on GitHub", "Alle Versionshinweise auf GitHub ansehen"),
            AutoSize = true,
            Dock = DockStyle.Fill
        };
        releaseLink.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(update.ReleaseUrl) { UseShellExecute = true }); }
            catch (Exception ex) { status.Text = T($"Could not open GitHub: {ex.Message}", $"GitHub konnte nicht geöffnet werden: {ex.Message}"); }
        };
        var explanation = new Label
        {
            Text = T("The installer will be downloaded and verified. Then the update setup opens and this app closes.", "Nach dem Download und der Prüfung öffnet sich das Installationsprogramm. Die App wird dann geschlossen."),
            AutoSize = true,
            Dock = DockStyle.Fill
        };
        status.Text = T("Ready to download the update.", "Bereit zum Herunterladen.");

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false
        };
        buttons.Controls.Add(installButton);
        buttons.Controls.Add(cancelButton);
        installButton.Click += async (_, _) => await InstallAsync();
        cancelButton.Click += (_, _) =>
        {
            if (downloading) CancelDownload();
            else Close();
        };
        FormClosing += (_, e) =>
        {
            if (!downloading) return;
            e.Cancel = true;
            CancelDownload();
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(15, 9, 15, 10), ColumnCount = 1, RowCount = 8 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(notesHeading, 0, 1);
        layout.Controls.Add(notes, 0, 2);
        layout.Controls.Add(releaseLink, 0, 3);
        layout.Controls.Add(explanation, 0, 4);
        layout.Controls.Add(progressBar, 0, 5);
        layout.Controls.Add(status, 0, 6);
        layout.Controls.Add(buttons, 0, 7);
        var frame = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        frame.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        frame.Controls.Add(ApodTheme.CreateHeader("Update"), 0, 0);
        frame.Controls.Add(layout, 0, 1);
        Controls.Add(frame);
        AcceptButton = installButton;
        CancelButton = cancelButton;
        Shown += (_, _) => installButton.Focus();
    }

    private async Task InstallAsync()
    {
        if (downloading) return;
        downloading = true;
        downloadCancellation = new CancellationTokenSource();
        installButton.Enabled = false;
        cancelButton.Text = T("Cancel download", "Download abbrechen");
        progressBar.Visible = true;
        progressBar.Style = ProgressBarStyle.Marquee;
        status.Text = T("Downloading installer…", "Installationsprogramm wird geladen…");
        string? installer = null;
        try
        {
            var progress = new Progress<UpdateDownloadProgress>(ShowProgress);
            installer = await service.DownloadAsync(update, downloadCancellation.Token, progress);
            status.Text = T("Installer verified. Opening update setup…", "Prüfung abgeschlossen. Installation startet…");
            using var process = Process.Start(new ProcessStartInfo(installer)
            {
                UseShellExecute = true,
                Arguments = "/APODUPDATE=1"
            });
            if (process is null) throw new InvalidOperationException(T("Windows could not start the installer.", "Windows konnte die Installation nicht starten."));
            InstallerStarted = true;
            downloading = false;
            DialogResult = DialogResult.OK;
        }
        catch (OperationCanceledException) when (downloadCancellation?.IsCancellationRequested == true)
        {
            status.Text = T("Download canceled. You can try again later.", "Download abgebrochen. Du kannst es später erneut versuchen.");
            progressBar.Value = 0;
            progressBar.Style = ProgressBarStyle.Blocks;
        }
        catch (Exception ex)
        {
            status.Text = T($"Could not install the update: {ex.Message}", $"Update fehlgeschlagen: {ex.Message}");
            progressBar.Style = ProgressBarStyle.Blocks;
            if (installer is not null) DeleteInstaller(installer);
        }
        finally
        {
            downloading = false;
            downloadCancellation.Dispose();
            downloadCancellation = null;
            if (!InstallerStarted)
            {
                installButton.Enabled = true;
                cancelButton.Enabled = true;
                cancelButton.Text = T("Later", "Später");
            }
        }
    }

    private void ShowProgress(UpdateDownloadProgress progress)
    {
        if (IsDisposed || !downloading || InstallerStarted) return;
        if (progress.Verifying)
        {
            progressBar.Style = ProgressBarStyle.Marquee;
            status.Text = T("Verifying installer…", "Installationsprogramm wird geprüft…");
            return;
        }
        if (progress.TotalBytes is > 0)
        {
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = (int)Math.Clamp(progress.BytesReceived * 100 / progress.TotalBytes.Value, 0, 100);
            status.Text = T($"Downloading installer… {progressBar.Value}%", $"Download… {progressBar.Value}%");
        }
        else
        {
            progressBar.Style = ProgressBarStyle.Marquee;
            status.Text = T($"Downloading installer… {progress.BytesReceived / 1024 / 1024} MB received", $"Download… {progress.BytesReceived / 1024 / 1024} MB empfangen");
        }
    }

    private void CancelDownload()
    {
        cancelButton.Enabled = false;
        status.Text = T("Canceling download…", "Download wird abgebrochen…");
        downloadCancellation?.Cancel();
    }

    private static void DeleteInstaller(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
            var directory = Path.GetDirectoryName(path);
            if (directory is not null && Directory.Exists(directory)) Directory.Delete(directory);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string FormatReleaseNotes(string notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return T("No release notes were provided for this version.", "Für diese Version liegen keine Hinweise vor.");
        var lines = notes.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = Regex.Replace(lines[i], @"^\s*#{1,6}\s+", string.Empty);
            line = Regex.Replace(line, @"^\s*[-*]\s+", "• ");
            line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]+\)", "$1");
            lines[i] = line.Replace("**", string.Empty).Replace("`", string.Empty);
        }
        return string.Join(Environment.NewLine, lines);
    }
}
