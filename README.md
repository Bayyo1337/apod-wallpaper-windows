# APOD Wallpaper for Windows

A small tray app that sets the latest suitable [NASA Astronomy Picture of the Day](https://science.nasa.gov/apod/) as the desktop wallpaper on Windows 10 or 11. It checks on sign-in and every hour. Video days and entries without a usable image fall back to the most recent available image in the APOD archive.

**[Download for Windows x64](https://github.com/Bayyo1337/apod-wallpaper-windows/releases/latest)** · [Release notes / Versionshinweise](docs/releases/v0.2.1.md) · [Development](docs/development.md) · [Architecture](docs/architecture.md)

## Install

Download the installer for the latest published version from the [Releases page](https://github.com/Bayyo1337/apod-wallpaper-windows/releases). The per-user installer needs no administrator privileges. It offers **Start with Windows**, checked by default on a new installation, and offers to start the app afterward. On an update, the wizard skips the initial setup choices and preserves the current sign-in setting, including changes made in the app. Silent updates preserve that setting and refresh the startup path when enabled. The installer is unsigned, so Windows SmartScreen may show a warning for a new download; review the publisher and source before continuing.

## Using the app

Right-click the tray icon to see the current image title, **Check now**, **Open APOD**, **Settings**, and **Exit**. Click the title to open the NASA page of the wallpaper currently set; **Open APOD** opens the same page. Until an image with a valid page URL has been set, the title is disabled and **Open APOD** opens the APOD home page. On video days or while offline, the title continues to point to the last wallpaper. A separate, disabled status line shows the last check or error.

The tray shows a preview. **Random APOD** picks an archive image. **Choose date** requests the exact day (from June 16, 1995 onward) and leaves the wallpaper unchanged on a video day or missing entry. Either action and restoring a gallery picture pause automatic changes for 24 hours. **Pause for 24 hours** also works independently. **Resume now** or **Check now** switches back to the latest daily picture immediately. Update checks continue during pauses.

**History and favorites** shows local thumbnails and lets you filter favorites, restore a picture, export a JPEG or delete a gallery entry. **Image details** shows the APOD publication date, title, explanation and credit when available. **Save image** exports the local JPEG, with an original download option for supported source file extensions.

Double-click the tray icon to open settings. The window shows the installed version. All monitors are selected by default, with **Fill** as the display mode. Windows applies that mode system-wide, including monitors not selected for APOD. **Start with Windows** reads and changes the same sign-in entry as the installer; changes take effect at the next sign-in and do not close the running app. If Windows cannot detect monitors, the current monitor selection is preserved and you can still change **Start with Windows**. If the network is unavailable, the current wallpaper stays in place and the next check retries.

In **Wallpaper**, select a monitor in the diagram or list, then choose a local image to keep on that display. The app remembers the file path. A missing file falls back to the daily picture. Choose **Use daily APOD** to remove the override. Span mode requires a shared picture. **General** offers German, English or the system language, optional change notifications and history retention. NASA descriptions and release notes remain in the source language. Failed checks retry after 5, 15 and 30 minutes, then hourly.

If the app cannot read a picture's favorite status, the tray disables the favorite command and checks again when you reopen the menu.

## Updates and local data

The app checks for new releases shortly after startup and every six hours. An available update appears as **Install update** in the tray menu and triggers a notification. When an update is available, **Check for updates** or **Install update** opens the update window. It shows the release notes and links to the GitHub release. During download, the window shows progress and the checksum verification step. You can cancel before the installer starts. Once verified, the interactive installer opens and the tray app exits. The upgrade wizard preserves your sign-in setting and offers to start the app afterward. If you cancel the installer, it attempts to restart the previous app.

Uninstall through Windows **Installed apps**. The uninstaller removes the sign-in entry and the app's local image and settings files. The app keeps the current and reserve images, settings and a backup under `%LOCALAPPDATA%\APODWallpaper`. The gallery retains pictures for 7 days by default, optionally 14 or 30 days or favorites only. Shortening retention removes expired non-favorites. Favorites are exempt from expiry. **Uninstalling deletes the gallery including favorites.** Export pictures you want to keep to another folder first.

## Build

Requires the .NET 10 SDK and Inno Setup 6 on Windows. Run `./packaging/build-release.ps1` in PowerShell. The script publishes a self-contained win-x64 app and creates the installer under `artifacts/`. The current build produces `APODWallpaper-Setup-0.2.1-win-x64.exe`. For release preparation and verification, see the [release guide](docs/releasing.md).

## APOD and image rights

The app reads the [APOD Basic JSON feed](https://api.nasa.gov/assets/files/apod/APOD-APIs-and-RSS-info.pdf) at `science.nasa.gov`. NASA permits using an APOD image as a personal desktop wallpaper. Individual images can have third-party copyright; the MIT license covers this program's code, not APOD images. This project is independent and is not endorsed by NASA. The installer contains no APOD images or NASA marks.
