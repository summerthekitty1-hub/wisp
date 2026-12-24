#define V GetEnv("WISP_VERSION")
[Setup]
AppId={{6F0B8E52-2C1D-4B1E-9E61-5B7C0D6A91F3}
AppName=Wisp
AppVersion={#V}
AppPublisher=Wisp
DefaultDirName={localappdata}\Programs\Wisp
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=Wisp-Setup
SetupIconFile=..\wisp.ico
UninstallDisplayIcon={app}\Wisp.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
ChangesAssociations=yes
[Tasks]
Name: desktop; Description: "Put an icon on the desktop"
[InstallDelete]
Type: filesandordirs; Name: "{app}\ublock"
[Files]
Source: "..\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
[Icons]
Name: "{autoprograms}\Wisp"; Filename: "{app}\Wisp.exe"
Name: "{autodesktop}\Wisp"; Filename: "{app}\Wisp.exe"; Tasks: desktop
[Registry]
Root: HKCU; Subkey: "Software\Classes\WispURL"; ValueType: string; ValueData: "Web page"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\WispURL"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\WispURL\DefaultIcon"; ValueType: string; ValueData: "{app}\Wisp.exe,0"
Root: HKCU; Subkey: "Software\Classes\WispURL\shell\open\command"; ValueType: string; ValueData: """{app}\Wisp.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp"; ValueType: string; ValueData: "Wisp"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\DefaultIcon"; ValueType: string; ValueData: "{app}\Wisp.exe,0"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\shell\open\command"; ValueType: string; ValueData: """{app}\Wisp.exe"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Wisp"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "A small, clean web browser"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\URLAssociations"; ValueType: string; ValueName: "http"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\URLAssociations"; ValueType: string; ValueName: "https"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".html"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".htm"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Wisp"; ValueData: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; Flags: uninsdeletevalue
[Run]
Filename: "{app}\Wisp.exe"; Description: "Open Wisp"; Flags: nowait postinstall skipifsilent
