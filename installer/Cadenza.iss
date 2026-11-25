#define MyAppName "Cadenza"
#define MyAppExeName "Cadenza.exe"
#define MyAppPublisher "visualtech.dk"
#define MyAppVersion "2.5.2"
#ifndef PublishDir
#define PublishDir "..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
#define OutputDir "..\artifacts\installer"
#endif
#ifndef OutputBaseFilename
#define OutputBaseFilename "CadenzaSetup-" + MyAppVersion
#endif

[Setup]
AppId={{6D02B0C2-778E-4E9A-9E87-1C7F4E3B8026}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Cadenza
DefaultGroupName={#MyAppName}
UsePreviousGroup=no
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseFilename}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\Cadenza\Assets\Icons\Cadenza.ico
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UninstallDisplayIcon={app}\Cadenza-{#MyAppVersion}.ico
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} installer
VersionInfoCopyright=(C) 2026 Ruben Mannstaedt

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\src\Cadenza\Assets\Icons\Cadenza.ico"; DestDir: "{app}"; DestName: "Cadenza-{#MyAppVersion}.ico"; Flags: ignoreversion
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "appsettings.json,MusicLibrary.exe,MusicLibrary.dll,MusicLibrary.pdb,MusicLibrary.deps.json,MusicLibrary.runtimeconfig.json"

[InstallDelete]
Type: files; Name: "{app}\MusicLibrary-*.ico"
Type: files; Name: "{app}\Cadenza-*.ico"
Type: files; Name: "{app}\MusicLibrary.exe"
Type: files; Name: "{app}\MusicLibrary.dll"
Type: files; Name: "{app}\MusicLibrary.pdb"
Type: files; Name: "{app}\MusicLibrary.deps.json"
Type: files; Name: "{app}\MusicLibrary.runtimeconfig.json"
Type: files; Name: "{autoprograms}\Music Library\Music Library.lnk"
Type: files; Name: "{autoprograms}\Music Library\Database Setup.lnk"
Type: dirifempty; Name: "{autoprograms}\Music Library"
Type: files; Name: "{autodesktop}\Music Library.lnk"
Type: files; Name: "{app}\THIRD-PARTY-NOTICES.md"
Type: files; Name: "{app}\licenses\Apache-2.0.txt"
Type: dirifempty; Name: "{app}\licenses"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\Cadenza-{#MyAppVersion}.ico"
Name: "{group}\Database Setup"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--configure-database"; IconFilename: "{app}\Cadenza-{#MyAppVersion}.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\Cadenza-{#MyAppVersion}.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
