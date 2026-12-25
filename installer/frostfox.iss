#define V GetEnv("WISP_VERSION")
[Setup]
AppId={{6F0B8E52-2C1D-4B1E-9E61-5B7C0D6A91F3}
AppName=Frostfox
AppVersion={#V}
AppPublisher=Frostfox
DefaultDirName={localappdata}\Programs\Frostfox
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=Frostfox-Setup
SetupIconFile=..\frostfox.ico
UninstallDisplayIcon={app}\Frostfox.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=no
ChangesAssociations=yes
[Tasks]
Name: desktop; Description: "Put an icon on the desktop"
[InstallDelete]
Type: filesandordirs; Name: "{app}\ublock"
Type: files; Name: "{app}\Wisp.exe"
Type: files; Name: "{app}\Wisp.exe.config"
Type: files; Name: "{autoprograms}\Wisp.lnk"
Type: files; Name: "{autodesktop}\Wisp.lnk"
Type: files; Name: "{app}\Diglett.exe"
Type: files; Name: "{app}\Diglett.exe.config"
Type: files; Name: "{autoprograms}\Diglett.lnk"
Type: files; Name: "{autodesktop}\Diglett.lnk"
[Files]
Source: "..\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
[Icons]
Name: "{autoprograms}\Frostfox"; Filename: "{app}\Frostfox.exe"
Name: "{autodesktop}\Frostfox"; Filename: "{app}\Frostfox.exe"; Tasks: desktop
[Registry]
Root: HKCU; Subkey: "Software\Classes\WispURL"; ValueType: string; ValueData: "Web page"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\WispURL"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\WispURL\DefaultIcon"; ValueType: string; ValueData: "{app}\Frostfox.exe,0"
Root: HKCU; Subkey: "Software\Classes\WispURL\shell\open\command"; ValueType: string; ValueData: """{app}\Frostfox.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp"; ValueType: string; ValueData: "Frostfox"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\DefaultIcon"; ValueType: string; ValueData: "{app}\Frostfox.exe,0"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\shell\open\command"; ValueType: string; ValueData: """{app}\Frostfox.exe"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Frostfox"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "A small, clean web browser"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\URLAssociations"; ValueType: string; ValueName: "http"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\URLAssociations"; ValueType: string; ValueName: "https"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".html"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".htm"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Wisp"; ValueData: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; Flags: uninsdeletevalue
[Run]
Filename: "{app}\Frostfox.exe"; Description: "Open Frostfox"; Flags: nowait postinstall skipifsilent

[Code]
// Windows can't replace a program that is running, so Frostfox is closed first: politely, and after a few seconds for sure
function Running: Boolean;
var R: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'), '/C tasklist /NH | findstr /I /B "Frostfox.exe Diglett.exe Wisp.exe"', '', SW_HIDE, ewWaitUntilTerminated, R) and (R = 0);
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
var R, I: Integer;
begin
  Result := '';
  if not Running then Exit;
  if not WizardSilent then
    if MsgBox('Frostfox is open. Setup will close it now to update it.' + #13#10 + 'Finish any downloads or anything you were typing first.', mbInformation, MB_OKCANCEL) <> IDOK then begin
      Result := 'Close Frostfox when you are ready, then run Setup again.'; Exit;
    end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Frostfox.exe /IM Diglett.exe /IM Wisp.exe', '', SW_HIDE, ewWaitUntilTerminated, R);
  for I := 1 to 24 do if Running then Sleep(500);
  if Running then Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Frostfox.exe /IM Diglett.exe /IM Wisp.exe', '', SW_HIDE, ewWaitUntilTerminated, R);
  for I := 1 to 20 do if Running then Sleep(500);
  Sleep(1500);
  if Running then Result := 'Frostfox could not be closed. End it in Task Manager, then run Setup again.';
end;
