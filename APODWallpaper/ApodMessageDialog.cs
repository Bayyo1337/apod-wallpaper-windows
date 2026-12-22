namespace APODWallpaper;

internal sealed class ApodMessageDialog : Form
{
    private ApodMessageDialog(string message, string title, MessageBoxIcon icon)
    {
        ApodTheme.ConfigureForm(this);
        Text = "APOD Wallpaper";
        ClientSize = new Size(450, 214);
        MinimumSize = new Size(360, 190);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        var highContrast = SystemInformation.HighContrast;
        var header = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = highContrast ? SystemColors.Window : Color.FromArgb(10, 27, 55)
        };
        header.Controls.Add(new Label
        {
            Text = "✦  APOD WALLPAPER",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(17, 0, 0, 0),
            ForeColor = highContrast ? SystemColors.WindowText : Color.White,
            Font = new Font(Font, FontStyle.Bold)
        });

        var heading = title == "APOD Wallpaper"
            ? icon == MessageBoxIcon.Error ? "Error" : "Information"
            : title;
        var measuredHeight = TextRenderer.MeasureText(message, Font, new Size(340, 0),
            TextFormatFlags.WordBreak).Height;
        ClientSize = new Size(450, Math.Clamp(measuredHeight + 175, 205, 350));
        var badge = new Label
        {
            Text = icon == MessageBoxIcon.Error ? "!" : "i",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopCenter,
            Font = new Font(Font.FontFamily, 18, FontStyle.Bold),
            ForeColor = icon == MessageBoxIcon.Error && !highContrast
                ? Color.FromArgb(174, 54, 57) : ApodTheme.Accent
        };
        var headingLabel = new Label
        {
            Text = heading,
            Dock = DockStyle.Fill,
            Font = new Font(Font, FontStyle.Bold)
        };
        var messageText = new TextBox
        {
            Text = message,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = measuredHeight > 120 ? ScrollBars.Vertical : ScrollBars.None,
            Dock = DockStyle.Fill,
            TabStop = measuredHeight > 120,
            AccessibleName = "Message",
            BackColor = SystemColors.Control,
            ForeColor = SystemColors.ControlText
        };
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 15, 16, 0),
            ColumnCount = 2,
            RowCount = 2
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.Controls.Add(badge, 0, 0);
        content.SetRowSpan(badge, 2);
        content.Controls.Add(headingLabel, 1, 0);
        content.Controls.Add(messageText, 1, 1);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, MinimumSize = new Size(88, 30) };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(8, 4, 16, 8)
        };
        buttons.Controls.Add(ok);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(content, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);

        AcceptButton = ok;
        CancelButton = ok;
        Shown += (_, _) => ok.Focus();
    }

    internal static DialogResult Show(IWin32Window? owner, string message, string title, MessageBoxIcon icon)
    {
        using var dialog = new ApodMessageDialog(message, title, icon);
        return owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
    }
}
