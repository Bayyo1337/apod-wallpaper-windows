namespace APODWallpaper.Tests;

internal sealed class SlowStream : Stream
{
   public override bool CanRead => true;

   public override bool CanSeek => false;

   public override bool CanWrite => false;

   public override long Length => throw new NotSupportedException();

   public override long Position
   {
      get => 0;
      set => throw new NotSupportedException();
   }

   public override void Flush() => throw new NotSupportedException();

   public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

   public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
   {
      await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
      return 0;
   }

   public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

   public override void SetLength(long value) => throw new NotSupportedException();

   public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
