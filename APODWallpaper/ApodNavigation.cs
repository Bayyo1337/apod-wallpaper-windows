namespace APODWallpaper;

internal static class ApodNavigation
{
    internal static string PictureTitle(AppState state, string imagePath) =>
        File.Exists(imagePath) && !string.IsNullOrWhiteSpace(state.Date)
            ? string.IsNullOrWhiteSpace(state.Title)
                ? $"APOD {state.Date}"
                : $"APOD {state.Date}: {state.Title}"
            : "No image set";

    internal static string? CurrentPageUrl(AppState state, string imagePath) =>
        File.Exists(imagePath) && !string.IsNullOrWhiteSpace(state.Date) &&
        Uri.TryCreate(state.PageUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri.ToString()
            : null;
}
