namespace APODWallpaper;

internal sealed class DatePickerDialog : Form
{
   private readonly DateTimePicker picker;

   internal DateOnly SelectedDate => DateOnly.FromDateTime(picker.Value);

   internal DatePickerDialog(bool german, DateOnly maxDate)
   {
      ApodTheme.ConfigureForm(this);

      Text = AppLocalization.Text(german, "Choose APOD date", "APOD-Datum wählen");
      ClientSize = new Size(365, 115);
      FormBorderStyle = FormBorderStyle.FixedDialog;
      StartPosition = FormStartPosition.CenterScreen;
      MaximizeBox = false;
      MinimizeBox = false;

      var minDateTime = ApodService.FirstDate.ToDateTime(TimeOnly.MinValue);
      var maxDateTime = maxDate.ToDateTime(TimeOnly.MinValue);

      if (maxDateTime < minDateTime)
      {
         maxDateTime = minDateTime;
      }

      picker = new DateTimePicker
      {
         MinDate = minDateTime,
         MaxDate = maxDateTime,
         Value = maxDateTime,
         Location = new Point(15, 15),
         Width = 335,
         AccessibleName = Text
      };

      var applyButton = new Button
      {
         Text = AppLocalization.Text(german, "Apply", "Übernehmen"),
         DialogResult = DialogResult.OK,
         Bounds = new Rectangle(225, 62, 125, 34)
      };

      var cancelButton = new Button
      {
         Text = AppLocalization.Text(german, "Cancel", "Abbrechen"),
         DialogResult = DialogResult.Cancel,
         Bounds = new Rectangle(90, 62, 125, 34)
      };

      Controls.AddRange([picker, applyButton, cancelButton]);
      AcceptButton = applyButton;
      CancelButton = cancelButton;
   }
}
