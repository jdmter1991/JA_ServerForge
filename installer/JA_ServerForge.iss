; Inno Setup 6 script for JA_ServerForge (Windows x64).
; Build: build/publish.sh <version> win-x64, then  iscc /DAppVersion=<version> installer/JA_ServerForge.iss
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{6C1F3B0E-4F2A-4E2B-9D3A-1A5F0C7E2B91}
AppName=JA_ServerForge
AppVersion={#AppVersion}
AppPublisher=JA_ServerForge contributors
DefaultDirName={localappdata}\Programs\JA_ServerForge
DefaultGroupName=JA_ServerForge
DisableProgramGroupPage=yes
; installs for the current user only, no administrator rights
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts
OutputBaseFilename=JA_ServerForge-{#AppVersion}-setup
SetupIconFile=..\src\JA_ServerForge.App\Assets\app.ico
UninstallDisplayIcon={app}\JA_ServerForge.exe
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "..\artifacts\publish\win-x64\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\JA_ServerForge"; Filename: "{app}\JA_ServerForge.exe"
Name: "{group}\Documentation"; Filename: "{app}\README.md"
Name: "{userdesktop}\JA_ServerForge"; Filename: "{app}\JA_ServerForge.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Run]
Filename: "{app}\JA_ServerForge.exe"; Description: "Start JA_ServerForge"; Flags: nowait postinstall skipifsilent

; The data folder (%APPDATA%\JA_ServerForge) is left in place on uninstall: it holds the user's servers and backups.
