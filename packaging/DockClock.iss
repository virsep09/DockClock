; DockClock installer script (Inno Setup 6/7)
; Build: ..\pack.ps1   (or run ISCC.exe /DAppVersion=1.0.0 DockClock.iss directly)

#define AppName "飞智底座时钟"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppPublisher "DockClock"
#define AppExe "DockClock.exe"

[Setup]
AppId={{5C3E9A17-7B4D-4A62-9F31-8E2C5D7A1B04}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://github.com/virsep09/DockClock
AppSupportURL=https://github.com/virsep09/DockClock/issues
AppUpdatesURL=https://github.com/virsep09/DockClock/releases
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} 安装程序
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\DockClock
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=no
AllowNoIcons=yes
UninstallFilesDir={app}\uninstall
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
#if FileExists(AddBackslash(CompilerPath) + "Languages\ChineseSimplified.isl")
Name: "chs"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#elif FileExists(AddBackslash(CompilerPath) + "Languages\Unofficial\ChineseSimplified.isl")
Name: "chs"; MessagesFile: "compiler:Languages\Unofficial\ChineseSimplified.isl"
#else
Name: "en"; MessagesFile: "compiler:Default.isl"
#endif

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加快捷方式："; Flags: checkedonce

[Files]
Source: "..\DockClock.build.exe"; DestDir: "{app}"; DestName: "{#AppExe}"; Flags: ignoreversion restartreplace
Source: "..\app.ico"; DestDir: "{app}"; Flags: ignoreversion
; The launcher lives inside {app} but is marked uninsneveruninstall; it deletes the
; remaining folder itself after Inno's uninstaller exits, avoiding a locked file.
Source: "..\DockClockUninstall.exe"; DestDir: "{app}"; Flags: ignoreversion uninsneveruninstall

; Old versions kept their uninstaller in the application root; move it out of sight.
[InstallDelete]
Type: files; Name: "{app}\unins000.exe"
Type: files; Name: "{app}\unins000.dat"
Type: files; Name: "{app}\unins000.msg"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; IconFilename: "{app}\app.ico"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon
Name: "{group}\卸载{#AppName}"; Filename: "{app}\DockClockUninstall.exe"; IconFilename: "{app}\app.ico"

[Run]
Filename: "{app}\{#AppExe}"; Description: "现在启动{#AppName}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = 'FlydigiDockClock';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{5C3E9A17-7B4D-4A62-9F31-8E2C5D7A1B04}_is1';

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Result := '';
  if CheckForMutexes('FlydigiDockClock_Single') then
  begin
    if MsgBox('检测到飞智底座时钟正在运行。' + #13#10 + #13#10 +
              '安装程序需要先关闭它。是否立即关闭并继续安装？',
              mbConfirmation, MB_YESNO) = IDYES then
    begin
      Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM DockClock.exe /F', '',
           SW_HIDE, ewWaitUntilTerminated, ResultCode);
      Sleep(800);
      if CheckForMutexes('FlydigiDockClock_Single') then
        Result := '无法关闭正在运行的飞智底座时钟，请手动退出后重试。';
    end
    else
      Result := '安装已取消：请先退出飞智底座时钟。';
  end;
end;

// Inno writes the Add/Remove Programs entry during installation. Override its
// uninstall command after setup so Windows always goes through our TEMP-safe launcher.
procedure CurStepChanged(CurStep: TSetupStep);
var
  RootKey: Integer;
  Launcher: String;
begin
  if CurStep = ssDone then
  begin
    if IsAdminInstallMode then RootKey := HKEY_LOCAL_MACHINE
    else RootKey := HKEY_CURRENT_USER;
    Launcher := ExpandConstant('{app}\DockClockUninstall.exe');
    try
      RegWriteStringValue(RootKey, UninstallKey, 'UninstallString', '"' + Launcher + '"');
      RegWriteStringValue(RootKey, UninstallKey, 'QuietUninstallString', '"' + Launcher + '" /SILENT');
      RegWriteStringValue(RootKey, UninstallKey, 'InstallLocation', ExpandConstant('{app}'));
      RegWriteStringValue(RootKey, UninstallKey, 'DisplayIcon', ExpandConstant('{app}\app.ico'));
    except
    end;
  end;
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
