using System.Drawing.Drawing2D;

namespace APODWallpaper;

internal sealed class ApodTrayMenuRenderer(string brandTag, Color navy, Color blue)
   : ToolStripProfessionalRenderer(new ApodTrayMenuColorTable())
{
   protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
   {
      e.Graphics.FillRectangle(SystemBrushes.Menu, e.AffectedBounds);

      if (e.ToolStrip.Items.Count == 0 ||
         e.ToolStrip.Items[0].Tag is not string tag ||
         !string.Equals(tag, brandTag, StringComparison.Ordinal))
      {
         return;
      }

      var brand = e.ToolStrip.Items[0];
      var headerBounds = new Rectangle(0, brand.Bounds.Top, e.ToolStrip.ClientSize.Width, brand.Height);

      if (headerBounds.Width <= 0 || headerBounds.Height <= 0)
      {
         return;
      }

      using var gradient = new LinearGradientBrush(headerBounds, navy, blue, LinearGradientMode.Horizontal);
      e.Graphics.FillRectangle(gradient, headerBounds);
   }

   protected override void OnRenderLabelBackground(ToolStripItemRenderEventArgs e)
   {
      if (e.Item.Tag is not string tag || !string.Equals(tag, brandTag, StringComparison.Ordinal))
      {
         base.OnRenderLabelBackground(e);
      }
   }
}
