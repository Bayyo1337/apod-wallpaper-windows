using System.Globalization;
using System.Runtime.InteropServices;

namespace APODWallpaper;

/// <summary>
/// Displays and edits wallpaper, monitor, language, notification, history, and startup settings.
/// </summary>
public sealed class SettingsForm : Form
{
   private static readonly WallpaperPosition[] Modes =
   [
      WallpaperPosition.Fill,
      WallpaperPosition.Fit,
      WallpaperPosition.Center,
      WallpaperPosition.Stretch,
      WallpaperPosition.Tile,
      WallpaperPosition.Span
   ];

   private static readonly string[] Languages = ["auto", "de", "en"];
   private static readonly int[] Retention = [0, 7, 14, 30];

   private readonly CheckedListBox monitors = new()
   {
      Dock = DockStyle.Fill,
      HorizontalScrollbar = true,
      IntegralHeight = false,
      MinimumSize = new Size(0, 80)
   };

   private readonly ComboBox position = CreateChoice();
   private readonly ComboBox language = CreateChoice();
   private readonly ComboBox history = CreateChoice();
   private readonly CheckBox startWithWindows = new() { AutoSize = true };
   private readonly CheckBox notifications = new() { AutoSize = true };
   private readonly List<MonitorInfo> monitorInfos;
   private readonly bool german;
   private readonly bool noSavedDisplayConnected;

   /// <summary>Gets the selected monitor IDs, or <see langword="null"/> when all monitors are managed.</summary>
   public List<string>? SelectedMonitorIds { get; private set; }

   /// <summary>Gets the selected system-wide wallpaper display position.</summary>
   public WallpaperPosition SelectedPosition { get; private set; }

   internal event EventHandler? CheckUpdatesRequested;

   /// <summary>Gets whether the app should start automatically when signing in to Windows.</summary>
   public bool StartWithWindows => startWithWindows.Checked;

   /// <summary>Gets whether connected monitors were available and wallpaper preferences can be saved.</summary>
   public bool CanEditWallpaper { get; private set; }

   /// <summary>Gets the selected UI language code (<c>auto</c>, <c>de</c>, or <c>en</c>).</summary>
   public string Language => language.SelectedIndex >= 0 && language.SelectedIndex < Languages.Length
      ? Languages[language.SelectedIndex]
      : "auto";

   /// <summary>Gets the selected gallery retention period in days, or <c>0</c> for favorites only.</summary>
   public int HistoryDays => history.SelectedIndex >= 0 && history.SelectedIndex < Retention.Length
      ? Retention[history.SelectedIndex]
      : 7;

   /// <summary>Gets whether wallpaper change notifications are enabled.</summary>
   public bool Notifications => notifications.Checked;

   /// <summary>Gets the configured per-monitor image path overrides.</summary>
   public Dictionary<string, string> MonitorImages { get; }

   /// <summary>Initializes a new <see cref="SettingsForm"/> using live monitor and startup state.</summary>
   public SettingsForm(AppState state, Version version)
      : this(state, version, GetAvailableMonitors(), AutoStart.IsEnabled())
   {
   }

