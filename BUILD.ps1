param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.tools\cli'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.tools\packages'
$mfspDotnet = Join-Path $PSScriptRoot '.tools\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $mfspDotnet)) { $mfspDotnet = 'dotnet' }
function Invoke-MfspDotnet([string[]]$Arguments) {
    & $mfspDotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed with exit code $LASTEXITCODE" }
}
Invoke-MfspDotnet @('restore', 'src\MFSP.App\MFSP.App.csproj', '--configfile', 'NuGet.Config', '--nologo')
Invoke-MfspDotnet @('build', 'src\MFSP.App\MFSP.App.csproj', '-c', 'Release', '--no-restore', '--nologo')
if (-not $SkipTests) {
    Invoke-MfspDotnet @('restore', 'tests\MFSP.Core.Tests\MFSP.Core.Tests.csproj', '--configfile', 'NuGet.Config', '--nologo')
    Invoke-MfspDotnet @('run', '--project', 'tests\MFSP.Core.Tests\MFSP.Core.Tests.csproj', '-c', 'Release', '--no-restore')
}
Invoke-MfspDotnet @('publish', 'src\MFSP.App\MFSP.App.csproj', '-c', 'Release', '--no-restore', '--no-build', '-o', 'artifacts\preview')
& .\GENERATE_DEMO.ps1 -DestinationRoot (Join-Path $PSScriptRoot 'artifacts\preview')
New-Item -ItemType Directory -Force 'artifacts\preview\licenses' | Out-Null
Copy-Item -LiteralPath '.tools\packages\microsoft.web.webview2\1.0.4370.26\LICENSE.txt' -Destination 'artifacts\preview\licenses\WebView2-LICENSE.txt' -Force
Copy-Item -LiteralPath '.tools\packages\microsoft.web.webview2\1.0.4370.26\NOTICE.txt' -Destination 'artifacts\preview\licenses\WebView2-NOTICE.txt' -Force
Write-Output 'Ready: artifacts\preview\FilePlayer.exe'
