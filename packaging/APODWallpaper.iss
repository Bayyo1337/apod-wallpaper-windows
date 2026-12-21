#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
[Setup]
AppId={{8E7B53C8-2B90-4939-B31F-6E561FE68953}
AppName=APOD Wallpaper for Windows
AppVersion={#AppVersion}
AppPublisher=APOD Wallpaper contributors
AppPublisherURL=https://github.com/Bayyo1337/apod-wallpaper-windows
DefaultDirName={localappdata}\Programs\APOD Wallpaper
DefaultGroupName=APOD Wallpaper
PrivilegesRequired=lowest
OutputDir=..\artifacts
OutputBaseFilename=APODWallpaper-Setup-{#AppVersion}-win-x64
SetupIconFile=..\assets\apod-wallpaper.ico
UninstallDisplayIcon={app}\APODWallpaper.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
ArchitecturesAllowed=x64compatible

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\APOD Wallpaper"; Filename: "{app}\APODWallpaper.exe"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "APODWallpaper"; ValueData: """{app}\APODWallpaper.exe"""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\APODWallpaper.exe"; Description: "Start APOD Wallpaper"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\APODWallpaper"
