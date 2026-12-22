#ifndef AppVersion
  #define AppVersion "0.2.0"
#endif
#ifndef PublishDir
  #error Run packaging/build-release.ps1 to specify the publish directory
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
WizardImageFile=..\assets\setup-stars.bmp
WizardSmallImageFile=..\assets\setup-stars-small.bmp
CloseApplications=yes
DisableDirPage=auto
DisableProgramGroupPage=auto
ArchitecturesAllowed=x64compatible

ShowLanguageDialog=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
english.StartApp=Start APOD Wallpaper
german.StartApp=APOD Wallpaper starten
english.Apod0=Startup
german.Apod0=Autostart
english.Apod1=Start APOD Wallpaper when you sign in
german.Apod1=APOD Wallpaper bei der Anmeldung starten
english.Apod2=You can change this later in Settings.
german.Apod2=Das kannst du später in den Einstellungen ändern.
english.Apod3=Start with Windows
german.Apod3=Mit Windows starten
english.Apod4=Welcome to the APOD Wallpaper update
german.Apod4=Willkommen beim Update von APOD Wallpaper
english.Apod5=This wizard will update your existing installation.
german.Apod5=Dieser Assistent aktualisiert deine vorhandene Installation.
english.Apod6=Could not enable Start with Windows.
german.Apod6=Der Autostart konnte nicht aktiviert werden.
english.Apod7=Could not disable Start with Windows.
german.Apod7=Der Autostart konnte nicht deaktiviert werden.

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\APOD Wallpaper"; Filename: "{app}\APODWallpaper.exe"

[Run]
Filename: "{app}\APODWallpaper.exe"; Description: "{cm:StartApp}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\APODWallpaper"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = 'APODWallpaper';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8E7B53C8-2B90-4939-B31F-6E561FE68953}_is1';

var
  AutoStartPage: TInputOptionWizardPage;
  IsUpgrade: Boolean;
  AppStartedUpdate: Boolean;
  SetupSucceeded: Boolean;
  StartWithWindows: Boolean;
  PreviousAppPath: String;

procedure InitializeWizard;
var
  ExistingValue: String;
begin
  IsUpgrade := RegKeyExists(HKCU, UninstallKey);
  AppStartedUpdate := ExpandConstant('{param:APODUPDATE|0}') = '1';
  if IsUpgrade then
  begin
    StartWithWindows := RegQueryStringValue(HKCU, RunKey, RunValue, ExistingValue);
    RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: App Path', PreviousAppPath);
    WizardForm.Caption := 'Update APOD Wallpaper';
    WizardForm.WelcomeLabel1.Caption := CustomMessage('Apod4');
    WizardForm.WelcomeLabel2.Caption := CustomMessage('Apod5');
  end
  else
  begin
    StartWithWindows := True;
    AutoStartPage := CreateInputOptionPage(wpSelectDir, CustomMessage('Apod0'),
      CustomMessage('Apod1'),
      CustomMessage('Apod2'), False, False);
    AutoStartPage.Add(CustomMessage('Apod3'));
    AutoStartPage.Values[0] := True;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssDone then SetupSucceeded := True;
  if CurStep <> ssPostInstall then Exit;
  if not IsUpgrade then StartWithWindows := AutoStartPage.Values[0];
  if StartWithWindows then
  begin
    if not RegWriteStringValue(HKCU, RunKey, RunValue,
      '"' + ExpandConstant('{app}\APODWallpaper.exe') + '"') then
      RaiseException(CustomMessage('Apod6'));
  end
  else if RegValueExists(HKCU, RunKey, RunValue) and
    not RegDeleteValue(HKCU, RunKey, RunValue) then
    RaiseException(CustomMessage('Apod7'));
end;

procedure DeinitializeSetup;
var
  ResultCode: Integer;
  PreviousExe: String;
begin
  if not AppStartedUpdate or not IsUpgrade or SetupSucceeded or (PreviousAppPath = '') then Exit;
  PreviousExe := AddBackslash(PreviousAppPath) + 'APODWallpaper.exe';
  if not FileExists(PreviousExe) then Exit;
  try
    if not ExecAsOriginalUser(PreviousExe, '', PreviousAppPath, SW_SHOWNORMAL, ewNoWait, ResultCode) then
      Log('Could not restart APOD Wallpaper after interrupted update. Error: ' + IntToStr(ResultCode));
  except
    Log('Could not restart APOD Wallpaper after interrupted update: ' + GetExceptionMessage);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RegDeleteValue(HKCU, RunKey, RunValue);
end;
