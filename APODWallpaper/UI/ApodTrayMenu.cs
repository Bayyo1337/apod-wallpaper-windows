namespace APODWallpaper;

internal static class ApodTrayMenu
{
   private const string BrandTag = "apod-brand";

   private static readonly Color Navy = Color.FromArgb(10, 27, 55);
   private static readonly Color Blue = Color.FromArgb(25, 82, 137);

   internal static void Configure(ContextMenuStrip menu, ToolStripMenuItem installUpdateItem)
   {
      menu.ShowImageMargin = false;
      menu.ShowCheckMargin = false;
      menu.ShowItemToolTips = true;

      var brandFont = new Font(menu.Font, FontStyle.Bold);
      var brand = new ToolStripLabel("✦  APOD WALLPAPER")
      {
         Tag = BrandTag,
         AutoSize = false,
         Size = new Size(255, 34),
         TextAlign = ContentAlignment.MiddleLeft,
         Padding = new Padding(9, 0, 0, 0),
         Font = brandFont
      };

      menu.Items.Insert(0, brand);

      var renderer = new ApodTrayMenuRenderer(BrandTag, Navy, Blue);

      void ApplyAppearance()
      {
         if (SystemInformation.HighContrast)
         {
            menu.RenderMode = ToolStripRenderMode.System;
            brand.BackColor = SystemColors.Menu;
            brand.ForeColor = SystemColors.MenuText;
            installUpdateItem.ForeColor = SystemColors.MenuText;
         }
         else
         {
            menu.Renderer = renderer;
            brand.ForeColor = Color.White;
            installUpdateItem.ForeColor = Blue;
         }
      }

      menu.Opening += (_, _) => ApplyAppearance();
      menu.Opened += (_, _) => brand.Width = menu.DisplayRectangle.Width;
      menu.Disposed += (_, _) => brandFont.Dispose();

      ApplyAppearance();
   }
}
