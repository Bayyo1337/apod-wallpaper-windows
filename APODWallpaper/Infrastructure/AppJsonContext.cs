using System.Text.Json.Serialization;

namespace APODWallpaper;

[JsonSerializable(typeof(ApodEntry))]
[JsonSerializable(typeof(List<ApodEntry>))]
[JsonSerializable(typeof(AppState))]
[JsonSerializable(typeof(GalleryItem))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
