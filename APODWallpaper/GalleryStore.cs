using System.Globalization;
using System.Text.Json;

namespace APODWallpaper;

internal sealed record GalleryItem(ApodEntry Entry, bool Favorite, DateTimeOffset AddedUtc);

internal sealed class GalleryStore(string directoryPath)
{
    private readonly string folder = Path.Combine(directoryPath, "gallery");

    // Never use a feed value or a path read from JSON directly as a file name.
    private string PathFor(ApodEntry entry, string extension)
    {
        if (!DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
            throw new InvalidDataException("Invalid APOD date.");
        return Path.Combine(folder, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + extension);
    }

    public string ImagePath(ApodEntry entry) => PathFor(entry, ".jpg");

    private GalleryItem? Read(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var item = JsonSerializer.Deserialize<GalleryItem>(File.ReadAllText(path));
            if (item?.Entry is null || PathFor(item.Entry, ".json") != path) return null;
            return item;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FileNotFoundException)
        {
            // A damaged record must not prevent access to other pictures.
            return null;
        }
    }

    public IReadOnlyList<GalleryItem> Items()
    {
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.json").Select(Read).OfType<GalleryItem>()
            .Where(item => File.Exists(ImagePath(item.Entry)))
            .OrderByDescending(item => item.AddedUtc).ToArray();
    }

    public bool IsFavorite(ApodEntry entry) => Read(PathFor(entry, ".json"))?.Favorite == true;

    public void Add(ApodEntry entry, string imagePath) => Store(entry, imagePath, toggle: false);

    public bool ToggleFavorite(ApodEntry entry, string imagePath) => Store(entry, imagePath, toggle: true);

    private bool Store(ApodEntry entry, string imagePath, bool toggle)
    {
        var target = ImagePath(entry);
        var metadata = PathFor(entry, ".json");
        Directory.CreateDirectory(folder);
        var prior = Read(metadata);
        var favorite = toggle ^ (prior?.Favorite ?? false);
        var added = toggle && prior != null ? prior.AddedUtc : DateTimeOffset.UtcNow;
        var item = new GalleryItem(entry with
        {
            Explanation = entry.Explanation ?? prior?.Entry.Explanation,
            Copyright = entry.Copyright ?? prior?.Entry.Copyright
        }, favorite, added);
        var temp = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            if (!string.Equals(Path.GetFullPath(imagePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(imagePath, temp);
                File.Move(temp, target, overwrite: true);
            }
            else if (!File.Exists(target)) throw new FileNotFoundException(null, target);
            File.WriteAllText(temp, JsonSerializer.Serialize(item));
            File.Move(temp, metadata, overwrite: true);
        }
        finally { File.Delete(temp); }
        return favorite;
    }

    public void Delete(ApodEntry entry)
    {
        File.Delete(ImagePath(entry));
        File.Delete(PathFor(entry, ".json"));
    }

    public void Trim(int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
        foreach (var item in Items())
            if (!item.Favorite && item.AddedUtc <= cutoff) Delete(item.Entry);
    }
}
