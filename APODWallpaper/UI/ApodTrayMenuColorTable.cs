namespace APODWallpaper;

internal sealed class ApodTrayMenuColorTable : ProfessionalColorTable
{
   public override Color ToolStripDropDownBackground => SystemColors.Menu;

   public override Color ImageMarginGradientBegin => SystemColors.Menu;

   public override Color ImageMarginGradientMiddle => SystemColors.Menu;

   public override Color ImageMarginGradientEnd => SystemColors.Menu;

   public override Color MenuItemSelected => Color.FromArgb(222, 237, 249);

   public override Color MenuItemBorder => Color.FromArgb(124, 169, 208);

   public override Color SeparatorDark => Color.FromArgb(194, 210, 224);

   public override Color SeparatorLight => SystemColors.Menu;
}
