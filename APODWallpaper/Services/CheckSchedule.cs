namespace APODWallpaper;

internal sealed class CheckSchedule
{
   private int failures;

   internal TimeSpan Next(bool failed)
   {
      failures = failed ? Math.Min(failures + 1, 4) : 0;

      var minutes = failures switch
      {
         1 => 5,
         2 => 15,
         3 => 30,
         _ => 60
      };

      return TimeSpan.FromMinutes(minutes);
   }
}
