namespace APODWallpaper;

internal static class ApodTheme
{
   internal static Color Accent => SystemInformation.HighContrast
      ? SystemColors.ControlText
      : Color.FromArgb(25, 82, 137);

   internal static void ConfigureForm(Form form)
   {
      form.AutoScaleDimensions = new SizeF(7, 15);
      form.AutoScaleMode = AutoScaleMode.Font;
      form.BackColor = SystemColors.Control;
      form.ForeColor = SystemColors.ControlText;
   }

   internal static Label SectionLabel(string text) => new()
   {
      Text = text,
      AutoSize = true,
      ForeColor = Accent,
      Margin = new Padding(3, 10, 3, 5)
   };

   internal static Control CreateHeader(string title) => new ApodHeaderPanel(title);
}
