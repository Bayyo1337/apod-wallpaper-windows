using System.Text.Json;

namespace APODWallpaper;

public sealed class AppState
{
    public string Language { get; set; } = "auto";
    public bool Notifications { get; set; }
    public int HistoryDays { get; set; } = 7;
    public Dictionary<string, string> MonitorImages { get; set; } = new();
    public DateTimeOffset? PausedUntil { get; set; }
    public ApodEntry? CurrentEntry { get; set; }
    public string? Date { get; set; }
    public string? Title { get; set; }
    public string? PageUrl { get; set; }
    public DateTimeOffset? LastChecked { get; set; }
    public string? LastError { get; set; }
    public List<string>? MonitorIds { get; set; } // null means all monitors, including future ones
    public WallpaperPosition Position { get; set; } = WallpaperPosition.Fill;
}

public sealed class StateStore(string? directory = null)
{
    public string DirectoryPath { get; } = directory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "APODWallpaper");
    public string CurrentImage => Path.Combine(DirectoryPath, "current.jpg");
    public string ReserveImage => Path.Combine(DirectoryPath, "reserve.jpg");
    private string StatePath => Path.Combine(DirectoryPath, "settings.json");

    public AppState Load()
    {
        Directory.CreateDirectory(DirectoryPath);
        return Read(StatePath) ?? Read(StatePath + ".bak") ?? new AppState();
    }

    private static AppState? Read(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(path));
            if (state is null) return null;
            state.MonitorImages ??= new();
            if (state.HistoryDays is not (0 or 7 or 14 or 30)) state.HistoryDays = 7;
            if (!Enum.IsDefined(state.Position)) state.Position = WallpaperPosition.Fill;
            return state;
        }
        catch (JsonException) { return null; }
    }

    public void Save(AppState state)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temp = StatePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state));
        if (Read(StatePath) is not null)
            File.Replace(temp, StatePath, StatePath + ".bak");
        else
            File.Move(temp, StatePath, overwrite: true);
    }

    public void ApplyImage(string temp, Action<string> apply)
    {
        var hadImage = File.Exists(CurrentImage);
        if (hadImage) File.Replace(temp, CurrentImage, ReserveImage);
        else File.Move(temp, CurrentImage);
        try { apply(CurrentImage); }
        catch
        {
            if (hadImage) File.Move(ReserveImage, CurrentImage, overwrite: true);
            else File.Delete(CurrentImage);
            throw;
        }
    }
}

internal sealed class CheckSchedule
{
    private int failures;

    internal TimeSpan Next(bool failed)
    {
        failures = failed ? Math.Min(failures + 1, 4) : 0;
        return TimeSpan.FromMinutes(failures switch { 1 => 5, 2 => 15, 3 => 30, _ => 60 });
    }
}
