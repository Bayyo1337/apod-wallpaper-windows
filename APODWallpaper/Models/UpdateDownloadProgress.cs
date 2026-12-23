namespace APODWallpaper;

internal sealed record UpdateDownloadProgress(long BytesReceived, long? TotalBytes, bool Verifying = false);
