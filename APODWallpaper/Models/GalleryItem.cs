namespace APODWallpaper;

internal sealed record GalleryItem(ApodEntry Entry, bool Favorite, DateTimeOffset AddedUtc);
