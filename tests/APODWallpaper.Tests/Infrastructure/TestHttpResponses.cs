using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace APODWallpaper.Tests;

internal static class TestHttpResponses
{
   internal static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK)
   {
      Content = new StringContent(value, Encoding.UTF8, "application/json")
   };

   internal static HttpResponseMessage Bytes(byte[] payload, string? mediaType = null)
   {
      var response = new HttpResponseMessage(HttpStatusCode.OK)
      {
         Content = new ByteArrayContent(payload)
      };

      if (mediaType is not null)
      {
         response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
      }

      return response;
   }

   internal static HttpResponseMessage WithFinalRequestUri(HttpResponseMessage response, Uri finalUri)
   {
      response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, finalUri);
      return response;
   }
}
