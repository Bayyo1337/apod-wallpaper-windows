using System.Runtime.InteropServices;

namespace APODWallpaper;

internal sealed class GalleryForm : Form
{
   private const int ThumbnailSize = 128;
   private const int PreviewMaxDimension = 1600;

   private readonly GalleryStore store;
   private readonly bool german;
   private readonly ListBox list = new()
   {
      DrawMode = DrawMode.OwnerDrawFixed,
      IntegralHeight = false,
      Dock = DockStyle.Fill,
      DisplayMember = nameof(GalleryItem.Entry)
   };

   private readonly CheckBox filter = new() { AutoSize = true };
   private readonly PictureBox preview = new()
   {
      SizeMode = PictureBoxSizeMode.Zoom,
      Dock = DockStyle.Fill,
      BackColor = Color.FromArgb(10, 19, 34)
   };

   private readonly TextBox details = new()
   {
      Dock = DockStyle.Fill,
      ReadOnly = true,
      Multiline = true,
      ScrollBars = ScrollBars.Vertical,
      BackColor = SystemColors.Control,
      BorderStyle = BorderStyle.None
   };

   private readonly Dictionary<string, Bitmap> thumbnails = new(StringComparer.Ordinal);
   private readonly SemaphoreSlim decoder = new(1, 1);
   private readonly CancellationTokenSource formLifetime = new();
   private readonly Button applyButton;
   private readonly Button favoriteButton;
   private readonly Button saveButton;
   private readonly Button deleteButton;

   private int decoderUsers = 1;
   private int disposed;
   private int listVersion;
   private int previewVersion;

   private GalleryItem? Current => list.SelectedItem as GalleryItem;

   internal ApodEntry? SelectedEntry => Current?.Entry;

   internal string? SelectedImagePath => SelectedEntry is { } entry ? store.ImagePath(entry) : null;

   internal GalleryForm(GalleryStore store, bool german)
   {
      ArgumentNullException.ThrowIfNull(store);

      this.store = store;
      this.german = german;

      ApodTheme.ConfigureForm(this);
      Text = T("History and favorites", "Verlauf und Favoriten");
      StartPosition = FormStartPosition.CenterScreen;
      ClientSize = new Size(870, 610);
      MinimumSize = new Size(700, 500);

      filter.Text = T("Favorites only", "Nur Favoriten");
      list.AccessibleName = Text;
      list.Format += (_, e) =>
      {
         if (e.ListItem is GalleryItem item)
         {
            e.Value = item.Entry.Title;
         }
      };
      list.FormattingEnabled = true;
      list.DrawItem += DrawRow;
      details.AccessibleName = T("Image details", "Bildinformationen");

      applyButton = CreateActionButton(T("Set wallpaper", "Als Hintergrund"), () => DialogResult = DialogResult.OK);
      favoriteButton = CreateActionButton(string.Empty, ToggleSelectedFavorite);
      saveButton = CreateActionButton(T("Save as…", "Speichern unter…"), ExportSelected);
      deleteButton = CreateActionButton(T("Delete…", "Löschen…"), DeleteSelected);

      var closeButton = CreateActionButton(T("Close", "Schließen"), () => DialogResult = DialogResult.Cancel);
      CancelButton = closeButton;
      AcceptButton = applyButton;

      var actions = new FlowLayoutPanel
      {
         AutoSize = true,
         Dock = DockStyle.Fill,
         FlowDirection = FlowDirection.RightToLeft,
         Padding = new Padding(8, 4, 8, 8)
      };

      actions.Controls.AddRange([closeButton, applyButton, favoriteButton, saveButton, deleteButton]);

      var layout = new TableLayoutPanel
      {
         Dock = DockStyle.Fill,
         ColumnCount = 2,
         RowCount = 5
      };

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

      list.SelectedIndexChanged += (_, _) => RunUiAsync(ShowSelectionAsync);
      list.DoubleClick += (_, _) => applyButton.PerformClick();
      filter.CheckedChanged += (_, _) => RunUiAsync(ReloadAsync);
      Shown += (_, _) =>
      {
         list.ItemHeight = list.Font.Height * 4;
         RunUiAsync(ReloadAsync);
      };
   }

   private string T(string english, string germanText) => AppLocalization.Text(german, english, germanText);

   private Button CreateActionButton(string text, Action action)
   {
      var button = new Button
      {
         AutoSize = true,
         MinimumSize = new Size(90, 30),
         Text = text
      };

      button.Click += (_, _) =>
      {
         try
         {
            action();
         }
         catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
         {
            ApodMessageDialog.Show(this, ex.Message, Text, MessageBoxIcon.Error);
         }
      };

      return button;
   }

