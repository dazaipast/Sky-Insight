; Имена мьютексов совпадают с DeploymentGuard.cs.
; Running держит открытое приложение. Installing держит сам установщик.

#define AppVersion "0.2.8"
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
AppMutex=Local\SkyInsight.Running
SetupMutex=Local\SkyInsight.Installing
AllowNoIcons=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Messages]
SetupAppRunningError=Sky Insight сейчас работает.%n%nЗакройте его через «Выход» в трее, затем нажмите «ОК». «Отмена» прервёт установку.

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#WebViewInstaller}"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{autoprograms}\Sky Insight"; Filename: "{app}\SkyInsight.exe"

[Run]
Filename: "{app}\SkyInsight.exe"; Description: "Запустить Sky Insight"; Flags: nowait postinstall skipifsilent

[Code]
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
  if (CurStep <> ssPostInstall) or WebView2Ready then Exit;
  if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebView2RuntimeInstallerX64.exe'), '/silent /install', '', SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode) then
  begin
    MsgBox('Не удалось запустить установку WebView2.', mbError, MB_OK);
    Exit;
  end;
  if (ResultCode <> 0) and (ResultCode <> 3010) then
    MsgBox('Компонент WebView2 не установился (код ' + IntToStr(ResultCode) + '). Sky Insight откроется после того, как этот компонент будет установлен.', mbError, MB_OK);
end;
