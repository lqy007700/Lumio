#ifdef Lite
  #define Edition "Lite"
  #define Infix "-Lite"
#else
  #define Edition "Full"
  #define Infix ""
#endif

[Setup]
AppId={{CFBE98AA-8201-48BD-9F81-F18665F351B4}
AppName=Lumio
AppVersion={#AppVersion}
AppVerName=Lumio {#Edition} {#AppVersion}
UninstallDisplayName=Lumio {#Edition}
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
OutputBaseFilename=Lumio{#Infix}-Setup-x64
OutputDir=..\artifacts\release
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
SetupMutex=LumioInstaller-CFBE98AA
Uninstallable=not IsPortableUpdate
CreateUninstallRegKey=not IsPortableUpdate

[Languages]
Name: "zhCN"; MessagesFile: "..\artifacts\build-tools\ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

#ifdef Lite
[CustomMessages]
zhCN.RuntimeNeeded=Lumio 轻量版需要 .NET 10 桌面运行时（x64）。%n%n此电脑未能启动轻量版。你可以改用自带运行时的 Full 完整版，或安装桌面运行时后重新打开此安装包。%n%n是否打开微软官方下载页？
en.RuntimeNeeded=Lumio Lite requires the .NET 10 Desktop Runtime (x64).%n%nLite could not start. Use Lumio Full or install the Desktop Runtime and run this setup again.%n%nOpen the Microsoft download page?
#endif

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\artifacts\package\{#Edition}\Lumio.exe"; DestDir: "{app}"; Flags: replacesameversion
Source: "..\artifacts\package\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion; Check: not IsPortableUpdate
Source: "..\artifacts\package\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion; Check: not IsPortableUpdate

[Icons]
Name: "{userprograms}\Lumio"; Filename: "{app}\Lumio.exe"; Check: not IsPortableUpdate
Name: "{userdesktop}\Lumio"; Filename: "{app}\Lumio.exe"; Tasks: desktopicon; Check: not IsPortableUpdate

[Run]
Filename: "{app}\Lumio.exe"; Description: "{cm:LaunchProgram,Lumio}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Lumio.exe"; Parameters: "--updated"; Flags: nowait; Check: IsOnlineUpdate

[Code]
function IsPortableUpdate: Boolean;
begin
  Result := ExpandConstant('{param:LUMIOUPDATE|}') = 'portable';
end;

function IsOnlineUpdate: Boolean;
begin
  Result := WizardSilent and (IsPortableUpdate or (ExpandConstant('{param:LUMIOUPDATE|}') = 'installed'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if IsOnlineUpdate and not FileExists(ExpandConstant('{app}\Lumio.exe')) then
    Result := 'Lumio.exe was not found in the update directory.';
end;

#ifdef Lite
function SetEnvironmentVariable(Name, Value: String): Boolean;
  external 'SetEnvironmentVariableW@kernel32.dll stdcall';

function InitializeSetup: Boolean;
var
  Code: Integer;
  Previous: String;
begin
  ExtractTemporaryFile('Lumio.exe');
  Previous := GetEnv('DOTNET_DISABLE_GUI_ERRORS');
  SetEnvironmentVariable('DOTNET_DISABLE_GUI_ERRORS', '1');
  try
    Result := Exec(ExpandConstant('{tmp}\Lumio.exe'), '--check-runtime', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
  finally
    SetEnvironmentVariable('DOTNET_DISABLE_GUI_ERRORS', Previous);
  end;
  if not Result then begin
    Log(Format('Lumio Lite runtime check failed (%d)', [Code]));
    if not WizardSilent then
      if MsgBox(CustomMessage('RuntimeNeeded'), mbInformation, MB_YESNO) = IDYES then
        ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;
#endif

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
