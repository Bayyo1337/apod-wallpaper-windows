using System.Drawing.Imaging;

namespace APODWallpaper.Tests;

internal static class TestImages
{
   internal static byte[] CreateJpeg(int width = 2, int height = 2) => Create(width, height, ImageFormat.Jpeg);

   internal static byte[] CreatePng(int width = 3, int height = 2) => Create(width, height, ImageFormat.Png);

   private static byte[] Create(int width, int height, ImageFormat format)
   {
      using var bitmap = new Bitmap(width, height);
      using var stream = new MemoryStream();
      bitmap.Save(stream, format);

      return stream.ToArray();
   }
}
