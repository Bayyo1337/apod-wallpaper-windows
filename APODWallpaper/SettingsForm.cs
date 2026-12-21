namespace APODWallpaper;

public sealed class SettingsForm : Form
{
    private readonly CheckedListBox monitors = new() { Dock = DockStyle.Fill, CheckOnClick = true };
    private readonly ComboBox position = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly CheckBox startWithWindows = new() { Dock = DockStyle.Top, Height = 32,
        Text = "Start with Windows", Padding = new Padding(8, 0, 0, 0) };
    private readonly List<MonitorInfo> monitorInfos;
    public List<string>? SelectedMonitorIds { get; private set; }
    public WallpaperPosition SelectedPosition { get; private set; }
    public bool StartWithWindows => startWithWindows.Checked;

    public SettingsForm(AppState state)
    {
        Text = "APOD Wallpaper – Settings";
        Width = 380;
        Height = 332;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        monitorInfos = DesktopWallpaper.GetMonitors();
        foreach (var monitor in monitorInfos)
            monitors.Items.Add(monitor.Label, state.MonitorIds is null ||
                state.MonitorIds.Contains(monitor.Id, StringComparer.OrdinalIgnoreCase));

        position.Items.AddRange(["Fill", "Fit", "Center", "Stretch", "Tile", "Span"]);
        position.SelectedItem = state.Position.ToString();
        if (position.SelectedIndex < 0) position.SelectedIndex = 0;
        startWithWindows.Checked = AutoStart.IsEnabled();

        var save = new Button { Text = "Save", DialogResult = DialogResult.None, Width = 85 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 85 };
        save.Click += (_, _) => Save();
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft,
            Height = 45, Padding = new Padding(6) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        var caption = new Label { Dock = DockStyle.Top, Height = 45,
            Text = "Choose the monitors for APOD. The display mode applies to all monitors.",
            Padding = new Padding(8) };
        Controls.Add(monitors);
        Controls.Add(startWithWindows);
        Controls.Add(position);
        Controls.Add(caption);
        Controls.Add(buttons);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private void Save()
    {
        if (monitors.CheckedIndices.Count == 0)
        {
            MessageBox.Show(this, "Choose at least one monitor.", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var ids = monitors.CheckedIndices.Cast<int>().Select(i => monitorInfos[i].Id).ToList();
        SelectedMonitorIds = ids.Count == monitorInfos.Count ? null : ids;
        SelectedPosition = Enum.Parse<WallpaperPosition>((string)position.SelectedItem!);
        DialogResult = DialogResult.OK;
        Close();
    }
}
