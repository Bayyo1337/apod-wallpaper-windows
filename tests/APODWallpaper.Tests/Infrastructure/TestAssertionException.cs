namespace APODWallpaper.Tests;

internal sealed class TestAssertionException(string message, Exception? innerException = null)
   : Exception(message, innerException);
