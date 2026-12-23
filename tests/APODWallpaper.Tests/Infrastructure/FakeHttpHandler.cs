namespace APODWallpaper.Tests;

internal sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
   protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();

      var response = respond(request);
      response.RequestMessage ??= request;

      return Task.FromResult(response);
   }
}
