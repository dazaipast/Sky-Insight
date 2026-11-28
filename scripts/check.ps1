param([string]$DotNet='dotnet',[switch]$Browser,[switch]$Native,[switch]$Scale,[string]$FfmpegDirectory='')
$ErrorActionPreference='Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
 & $DotNet build src/SkyInsight/SkyInsight.csproj -c Release
 if($LASTEXITCODE -ne 0){throw 'Build failed'}
 $checks=@('Adapters','Connections','Analysis','IdAnalysis','TextRoles','Audio','CredentialStore','Directory','Regulations','References','Pipeline','Reports','Deployment','Instance','Access','Retention')
 if($Scale){$checks+='Scale'}
 if($FfmpegDirectory){
  $FfmpegDirectory=(Resolve-Path -LiteralPath $FfmpegDirectory).Path
  foreach($binary in @('ffmpeg.exe','ffprobe.exe')){
   if(!(Test-Path -LiteralPath (Join-Path $FfmpegDirectory $binary) -PathType Leaf)){throw "Missing FFmpeg test binary: $binary"}
  }
  $previousFfmpeg=$env:SKY_FFMPEG_BIN
  try {
   $env:SKY_FFMPEG_BIN=$FfmpegDirectory
   & $DotNet run --project tests/Audio.Real.Check -c Release
   if($LASTEXITCODE -ne 0){throw 'Real FFmpeg check failed'}
  } finally {$env:SKY_FFMPEG_BIN=$previousFfmpeg}
 }
 foreach($check in $checks){
  Write-Output "Checking $check"
  & $DotNet run --project "tests/$check.Check" -c Release
  if($LASTEXITCODE -ne 0){throw "Check failed: $check"}
 }
 & node tests/UI.Check.cjs
 if($LASTEXITCODE -ne 0){throw 'UI regression failed'}
 if($Browser){& node tests/Browser.Check.cjs;if($LASTEXITCODE -ne 0){throw 'Browser check failed'}}
 if($Native){$env:SKY_DOTNET=(Get-Command $DotNet).Source;& node tests/Native.Check.cjs;if($LASTEXITCODE -ne 0){throw 'Native check failed'}}
} finally {Pop-Location}


