; DockClock installer script (Inno Setup 6/7)
; Build: ..\pack.ps1   (or run ISCC.exe DockClock.iss directly)

#define AppName "飞智底座时钟"
#define AppVersion "1.0"
#define AppPublisher "DockClock"
#define AppExe "DockClock.exe"

[Setup]
AppId={{5C3E9A17-7B4D-4A62-9F31-8E2C5D7A1B04}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
VersionInfoVersion=1.0.0.0
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} 安装程序
VersionInfoProductName={#AppName}
DefaultDirName={localappdata}\Programs\DockClock
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=no
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=DockClock-Setup-{#AppVersion}
SetupIconFile=..\app.ico
UninstallDisplayIcon={app}\app.ico
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "chs"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加快捷方式："; Flags: checkedonce

[Files]
Source: "..\DockClock.build.exe"; DestDir: "{app}"; DestName: "{#AppExe}"; Flags: ignoreversion restartreplace
Source: "..\app.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; IconFilename: "{app}\app.ico"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon
Name: "{group}\卸载{#AppName}"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "现在启动{#AppName}"; Flags: nowait postinstall skipifsilent

; Uninstalling removes the whole installation folder, including settings and logs
; that the program created at runtime.
[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = 'FlydigiDockClock';

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes('FlydigiDockClock_Single') then
    Result := '检测到飞智底座时钟正在运行，请先右键通知区域图标退出程序，再继续安装。';
end;

// Runs before the uninstaller touches any file: refuse to continue while the app is up.
function InitializeUninstall(): Boolean;
begin
  Result := True;
  if CheckForMutexes('FlydigiDockClock_Single') then
  begin
    MsgBox('飞智底座时钟正在运行。' + #13#10 + #13#10 +
           '请先在系统托盘右键时钟图标，选择“退出程序”，再重新运行卸载。',
           mbError, MB_OK);
    Result := False;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, RunValue);
  end;
end;
