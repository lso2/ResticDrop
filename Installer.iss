; ResticDrop one-click installer script for Inno Setup (https://jrsoftware.org/isinfo.php).
;
; This produces a single ResticDropSetup.exe. ResticDrop writes only to
; %APPDATA%\ResticDrop and never needs elevation, so the installer runs without
; administrator rights (PrivilegesRequired=lowest). It installs the executable,
; creates a Start menu shortcut and an optional desktop shortcut, and launches
; the app. Uninstall leaves the saved connection settings in place.
;
; To build: build ResticDrop.sln in Visual Studio, then open this file in Inno
; Setup and press Compile. Either configuration works.

#define MyAppName "ResticDrop"
#define MyAppVersion "2.2.0"
#define MyAppPublisher "PlexPixel"
#define MyAppExe "ResticDrop.exe"

; Visual Studio opens on Debug, so take whichever configuration built.
#ifexist "ResticDrop\bin\x64\Release\ResticDrop.exe"
  #define SrcExe "ResticDrop\bin\x64\Release\ResticDrop.exe"
#else
  #define SrcExe "ResticDrop\bin\x64\Debug\ResticDrop.exe"
#endif

[Setup]
AppId={{9D4E2F18-7A63-4C05-B1E9-2F8A6D3C4B70}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\{#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputBaseFilename=ResticDropSetup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; Setup continues only after the license is accepted.
LicenseFile=LICENSE
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SrcExe}"; DestDir: "{app}"; Flags: ignoreversion
; The license is installed with the program.
Source: "LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Comment: "Drag and drop upload queue for restic"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Comment: "Drag and drop upload queue for restic"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "Launch ResticDrop"; Flags: nowait postinstall skipifsilent

[Code]
// The license page opens with nothing agreed to, on a first install and on an upgrade.
procedure InitializeWizard;
begin
  WizardForm.LicenseNotAcceptedRadio.Checked := True;
end;

{ restic is not bundled. Without it on PATH every transfer fails at the moment it
  starts, which reads as a broken app rather than a missing dependency, so the
  check happens here where it can be explained. }
function InitializeSetup(): Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  if not Exec('cmd.exe', '/c where restic', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
  begin
    if MsgBox('restic.exe was not found on your PATH.' + #13#10#13#10 +
              'ResticDrop runs restic to do the uploading, so transfers will fail until it is installed.' + #13#10#13#10 +
              'Install anyway?', mbConfirmation, MB_YESNO) = IDNO then
      Result := False;
  end;
end;
