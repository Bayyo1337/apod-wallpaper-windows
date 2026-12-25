namespace APODWallpaper.Tests;

internal sealed class SlowHandler : HttpMessageHandler
{
   protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
   {
      var response = new HttpResponseMessage
      {
         Content = new StreamContent(new SlowStream()),
         RequestMessage = request
      };

      return Task.FromResult(response);
   }
}
