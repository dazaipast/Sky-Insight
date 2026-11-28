param(
 [string]$DotNet='dotnet',
 [Parameter(Mandatory=$true)][string]$Compiler,
 [Parameter(Mandatory=$true)][string]$FfmpegDirectory,
 [Parameter(Mandatory=$true)][string]$FfmpegSourcesArchive,
 [Parameter(Mandatory=$true)][string]$WebViewInstaller
)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path -Parent $PSScriptRoot
foreach($inputPath in @($Compiler,$FfmpegDirectory,$FfmpegSourcesArchive,$WebViewInstaller)){if(!(Test-Path -LiteralPath $inputPath)){throw "Missing build input: $inputPath"}}
$Compiler=(Resolve-Path -LiteralPath $Compiler).Path
$FfmpegDirectory=(Resolve-Path -LiteralPath $FfmpegDirectory).Path
$FfmpegSourcesArchive=(Resolve-Path -LiteralPath $FfmpegSourcesArchive).Path
$WebViewInstaller=(Resolve-Path -LiteralPath $WebViewInstaller).Path
$DotNet=(Get-Command $DotNet -ErrorAction Stop).Source
$ffmpeg=Join-Path $FfmpegDirectory 'bin/ffmpeg.exe'
$ffprobe=Join-Path $FfmpegDirectory 'bin/ffprobe.exe'
$license=Join-Path $FfmpegDirectory 'LICENSE.txt'
foreach($requiredFile in @($Compiler,$ffmpeg,$ffprobe,$license,$FfmpegSourcesArchive,$WebViewInstaller)){
 if(!(Test-Path -LiteralPath $requiredFile -PathType Leaf) -or (Get-Item -LiteralPath $requiredFile).Length -eq 0){throw "Required nonempty build file: $requiredFile"}
}
$configuration=(& $ffmpeg -buildconf 2>&1 | Out-String)
if($LASTEXITCODE -ne 0 -or $configuration -match '--enable-(gpl|nonfree)'){throw 'This packaging workflow requires a working LGPL build without GPL/nonfree options'}
$signature=Get-AuthenticodeSignature -LiteralPath $WebViewInstaller
if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation'){throw 'WebView2 signature is not valid'}
Push-Location $taskRoot
try {
 [xml]$project=Get-Content src/SkyInsight/SkyInsight.csproj
 $version=$project.Project.PropertyGroup.Version
 $publish=Join-Path $taskRoot 'release/publish'
 if(Test-Path -LiteralPath $publish){throw 'release/publish already exists; use a fresh staging checkout to avoid mixing builds'}
 & $DotNet publish src/SkyInsight/SkyInsight.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $publish
 if($LASTEXITCODE -ne 0){throw 'Publish failed'}
 & $DotNet publish src/SkyInsight.Setup/SkyInsight.Setup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o release/setup-ui
 if($LASTEXITCODE -ne 0){throw 'Setup UI publish failed'}

 Copy-Item -Path (Join-Path $FfmpegDirectory 'bin/*') -Destination $publish
 $notices=Join-Path $publish 'ThirdParty/FFmpeg';New-Item -ItemType Directory -Force $notices | Out-Null
 Copy-Item -LiteralPath $license -Destination (Join-Path $notices 'LICENSE.txt')
 Copy-Item -LiteralPath $FfmpegSourcesArchive -Destination (Join-Path $notices (Split-Path -Leaf $FfmpegSourcesArchive))
 $configuration | Set-Content (Join-Path $notices 'build-configuration.txt')
 $binaryFiles=Get-ChildItem -LiteralPath (Join-Path $FfmpegDirectory 'bin') -File
 $hashes=@($binaryFiles | ForEach-Object {Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256})
 $hashes+=Get-FileHash -LiteralPath $license,$FfmpegSourcesArchive -Algorithm SHA256
 $hashes | Select-Object Hash,@{n='File';e={Split-Path -Leaf $_.Path}} | ConvertTo-Json | Set-Content (Join-Path $notices 'SHA256.json')
 New-Item -ItemType Directory -Force installer/prerequisites | Out-Null
 Copy-Item -LiteralPath $WebViewInstaller -Destination installer/prerequisites/MicrosoftEdgeWebView2RuntimeInstallerX64.exe
 Copy-Item -LiteralPath src/README.md -Destination (Join-Path $publish 'README.md')
 & $Compiler installer/SkyInsight.iss
 if($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
 Get-FileHash -LiteralPath "release/SkyInsight-$version-Setup.exe" -Algorithm SHA256
} finally {Pop-Location}