   private void ToggleSelectedFavorite()
   {
      if (Current is not { } item)
      {
         return;
      }

      store.ToggleFavorite(item.Entry, store.ImagePath(item.Entry));
      RunUiAsync(ReloadAsync);
   }

   private void DeleteSelected()
   {
      if (Current is not { } item)
      {
         return;
      }

      var confirmation = MessageBox.Show(
         this,
         T("Remove this picture from history and favorites?", "Dieses Bild aus Verlauf und Favoriten entfernen?"),
         Text,
         MessageBoxButtons.YesNo,
         MessageBoxIcon.Question,
         MessageBoxDefaultButton.Button2);

      if (confirmation != DialogResult.Yes)
      {
         return;
      }

      store.Delete(item.Entry);

      if (thumbnails.Remove(item.Entry.Date, out var bitmap))
      {
         bitmap.Dispose();
      }

      RunUiAsync(ReloadAsync);
   }

   private void ExportSelected()
   {
      if (Current is not { } item)
      {
         return;
      }

      using var dialog = new SaveFileDialog
      {
         Filter = "JPEG (*.jpg)|*.jpg",
         FileName = $"APOD-{item.Entry.Date}.jpg"
      };

      if (dialog.ShowDialog(this) == DialogResult.OK)
      {
         File.Copy(store.ImagePath(item.Entry), dialog.FileName, overwrite: true);
      }
   }

   private void DrawRow(object? sender, DrawItemEventArgs e)
   {
      if (e.Index < 0 || e.Index >= list.Items.Count)
      {
         return;
      }

      var item = (GalleryItem)list.Items[e.Index];
      var row = Rectangle.Inflate(e.Bounds, -5, -4);

      e.DrawBackground();

      if (thumbnails.TryGetValue(item.Entry.Date, out var thumb))
      {
         e.Graphics.DrawImage(thumb, row.X, row.Y, row.Height, row.Height);
      }

      var line = new Rectangle(row.X + row.Height + 6, row.Y, row.Width - row.Height - 6, row.Height / 2);
      const TextFormatFlags flags =
         TextFormatFlags.VerticalCenter |
         TextFormatFlags.EndEllipsis |
         TextFormatFlags.NoPrefix |
         TextFormatFlags.SingleLine;

      var dateLabel = item.Favorite ? string.Concat("★ ", item.Entry.Date) : item.Entry.Date;
      TextRenderer.DrawText(e.Graphics, dateLabel, e.Font, line, e.ForeColor, flags);

      line.Y += line.Height;
      TextRenderer.DrawText(e.Graphics, item.Entry.Title, e.Font, line, e.ForeColor, flags);

      e.DrawFocusRectangle();
   }

   private async Task<Bitmap?> DecodeAsync(ApodEntry entry, int version, bool thumbnail)
   {
      if (Volatile.Read(ref disposed) != 0 || !TryAddDecoderRef())
      {
         return null;
      }

      var token = formLifetime.Token;
      var entered = false;

      try
      {
         await decoder.WaitAsync(token);
         entered = true;

         if (IsDisposed || token.IsCancellationRequested || version != (thumbnail ? listVersion : previewVersion))
         {
            return null;
         }

         var imagePath = store.ImagePath(entry);
         var targetSize = thumbnail ? ThumbnailSize : PreviewMaxDimension;

         return await Task.Run(() => LoadPreview(imagePath, targetSize, thumbnail), token);
      }
      catch (OperationCanceledException)
      {
         return null;
      }
      finally
      {
         if (entered)
         {
            decoder.Release();
         }

         ReleaseDecoderRef();
      }
   }

   private static Bitmap? LoadPreview(string path, int size, bool square)
   {
      try
      {
         using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
         using var source = Image.FromStream(stream);

         var maxSide = Math.Max(source.Width, source.Height);

         if (maxSide <= 0)
         {
            return null;
         }

         var scale = Math.Min(1d, (double)size / maxSide);
         var width = Math.Max(1, (int)(source.Width * scale));
         var height = Math.Max(1, (int)(source.Height * scale));

         if (!square)
         {
            return new Bitmap(source, width, height);
         }

         var thumb = new Bitmap(size, size);

         try
         {
            using var graphics = Graphics.FromImage(thumb);
            var side = Math.Min(source.Width, source.Height);

            graphics.DrawImage(
               source,
               new Rectangle(0, 0, size, size),
               (source.Width - side) / 2,
               (source.Height - side) / 2,
               side,
               side,
               GraphicsUnit.Pixel);

            return thumb;
         }
         catch
         {
            thumb.Dispose();
            throw;
         }
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
         or OutOfMemoryException or ExternalException)
      {
         return null;
      }
   }

