#ifndef AppSourceDir
  #error AppSourceDir must point to the Release application output directory.
#endif

#ifndef AppVersion
  #define AppVersion "0.1.2"
#endif

#ifndef RepositoryRoot
  #error RepositoryRoot must point to the repository root.
#endif

#define AppName "Whiteboard"

[Setup]
AppId={{C904ECF1-7335-4E37-9A49-8254AD88269F}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=ltpara
DefaultDirName={localappdata}\Programs\Whiteboard
DefaultGroupName=Whiteboard
DisableProgramGroupPage=yes
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\Whiteboard.App.exe
OutputBaseFilename=Whiteboard-Setup-win-x64-{#AppVersion}
SetupLogging=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
PrivilegesRequired=lowest
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
ChangesEnvironment=no
ChangesAssociations=yes
CloseApplications=yes
AppMutex=Local\ltpara.Whiteboard.App

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式："; Flags: unchecked
Name: "associate"; Description: "将 .wboard 文件关联到 Whiteboard"; GroupDescription: "文件关联："; Flags: unchecked

[Files]
Source: "{#AppSourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.xml,*.lib,*.a,Models\Translation\en-zh\onnx\*.onnx,Models\Translation\zh-en\onnx\*.onnx"
Source: "{#AppSourceDir}\Models\Translation\en-zh\onnx\*.onnx"; DestDir: "{app}\Models\Translation\en-zh\onnx"; Flags: ignoreversion nocompression
Source: "{#AppSourceDir}\Models\Translation\zh-en\onnx\*.onnx"; DestDir: "{app}\Models\Translation\zh-en\onnx"; Flags: ignoreversion nocompression
Source: "{#RepositoryRoot}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#RepositoryRoot}\docs\快速开始.md"; DestDir: "{app}"; DestName: "快速开始.md"; Flags: ignoreversion
Source: "{#RepositoryRoot}\docs\AI教室模块集成.md"; DestDir: "{app}\docs"; Flags: ignoreversion

[Registry]
Root: HKCU; Subkey: "Software\Classes\.wboard"; ValueType: string; ValueName: ""; ValueData: "ltpara.Whiteboard.Courseware"; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\ltpara.Whiteboard.Courseware"; ValueType: string; ValueName: ""; ValueData: "Whiteboard 课件"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\ltpara.Whiteboard.Courseware\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\Whiteboard.App.exe,0"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\ltpara.Whiteboard.Courseware\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Whiteboard.App.exe"" ""%1"""; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "ltpara Whiteboard"; ValueData: "Software\ltpara\Whiteboard\Capabilities"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\ltpara\Whiteboard\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Whiteboard"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\ltpara\Whiteboard\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Windows classroom whiteboard editor"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\ltpara\Whiteboard\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\Whiteboard.App.exe,0"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\ltpara\Whiteboard\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wboard"; ValueData: "ltpara.Whiteboard.Courseware"; Flags: uninsdeletekey; Tasks: associate

[Icons]
Name: "{group}\Whiteboard"; Filename: "{app}\Whiteboard.App.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Whiteboard"; Filename: "{app}\Whiteboard.App.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Whiteboard.App.exe"; Description: "{cm:LaunchProgram,Whiteboard}"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent

[Code]
const
  SHCNE_ASSOCCHANGED = $08000000;
  SHCNF_IDLIST = $0000;

procedure SHChangeNotify(wEventId, uFlags, dwItem1, dwItem2: Integer);
  external 'SHChangeNotify@shell32.dll stdcall';

var
  CapturedWboardBackup: Boolean;
  CapturedWboardKeyExists: Cardinal;
  CapturedWboardValueExists: Cardinal;
  CapturedWboardAssociation: string;

function IsProcessRunning(const ExeName: string): Boolean;
var
  WbemLocator: Variant;
  WMIService: Variant;
  ProcessList: Variant;
begin
  Result := False;
  try
    WbemLocator := CreateOleObject('WbemScripting.SWbemLocator');
    WMIService := WbemLocator.ConnectServer('localhost', 'root\CIMV2');
    ProcessList := WMIService.ExecQuery(
      'SELECT Name FROM Win32_Process WHERE Name = ''' + ExeName + '''');
    Result := (not VarIsNull(ProcessList)) and (ProcessList.Count > 0);
  except
    Result := False;
  end;
end;

function GetRunningAppProcess(): string;
begin
  if IsProcessRunning('Whiteboard.App.exe') then
    Result := 'Whiteboard.App.exe'
  else if IsProcessRunning('ClassroomAi.ConsoleHost.exe') then
    Result := 'ClassroomAi.ConsoleHost.exe'
  else if IsProcessRunning('TeachingBoard.Host.exe') then
    Result := 'TeachingBoard.Host.exe'
  else
    Result := '';
end;

function InitializeSetup(): Boolean;
var
  NetRelease: Cardinal;
begin
  Result := True;
  CapturedWboardBackup := False;
  if (not RegQueryDWordValue(HKLM64,
      'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', NetRelease)) or
      (NetRelease < 528040) then
  begin
    MsgBox('.NET Framework 4.8 未安装或版本过低。请先更新 Windows，再运行安装程序。',
      mbCriticalError, MB_OK);
    Result := False;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  RunningProcess: string;
begin
  Result := '';
  RunningProcess := GetRunningAppProcess();
  if RunningProcess <> '' then
    Result := '检测到 Whiteboard 或其后台助手进程（' + RunningProcess +
      '）正在运行。请先关闭 Whiteboard 后再重试安装。';
end;

function InitializeUninstall(): Boolean;
var
  RunningProcess: string;
begin
  Result := True;
  RunningProcess := GetRunningAppProcess();
  if RunningProcess <> '' then
  begin
    if not UninstallSilent then
      MsgBox('检测到 Whiteboard 或其后台助手进程（' + RunningProcess +
        '）正在运行。请先关闭 Whiteboard 后再重试卸载。', mbCriticalError, MB_OK);
    Result := False;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  BackupKey: string;
  AssociationBackupExists: Cardinal;
begin
  BackupKey := 'Software\ltpara\Whiteboard\Installer';

  if (CurStep = ssInstall) and WizardIsTaskSelected('associate') then
  begin
    CapturedWboardBackup := False;
    // Keep the association saved by the first installation across upgrades.
    if RegQueryDWordValue(HKCU, BackupKey, 'PreviousWboardKeyExists', AssociationBackupExists) then
      Exit;

    if RegKeyExists(HKCU, 'Software\Classes\.wboard') then
      CapturedWboardKeyExists := 1
    else
      CapturedWboardKeyExists := 0;

    if RegQueryStringValue(HKCU, 'Software\Classes\.wboard', '', CapturedWboardAssociation) then
      CapturedWboardValueExists := 1
    else
    begin
      CapturedWboardValueExists := 0;
      CapturedWboardAssociation := '';
    end;
    CapturedWboardBackup := True;
    Exit;
  end;

  if (CurStep = ssPostInstall) and CapturedWboardBackup then
  begin
    RegWriteDWordValue(HKCU, BackupKey, 'PreviousWboardKeyExists', CapturedWboardKeyExists);
    RegWriteDWordValue(HKCU, BackupKey, 'PreviousWboardAssociationExists', CapturedWboardValueExists);
    if CapturedWboardValueExists = 1 then
      RegWriteStringValue(HKCU, BackupKey, 'PreviousWboardAssociation', CapturedWboardAssociation)
    else
      RegDeleteValue(HKCU, BackupKey, 'PreviousWboardAssociation');
    CapturedWboardBackup := False;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  BackupKey: string;
  AssociationKeyPreviouslyExisted: Cardinal;
  AssociationPreviouslyExisted: Cardinal;
  PreviousAssociation: string;
  CurrentAssociation: string;
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;

  BackupKey := 'Software\ltpara\Whiteboard\Installer';
  if RegQueryDWordValue(HKCU, BackupKey, 'PreviousWboardAssociationExists', AssociationPreviouslyExisted) and
      RegQueryDWordValue(HKCU, BackupKey, 'PreviousWboardKeyExists', AssociationKeyPreviouslyExisted) then
  begin
    if RegQueryStringValue(HKCU, 'Software\Classes\.wboard', '', CurrentAssociation) and
        (CompareText(CurrentAssociation, 'ltpara.Whiteboard.Courseware') = 0) then
    begin
      if (AssociationPreviouslyExisted = 1) and
          RegQueryStringValue(HKCU, BackupKey, 'PreviousWboardAssociation', PreviousAssociation) then
        RegWriteStringValue(HKCU, 'Software\Classes\.wboard', '', PreviousAssociation)
      else
        RegDeleteValue(HKCU, 'Software\Classes\.wboard', '');

      if (AssociationKeyPreviouslyExisted = 0) then
        RegDeleteKeyIfEmpty(HKCU, 'Software\Classes\.wboard');

      SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, 0, 0);
    end;

    RegDeleteValue(HKCU, BackupKey, 'PreviousWboardAssociation');
    RegDeleteValue(HKCU, BackupKey, 'PreviousWboardAssociationExists');
    RegDeleteValue(HKCU, BackupKey, 'PreviousWboardKeyExists');
    RegDeleteKeyIfEmpty(HKCU, BackupKey);
    RegDeleteKeyIfEmpty(HKCU, 'Software\ltpara\Whiteboard');
    RegDeleteKeyIfEmpty(HKCU, 'Software\ltpara');
  end;
end;
