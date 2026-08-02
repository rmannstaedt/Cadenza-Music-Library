#define MyAppName "Music Library"
#define MyAppExeName "MusicLibrary.exe"
#define MyAppPublisher "visualtech.dk"
#define MyAppVersion "2.4.1"
#ifndef PublishDir
#define PublishDir "..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
#define OutputDir "..\artifacts\installer"
#endif
#ifndef OutputBaseFilename
#define OutputBaseFilename "MusicLibrarySetup-" + MyAppVersion
#endif

[Setup]
AppId={{6D02B0C2-778E-4E9A-9E87-1C7F4E3B8026}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Music Library
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseFilename}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\Assets\Icons\MusicLibrary.ico
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UninstallDisplayIcon={app}\MusicLibrary-{#MyAppVersion}.ico
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} installer
VersionInfoCopyright=(C) 2026 Ruben Mannstaedt

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\Assets\Icons\MusicLibrary.ico"; DestDir: "{app}"; DestName: "MusicLibrary-{#MyAppVersion}.ico"; Flags: ignoreversion
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "appsettings.json"

[InstallDelete]
Type: files; Name: "{app}\MusicLibrary-*.ico"
Type: files; Name: "{app}\THIRD-PARTY-NOTICES.md"
Type: files; Name: "{app}\licenses\Apache-2.0.txt"
Type: dirifempty; Name: "{app}\licenses"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\MusicLibrary-{#MyAppVersion}.ico"
Name: "{group}\Database Setup"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--configure-database"; IconFilename: "{app}\MusicLibrary-{#MyAppVersion}.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\MusicLibrary-{#MyAppVersion}.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
