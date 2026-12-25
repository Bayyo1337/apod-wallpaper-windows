namespace APODWallpaper;

internal sealed record AvailableUpdate(
   Version Version,
   string Tag,
   string DownloadUrl,
   string Sha256,
   string ReleaseUrl,
   string ReleaseNotes);
