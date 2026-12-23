using System.Diagnostics.CodeAnalysis;

namespace APODWallpaper;

internal static class UrlValidation
{
   internal static bool TryCreateHttpsUri(string? value, [NotNullWhen(true)] out Uri? uri)
   {
      if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) &&
         string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
      {
         uri = parsed;
         return true;
      }

      uri = null;
      return false;
   }

   internal static bool IsHttpsUrl(string? value) => TryCreateHttpsUri(value, out _);

   internal static void EnsureHttpsResponse(HttpResponseMessage response, string errorMessage)
   {
      if (response.RequestMessage?.RequestUri is { } finalUri &&
         !string.Equals(finalUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
      {
         throw new InvalidDataException(errorMessage);
      }
   }
}
