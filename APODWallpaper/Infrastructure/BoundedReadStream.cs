namespace APODWallpaper;

internal sealed class BoundedReadStream(Stream inner, long maxBytes, string limitExceededMessage) : Stream
{
   private long totalBytesRead;

   public override bool CanRead => inner.CanRead;

   public override bool CanSeek => false;

   public override bool CanWrite => false;

   public override long Length => throw new NotSupportedException();

   public override long Position
   {
      get => totalBytesRead;
      set => throw new NotSupportedException();
   }

   public override void Flush() => throw new NotSupportedException();

   public override int Read(byte[] buffer, int offset, int count)
   {
      var read = inner.Read(buffer, offset, count);

      EnsureWithinLimit(read);

      return read;
   }

   public override int Read(Span<byte> buffer)
   {
      var read = inner.Read(buffer);

      EnsureWithinLimit(read);

      return read;
   }

   public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
   {
      var read = await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);

      EnsureWithinLimit(read);

      return read;
   }

   public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
   {
      var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

      EnsureWithinLimit(read);

      return read;
   }

   public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

   public override void SetLength(long value) => throw new NotSupportedException();

   public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

   private void EnsureWithinLimit(int bytesRead)
   {
      totalBytesRead += bytesRead;

      if (totalBytesRead > maxBytes)
      {
         throw new InvalidDataException(limitExceededMessage);
      }
   }
}
