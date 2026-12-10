; ImmichWindowsWallpaper: instalator dla jednego użytkownika, bez uprawnień administratora (DIST-1–4).
; Budowanie (zwykle przez build/Build-Package.ps1):
;   ISCC /DAppVersion=0.1.0 /DFileVersion=0.1.0.0 /DArch=x64 /DSourceExe=<ścieżka do .exe> /O<folder wyjściowy> installer\ImmichWindowsWallpaper.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef FileVersion
  #define FileVersion "0.0.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef SourceExe
  #error Pass /DSourceExe=<path to the published ImmichWindowsWallpaper.exe>
#endif

#define AppName "ImmichWindowsWallpaper"
#define AppExe "ImmichWindowsWallpaper.exe"
; Ten sam identyfikator co AppIdentity.AppUserModelId: powiadomienia z przyciskami (OFF-4).
#define AppUserModelId "BBarbuz.ImmichWindowsWallpaper"
; Ta sama nazwa co NotificationLinks.Scheme.
#define ProtocolScheme "immich-wallpaper"
; Ta sama nazwa co SingleInstance.MutexName.
#define AppMutexName "Local\ImmichWindowsWallpaper-3F1B6C2E-8D4A-4C7B-9E21-6A5D0F8B7C43"
#define AppGuid "8C3F2B71-5E4A-4D9B-A6C2-1F7E9D3B5A40"
#define RepoUrl "https://github.com/BBarbuz/ImmichWindowsWallpaper"

[Setup]
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=BBarbuz
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
VersionInfoVersion={#FileVersion}
VersionInfoProductVersion={#FileVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup
; DIST-1: %LOCALAPPDATA%\Programs\ImmichWindowsWallpaper, bez UAC. Stała ścieżka: aplikacja po niej rozpoznaje wersję zainstalowaną (UPD-1).
PrivilegesRequired=lowest
DefaultDirName={userpf}\{#AppName}
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
ShowLanguageDialog=no
WizardStyle=modern
SetupIconFile=..\src\ImmichWindowsWallpaper\Resources\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputBaseFilename={#AppName}-Setup-{#AppVersion}-{#Arch}
Compression=lzma2/max
SolidCompression=yes
; Windows 10 22H2 i nowsze.
MinVersion=10.0.19045
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
; DIST-3: aplikację zamyka PrepareToInstall (polecenie --exit); Restart Manager jest tylko zapasem.
CloseApplications=force
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"

[CustomMessages]
en.AutostartTask=Start {#AppName} when I sign in to Windows
pl.AutostartTask=Uruchamiaj {#AppName} razem z Windows
en.DeleteDataQuestion=Also delete the settings and cached photos of {#AppName}?%n%nChoose No to keep them in case you install it again.
pl.DeleteDataQuestion=Usunąć także ustawienia i zdjęcia z bufora aplikacji {#AppName}?%n%nWybierz Nie, żeby je zachować na wypadek ponownej instalacji.

[Tasks]
; DIST-2: autostart domyślnie włączony, ale tylko przy pierwszej instalacji: aktualizacja nie zmienia wyboru użytkownika.
Name: "autostart"; Description: "{cm:AutostartTask}"; Check: not IsUpgrade

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "{#AppExe}"; Flags: ignoreversion

[Icons]
; DIST-2: skrót w menu Start z identyfikatorem aplikacji (natywne powiadomienia, OFF-4).
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; AppUserModelID: "{#AppUserModelId}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; Tasks: autostart
; OFF-4: przyciski powiadomień uruchamiają aplikację adresem immich-wallpaper:…
Root: HKCU; Subkey: "Software\Classes\{#ProtocolScheme}"; ValueType: string; ValueName: ""; ValueData: "URL:{#AppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\{#ProtocolScheme}"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\{#ProtocolScheme}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; DIST-3: cicha aktualizacja (UPD-1, winget) uruchamia ponownie aplikację, jeśli działała.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: RestartAfterSilentInstall

[UninstallRun]
; DIST-4: zamyka aplikację i przywraca tapetę sprzed pierwszego uruchomienia.
Filename: "{app}\{#AppExe}"; Parameters: "--uninstall"; Flags: waituntilterminated runhidden; RunOnceId: "RestoreWallpaper"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

var
  AppWasRunning: Boolean;

function IsUpgrade: Boolean;
begin
  Result := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#AppGuid}}_is1');
end;

function RestartAfterSilentInstall: Boolean;
begin
  Result := WizardSilent and AppWasRunning;
end;

{ DIST-3: działająca kopia zamyka się sama (polecenie --exit przez kanał instancji), zanim pliki zostaną podmienione. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Exe: String;
  ExitCode: Integer;
begin
  Result := '';
  Exe := ExpandConstant('{app}\{#AppExe}');
  if CheckForMutexes('{#AppMutexName}') and FileExists(Exe) then
  begin
    AppWasRunning := True;
    Log('Closing the running application.');
    if not Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) or (ExitCode <> 0) then
      Log(Format('The application did not confirm closing (exit code %d); Restart Manager will close it.', [ExitCode]));
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RunValue, DataDir: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    { Autostart mógł włączyć także kreator aplikacji: usuwany, gdy wskazuje na tę instalację. }
    if RegQueryStringValue(HKCU, RunKey, '{#AppName}', RunValue)
      and (Pos(Lowercase(ExpandConstant('{app}')), Lowercase(RunValue)) > 0) then
      RegDeleteValue(HKCU, RunKey, '{#AppName}');
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    { DIST-4: dane zostają, chyba że użytkownik wybierze inaczej (w trybie cichym zawsze zostają). }
    DataDir := ExpandConstant('{localappdata}\{#AppName}');
    if (not UninstallSilent) and DirExists(DataDir)
      and (MsgBox(CustomMessage('DeleteDataQuestion'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(DataDir, True, True, True);
  end;
end;
