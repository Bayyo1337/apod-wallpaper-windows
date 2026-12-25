using System.Globalization;

namespace APODWallpaper;

internal sealed class MonitorMapPanel : Panel
{
   private readonly IReadOnlyList<MonitorInfo> monitors;
   private int selectedIndex = -1;

   internal event Action<int>? MonitorSelected;

   internal MonitorMapPanel(IReadOnlyList<MonitorInfo> monitors, bool visible)
   {
      this.monitors = monitors;

      DoubleBuffered = true;
      ResizeRedraw = true;
      Dock = DockStyle.Fill;
      MinimumSize = new Size(0, 100);
      Height = 100;
      Visible = visible;
      BackColor = SystemColors.Window;
   }

   internal void SetSelectedIndex(int index)
   {
      if (selectedIndex == index)
      {
         return;
      }

      selectedIndex = index;
      Invalidate();
   }

   protected override void OnPaint(PaintEventArgs e)
   {
      base.OnPaint(e);

      if (!TryComputeTransform(ClientSize, out var bounds, out var scale))
      {
         return;
      }

      for (var i = 0; i < monitors.Count; i++)
      {
         var rect = ProjectMonitorRect(monitors[i].Bounds, ClientSize, bounds, scale);
         var selected = i == selectedIndex;

         e.Graphics.FillRectangle(selected ? SystemBrushes.Highlight : SystemBrushes.Control, rect);
         e.Graphics.DrawRectangle(SystemPens.ControlDark, rect);

         TextRenderer.DrawText(
            e.Graphics,
            (i + 1).ToString(CultureInfo.InvariantCulture),
            Font,
            rect,
            selected ? SystemColors.HighlightText : SystemColors.ControlText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
      }
   }

   protected override void OnMouseClick(MouseEventArgs e)
   {
      base.OnMouseClick(e);

      if (!TryComputeTransform(ClientSize, out var bounds, out var scale))
      {
         return;
      }

      for (var i = 0; i < monitors.Count; i++)
      {
         var rect = ProjectMonitorRect(monitors[i].Bounds, ClientSize, bounds, scale);

         if (rect.Contains(e.Location))
         {
            MonitorSelected?.Invoke(i);
            return;
         }
      }
   }

   private bool TryComputeTransform(Size size, out Rectangle unionBounds, out double scale)
   {
      unionBounds = default;
      scale = 0d;

      if (monitors.Count == 0 || size.Width <= 16 || size.Height <= 16)
      {
         return false;
      }

      unionBounds = monitors[0].Bounds;

      for (var i = 1; i < monitors.Count; i++)
      {
         unionBounds = Rectangle.Union(unionBounds, monitors[i].Bounds);
      }

      if (unionBounds.Width <= 0 || unionBounds.Height <= 0)
      {
         return false;
      }

      scale = Math.Min((size.Width - 16d) / unionBounds.Width, (size.Height - 16d) / unionBounds.Height);

      return scale > 0d;
   }

   private static Rectangle ProjectMonitorRect(Rectangle monitorBounds, Size canvasSize, Rectangle unionBounds, double scale)
   {
      var x = (int)((canvasSize.Width - unionBounds.Width * scale) / 2d + (monitorBounds.X - unionBounds.X) * scale) + 2;
      var y = (int)((canvasSize.Height - unionBounds.Height * scale) / 2d + (monitorBounds.Y - unionBounds.Y) * scale) + 2;
      var width = Math.Max(1, (int)(monitorBounds.Width * scale) - 4);
      var height = Math.Max(1, (int)(monitorBounds.Height * scale) - 4);

      return new Rectangle(x, y, width, height);
   }
}
