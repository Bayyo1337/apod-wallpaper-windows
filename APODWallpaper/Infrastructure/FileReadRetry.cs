namespace APODWallpaper;

internal static class FileReadRetry
{
   private static readonly TimeSpan[] Delays =
   [
      TimeSpan.FromMilliseconds(20),
      TimeSpan.FromMilliseconds(40),
      TimeSpan.FromMilliseconds(80)
   ];

   internal static bool IsTransient(Exception ex) =>
      ex is UnauthorizedAccessException ||
      (ex is IOException && ex is not (FileNotFoundException or DirectoryNotFoundException or PathTooLongException or DriveNotFoundException));

   internal static T Execute<T>(Func<T> read, Action<TimeSpan> wait)
   {
      for (var attempt = 0; ; attempt++)
      {
         try
         {
            return read();
         }
         catch (Exception ex) when (IsTransient(ex) && attempt < Delays.Length)
         {
            wait(Delays[attempt]);
         }
      }
   }
}
