namespace APODWallpaper.Tests;

internal sealed class InlineProgress(Action<UpdateDownloadProgress> report) : IProgress<UpdateDownloadProgress>
{
   public void Report(UpdateDownloadProgress value) => report(value);
}
