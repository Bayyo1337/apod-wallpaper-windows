namespace APODWallpaper;

internal static class ApodTheme
{
    internal static Color Accent => SystemInformation.HighContrast
        ? SystemColors.ControlText : Color.FromArgb(25, 82, 137);

    internal static void ConfigureForm(Form form)
    {
        form.AutoScaleDimensions = new SizeF(7, 15);
        form.AutoScaleMode = AutoScaleMode.Font;
        form.BackColor = SystemColors.Control;
        form.ForeColor = SystemColors.ControlText;
    }

    internal static Label SectionLabel(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Accent,
        Margin = new Padding(3, 10, 3, 5)
    };

    internal static Control CreateHeader(string title) => new Header(title);

    private sealed class Header : Panel
    {
        private readonly Font titleFont;

        internal Header(string title)
        {
            Dock = DockStyle.Fill;
            Height = 82;
            MinimumSize = new Size(0, 82);
            Margin = Padding.Empty;
            var highContrast = SystemInformation.HighContrast;
            BackColor = highContrast ? SystemColors.Window : Color.FromArgb(10, 27, 55);
            ForeColor = highContrast ? SystemColors.WindowText : Color.White;
            titleFont = new Font(Font.FontFamily, 16, FontStyle.Bold);
            Controls.Add(new Label {
                Text = "APOD Wallpaper", AutoSize = true, BackColor = Color.Transparent,
                Location = new Point(15, 11)
            });
            Controls.Add(new Label {
                Text = title, AutoSize = true, BackColor = Color.Transparent,
                Font = titleFont, Location = new Point(14, 31)
            });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (SystemInformation.HighContrast) return;
            var unit = DeviceDpi / 96f;
            using var brush = new SolidBrush(Color.FromArgb(103, 169, 226));
            using var pen = new Pen(brush, unit);
            foreach (var (offset, y, radius) in new (int, int, int)[] {
                (32, 25, 5), (68, 42, 3), (96, 19, 2), (120, 47, 2), (42, 57, 2)
            })
            {
                var x = Width - offset * unit;
                var vertical = y * unit;
                var r = radius * unit;
                e.Graphics.DrawLine(pen, x - r, vertical, x + r, vertical);
                e.Graphics.DrawLine(pen, x, vertical - r, x, vertical + r);
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) titleFont.Dispose();
        }
    }
}
