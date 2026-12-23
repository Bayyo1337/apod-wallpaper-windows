namespace APODWallpaper;

internal static class ApodNavigation
{
   internal static string PictureTitle(AppState state, string imagePath)
   {
      ArgumentNullException.ThrowIfNull(state);

      if (!File.Exists(imagePath) || string.IsNullOrWhiteSpace(state.Date))
      {
         return "No image set";
      }

      return string.IsNullOrWhiteSpace(state.Title)
         ? $"APOD {state.Date}"
         : $"APOD {state.Date}: {state.Title}";
   }

   internal static string? CurrentPageUrl(AppState state, string imagePath)
   {
      ArgumentNullException.ThrowIfNull(state);

      if (!File.Exists(imagePath) ||
         string.IsNullOrWhiteSpace(state.Date) ||
         !UrlValidation.TryCreateHttpsUri(state.PageUrl, out var uri))
      {
         return null;
      }

      return uri.ToString();
   }
}
