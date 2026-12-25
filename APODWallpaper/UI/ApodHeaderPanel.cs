namespace APODWallpaper;

internal sealed class ApodHeaderPanel : Panel
{
   private static readonly (int Offset, int Y, int Radius)[] Stars =
   [
      (32, 25, 5),
      (68, 42, 3),
      (96, 19, 2),
      (120, 47, 2),
      (42, 57, 2)
   ];

   private static readonly Color HeaderBackground = Color.FromArgb(10, 27, 55);
   private static readonly Color StarColor = Color.FromArgb(103, 169, 226);

   private readonly Font titleFont;

   internal ApodHeaderPanel(string title)
   {
      DoubleBuffered = true;
      ResizeRedraw = true;
      Dock = DockStyle.Fill;
      Height = 82;
      MinimumSize = new Size(0, 82);
      Margin = Padding.Empty;

      var highContrast = SystemInformation.HighContrast;
      BackColor = highContrast ? SystemColors.Window : HeaderBackground;
      ForeColor = highContrast ? SystemColors.WindowText : Color.White;
      titleFont = new Font(Font.FontFamily, 16, FontStyle.Bold);

      Controls.Add(new Label
      {
         Text = "APOD Wallpaper",
         AutoSize = true,
         BackColor = Color.Transparent,
         Location = new Point(15, 11)
      });

      Controls.Add(new Label
      {
         Text = title,
         AutoSize = true,
         BackColor = Color.Transparent,
         Font = titleFont,
         Location = new Point(14, 31)
      });
   }

   protected override void OnPaint(PaintEventArgs e)
   {
      base.OnPaint(e);

      if (SystemInformation.HighContrast)
      {
         return;
      }

      var unit = DeviceDpi / 96f;
      using var brush = new SolidBrush(StarColor);
      using var pen = new Pen(brush, unit);

      for (var i = 0; i < Stars.Length; i++)
      {
         var (offset, y, radius) = Stars[i];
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

      if (disposing)
      {
         titleFont.Dispose();
      }
   }
}
