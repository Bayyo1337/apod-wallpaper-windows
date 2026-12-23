using System.Net;

namespace APODWallpaper.Tests;

internal sealed class UnknownLengthContent(byte[] bytes) : HttpContent
{
   protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
      stream.WriteAsync(bytes).AsTask();

   protected override bool TryComputeLength(out long length)
   {
      length = 0;
      return false;
   }
}
