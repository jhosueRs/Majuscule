; Build the app first:  dotnet publish src -c Release -o publish
#define AppName "TextCase"
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{890FD6B8-BC68-452D-96C9-994EF0ECB9AB}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=TextCase
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputDir=..\dist
OutputBaseFilename=TextCaseSetup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Per-user install by default: no UAC prompt. Users can still choose "all users".
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayIcon={app}\TextCase.exe
AppMutex=TextCase.SingleInstance
CloseApplications=yes
; SignTool=...   <- sign the exe AND the installer to avoid SmartScreen warnings

[Tasks]
Name: "startup"; Description: "Start TextCase when Windows starts"; Flags: unchecked

[Files]
Source: "..\publish\TextCase.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\TextCase"; Filename: "{app}\TextCase.exe"
Name: "{group}\Uninstall TextCase"; Filename: "{uninstallexe}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "TextCase"; ValueData: """{app}\TextCase.exe"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\TextCase.exe"; Description: "Launch TextCase"; Flags: nowait postinstall skipifsilent
