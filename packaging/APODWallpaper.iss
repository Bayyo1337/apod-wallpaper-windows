#ifndef AppVersion
  #define AppVersion "0.1.2"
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

[Run]
Filename: "{app}\APODWallpaper.exe"; Description: "Start APOD Wallpaper"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\APODWallpaper"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = 'APODWallpaper';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8E7B53C8-2B90-4939-B31F-6E561FE68953}_is1';

var
  AutoStartPage: TInputOptionWizardPage;

procedure InitializeWizard;
var
  ExistingValue: String;
begin
  AutoStartPage := CreateInputOptionPage(wpSelectDir, 'Autostart',
    'Start bei der Windows-Anmeldung',
    'Die Einstellung kann später in der App geändert werden.', False, False);
  AutoStartPage.Add('Mit Windows starten');
  if RegKeyExists(HKCU, UninstallKey) then
    AutoStartPage.Values[0] := RegQueryStringValue(HKCU, RunKey, RunValue, ExistingValue)
  else
    AutoStartPage.Values[0] := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then Exit;
  if AutoStartPage.Values[0] then
  begin
    if not RegWriteStringValue(HKCU, RunKey, RunValue,
      '"' + ExpandConstant('{app}\APODWallpaper.exe') + '"') then
      RaiseException('Der Autostart-Eintrag konnte nicht geschrieben werden.');
  end
  else if RegValueExists(HKCU, RunKey, RunValue) and
    not RegDeleteValue(HKCU, RunKey, RunValue) then
    RaiseException('Der Autostart-Eintrag konnte nicht entfernt werden.');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RegDeleteValue(HKCU, RunKey, RunValue);
end;
