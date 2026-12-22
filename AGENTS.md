# Repository guide

APOD Wallpaper is a C# WinForms tray app for Windows 10 and 11 targeting .NET 10.

## Start here

- Read [README.md](README.md) for user-facing behavior and [Architecture](docs/architecture.md) for the runtime and data flow.
- Follow the [development guide](docs/development.md) when changing code and the [release guide](docs/releasing.md) for versions, packaging and publication.
- Check `git status --short --branch` before editing. Preserve existing work and check the actual branch, tags and GitHub releases when version history matters.
- Keep temporary session notes and local installation details out of tracked documentation.

## Collaboration

- When tasks have independent parts, delegate suitable work in parallel to lower-cost worker subagents whenever available.
- Give each worker a bounded assignment, identify the files they own and agree on shared interfaces before editing.
- Handle small or tightly coupled edits directly when coordination would cost more than it saves.
- The primary agent reviews the combined diff, resolves integration issues and verifies the result.

## Where to work

App files below are relative to `APODWallpaper/`.

| Area | Files and responsibilities |
| --- | --- |
| Tray and scheduling | `Program.cs` coordinates checks, manual selections, pauses, notifications and dialogs. `ApodNavigation.cs` resolves the current title and NASA link. |
| NASA archive | `ApodService.cs` handles the feed, date and random lookups, metadata, original downloads and JPEG conversion. |
| Local state | `AppState.cs` contains settings, backup recovery, wallpaper rollback and the retry schedule. |
| Gallery | `GalleryStore.cs` manages history, retention and favorites. `GalleryForm.cs` handles browsing, previews and export. |
| Windows integration | `SettingsForm.cs` edits preferences. `DesktopWallpaper.cs` handles COM and per-monitor images. `AutoStart.cs` manages the per-user Run entry. |
| Appearance | `ApodTheme.cs`, `ApodTrayMenu.cs` and `ApodMessageDialog.cs` provide shared styling and dialogs. |
| Updates | `UpdateService.cs` checks GitHub releases and verifies downloads. `UpdateForm.cs` shows notes, handles cancellation and launches the verified installer. |

Packaging lives in `packaging/`, artwork in `assets/` and automated checks in `tests/APODWallpaper.Tests/`.

## Change guidelines

- Write new UI text in English and German. Reuse the shared theme and respect Windows high contrast.
- Preserve settings, monitor selection, favorites and the user's startup choice across upgrades.
- Keep the current picture and its metadata consistent when a download or desktop operation fails.
- Keep installer URL and SHA-256 verification in place before launch.
- Update the README when behavior changes and the architecture guide when responsibilities or data flow change.

## Verification

Run the test executable from the repository root in PowerShell after code changes.

```powershell
dotnet run --project tests/APODWallpaper.Tests/APODWallpaper.Tests.csproj -c Release
```

- Add regression coverage in `Program.cs` or `ArchiveChecks.cs` in the test project. Prefer fake HTTP responses and temporary directories.
- For network tests, append `-- --live` for NASA or `-- --update-live` to download and verify the current public installer without running it.
- Report skipped desktop COM checks separately. Monitor detection alone does not verify wallpaper changes.
- For packaging or release work, run `./packaging/build-release.ps1` with Inno Setup 6 installed. Keep generated `publish/` and `artifacts/` out of Git.
- For documentation-only edits, check links, commands and `git diff --check`.

## Releases

Use the agreed semantic version. Keep implementation work separate from decisions to bump a version or publish.
Follow [Publishing a release](docs/releasing.md) for the version locations, bilingual notes and verification steps.
Pushing a `vX.Y.Z` tag triggers [public release automation](.github/workflows/release.yml).
Verify the remote commit, tag, Actions run, release notes and installer independently of a successful local build.
