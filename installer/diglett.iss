#define V GetEnv("WISP_VERSION")
[Setup]
AppId={{6F0B8E52-2C1D-4B1E-9E61-5B7C0D6A91F3}
AppName=Diglett
AppVersion={#V}
AppPublisher=Diglett
DefaultDirName={localappdata}\Programs\Diglett
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=Diglett-Setup
SetupIconFile=..\diglett.ico
UninstallDisplayIcon={app}\Diglett.exe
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
[Files]
Source: "..\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
[Icons]
Name: "{autoprograms}\Diglett"; Filename: "{app}\Diglett.exe"
Name: "{autodesktop}\Diglett"; Filename: "{app}\Diglett.exe"; Tasks: desktop
[Registry]
Root: HKCU; Subkey: "Software\Classes\WispURL"; ValueType: string; ValueData: "Web page"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\WispURL"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\WispURL\DefaultIcon"; ValueType: string; ValueData: "{app}\Diglett.exe,0"
Root: HKCU; Subkey: "Software\Classes\WispURL\shell\open\command"; ValueType: string; ValueData: """{app}\Diglett.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp"; ValueType: string; ValueData: "Diglett"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\DefaultIcon"; ValueType: string; ValueData: "{app}\Diglett.exe,0"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\shell\open\command"; ValueType: string; ValueData: """{app}\Diglett.exe"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Diglett"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "A small, clean web browser"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\URLAssociations"; ValueType: string; ValueName: "http"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\URLAssociations"; ValueType: string; ValueName: "https"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".html"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Wisp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".htm"; ValueData: "WispURL"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Wisp"; ValueData: "Software\Clients\StartMenuInternet\Wisp\Capabilities"; Flags: uninsdeletevalue
[Run]
Filename: "{app}\Diglett.exe"; Description: "Open Diglett"; Flags: nowait postinstall skipifsilent

[Code]
// Windows can't replace a program that is running, so Diglett is closed first: politely, and after a few seconds for sure
function Running: Boolean;
var R: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'), '/C tasklist /FI "IMAGENAME eq Diglett.exe" /NH | find /I "Diglett.exe"', '', SW_HIDE, ewWaitUntilTerminated, R) and (R = 0);
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
var R, I: Integer;
begin
  Result := '';
  if not Running then Exit;
  if not WizardSilent then
    if MsgBox('Diglett is open. Setup will close it now to update it.' + #13#10 + 'Finish any downloads or anything you were typing first.', mbInformation, MB_OKCANCEL) <> IDOK then begin
      Result := 'Close Diglett when you are ready, then run Setup again.'; Exit;
    end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Diglett.exe', '', SW_HIDE, ewWaitUntilTerminated, R);
  for I := 1 to 8 do if Running then Sleep(500);
  if Running then Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Diglett.exe', '', SW_HIDE, ewWaitUntilTerminated, R);
  for I := 1 to 20 do if Running then Sleep(500);
  Sleep(700);
  if Running then Result := 'Diglett could not be closed. End it in Task Manager, then run Setup again.';
end;
