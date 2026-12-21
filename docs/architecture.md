# Architecture

## Runtime flow

`Program.Main` allows one process per Windows session and starts `TrayContext`. The tray context owns the menu, notification icon, HTTP client, and timers. It checks APOD shortly after launch and hourly. It checks GitHub releases shortly after launch and every six hours; **Check for updates** also starts a manual check.

`ApodService` reads NASA's APOD Basic feed in date order, skips videos and entries without an HTTPS image URL, downloads a usable image, and converts it to JPEG. `StateStore` promotes the new image to `%LOCALAPPDATA%\APODWallpaper\current.jpg` and keeps one `reserve.jpg` for recovery. After `DesktopWallpaper.Apply` succeeds, `TrayContext` saves the date, title, and page URL in `settings.json`. On an offline or failed check, the existing wallpaper and its APOD link remain.

The tray title and **Open APOD** use `ApodNavigation` to open the saved HTTPS page URL of the image currently on disk. Without a usable saved image and URL, the title is disabled and **Open APOD** opens the APOD home page. The separate status line shows the latest check or error.

## Updates

`UpdateService` reads the latest public GitHub release, compares its `v*` tag with the assembly version, and finds the expected win-x64 installer asset. The URL must point to this repository's release asset. Before launch, the download is limited to 200 MB and checked against the release's SHA-256 digest. A manual check with an available update offers immediate installation in a Yes/No dialog; the tray also shows **Install update**. On installation, `TrayContext` starts the verified installer and exits. Inno Setup completes the interactive upgrade and can start the app afterward.

## Windows integration and packaging

`DesktopWallpaper` uses the Windows `IDesktopWallpaper` COM interface. Monitor selection is stored in `settings.json`; the wallpaper position applies system-wide. `AutoStart` and the Inno Setup script both read and change the `APODWallpaper` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. A fresh install defaults to enabled. An upgrade reads the current value and preserves that choice, including during silent installation. Uninstall removes the value.

`packaging/build-release.ps1` publishes a self-contained, single-file win-x64 app and compiles `packaging/APODWallpaper.iss`. Pushing a `v*` tag runs `.github/workflows/release.yml`: tests, Inno Setup installation, installer build, and upload to the GitHub Release.
