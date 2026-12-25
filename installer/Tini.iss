; Built by build.ps1 -Package
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{6E0B7E52-2C0B-4B0E-9B51-5D5C8E0A7A11}
AppName=Tini
AppVersion={#AppVersion}
AppVerName=Tini {#AppVersion}
AppPublisher=eymenyilmazturk
AppPublisherURL=https://github.com/eymenyilmazturk/tini
AppSupportURL=https://github.com/eymenyilmazturk/tini/issues
AppUpdatesURL=https://github.com/eymenyilmazturk/tini/releases
VersionInfoVersion={#AppVersion}
; Installs for the current user only, so no administrator prompt is needed.
PrivilegesRequired=lowest
DefaultDirName={autopf}\Tini
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=Tini-{#AppVersion}-Setup
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\Tini.exe
UninstallDisplayName=Tini
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; The running app is asked to quit in PrepareToInstall below.
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
en.Startup=Start Tini with Windows
tr.Startup=Tini Windows ile başlasın
en.RemoveSettings=Remove your Tini settings as well?
tr.RemoveSettings=Tini ayarların da silinsin mi?

[Tasks]
Name: "startup"; Description: "{cm:Startup}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\build\Tini.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Tini"; Filename: "{app}\Tini.exe"
Name: "{autodesktop}\Tini"; Filename: "{app}\Tini.exe"; Tasks: desktopicon

[Registry]
; The same value the app's own "Start with Windows" switch uses.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Tini"; ValueData: """{app}\Tini.exe"""; Tasks: startup

[Run]
Filename: "{app}\Tini.exe"; Description: "{cm:LaunchProgram,Tini}"; Flags: nowait postinstall skipifsilent

[Code]
procedure QuitApp;
var
  Code: Integer;
begin
  if FileExists(ExpandConstant('{app}\Tini.exe')) then
    Exec(ExpandConstant('{app}\Tini.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  QuitApp;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    QuitApp;
    // Leave the entry alone if it belongs to a copy somewhere else.
    if RegQueryStringValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Tini', Value) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Value)) > 0) then
      RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Tini');
  end;
  if (CurUninstallStep = usPostUninstall) and DirExists(ExpandConstant('{userappdata}\Tini')) and not UninstallSilent then
    if MsgBox(ExpandConstant('{cm:RemoveSettings}'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DeleteFile(ExpandConstant('{userappdata}\Tini\settings.ini'));
      DeleteFile(ExpandConstant('{userappdata}\Tini\error.log'));
      RemoveDir(ExpandConstant('{userappdata}\Tini'));
    end;
end;
