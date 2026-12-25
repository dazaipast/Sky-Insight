; Running совпадает с DeploymentGuard.RunningMutex.
; Installing совпадает с DeploymentGuard.InstallingMutex и отпускается до запуска программы.
; Setup только не даёт запустить второй установщик.

#define AppVersion "0.2.10"
#define PublishDir "..\release\publish"
#define WebViewInstaller "prerequisites\MicrosoftEdgeWebView2RuntimeInstallerX64.exe"

[Setup]
AppId={{A7C3E1B4-9F2D-4C6A-8B15-6D0E4F2A91C3}
AppName=Sky Insight
AppVersion={#AppVersion}
AppPublisher=Sky Insight
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=Sky Insight
DefaultDirName={localappdata}\Programs\Sky Insight
DefaultGroupName=Sky Insight
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
CloseApplications=no
RestartApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=SkyInsight-{#AppVersion}-Setup
SetupIconFile=..\src\SkyInsight\Assets\SkyInsight.ico
UninstallDisplayIcon={app}\SkyInsight.exe
UninstallDisplayName=Sky Insight
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
ShowLanguageDialog=no
LicenseFile=agreement.txt
AppMutex=Local\SkyInsight.Running
SetupMutex=Local\SkyInsight.Setup
AllowNoIcons=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Messages]
WizardLicense=Пользовательское соглашение
LicenseLabel3=Ознакомьтесь с пользовательским соглашением. Для продолжения установки необходимо принять его условия.
LicenseAccepted=Я &принимаю условия соглашения
LicenseNotAccepted=Я &не принимаю условия соглашения
SetupAppRunningError=Sky Insight сейчас работает.%n%nЗакройте его через «Выход» в трее, затем нажмите «ОК». «Отмена» прервёт установку.

[Files]
Source: "..\release\setup-ui\SkyInsight.SetupUi.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\release\setup-ui\SkyInsight.SetupUi.exe"; Flags: dontcopy
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#WebViewInstaller}"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{autoprograms}\Sky Insight"; Filename: "{app}\SkyInsight.exe"
Name: "{autodesktop}\Sky Insight"; Filename: "{app}\SkyInsight.exe"

[Run]
Filename: "{app}\SkyInsight.exe"; Description: "Запустить Sky Insight"; Flags: nowait postinstall skipifsilent

[Code]
var
  InstallingMutex: THandle;

function CreateMutex(lpMutexAttributes: Cardinal; bInitialOwner: Boolean; lpName: String): THandle;
  external 'CreateMutexW@kernel32.dll stdcall';
function CloseHandle(hObject: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';
function GetCurrentProcessId: Cardinal;
  external 'GetCurrentProcessId@kernel32.dll stdcall';

procedure HoldInstalling;
begin
  if InstallingMutex = 0 then
    InstallingMutex := CreateMutex(0, False, 'Local\SkyInsight.Installing');
end;

procedure ReleaseInstalling;
begin
  if InstallingMutex <> 0 then
  begin
    CloseHandle(InstallingMutex);
    InstallingMutex := 0;
  end;
end;

function InitializeSetup: Boolean;
var
  Code: Integer;
  Dir, Source, Dest, Args: String;
begin
  HoldInstalling;
  if WizardSilent or (ExpandConstant('{param:SKIPUI|0}') = '1') then begin
    Result := True;
    Exit;
  end;
  ExtractTemporaryFile('SkyInsight.SetupUi.exe');
  Dir := ExpandConstant('{%TEMP}\SkyInsight-SetupUi');
  ForceDirectories(Dir);
  Source := ExpandConstant('{tmp}\SkyInsight.SetupUi.exe');
  Dest := Dir + '\SkyInsight.SetupUi.exe';
  CopyFile(Source, Dest, False);
  Args := '/parent=' + IntToStr(GetCurrentProcessId()) + ' /setup="' + ExpandConstant('{srcexe}') + '"';
  if not Exec(Dest, Args, Dir, SW_SHOWNORMAL, ewNoWait, Code) then
    MsgBox('Не удалось открыть окно установки.', mbError, MB_OK);
  Result := False;
end;

procedure DeinitializeSetup;
begin
  ReleaseInstalling;
end;

function SwitchPresent(const Name: String): Boolean;
begin
  Result := ExpandConstant('{param:' + Name + '|missing}') <> 'missing';
end;

function InitializeUninstall: Boolean;
var
  Code: Integer;
  Dir, Source, Dest, Args: String;
begin
  HoldInstalling;
  if SwitchPresent('VERYSILENT') or SwitchPresent('SILENT') or (ExpandConstant('{param:SKIPUI|0}') = '1') then begin
    Result := True;
    Exit;
  end;
  Source := ExpandConstant('{app}\SkyInsight.SetupUi.exe');
  if not FileExists(Source) then begin
    Result := True;
    Exit;
  end;
  Dir := ExpandConstant('{%TEMP}\SkyInsight-SetupUi');
  ForceDirectories(Dir);
  Dest := Dir + '\SkyInsight.SetupUi.exe';
  if not CopyFile(Source, Dest, False) then begin
    Result := True;
    Exit;
  end;
  Args := '/uninstall /parent=' + IntToStr(GetCurrentProcessId()) + ' /setup="' + ExpandConstant('{uninstallexe}') + '"';
  if not Exec(Dest, Args, Dir, SW_SHOWNORMAL, ewNoWait, Code) then
    MsgBox('Не удалось открыть окно удаления.', mbError, MB_OK);
  Result := False;
end;

procedure DeinitializeUninstall;
begin
  ReleaseInstalling;
end;

function WebView2Ready: Boolean;
var
  Version: String;
begin
  Result := False;
  if RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) then
    Result := (Version <> '') and (Version <> '0.0.0.0');
  if (not Result) and RegQueryStringValue(HKLM, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) then
    Result := (Version <> '') and (Version <> '0.0.0.0');
  if (not Result) and RegQueryStringValue(HKCU, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) then
    Result := (Version <> '') and (Version <> '0.0.0.0');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  if not WebView2Ready then
  begin
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebView2RuntimeInstallerX64.exe'), '/silent /install', '', SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode) then
      MsgBox('Не удалось запустить установку WebView2.', mbError, MB_OK)
    else if (ResultCode <> 0) and (ResultCode <> 3010) then
      MsgBox('Компонент WebView2 не установился (код ' + IntToStr(ResultCode) + '). Sky Insight откроется после того, как этот компонент будет установлен.', mbError, MB_OK);
  end;
  {Отпустить до страницы «Готово»: иначе запуск в конце видит незавершённую установку и сразу закрывается.}
  ReleaseInstalling;
end;
