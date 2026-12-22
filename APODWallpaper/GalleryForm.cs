namespace APODWallpaper;

internal sealed class GalleryForm : Form
{
    private readonly GalleryStore store;
    private readonly bool german;
    private readonly ListBox list = new()
    {
        DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, Dock = DockStyle.Fill,
        DisplayMember = nameof(GalleryItem.Entry)
    };
    private readonly CheckBox filter = new() { AutoSize = true };
    private readonly PictureBox preview = new()
    {
        SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill, BackColor = Color.FromArgb(10, 19, 34)
    };
    private readonly TextBox details = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
        BackColor = SystemColors.Control, BorderStyle = BorderStyle.None
    };
    private readonly Dictionary<string, Bitmap> thumbnails = new();
    private readonly SemaphoreSlim decoder = new(1, 1);
    private readonly Button apply, favorite, save, delete;
    private int listVersion, previewVersion;
    private GalleryItem? Current => list.SelectedItem as GalleryItem;
    public ApodEntry? SelectedEntry => Current?.Entry;
    public string? SelectedImagePath => SelectedEntry is { } entry ? store.ImagePath(entry) : null;

    private string T(string en, string de) => german ? de : en;

    public GalleryForm(GalleryStore store, bool german)
    {
        this.store = store;
        this.german = german;
        ApodTheme.ConfigureForm(this);
        Text = T("History and favorites", "Verlauf und Favoriten");
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(870, 610);
        MinimumSize = new Size(700, 500);
        filter.Text = T("Favorites only", "Nur Favoriten");
        list.AccessibleName = Text;
        list.Format += (_, e) => { if (e.ListItem is GalleryItem item) e.Value = item.Entry.Title; };
        list.FormattingEnabled = true;
        list.DrawItem += DrawRow;
        details.AccessibleName = T("Image details", "Bildinformationen");
        Button ActionButton(string text, Action action)
        {
            var button = new Button { AutoSize = true, MinimumSize = new Size(90, 30), Text = text };
            button.Click += (_, _) =>
            {
                try { action(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    ApodMessageDialog.Show(this, ex.Message, Text, MessageBoxIcon.Error);
                }
            };
            return button;
        }

        apply = ActionButton(T("Set wallpaper", "Als Hintergrund"), () => DialogResult = DialogResult.OK);
        favorite = ActionButton("", () =>
        {
            if (Current is not { } item) return;
            store.ToggleFavorite(item.Entry, store.ImagePath(item.Entry));
            Reload();
        });
        save = ActionButton(T("Save as…", "Speichern unter…"), Export);
        delete = ActionButton(T("Delete…", "Löschen…"), () =>
        {
            if (Current is not { } item) return;
            if (MessageBox.Show(this, T("Remove this picture from history and favorites?",
                    "Dieses Bild aus Verlauf und Favoriten entfernen?"), Text, MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            store.Delete(item.Entry);
            if (thumbnails.Remove(item.Entry.Date, out var bitmap)) bitmap.Dispose();
            Reload();
        });
        var close = ActionButton(T("Close", "Schließen"), () => DialogResult = DialogResult.Cancel);
        CancelButton = close;
        AcceptButton = apply;

        var actions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8, 4, 8, 8)
        };
        actions.Controls.AddRange([close, apply, favorite, save, delete]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var header = ApodTheme.CreateHeader(Text);
        layout.Controls.Add(header, 0, 0);
        layout.SetColumnSpan(header, 2);
        filter.Margin = new Padding(14, 12, 0, 8);
        layout.Controls.Add(filter, 0, 1);
        list.Margin = new Padding(14, 0, 5, 6);
        layout.Controls.Add(list, 0, 2);
        layout.SetRowSpan(list, 2);
        preview.Margin = new Padding(6, 12, 14, 6);
        layout.Controls.Add(preview, 1, 1);
        layout.SetRowSpan(preview, 2);
        details.Margin = new Padding(6, 4, 14, 6);
        layout.Controls.Add(details, 1, 3);
        layout.Controls.Add(actions, 0, 4);
        layout.SetColumnSpan(actions, 2);
        Controls.Add(layout);

        list.SelectedIndexChanged += (_, _) => ShowSelection();
        list.DoubleClick += (_, _) => apply.PerformClick();
        filter.CheckedChanged += (_, _) => Reload();
        Shown += (_, _) => { list.ItemHeight = list.Font.Height * 4; Reload(); };
    }

    private void Export()
    {
        if (Current is not { } item) return;
        using var dialog = new SaveFileDialog { Filter = "JPEG (*.jpg)|*.jpg", FileName = $"APOD-{item.Entry.Date}.jpg" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            File.Copy(store.ImagePath(item.Entry), dialog.FileName, overwrite: true);
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var item = (GalleryItem)list.Items[e.Index];
        var row = Rectangle.Inflate(e.Bounds, -5, -4);
        e.DrawBackground();
        if (thumbnails.TryGetValue(item.Entry.Date, out var thumb))
            e.Graphics.DrawImage(thumb, row.X, row.Y, row.Height, row.Height);
        var line = new Rectangle(row.X + row.Height + 6, row.Y, row.Width - row.Height - 6, row.Height / 2);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(e.Graphics, (item.Favorite ? "★ " : "") + item.Entry.Date, e.Font, line, e.ForeColor, flags);
        line.Y += line.Height;
        TextRenderer.DrawText(e.Graphics, item.Entry.Title, e.Font, line, e.ForeColor, flags);
        e.DrawFocusRectangle();
    }

    // Queue only one full-resolution decode at a time, skipping stale selections.
    private async Task<Bitmap?> DecodeAsync(ApodEntry entry, int version, bool thumbnail)
    {
        await decoder.WaitAsync();
        try
        {
            if (IsDisposed || version != (thumbnail ? listVersion : previewVersion)) return null;
            return await Task.Run(() => LoadPreview(store.ImagePath(entry), thumbnail ? 128 : 1600, thumbnail));
        }
        finally { decoder.Release(); }
    }

    // Render detached bitmaps off the UI thread so browsing never holds a file lock.
    private static Bitmap? LoadPreview(string path, int size, bool square)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var source = Image.FromStream(stream);
            var scale = Math.Min(1d, (double)size / Math.Max(source.Width, source.Height));
            var width = Math.Max(1, (int)(source.Width * scale));
            var height = Math.Max(1, (int)(source.Height * scale));
            if (!square) return new Bitmap(source, width, height);
            var thumb = new Bitmap(size, size);
            using var graphics = Graphics.FromImage(thumb);
            var side = Math.Min(source.Width, source.Height);
            graphics.DrawImage(source, new Rectangle(0, 0, size, size),
                (source.Width - side) / 2, (source.Height - side) / 2, side, side, GraphicsUnit.Pixel);
            return thumb;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or OutOfMemoryException or System.Runtime.InteropServices.ExternalException) { return null; }
    }

    private async void Reload()
    {
        var version = ++listVersion;
        var date = SelectedEntry?.Date;
        list.Items.Clear();
        ShowSelection();
        GalleryItem[] rows;
        try { rows = store.Items().Where(item => !filter.Checked || item.Favorite).ToArray(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            details.Text = ex.Message;
            return;
        }
        if (rows.Length == 0) return;
        list.Items.AddRange(rows);
        list.SelectedIndex = Math.Max(0, Array.FindIndex(rows, item => item.Entry.Date == date));
        foreach (var item in rows)
        {
            if (thumbnails.ContainsKey(item.Entry.Date)) continue;
            var bitmap = await DecodeAsync(item.Entry, version, thumbnail: true);
            if (IsDisposed || version != listVersion) { bitmap?.Dispose(); return; }
            if (bitmap == null) continue;
            thumbnails[item.Entry.Date] = bitmap;
            list.Invalidate();
        }
    }

    private async void ShowSelection()
    {
        var version = ++previewVersion;
        var item = Current;
        preview.Image?.Dispose();
        preview.Image = null;
        apply.Enabled = save.Enabled = false;
        delete.Enabled = favorite.Enabled = item != null;
        favorite.Text = item?.Favorite == true ? T("Unfavorite", "Favorit entfernen") : T("★ Favorite", "★ Favorit");
        if (item == null)
        {
            details.Text = filter.Checked ? T("No favorites yet.", "Noch keine Favoriten.")
                : T("Your wallpaper history will appear here.", "Hier erscheint der Verlauf deiner Hintergrundbilder.");
            return;
        }
        var entry = item.Entry;
        details.Text = string.Join(Environment.NewLine, new[] { $"{entry.Date}   ·   {entry.Title}",
            entry.Copyright, entry.Explanation }.Where(value => !string.IsNullOrWhiteSpace(value)));
        var image = await DecodeAsync(entry, version, thumbnail: false);
        if (IsDisposed || version != previewVersion) { image?.Dispose(); return; }
        preview.Image = image;
        apply.Enabled = save.Enabled = image != null;
        if (image == null) details.Text = T("Cannot load this image.", "Bild konnte nicht geladen werden.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            preview.Image?.Dispose();
            foreach (var image in thumbnails.Values) image.Dispose();
            thumbnails.Clear();
        }
        base.Dispose(disposing);
    }
}
