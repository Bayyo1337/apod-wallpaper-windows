using System.Globalization;
using System.Runtime.InteropServices;

namespace APODWallpaper;

public sealed class SettingsForm : Form
{
    private static readonly WallpaperPosition[] Modes = [WallpaperPosition.Fill, WallpaperPosition.Fit,
        WallpaperPosition.Center, WallpaperPosition.Stretch, WallpaperPosition.Tile, WallpaperPosition.Span];
    private static readonly string[] Languages = ["auto", "de", "en"];
    private static readonly int[] Retention = [0, 7, 14, 30];
    private readonly CheckedListBox monitors = new()
    {
        Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false, MinimumSize = new Size(0, 80)
    };
    private readonly ComboBox position = Choice();
    private readonly ComboBox language = Choice();
    private readonly ComboBox history = Choice();
    private readonly CheckBox startWithWindows = new() { AutoSize = true };
    private readonly CheckBox notifications = new() { AutoSize = true };
    private readonly List<MonitorInfo> monitorInfos;
    private readonly bool german;
    private readonly bool noSavedDisplayConnected;
    public List<string>? SelectedMonitorIds { get; private set; }
    public WallpaperPosition SelectedPosition { get; private set; }
    internal event EventHandler? CheckUpdatesRequested;
    public bool StartWithWindows => startWithWindows.Checked;
    public bool CanEditWallpaper { get; private set; }
    public string Language => Languages[language.SelectedIndex];
    public int HistoryDays => Retention[history.SelectedIndex];
    public bool Notifications => notifications.Checked;
    public Dictionary<string, string> MonitorImages { get; }

    private string T(string en, string de) => german ? de : en;
    private static ComboBox Choice() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private static Button ActionButton(string text) => new() { Text = text, AutoSize = true, MinimumSize = new Size(88, 30) };

    public SettingsForm(AppState state, Version version)
        : this(state, version, GetAvailableMonitors(), AutoStart.IsEnabled()) { }

