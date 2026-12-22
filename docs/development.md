# Development

See the [architecture guide](architecture.md) for runtime and data flow and the [release guide](releasing.md) for publishing. The [README](../README.md) describes user-facing behavior.

## Windows UI

The app uses WinForms. Keep app-owned text available in English and German using the existing `T` helpers and language selection patterns. The system option follows the current UI culture. NASA descriptions and release notes remain in their source language.

Use `ApodTheme` for form styling, headers and section labels. Preserve system colors in high contrast and font-based scaling. Give interactive controls meaningful localized accessible names, keep keyboard navigation usable, and check layouts with longer German labels and increased display scaling.

## Local data and upgrades

`StateStore` uses `%LOCALAPPDATA%\APODWallpaper` by default. Keep existing settings readable when adding fields, and preserve the settings backup and image rollback behavior. `GalleryStore` keeps date-based image and metadata pairs under `gallery/`. Favorites survive retention trimming. Use temporary directories for tests so real settings and pictures remain intact.

The app and installer share the per-user Windows Run entry. Preserve the existing startup choice during upgrades, including silent upgrades. Uninstall removes local data, including favorites, so use a disposable profile or back up data before testing it.

## Verification

From the repository root, run the offline checks in PowerShell.

```powershell
dotnet run --project tests/APODWallpaper.Tests/APODWallpaper.Tests.csproj -c Release
```

The test runner uses fake HTTP responses for service and update checks. Both optional live checks require network access. Append `-- --live` to fetch a real NASA image or `-- --update-live` to download and verify the public installer without running it.

For interactive checks, use a Windows desktop session. Check both languages, keyboard navigation, high contrast and scaling. Exercise monitor selection, wallpaper changes and startup settings with awareness that these affect the current desktop or user account. Monitor COM enumeration may be unavailable in noninteractive sessions. Test installer upgrades in a disposable Windows environment when possible. The installer build procedure and release checks are in the [release guide](releasing.md).
