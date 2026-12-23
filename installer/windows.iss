; Inno Setup script. Build: ISCC /DAppVersion=1.2.3 /DPublishDir=<dir with the published app> /DOutDir=<dir> installer\windows.iss
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef PublishDir
  #error PublishDir is not defined
#endif
#ifndef OutDir
  #define OutDir "."
#endif

[Setup]
AppId={{6F0B8C1E-4D3A-4B7E-9C52-1A8E7D5B3F90}
AppName=Marstek Monitor
AppVersion={#AppVersion}
AppPublisher=Marstek Monitor
AppPublisherURL=https://github.com/kholodniakruslan/marstek-monitor
; Per user: no administrator rights, installs to %LOCALAPPDATA%\Programs\Marstek Monitor
PrivilegesRequired=lowest
DefaultDirName={autopf}\Marstek Monitor
DefaultGroupName=Marstek Monitor
DisableProgramGroupPage=yes
DisableDirPage=auto
UninstallDisplayIcon={app}\MarstekMonitor.exe
OutputDir={#OutDir}
OutputBaseFilename=MarstekMonitor-win-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AppVersion}

[Languages]
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Marstek Monitor"; Filename: "{app}\MarstekMonitor.exe"

[Run]
; Normal install: offer to start. Silent install (an update started by the app): start the new version at once.
Filename: "{app}\MarstekMonitor.exe"; Description: "{cm:LaunchProgram,Marstek Monitor}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\MarstekMonitor.exe"; Flags: nowait; Check: WizardSilent