    internal SettingsForm(AppState state, Version version, List<MonitorInfo> availableMonitors,
        bool autostartEnabled)
    {
        german = state.Language == "de" || (state.Language == "auto" &&
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de");
        ApodTheme.ConfigureForm(this);
        var title = T("Settings", "Einstellungen");
        Text = "APOD Wallpaper – " + title;
        ClientSize = new Size(570, 600);
        MinimumSize = new Size(470, 450);
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;

        monitorInfos = availableMonitors;
        CanEditWallpaper = monitorInfos.Count > 0;
        SelectedMonitorIds = state.MonitorIds;
        SelectedPosition = state.Position;
        MonitorImages = new(state.MonitorImages ?? [], StringComparer.OrdinalIgnoreCase);
        monitors.Enabled = position.Enabled = CanEditWallpaper;
        monitors.AccessibleName = T("Monitors", "Monitore");
        position.AccessibleName = T("Display mode", "Anzeigemodus");
        for (var i = 0; i < monitorInfos.Count; i++)
            monitors.Items.Add(MonitorLabel(i), state.MonitorIds is null ||
                state.MonitorIds.Contains(monitorInfos[i].Id, StringComparer.OrdinalIgnoreCase));
        noSavedDisplayConnected = monitors.CheckedIndices.Count == 0;
        if (CanEditWallpaper) monitors.SelectedIndex = 0;
        else monitors.Items.Add(T("No monitors detected", "Keine Monitore erkannt"));

        position.Items.AddRange(german ? ["Ausfüllen", "Anpassen", "Zentrieren", "Dehnen", "Kacheln", "Strecken über alle Monitore"]
            : ["Fill", "Fit", "Center", "Stretch", "Tile", "Span"]);
        position.SelectedIndex = Math.Max(0, Array.IndexOf(Modes, state.Position));
        startWithWindows.Text = T("Start with Windows", "Mit Windows starten");
        startWithWindows.Checked = autostartEnabled;
        notifications.Text = T("Notify me when the wallpaper changes", "Bei Bildwechsel benachrichtigen");
        notifications.Checked = state.Notifications;
        language.AccessibleName = T("Language", "Sprache");
        language.Items.AddRange([T("System language", "Systemsprache"), "Deutsch", "English"]);
        language.SelectedIndex = Math.Max(0, Array.IndexOf(Languages, state.Language));
        history.AccessibleName = T("Keep history", "Bildverlauf speichern");
        foreach (var days in Retention)
            history.Items.Add(days == 0 ? T("Favorites only", "Nur Favoriten") : days + T(" days", " Tage"));
        var index = Array.IndexOf(Retention, state.HistoryDays);
        history.SelectedIndex = index >= 0 ? index : 1;

        var save = ActionButton(T("Save", "Speichern"));
        var cancel = ActionButton(T("Cancel", "Abbrechen"));
        cancel.DialogResult = DialogResult.Cancel;
        save.Click += (_, _) => SaveSettings();

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Padding = new Padding(12, 4, 12, 9) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var displayVersion = version.Build >= 0 ? version.ToString(3) : version.ToString();
        footer.Controls.Add(new Label { Text = $"Version {displayVersion}", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        footer.Controls.Add(cancel, 1, 0);
        footer.Controls.Add(save, 2, 0);

        var tabs = new TabControl { Dock = DockStyle.Fill, Margin = new Padding(12, 12, 12, 0) };
        var wallpaper = new TabPage(T("Wallpaper", "Hintergrund")) { AutoScroll = true };
        var general = new TabPage(T("General", "Allgemein")) { AutoScroll = true };
        var updates = new TabPage("Updates") { AutoScroll = true };
        var check = ActionButton(T("Check for updates", "Nach Updates suchen"));
        check.Click += (_, _) => CheckUpdatesRequested?.Invoke(this, EventArgs.Empty);
        updates.Controls.Add(Stack(ApodTheme.SectionLabel("APOD Wallpaper · " + displayVersion),
            new Label { AutoSize = true, Text = T("Checks automatically at startup and every six hours.",
                "Automatische Prüfung beim Start und alle sechs Stunden.") },
            check));
        tabs.TabPages.AddRange([wallpaper, general, updates]);
        wallpaper.Controls.Add(WallpaperControls());
        general.Controls.Add(Stack(
            ApodTheme.SectionLabel(T("Startup and notifications", "Start und Benachrichtigungen")),
            startWithWindows, notifications,
            ApodTheme.SectionLabel(language.AccessibleName), language,
            ApodTheme.SectionLabel(history.AccessibleName), history,
            new Label { AutoSize = true, Text = T("Favorites are kept until you remove them.",
                "Favoriten bleiben gespeichert, bis du sie entfernst.") }));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(ApodTheme.CreateHeader(title), 0, 0);
        layout.Controls.Add(tabs, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private static TableLayoutPanel Stack(params Control[] rows)
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10),
            ColumnCount = 1, RowCount = rows.Length };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < rows.Length; i++)
        {
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.Controls.Add(rows[i], 0, i);
        }
        return panel;
    }

    private Control WallpaperControls()
    {
        var map = new Panel { Dock = DockStyle.Fill, MinimumSize = new Size(0, 100),
            Height = 100, Visible = CanEditWallpaper, BackColor = SystemColors.Window };
        map.Resize += (_, _) => map.Invalidate();
        monitors.SelectedIndexChanged += (_, _) => map.Invalidate();
        map.Paint += (_, e) =>
        {
            foreach (var (i, rect) in MonitorLayout(map.ClientSize))
            {
                var selected = i == monitors.SelectedIndex;
                e.Graphics.FillRectangle(selected ? SystemBrushes.Highlight : SystemBrushes.Control, rect);
                e.Graphics.DrawRectangle(SystemPens.ControlDark, rect);
                TextRenderer.DrawText(e.Graphics, (i + 1).ToString(), Font, rect,
                    selected ? SystemColors.HighlightText : SystemColors.ControlText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        };
        map.MouseClick += (_, e) =>
        {
            foreach (var (i, rect) in MonitorLayout(map.ClientSize))
                if (rect.Contains(e.Location)) monitors.SelectedIndex = i;
        };

        var choose = ActionButton(T("Choose image…", "Bild wählen…"));
        var reset = ActionButton(T("Use daily APOD", "Tägliches APOD"));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Enabled = CanEditWallpaper };
        actions.Controls.AddRange([choose, reset]);
        choose.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = T("Images", "Bilder") + "|*.jpg;*.jpeg;*.png;*.bmp", Title = choose.Text };
            if (picker.ShowDialog(this) == DialogResult.OK) SetImage(picker.FileName);
        };
        reset.Click += (_, _) => SetImage(null);

        return Stack(ApodTheme.SectionLabel(T("Check the monitors to manage. Select one to change its image.",
                "Monitore anhaken und zum Ändern des Bildes eine Zeile auswählen.")),
            map, monitors, actions,
            ApodTheme.SectionLabel(position.AccessibleName!), position,
            new Label { AutoSize = true, Text = CanEditWallpaper ?
                T("The display mode applies to all monitors. Missing files fall back to APOD.",
                  "Der Modus gilt für alle Monitore. Bei fehlenden Dateien wird APOD verwendet.") :
                T("Windows could not detect monitors. Your wallpaper settings will be kept.",
                  "Windows erkennt keine Monitore. Die Einstellungen bleiben erhalten.") });
    }

