using System.Text.Json;

namespace APODWallpaper;

public sealed class AppState
{
    public string? Date { get; set; }
    public string? Title { get; set; }
    public string? PageUrl { get; set; }
    public DateTimeOffset? LastChecked { get; set; }
    public string? LastError { get; set; }
    public List<string>? MonitorIds { get; set; } // null means all monitors, including future ones
    public WallpaperPosition Position { get; set; } = WallpaperPosition.Fill;
}

public sealed class StateStore
{
    public string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "APODWallpaper");
    public string CurrentImage => Path.Combine(DirectoryPath, "current.jpg");
    public string ReserveImage => Path.Combine(DirectoryPath, "reserve.jpg");
    private string StatePath => Path.Combine(DirectoryPath, "settings.json");

    public AppState Load()
    {
        Directory.CreateDirectory(DirectoryPath);
        if (!File.Exists(StatePath)) return new AppState();
        try { return JsonSerializer.Deserialize<AppState>(File.ReadAllText(StatePath)) ?? new AppState(); }
        catch (JsonException) { return new AppState(); }
    }

    public void Save(AppState state)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temp = StatePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state));
        File.Move(temp, StatePath, overwrite: true);
    }

    public void Promote(string temp)
    {
        if (File.Exists(ReserveImage)) File.Delete(ReserveImage);
        if (File.Exists(CurrentImage)) File.Move(CurrentImage, ReserveImage);
        try { File.Move(temp, CurrentImage); }
        catch
        {
            if (File.Exists(ReserveImage)) File.Move(ReserveImage, CurrentImage);
            throw;
        }
    }

    public void RestoreReserve()
    {
        if (!File.Exists(ReserveImage)) return;
        if (File.Exists(CurrentImage)) File.Delete(CurrentImage);
        File.Move(ReserveImage, CurrentImage);
    }
}