   private async Task ReloadAsync()
   {
      var version = ++listVersion;
      var selectedDate = SelectedEntry?.Date;

      list.Items.Clear();
      await ShowSelectionAsync();

      List<GalleryItem> rows;

      try
      {
         var allItems = store.Items();
         rows = new List<GalleryItem>(allItems.Count);

         for (var i = 0; i < allItems.Count; i++)
         {
            if (!filter.Checked || allItems[i].Favorite)
            {
               rows.Add(allItems[i]);
            }
         }
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
      {
         details.Text = ex.Message;
         return;
      }

      if (IsDisposed || version != listVersion || rows.Count == 0)
      {
         return;
      }

      var selectedIndex = 0;

      for (var i = 0; i < rows.Count; i++)
      {
         list.Items.Add(rows[i]);

         if (selectedDate is not null && string.Equals(rows[i].Entry.Date, selectedDate, StringComparison.Ordinal))
         {
            selectedIndex = i;
         }
      }

      list.SelectedIndex = selectedIndex;

      for (var i = 0; i < rows.Count; i++)
      {
         var item = rows[i];

         if (thumbnails.ContainsKey(item.Entry.Date))
         {
            continue;
         }

         var bitmap = await DecodeAsync(item.Entry, version, thumbnail: true);

         if (IsDisposed || version != listVersion)
         {
            bitmap?.Dispose();
            return;
         }

         if (bitmap is null)
         {
            continue;
         }

         thumbnails[item.Entry.Date] = bitmap;
         list.Invalidate();
      }
   }

   private async Task ShowSelectionAsync()
   {
      var version = ++previewVersion;
      var item = Current;

      preview.Image?.Dispose();
      preview.Image = null;
      applyButton.Enabled = false;
      saveButton.Enabled = false;
      deleteButton.Enabled = item is not null;
      favoriteButton.Enabled = item is not null;
      favoriteButton.Text = item?.Favorite == true
         ? T("Unfavorite", "Favorit entfernen")
         : T("★ Favorite", "★ Favorit");

      if (item is null)
      {
         details.Text = filter.Checked
            ? T("No favorites yet.", "Noch keine Favoriten.")
            : T("Your wallpaper history will appear here.", "Hier erscheint der Verlauf deiner Hintergrundbilder.");

         return;
      }

      var entry = item.Entry;
      details.Text = BuildDetailsText(entry);

      var image = await DecodeAsync(entry, version, thumbnail: false);

      if (IsDisposed || version != previewVersion)
      {
         image?.Dispose();
         return;
      }

      preview.Image = image;
      applyButton.Enabled = image is not null;
      saveButton.Enabled = image is not null;

      if (image is null)
      {
         details.Text = T("Cannot load this image.", "Bild konnte nicht geladen werden.");
      }
   }

   private static string BuildDetailsText(ApodEntry entry)
   {
      var parts = new List<string>(3)
      {
         $"{entry.Date}   ·   {entry.Title}"
      };

      if (!string.IsNullOrWhiteSpace(entry.Copyright))
      {
         parts.Add(entry.Copyright);
      }

      if (!string.IsNullOrWhiteSpace(entry.Explanation))
      {
         parts.Add(entry.Explanation);
      }

      return string.Join(Environment.NewLine, parts);
   }

   private async void RunUiAsync(Func<Task> action)
   {
      try
      {
         await action();
      }
      catch (Exception ex) when (!IsDisposed)
      {
         details.Text = ex.Message;
      }
   }

   private bool TryAddDecoderRef()
   {
      while (true)
      {
         var current = Volatile.Read(ref decoderUsers);

         if (current <= 0)
         {
            return false;
         }

         if (Interlocked.CompareExchange(ref decoderUsers, current + 1, current) == current)
         {
            return true;
         }
      }
   }

   private void ReleaseDecoderRef()
   {
      if (Interlocked.Decrement(ref decoderUsers) == 0)
      {
         decoder.Dispose();
      }
   }

   protected override void Dispose(bool disposing)
   {
      if (disposing && Interlocked.Exchange(ref disposed, 1) == 0)
      {
         formLifetime.Cancel();
         formLifetime.Dispose();
         ReleaseDecoderRef();

         preview.Image?.Dispose();
         preview.Image = null;

         foreach (var image in thumbnails.Values)
         {
            image.Dispose();
         }

         thumbnails.Clear();
      }

      base.Dispose(disposing);
   }
}