   internal SettingsForm(
      AppState state,
      Version version,
      List<MonitorInfo> availableMonitors,
      bool autostartEnabled)
   {
      ArgumentNullException.ThrowIfNull(state);
      ArgumentNullException.ThrowIfNull(version);
      ArgumentNullException.ThrowIfNull(availableMonitors);

      german = AppLocalization.IsGerman(state.Language);
      ApodTheme.ConfigureForm(this);

      var title = T("Settings", "Einstellungen");
      Text = "APOD Wallpaper - " + title;
      ClientSize = new Size(570, 600);
      MinimumSize = new Size(470, 450);
      StartPosition = FormStartPosition.CenterScreen;
      MaximizeBox = false;
      MinimizeBox = false;

      monitorInfos = availableMonitors;
      CanEditWallpaper = monitorInfos.Count > 0;
      SelectedMonitorIds = state.MonitorIds;
      SelectedPosition = state.Position;
      MonitorImages = new Dictionary<string, string>(state.MonitorImages ?? [], StringComparer.OrdinalIgnoreCase);

      monitors.Enabled = CanEditWallpaper;
      position.Enabled = CanEditWallpaper;
      monitors.AccessibleName = T("Monitors", "Monitore");
      position.AccessibleName = T("Display mode", "Anzeigemodus");

      var savedSelection = state.MonitorIds is null
         ? null
         : new HashSet<string>(state.MonitorIds, StringComparer.OrdinalIgnoreCase);

      for (var i = 0; i < monitorInfos.Count; i++)
      {
         var isChecked = savedSelection is null || savedSelection.Contains(monitorInfos[i].Id);
         monitors.Items.Add(FormatMonitorLabel(i), isChecked);
      }

      noSavedDisplayConnected = monitors.CheckedIndices.Count == 0;

      if (CanEditWallpaper)
      {
         monitors.SelectedIndex = 0;
      }
      else
      {
         monitors.Items.Add(T("No monitors detected", "Keine Monitore erkannt"));
      }

      position.Items.AddRange(german
         ? ["Ausfüllen", "Anpassen", "Zentrieren", "Dehnen", "Kacheln", "Strecken über alle Monitore"]
         : ["Fill", "Fit", "Center", "Stretch", "Tile", "Span"]);

      position.SelectedIndex = Math.Max(0, Array.IndexOf(Modes, state.Position));

      startWithWindows.Text = T("Start with Windows", "Mit Windows starten");
      startWithWindows.Checked = autostartEnabled;

      notifications.Text = T("Notify me when the wallpaper changes", "Bei Bildwechsel benachrichtigen");
      notifications.Checked = state.Notifications;

      language.AccessibleName = T("Language", "Sprache");
      language.Items.AddRange([T("System language", "Systemsprache"), "Deutsch", "English"]);
      language.SelectedIndex = Math.Max(0, Array.IndexOf(Languages, state.Language));

      history.AccessibleName = T("Keep history", "Bildverlauf speichern");

      for (var i = 0; i < Retention.Length; i++)
      {
         var days = Retention[i];
         var label = days == 0
            ? T("Favorites only", "Nur Favoriten")
            : string.Concat(days.ToString(CultureInfo.InvariantCulture), T(" days", " Tage"));

         history.Items.Add(label);
      }

      var retentionIndex = Array.IndexOf(Retention, state.HistoryDays);
      history.SelectedIndex = retentionIndex >= 0 ? retentionIndex : 1;

      var saveButton = CreateActionButton(T("Save", "Speichern"));
      var cancelButton = CreateActionButton(T("Cancel", "Abbrechen"));
      cancelButton.DialogResult = DialogResult.Cancel;
      saveButton.Click += (_, _) => SaveSettings();

      var footer = new TableLayoutPanel
      {
         Dock = DockStyle.Fill,
         AutoSize = true,
         ColumnCount = 3,
         Padding = new Padding(12, 4, 12, 9)
      };

      footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
      footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
      footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

      var displayVersion = version.ToDisplayString();
      footer.Controls.Add(new Label { Text = $"Version {displayVersion}", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
      footer.Controls.Add(cancelButton, 1, 0);
      footer.Controls.Add(saveButton, 2, 0);

      var tabs = new TabControl
      {
         Dock = DockStyle.Fill,
         Margin = new Padding(12, 12, 12, 0)
      };

      var wallpaperTab = new TabPage(T("Wallpaper", "Hintergrund")) { AutoScroll = true };
      var generalTab = new TabPage(T("General", "Allgemein")) { AutoScroll = true };
      var updatesTab = new TabPage("Updates") { AutoScroll = true };

      var checkUpdatesButton = CreateActionButton(T("Check for updates", "Nach Updates suchen"));
      checkUpdatesButton.Click += (_, _) => CheckUpdatesRequested?.Invoke(this, EventArgs.Empty);

      updatesTab.Controls.Add(BuildStack(
         ApodTheme.SectionLabel("APOD Wallpaper · " + displayVersion),
         new Label
         {
            AutoSize = true,
            Text = T(
               "Checks automatically at startup and every six hours.",
               "Automatische Prüfung beim Start und alle sechs Stunden.")
         },
         checkUpdatesButton));

      wallpaperTab.Controls.Add(BuildWallpaperControls());

      generalTab.Controls.Add(BuildStack(
         ApodTheme.SectionLabel(T("Startup and notifications", "Start und Benachrichtigungen")),
         startWithWindows,
         notifications,
         ApodTheme.SectionLabel(language.AccessibleName),
         language,
         ApodTheme.SectionLabel(history.AccessibleName),
         history,
         new Label
         {
            AutoSize = true,
            Text = T(
               "Favorites are kept until you remove them.",
               "Favoriten bleiben gespeichert, bis du sie entfernst.")
         }));

      tabs.TabPages.AddRange([wallpaperTab, generalTab, updatesTab]);

      var layout = new TableLayoutPanel
      {
         Dock = DockStyle.Fill,
         ColumnCount = 1,
         RowCount = 3
      };

      layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
      layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
      layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
      layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
      layout.Controls.Add(ApodTheme.CreateHeader(title), 0, 0);
      layout.Controls.Add(tabs, 0, 1);
      layout.Controls.Add(footer, 0, 2);

      Controls.Add(layout);
      AcceptButton = saveButton;
      CancelButton = cancelButton;
   }

   private string T(string english, string germanText) => AppLocalization.Text(german, english, germanText);

   private static ComboBox CreateChoice() => new()
   {
      DropDownStyle = ComboBoxStyle.DropDownList,
      Dock = DockStyle.Top
   };

   private static Button CreateActionButton(string text) => new()
   {
      Text = text,
      AutoSize = true,
      MinimumSize = new Size(88, 30)
   };

   private static TableLayoutPanel BuildStack(params Control[] rows)
   {
      var panel = new TableLayoutPanel
      {
         Dock = DockStyle.Top,
         AutoSize = true,
         Padding = new Padding(10),
         ColumnCount = 1,
         RowCount = rows.Length
      };

      panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

      for (var i = 0; i < rows.Length; i++)
      {
         panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
         panel.Controls.Add(rows[i], 0, i);
      }

      return panel;
   }

   private TableLayoutPanel BuildWallpaperControls()
   {
      var map = new MonitorMapPanel(monitorInfos, CanEditWallpaper);
      map.SetSelectedIndex(monitors.SelectedIndex);
      monitors.SelectedIndexChanged += (_, _) => map.SetSelectedIndex(monitors.SelectedIndex);
      map.MonitorSelected += index => monitors.SelectedIndex = index;

      var chooseButton = CreateActionButton(T("Choose image…", "Bild wählen…"));
      var resetButton = CreateActionButton(T("Use daily APOD", "Tägliches APOD"));

      var actions = new FlowLayoutPanel
      {
         Dock = DockStyle.Top,
         AutoSize = true,
         Enabled = CanEditWallpaper
      };

      actions.Controls.AddRange([chooseButton, resetButton]);

      chooseButton.Click += (_, _) =>
      {
         using var picker = new OpenFileDialog
         {
            Filter = T("Images", "Bilder") + "|*.jpg;*.jpeg;*.png;*.bmp",
            Title = chooseButton.Text
         };

         if (picker.ShowDialog(this) == DialogResult.OK)
         {
            SetMonitorImage(picker.FileName);
         }
      };

      resetButton.Click += (_, _) => SetMonitorImage(null);

      return BuildStack(
         ApodTheme.SectionLabel(T(
            "Check the monitors to manage. Select one to change its image.",
            "Monitore anhaken und zum Ändern des Bildes eine Zeile auswählen.")),
         map,
         monitors,
         actions,
         ApodTheme.SectionLabel(position.AccessibleName!),
         position,
         new Label
         {
            AutoSize = true,
            Text = CanEditWallpaper
               ? T(
                  "The display mode applies to all monitors. Missing files fall back to APOD.",
                  "Der Modus gilt für alle Monitore. Bei fehlenden Dateien wird APOD verwendet.")
               : T(
                  "Windows could not detect monitors. Your wallpaper settings will be kept.",
                  "Windows erkennt keine Monitore. Die Einstellungen bleiben erhalten.")
         });
   }

   private string FormatMonitorLabel(int index)
   {
      var screen = monitorInfos[index];
      var file = MonitorImages.TryGetValue(screen.Id, out var path)
         ? Path.GetFileName(path)
         : T("Daily APOD", "Tägliches APOD");

      return $"{screen.Label}  ·  {file}";
   }

   private void SetMonitorImage(string? file)
   {
      var index = monitors.SelectedIndex;

      if (index < 0 || index >= monitorInfos.Count)
      {
         return;
      }

      var id = monitorInfos[index].Id;

      if (file is null)
      {
         MonitorImages.Remove(id);
      }
      else
      {
         MonitorImages[id] = file;
      }

      monitors.Items[index] = FormatMonitorLabel(index);
      monitors.SetItemChecked(index, true);
   }

   private void SaveSettings()
   {
      if (CanEditWallpaper)
      {
         var checkedIds = new List<string>(monitors.CheckedIndices.Count);
         var checkedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

         for (var i = 0; i < monitors.CheckedIndices.Count; i++)
         {
            var monitorId = monitorInfos[monitors.CheckedIndices[i]].Id;
            checkedIds.Add(monitorId);
            checkedSet.Add(monitorId);
         }

         var mode = position.SelectedIndex >= 0 && position.SelectedIndex < Modes.Length
            ? Modes[position.SelectedIndex]
            : WallpaperPosition.Fill;

         if (checkedIds.Count == 0 && noSavedDisplayConnected)
         {
            CanEditWallpaper = false;
            DialogResult = DialogResult.OK;
            return;
         }

         if (checkedIds.Count == 0 || (mode == WallpaperPosition.Span && HasAnyOverride(checkedIds)))
         {
            var message = checkedIds.Count == 0
               ? T("Choose at least one monitor.", "Mindestens einen Monitor auswählen.")
               : T(
                  "Choose another display mode to use individual images.",
                  "Für einzelne Bilder bitte einen anderen Anzeigemodus wählen.");

            ApodMessageDialog.Show(this, message, T("Monitor selection", "Monitorauswahl"), MessageBoxIcon.Information);
            monitors.Focus();
            return;
         }

         if (!IsSelectionUnchanged(checkedSet))
         {
            SelectedMonitorIds = checkedIds.Count == monitorInfos.Count ? null : checkedIds;
         }

         SelectedPosition = mode;
      }

      DialogResult = DialogResult.OK;
   }

   private bool HasAnyOverride(List<string> ids)
   {
      for (var i = 0; i < ids.Count; i++)
      {
         if (MonitorImages.ContainsKey(ids[i]))
         {
            return true;
         }
      }

      return false;
   }

   private bool IsSelectionUnchanged(HashSet<string> checkedSet)
   {
      if (SelectedMonitorIds is null)
      {
         return false;
      }

      var previousSet = new HashSet<string>(SelectedMonitorIds, StringComparer.OrdinalIgnoreCase);

      for (var i = 0; i < monitorInfos.Count; i++)
      {
         var monitorId = monitorInfos[i].Id;

         if (previousSet.Contains(monitorId) != checkedSet.Contains(monitorId))
         {
            return false;
         }
      }

      return true;
   }

   private static List<MonitorInfo> GetAvailableMonitors()
   {
      try
      {
         return DesktopWallpaper.GetMonitors();
      }
      catch (Exception ex) when (ex is ExternalException or UnauthorizedAccessException)
      {
         return [];
      }
   }
}
