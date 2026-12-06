; ID6 Mode Tray installer (Inno Setup 6).
; Built by ModeTray\scripts\publish-release.ps1, which passes AppVersion, SourceDir, OutputDir and AssetsDir.
; Per-user install: no administrator rights, files go to %LOCALAPPDATA%\Programs\ID6 Mode Tray.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\artifacts\ID6ModeTray"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\artifacts"
#endif
#ifndef AssetsDir
  #define AssetsDir "..\assets"
#endif

#define AppName "ID6 Mode Tray"
#define AppExe "ID6ModeTray.exe"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
#define RunValue "ID6ModeTray"

[Setup]
AppId={{7D7E829B-951E-4BE2-A694-B1B857C08A94}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=ID6 Mode Tray (unofficial)
AppPublisherURL=https://github.com/BeetMan/id6-mode-tray
AppSupportURL=https://github.com/BeetMan/id6-mode-tray/issues
AppUpdatesURL=https://github.com/BeetMan/id6-mode-tray/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#OutputDir}
OutputBaseFilename=ID6ModeTray-{#AppVersion}-setup
SetupIconFile={#AssetsDir}\id6-mode.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
ShowLanguageDialog=no
; The running tray is stopped in PrepareToInstall instead of through Restart Manager,
; because it has no visible top-level window to close.
CloseApplications=no

[Languages]
Name: "chs"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
chs.AutoStart=登录 Windows 时自动启动托盘
en.AutoStart=Start the tray when I sign in to Windows
chs.RuntimeMissing=没有检测到 .NET 10 桌面运行时（Microsoft.WindowsDesktop.App 10.x），ID6 Mode Tray 需要它才能运行。%n%n选「是」打开下载页面并继续安装，选「否」直接继续安装，选「取消」退出安装。
en.RuntimeMissing=The .NET 10 Desktop Runtime (Microsoft.WindowsDesktop.App 10.x) was not found. ID6 Mode Tray needs it to run.%n%nYes opens the download page and continues, No continues without it, Cancel quits setup.

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.log,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Same value the app's own "开机自启动" setting writes, so the two stay in sync.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#RunValue}"; ValueData: """{app}\{#AppExe}"""; Tasks: autostart

[UninstallDelete]
; The app writes its diagnostic log next to the exe; settings in %LOCALAPPDATA%\ID6ModeTray are kept.
Type: files; Name: "{app}\ID6ModeTray.log"

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
function DesktopRuntime10Installed(): Boolean;
var
  FindRec: TFindRec;
  Root: String;
begin
  Result := False;
  Root := GetEnv('DOTNET_ROOT');
  if (Root <> '') and FindFirst(AddBackslash(Root) + 'shared\Microsoft.WindowsDesktop.App\10.*', FindRec) then
  begin
    FindClose(FindRec);
    Result := True;
    exit;
  end;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec) then
  begin
    FindClose(FindRec);
    Result := True;
  end;
end;

function InitializeSetup(): Boolean;
var
  Answer: Integer;
  ErrorCode: Integer;
begin
  Result := True;
  if DesktopRuntime10Installed() then
    exit;
  Log('.NET 10 Desktop Runtime not found.');
  if WizardSilent() then
    exit;
  Answer := MsgBox(CustomMessage('RuntimeMissing'), mbConfirmation, MB_YESNOCANCEL);
  if Answer = IDCANCEL then
    Result := False
  else if Answer = IDYES then
    ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
end;

procedure StopRunningTray();
var
  ResultCode: Integer;
begin
  { Only one tray instance can run (it holds a mutex), so stop it before files are replaced or removed. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningTray();
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  { Unticking the start-up task also turns off a start-up entry left by an earlier (zip) copy. }
  if (CurStep = ssPostInstall) and not WizardIsTaskSelected('autostart') then
    RegDeleteValue(HKEY_CURRENT_USER, '{#RunKey}', '{#RunValue}');
end;

function InitializeUninstall(): Boolean;
begin
  StopRunningTray();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  { Remove the start-up entry if it points at this installation (it may have been set by the app). }
  if (CurUninstallStep = usPostUninstall) and
     RegQueryStringValue(HKEY_CURRENT_USER, '{#RunKey}', '{#RunValue}', Command) and
     (Pos(Lowercase(ExpandConstant('{app}')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKEY_CURRENT_USER, '{#RunKey}', '{#RunValue}');
end;
