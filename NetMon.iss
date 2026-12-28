; NetMon installer (Inno Setup 6).
; Build:  build-installer.ps1  (publishes self-contained win-x64, then compiles this)
; Manual: dotnet publish app\NetMon.App\NetMon.App.csproj -c Release -r win-x64 --self-contained true -o publish
;         ISCC NetMon.iss
; Version: override with  /DMyAppVersion=1.2.3  — otherwise matches <Version> in
; app\NetMon.App\NetMon.App.csproj (1.0.0). Keep the two in sync.
; No auto-update in v1: manual install/upgrade only (ADR 0006).

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#define MyAppName "NetMon"
#define MyAppPublisher "NetMon"
#define MyAppExeName "NetMon.App.exe"
; Stable identity: upgrades/uninstalls match on AppId, not on the install folder.
#define MyAppId "{{A3F5C81E-4B27-4E1D-9C6A-2D8F0B5E7A41}}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Per-user install (no UAC): the app's start-with-Windows entry is HKCU, and
; settings/history live under %LocalAppData%\NetMon, so admin rights buy nothing.
PrivilegesRequired=lowest
OutputDir=output
OutputBaseFilename=NetMon-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; A previous instance may be tray-only (no visible window), so CloseApplications
; alone is not enough — CurStepChanged below also kills it before files land.
CloseApplications=yes
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}

[Tasks]
Name: "startup"; Description: "Start NetMon with Windows"; GroupDescription: "Startup:"; Flags: checkedonce

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; Start Menu entry (spec story 21) + uninstall entry.
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"

[Registry]
; Same value the app writes itself (StartupRegistry: HKCU ...\Run, "NetMon",
; quoted exe + --minimized). Only when the startup task is ticked; the app's
; Settings toggle can change it afterwards. Removed on uninstall.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; \
  ValueName: "NetMon"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; \
  Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: postinstall nowait

[Code]
procedure KillRunningApp;
var
  ResultCode: Integer;
begin
  // Tray-only instances have no window for CloseApplications to find. Failure
  // (not running, or already gone) is fine — just proceed.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM {#MyAppExeName} /F',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    KillRunningApp;
end;
