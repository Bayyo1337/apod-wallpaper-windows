# APOD Wallpaper for Windows

A small tray app that sets the latest suitable [NASA Astronomy Picture of the Day](https://science.nasa.gov/apod/) as the desktop wallpaper on Windows 10 or 11. It checks on sign-in and every hour. Video days and entries without a usable image fall back to the most recent available image in the APOD archive.

## Install

Download `APODWallpaper-Setup-0.1.2-win-x64.exe` from the [Releases page](https://github.com/Bayyo1337/apod-wallpaper-windows/releases), then run it. The per-user installer needs no administrator privileges. It starts the app and offers **Mit Windows starten** (start with Windows), checked by default on a new installation. On an update, the checkbox reflects the current sign-in setting, including changes made in the app. Silent updates preserve that setting and refresh the startup path when enabled. The installer is unsigned, so Windows SmartScreen may show a warning for a new download; review the publisher and source before continuing.

Right-click the tray icon to see the current image title, **Check now**, **Open APOD**, **Settings**, and **Exit**. Click the title to open the NASA page of the wallpaper currently set; **Open APOD** opens the same page. Until an image with a valid page URL has been set, the title is disabled and **Open APOD** opens the APOD home page. On video days or while offline, the title continues to point to the last wallpaper. A separate, disabled status line shows the last check or error.

Double-click the tray icon to open settings. All monitors are selected by default, with **Fill** as the display mode. Windows applies that mode system-wide, including monitors not selected for APOD. **Start with Windows** reads and changes the same sign-in entry as the installer; changes take effect at the next sign-in and do not close the running app. If the network is unavailable, the current wallpaper stays in place and the next check retries.

The app checks for new releases shortly after startup and every six hours. An available update appears as **Install update** in the tray menu and triggers a notification. You can also choose **Check for updates** at any time; when an update is found, the dialog offers to install it immediately. Starting the update downloads the installer, verifies its SHA-256 checksum against the GitHub release, starts it, and closes the running app. The installer remains interactive and preserves the existing sign-in choice.

Uninstall through Windows **Installed apps**. The uninstaller removes the sign-in entry and the app's local image and settings files. The app keeps only the current image and one reserve image under `%LOCALAPPDATA%\APODWallpaper`; it has no history or gallery.

## Build

Requires the .NET 10 SDK and Inno Setup 6 on Windows. Run `./packaging/build-release.ps1` in PowerShell. The script publishes a self-contained win-x64 app and creates the installer under `artifacts/`. Pushing a `v*` tag builds the installer and attaches it to a GitHub Release through the included workflow.

## APOD and image rights

The app reads the [APOD Basic JSON feed](https://api.nasa.gov/assets/files/apod/APOD-APIs-and-RSS-info.pdf) at `science.nasa.gov`. NASA permits using an APOD image as a personal desktop wallpaper. Individual images can have third-party copyright; the MIT license covers this program's code, not APOD images. This project is independent and is not endorsed by NASA. The installer contains no APOD images or NASA marks.
