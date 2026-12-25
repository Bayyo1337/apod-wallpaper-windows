using System.Globalization;

namespace APODWallpaper;

internal static class AppLocalization
{
   private static readonly CultureInfo GermanCulture = CultureInfo.GetCultureInfo("de-DE");
   private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

   internal static bool IsGerman(string? language) =>
      string.Equals(language, "de", StringComparison.OrdinalIgnoreCase) ||
      (string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase) &&
         string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "de", StringComparison.OrdinalIgnoreCase));

   internal static CultureInfo ResolveCulture(string? language) =>
      string.Equals(language, "de", StringComparison.OrdinalIgnoreCase)
         ? GermanCulture
         : string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)
            ? EnglishCulture
            : CultureInfo.CurrentCulture;

   internal static string Text(bool german, string english, string germanText) =>
      german ? germanText : english;
}
