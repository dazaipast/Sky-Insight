param(
    [string]$DotNet = "$env:LOCALAPPDATA\SkyInsight\dotnet\dotnet.exe",
    [string]$Compiler = '',
    [switch]$InstallerTest
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
Push-Location $taskRoot
try {
    if(!$Compiler){$Compiler=Join-Path $taskRoot 'tools\InnoSetup\ISCC.exe'}
    if(!(Test-Path -LiteralPath $DotNet)){throw 'Укажите путь к .NET 10 SDK через -DotNet.'}
    if(!(Test-Path -LiteralPath $Compiler)){throw 'Укажите путь к Inno Setup ISCC.exe через -Compiler.'}
    [xml]$project=Get-Content -LiteralPath src/SkyInsight/SkyInsight.csproj
    $version=$project.Project.PropertyGroup.Version | Select-Object -First 1
    if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Некорректная версия проекта.'}
    $manifest=Get-Content -Raw -LiteralPath installer/prerequisites/manifest.json | ConvertFrom-Json
    $runtime=Join-Path $taskRoot ('installer\prerequisites\'+$manifest.webView2.file)
    if(!(Test-Path -LiteralPath $runtime)){throw 'Нет полного установщика WebView2. См. installer/README.md.'}
    if((Get-FileHash -LiteralPath $runtime -Algorithm SHA256).Hash -ne $manifest.webView2.sha256){throw 'Контрольная сумма WebView2 не совпала.'}
    $signature=Get-AuthenticodeSignature -LiteralPath $runtime
    if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch [regex]::Escape($manifest.webView2.signer)){throw 'Цифровая подпись WebView2 не подтверждена.'}
    $payload=Join-Path $taskRoot ('dist\SkyInsight-'+$version)
    & $DotNet publish src/SkyInsight/SkyInsight.csproj --no-restore --disable-build-servers -c Release -r win-x64 --self-contained true -p:UseSharedCompilation=false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o $payload
    if($LASTEXITCODE -ne 0){throw 'Сборка приложения завершилась ошибкой.'}
    Copy-Item -LiteralPath src/README.md -Destination (Join-Path $payload 'README.md')
    $compilerArgs=@('/Qp',('/DAppVersion='+$version),('/DPayloadDir='+$payload))
    if($InstallerTest){$compilerArgs+='/DInstallerTest=1'}
    & $Compiler @compilerArgs installer/SkyInsight.iss
    if($LASTEXITCODE -ne 0){throw 'Сборка установщика завершилась ошибкой.'}
    if(!$InstallerTest){
        $zip=Join-Path $taskRoot ('dist\SkyInsight-'+$version+'.zip')
        Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $zip -Force
        $setup=Join-Path $taskRoot ('dist\SkyInsight-'+$version+'-Setup.exe')
        $hashes=@(Get-FileHash -LiteralPath $setup,$zip -Algorithm SHA256) | ForEach-Object { $_.Hash+'  '+(Split-Path -Leaf $_.Path) }
        $hashes | Set-Content -LiteralPath (Join-Path $taskRoot ('dist\SkyInsight-'+$version+'-SHA256.txt')) -Encoding utf8
    }
} finally { Pop-Location }
