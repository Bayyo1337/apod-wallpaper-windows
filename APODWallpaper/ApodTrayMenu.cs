using System.Drawing.Drawing2D;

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

        var brand = new ToolStripLabel("✦  APOD WALLPAPER")
        {
            Tag = BrandTag,
            AutoSize = false,
            Size = new Size(255, 34),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(9, 0, 0, 0),
            Font = new Font(menu.Font, FontStyle.Bold)
        };
        menu.Items.Insert(0, brand);

        var renderer = new Renderer();
        void SetAppearance()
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

        menu.Opening += (_, _) => SetAppearance();
        menu.Opened += (_, _) => brand.Width = menu.DisplayRectangle.Width;
        SetAppearance();
    }

    private sealed class Renderer : ToolStripProfessionalRenderer
    {
        internal Renderer() : base(new Colors()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(SystemColors.Menu);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
            if (e.ToolStrip.Items.Count == 0 ||
                e.ToolStrip.Items[0].Tag is not string tag || tag != BrandTag)
                return;

            var brand = e.ToolStrip.Items[0];
            var headerBounds = new Rectangle(0, brand.Bounds.Top,
                e.ToolStrip.ClientSize.Width, brand.Height);
            if (headerBounds.Width <= 0 || headerBounds.Height <= 0) return;
            using var gradient = new LinearGradientBrush(headerBounds, Navy, Blue,
                LinearGradientMode.Horizontal);
            e.Graphics.FillRectangle(gradient, headerBounds);
        }

        protected override void OnRenderLabelBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Tag is not string tag || tag != BrandTag)
            {
                base.OnRenderLabelBackground(e);
                return;
            }

            // The background is painted across the whole drop-down in OnRenderToolStripBackground.
        }
    }

    private sealed class Colors : ProfessionalColorTable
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
}
