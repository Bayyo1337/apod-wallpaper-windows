# APOD Wallpaper for Windows

A small tray app that sets the latest suitable [NASA Astronomy Picture of the Day](https://science.nasa.gov/apod/) as the desktop wallpaper on Windows 10 or 11. It checks on sign-in and every hour. Video days and entries without a usable image fall back to the most recent available image in the APOD archive.

## Install

Download `APODWallpaper-Setup-1.0.0-win-x64.exe` from the [Releases page](https://github.com/Bayyo1337/apod-wallpaper-windows/releases), then run it. The per-user installer needs no administrator privileges. It starts the app and registers it to start at sign-in. The first release is unsigned, so Windows SmartScreen may show a warning for a new download; review the publisher and source before continuing.

Right-click the tray icon for **Check now**, **Open APOD**, **Settings**, and **Exit**. Double-click it to open settings. All monitors are selected by default, with **Fill** as the display mode. Windows applies that mode system-wide, including monitors not selected for APOD. The status menu item shows the last image, check time, or error. If the network is unavailable, the current wallpaper stays in place and the next check retries.

Uninstall through Windows **Installed apps**. The uninstaller removes the sign-in entry and the app's local image and settings files. The app keeps only the current image and one reserve image under `%LOCALAPPDATA%\APODWallpaper`; it has no history or gallery.

## Build

Requires the .NET 10 SDK and Inno Setup 6 on Windows. Run `./packaging/build-release.ps1` in PowerShell. The script publishes a self-contained win-x64 app and creates the installer under `artifacts/`. Pushing a `v*` tag builds the installer and attaches it to a GitHub Release through the included workflow.

## APOD and image rights

The app reads the [APOD Basic JSON feed](https://api.nasa.gov/assets/files/apod/APOD-APIs-and-RSS-info.pdf) at `science.nasa.gov`. NASA permits using an APOD image as a personal desktop wallpaper. Individual images can have third-party copyright; the MIT license covers this program's code, not APOD images. This project is independent and is not endorsed by NASA. The installer contains no APOD images or NASA marks.

