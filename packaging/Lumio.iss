[Setup]
AppId={{CFBE98AA-8201-48BD-9F81-F18665F351B4}
AppName=Lumio
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
AppPublisher=Lumio contributors
AppPublisherURL=https://github.com/lqy007700/Lumio
AppSupportURL=https://github.com/lqy007700/Lumio/issues
AppUpdatesURL=https://github.com/lqy007700/Lumio/releases/latest
DefaultDirName={localappdata}\Programs\Lumio
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableProgramGroupPage=yes
WizardStyle=modern
SetupIconFile=..\Lumio\Assets\Lumio.ico
UninstallDisplayIcon={app}\Lumio.exe
OutputBaseFilename=Lumio-Setup-x64
OutputDir=..\artifacts\release
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
SetupMutex=LumioInstaller-CFBE98AA

[Languages]
Name: "zhCN"; MessagesFile: "..\artifacts\build-tools\ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\artifacts\package\Lumio.exe"; DestDir: "{app}"
Source: "..\artifacts\package\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\package\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Lumio"; Filename: "{app}\Lumio.exe"
Name: "{userdesktop}\Lumio"; Filename: "{app}\Lumio.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Lumio.exe"; Description: "{cm:LaunchProgram,Lumio}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Key, Command: String;
begin
  if CurUninstallStep = usPostUninstall then begin
    Key := 'Software\Microsoft\Windows\CurrentVersion\Run';
    if RegQueryStringValue(HKCU, Key, 'Lumio', Command) and
       (CompareText(Command, ExpandConstant('"{app}\Lumio.exe" --background')) = 0) then
      RegDeleteValue(HKCU, Key, 'Lumio');
  end;
end;
