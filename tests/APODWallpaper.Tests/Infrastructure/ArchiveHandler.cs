using System.Globalization;
using System.Net;
using System.Net.Http.Json;

namespace APODWallpaper.Tests;

internal sealed class ArchiveHandler(byte[] png) : HttpMessageHandler
{
   internal bool SimulateGaps { get; set; } = true;

   protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
   {
      var path = request.RequestUri!.AbsolutePath;

      if (string.Equals(path, "/image.png", StringComparison.Ordinal))
      {
         return Task.FromResult(new HttpResponseMessage
         {
            Content = new ByteArrayContent(png),
            RequestMessage = request
         });
      }

      var id = request.RequestUri.Segments[^1];

      if (SimulateGaps && string.Equals(id, "950617", StringComparison.Ordinal))
      {
         return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
      }

      var century = id.StartsWith('9') ? "19" : "20";
      var date = DateOnly.ParseExact(century + id, "yyyyMMdd", CultureInfo.InvariantCulture);

      var response = new HttpResponseMessage
      {
         Content = JsonContent.Create(new
         {
            date,
            title = "Archive",
            media_type = SimulateGaps && string.Equals(id, "950618", StringComparison.Ordinal) ? "video" : "image",
            hdurl = SimulateGaps && string.Equals(id, "950619", StringComparison.Ordinal)
               ? "http://example.test/image.png"
               : "https://example.test/image.png",
            explanation = "<b>A</b> &amp; B<br>C",
            credit = "<a>NASA</a>"
         }),
         RequestMessage = request
      };

      return Task.FromResult(response);
   }
}
