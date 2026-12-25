using System.Net;

namespace APODWallpaper;

internal static class HttpClientFactory
{
   internal static HttpClient Create(Version version)
   {
      var handler = new SocketsHttpHandler
      {
         AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
         PooledConnectionLifetime = TimeSpan.FromMinutes(15),
         ConnectTimeout = TimeSpan.FromSeconds(15),
         MaxAutomaticRedirections = 5
      };

      var client = new HttpClient(handler, disposeHandler: true)
      {
         Timeout = TimeSpan.FromMinutes(2)
      };

      client.DefaultRequestHeaders.UserAgent.ParseAdd($"APODWallpaperForWindows/{version.ToDisplayString()}");

      return client;
   }
}
