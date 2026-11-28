; Build through scripts/build-release.ps1; no secrets or user data in PayloadDir.
#ifndef AppVersion
  #error AppVersion is required
#endif
#ifndef PayloadDir
  #error PayloadDir is required
#endif
#ifdef InstallerTest
  #define ProductId "SkyInsight.InstallerTest"
  #define ProductName "Sky Insight Installer Test"
#else
  #define ProductId "SkyInsight.Desktop"
  #define ProductName "Sky Insight"
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#AppVersion}
AppPublisher=Sky Insight
DefaultDirName={localappdata}\Programs\{#ProductName}
DefaultGroupName={#ProductName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.14393
OutputDir=..\dist
#ifdef InstallerTest
OutputBaseFilename=SkyInsight-{#AppVersion}-Setup-Test
#else
OutputBaseFilename=SkyInsight-{#AppVersion}-Setup
#endif
SetupIconFile=..\src\SkyInsight\Assets\SkyInsight.ico
UninstallDisplayIcon={app}\SkyInsight.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no
RestartApplications=no
AppMutex=Local\SkyInsight.Running
SetupMutex=Local\SkyInsight.Setup
Uninstallable=yes
DisableWelcomePage=no
InfoBeforeFile=install-notes.txt
VersionInfoDescription=Sky Insight — установка
VersionInfoVersion={#AppVersion}

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; Flags: unchecked

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "prerequisites\MicrosoftEdgeWebView2RuntimeInstallerX64.exe"; Flags: dontcopy

[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\SkyInsight.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\SkyInsight.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\SkyInsight.exe"; Description: "Запустить Sky Insight"; Flags: nowait postinstall skipifsilent

[Code]
var
  InstallingHandle: THandle;

function CreateMutexW(Attributes: Integer; InitialOwner: Boolean; Name: String): THandle;
  external 'CreateMutexW@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';
function CreateFileW(Name: String; Access, Share: Cardinal; Attributes: Integer; Creation, Flags: Cardinal; Template: THandle): THandle;
  external 'CreateFileW@kernel32.dll stdcall';

procedure ReleaseInstallGuard;
begin
  if InstallingHandle <> 0 then begin
    CloseHandle(InstallingHandle);
    InstallingHandle := 0;
  end;
end;

function AppIsRunning: Boolean;
var Handle: THandle; Exe: String;
begin
  Result := CheckForMutexes('Local\SkyInsight.Running');
  if Result then exit;
  // Also catch pre-0.2.8 copies in this installation directory.
  Exe := ExpandConstant('{app}\SkyInsight.exe');
  if FileExists(Exe) then begin
    Handle := CreateFileW(Exe, $C0000000, 0, 0, 3, $80, 0);
    Result := Handle = THandle(-1);
    if Handle <> THandle(-1) then CloseHandle(Handle);
  end;
end;

function RuntimeRegistered(Root: Integer; Key: String): Boolean;
var Version: String;
begin
  Result := RegQueryStringValue(Root, Key, 'pv', Version) and
    (Version <> '') and (Version <> '0.0.0.0');
end;

function HasWebView2: Boolean;
begin
  Result := RuntimeRegistered(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}') or
    RuntimeRegistered(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  if InstallingHandle = 0 then
    InstallingHandle := CreateMutexW(0, False, 'Local\SkyInsight.Installing');
  if InstallingHandle = 0 then begin
    Result := 'Не удалось заблокировать запуск приложения на время установки.';
    exit;
  end;
  if AppIsRunning then begin
    Result := 'Завершите Sky Insight через «Выход» в трее, дождитесь сохранения задач и повторите установку. Программа не будет закрыта принудительно.';
    ReleaseInstallGuard;
    exit;
  end;
  if not HasWebView2 then begin
    WizardForm.StatusLabel.Caption := 'Установка Microsoft Edge WebView2 Runtime…';
    ExtractTemporaryFile('MicrosoftEdgeWebView2RuntimeInstallerX64.exe');
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebView2RuntimeInstallerX64.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, Code) then begin
      Result := 'Не удалось запустить включённый установщик WebView2. Обратитесь к администратору.';
      ReleaseInstallGuard;
      exit;
    end;
    if not HasWebView2 then begin
      Result := 'Microsoft WebView2 не установлен (код ' + IntToStr(Code) + '). Проверьте политики Windows и повторите установку.';
      ReleaseInstallGuard;
    end;
  end;
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step = ssPostInstall then ReleaseInstallGuard;
end;

procedure DeinitializeSetup;
begin
  ReleaseInstallGuard;
end;

function InitializeUninstall: Boolean;
begin
  InstallingHandle := CreateMutexW(0, False, 'Local\SkyInsight.Installing');
  Result := (InstallingHandle <> 0) and not AppIsRunning;
  if not Result then begin
    if not UninstallSilent then MsgBox('Завершите Sky Insight через «Выход» в трее и повторите удаление. Данные и настройки сохранятся.', mbInformation, MB_OK);
    ReleaseInstallGuard;
  end;
end;

procedure DeinitializeUninstall;
begin
  ReleaseInstallGuard;
end;
