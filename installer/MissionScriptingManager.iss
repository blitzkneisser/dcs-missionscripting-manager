; Inno Setup 6 script for MissionScripting Manager. Built by tools\package.ps1 (build.cmd setup / GitHub Actions):
;   ISCC /DMyAppVersion=1.2.0 /DStageDir=<dist\stage\MissionScriptingManager> installer\MissionScriptingManager.iss
; Per-user install without admin rights. Uninstall and upgrades keep settings.ini, backup\, blocks.state,
; update.log and every block file (shipped blocks are installed only if missing and never uninstalled).

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif
#ifndef StageDir
  #define StageDir "..\dist\stage\MissionScriptingManager"
#endif
#define MyAppName "MissionScripting Manager"
#define MyAppExe "MissionScriptingManager.exe"
#define MyAppUrl "https://github.com/blitzkneisser/dcs-missionscripting-manager"

[Setup]
AppId={{95EE46FC-22FE-4E81-93A4-4F2722B988FB}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=blitzkneisser
AppCopyright=Copyright (c) 2026 blitzkneisser, MIT License
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases
VersionInfoVersion={#MyAppVersion}
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\MissionScriptingManager
DisableDirPage=auto
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
SetupIconFile=..\app.ico
OutputDir=..\dist
OutputBaseFilename=MissionScriptingManager-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#StageDir}\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "{#StageDir}\shipped.state"; DestDir: "{app}"; Flags: ignoreversion
; blocks: never overwrite (the app updates untouched ones itself) and never remove (may be edited by the user)
Source: "{#StageDir}\blocks\*.lua"; DestDir: "{app}\blocks"; Flags: onlyifdoesntexist uninsneveruninstall

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; files the app creates itself and that are safe to drop; settings.ini, backup\, blocks\ and blocks.state stay
Type: files; Name: "{app}\{#MyAppExe}.old"
Type: files; Name: "{app}\{#MyAppExe}.new"
Type: files; Name: "{app}\remote.state"
