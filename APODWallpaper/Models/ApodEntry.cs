using System.Text.Json.Serialization;

namespace APODWallpaper;

/// <summary>
/// Represents a single NASA Astronomy Picture of the Day archive entry.
/// </summary>
public sealed record ApodEntry(
   [property: JsonPropertyName("date")] string Date,
   [property: JsonPropertyName("title")] string Title,
   [property: JsonPropertyName("media_type")] string MediaType,
   [property: JsonPropertyName("hdurl")] string? ImageUrl,
   [property: JsonPropertyName("url")] string? PageUrl,
   [property: JsonPropertyName("explanation")] string? Explanation = null,
   [property: JsonPropertyName("copyright")] string? Copyright = null)
{
   [JsonInclude]
   [JsonPropertyName("credit")]
   internal string? Credit { get; init; }
}
