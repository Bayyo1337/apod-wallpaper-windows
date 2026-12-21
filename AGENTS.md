# Repository guide

This is a Windows tray app written in C#/.NET 10. Read [README.md](README.md) for user-facing behavior and [docs/architecture.md](docs/architecture.md) for the code and data flow. If `SESSION_HANDOFF.md` exists, read it for the current local state; it is a temporary note, not a release specification.

## Collaboration

When a task has independent parts, delegate suitable parts to lower-cost worker subagents whenever available. Give each worker a clear, bounded assignment; the primary agent integrates the results and verifies the final change. Handle small or tightly coupled edits directly when delegation would add more overhead than it saves.

## Where to work

- `APODWallpaper/Program.cs`: tray menu, periodic APOD checks, automatic and manual update checks, installer launch.
- `APODWallpaper/ApodService.cs`: NASA feed and image download. `AppState.cs` stores the current image metadata and settings.
- `APODWallpaper/UpdateService.cs`: GitHub release lookup, version comparison, installer download and SHA-256 verification.
- `APODWallpaper/SettingsForm.cs` and `AutoStart.cs`: app settings and the per-user Windows Run entry.
- `APODWallpaper/DesktopWallpaper.cs`: Windows desktop wallpaper COM interface.
- `packaging/APODWallpaper.iss`: per-user Inno Setup installer. `.github/workflows/release.yml` builds a release from `v*` tags.
- `tests/APODWallpaper.Tests/Program.cs`: service and update checks with fake HTTP responses.

## Build and verification

Run from the repository root in PowerShell:

```powershell
dotnet run --project tests/APODWallpaper.Tests/APODWallpaper.Tests.csproj -c Release
./packaging/build-release.ps1
```

The installer build needs Inno Setup 6 and writes to ignored `publish/` and `artifacts/`. `--update-live` on the test project downloads and verifies the current public installer; it needs network access. `--live` fetches a real NASA image. Desktop COM monitor enumeration can be unavailable in noninteractive sessions.

When changing the release version, update `APODWallpaper/APODWallpaper.csproj`, `packaging/APODWallpaper.iss`, `packaging/build-release.ps1`, and the installer name in `README.md`. Do not infer publication from a local build: check the repository, tag, Actions run, and release asset separately.
