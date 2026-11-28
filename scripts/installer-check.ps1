param([string]$Version='0.2.8')
$ErrorActionPreference='Stop'
$taskRoot=Split-Path -Parent $PSScriptRoot
$setup=Join-Path $taskRoot ('dist\SkyInsight-'+$Version+'-Setup-Test.exe')
$target=Join-Path $taskRoot ('dist\installer-test-'+[guid]::NewGuid().ToString('N'))
$log=$target+'.log'
$script:ObservedInstallGuard=$false
function Invoke-TestSetup {
    $process=Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-','/NOICONS',('/DIR="'+$target+'"'),('/LOG="'+$log+'"')) -WindowStyle Hidden -PassThru
    while(!$process.WaitForExit(20)){
        [System.Threading.Mutex]$observed=$null
        if([System.Threading.Mutex]::TryOpenExisting('Local\SkyInsight.Installing',[ref]$observed)){
            $script:ObservedInstallGuard=$true;$observed.Dispose()
        }
    }
    return $process.ExitCode
}
if(!(Test-Path -LiteralPath $setup)){throw 'Сначала соберите -InstallerTest; production AppId в тесте не используется.'}
# A running application must reject setup, without terminating the application.
$guard=[System.Threading.Mutex]::new($false,'Local\SkyInsight.Running')
try {
    if((Invoke-TestSetup) -eq 0){throw 'Installer ignored running application mutex.'}
    if(Test-Path -LiteralPath (Join-Path $target 'SkyInsight.exe')){throw 'Blocked installer wrote application files.'}
} finally { $guard.Dispose() }
if((Invoke-TestSetup) -ne 0){throw ('Test install failed. See '+$log)}
$exe=Join-Path $target 'SkyInsight.exe'
if(!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath (Join-Path $target 'Web\index.html'))){throw 'Missing application payload.'}
if((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -ne $Version){throw 'Installed application version differs from requested release.'}
$published=Join-Path $taskRoot ('dist\SkyInsight-'+$Version+'\SkyInsight.exe')
if((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath $published).Hash){throw 'Installed application differs from published executable.'}
if(Test-Path -LiteralPath (Join-Path $target 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe')){throw 'Temporary prerequisite left in app directory.'}
$sentinel=Join-Path $target 'unmanaged-fixture.txt';[IO.File]::WriteAllText($sentinel,'Synthetic file: retain on uninstall.')
# Older releases lack RunningMutex. An exclusive file lock must still block update.
$locked=[IO.File]::Open($exe,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
try { if((Invoke-TestSetup) -eq 0){throw 'Installer ignored locked executable.'} } finally { $locked.Dispose() }
if((Invoke-TestSetup) -ne 0){throw 'Reinstall failed after releasing application lock.'}
$uninstall=Join-Path $target 'unins000.exe'
$guard=[System.Threading.Mutex]::new($false,'Local\SkyInsight.Running')
try {
    $process=Start-Process -FilePath $uninstall -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -WindowStyle Hidden -Wait -PassThru
    if(!(Test-Path -LiteralPath $exe)){throw 'Uninstaller ignored running application.'}
} finally { $guard.Dispose() }
$process=Start-Process -FilePath $uninstall -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -WindowStyle Hidden -Wait -PassThru
if($process.ExitCode -ne 0 -or (Test-Path -LiteralPath $exe)){throw 'Test uninstall failed.'}
if(!(Test-Path -LiteralPath $sentinel)){throw 'Uninstaller deleted unmanaged data.'}
if(Test-Path -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SkyInsight.InstallerTest_is1'){throw 'Test uninstall registration retained.'}
if(!$script:ObservedInstallGuard){throw 'Installer did not expose its install guard during file changes.'}
Write-Output 'Installer: running mutex, installed payload, locked old executable, reinstall, guarded uninstall and retained unmanaged file OK.'
Write-Output ('Isolated test location/log: '+$target)