    private IEnumerable<(int Index, Rectangle Rect)> MonitorLayout(Size size)
    {
        if (!CanEditWallpaper || size.Width <= 16 || size.Height <= 16) yield break;
        var bounds = monitorInfos.Select(m => m.Bounds).Aggregate(Rectangle.Union);
        if (bounds.Width <= 0 || bounds.Height <= 0) yield break;
        var scale = Math.Min((size.Width - 16d) / bounds.Width, (size.Height - 16d) / bounds.Height);
        for (var i = 0; i < monitorInfos.Count; i++)
        {
            var r = monitorInfos[i].Bounds;
            yield return (i, new Rectangle(
                (int)((size.Width - bounds.Width * scale) / 2 + (r.X - bounds.X) * scale) + 2,
                (int)((size.Height - bounds.Height * scale) / 2 + (r.Y - bounds.Y) * scale) + 2,
                Math.Max(1, (int)(r.Width * scale) - 4), Math.Max(1, (int)(r.Height * scale) - 4)));
        }
    }

    private string MonitorLabel(int index)
    {
        var screen = monitorInfos[index];
        var file = MonitorImages.TryGetValue(screen.Id, out var path) ? Path.GetFileName(path) : T("Daily APOD", "Tägliches APOD");
        return $"{screen.Label}  ·  {file}";
    }

    private void SetImage(string? file)
    {
        var index = monitors.SelectedIndex;
        if (index < 0) return;
        var id = monitorInfos[index].Id;
        if (file is null) MonitorImages.Remove(id);
        else MonitorImages[id] = file;
        monitors.Items[index] = MonitorLabel(index);
        monitors.SetItemChecked(index, true);
    }

    private void SaveSettings()
    {
        if (CanEditWallpaper)
        {
            var ids = monitors.CheckedIndices.Cast<int>().Select(i => monitorInfos[i].Id).ToList();
            var mode = Modes[position.SelectedIndex];
            if (ids.Count == 0 && noSavedDisplayConnected)
            {
                CanEditWallpaper = false;
                DialogResult = DialogResult.OK;
                return;
            }
            if (ids.Count == 0 || (mode == WallpaperPosition.Span && ids.Any(MonitorImages.ContainsKey)))
            {
                var message = ids.Count == 0 ? T("Choose at least one monitor.", "Mindestens einen Monitor auswählen.")
                    : T("Choose another display mode to use individual images.", "Für einzelne Bilder bitte einen anderen Anzeigemodus wählen.");
                ApodMessageDialog.Show(this, message, T("Monitor selection", "Monitorauswahl"), MessageBoxIcon.Information);
                monitors.Focus();
                return;
            }
            var unchanged = SelectedMonitorIds != null && monitorInfos.All(m =>
                SelectedMonitorIds.Contains(m.Id, StringComparer.OrdinalIgnoreCase) == ids.Contains(m.Id));
            if (!unchanged) SelectedMonitorIds = ids.Count == monitorInfos.Count ? null : ids;
            SelectedPosition = mode;
        }
        DialogResult = DialogResult.OK;
    }

    private static List<MonitorInfo> GetAvailableMonitors()
    {
        try { return DesktopWallpaper.GetMonitors(); }
        catch (Exception ex) when (ex is ExternalException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
