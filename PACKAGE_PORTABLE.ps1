param([string]$StagingRoot = '', [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not $SkipBuild) {
    & .\BUILD.ps1
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
}
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.tools\cli'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.tools\packages'
$mfspDotnet = Join-Path $PSScriptRoot '.tools\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $mfspDotnet)) { $mfspDotnet = 'dotnet' }
[xml]$project = Get-Content -LiteralPath 'src\MFSP.App\MFSP.App.csproj' -Raw
$version = $project.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$name = "FilePlayer-$version-win-x64-portable"
$releaseRoot = Join-Path $PSScriptRoot 'artifacts\releases'
New-Item -ItemType Directory -Force $releaseRoot | Out-Null
if (-not $StagingRoot) { $StagingRoot = $releaseRoot }
$destination = Join-Path $StagingRoot $name
if (Test-Path -LiteralPath $destination) { throw "Release folder already exists: $destination" }
& $mfspDotnet publish src\MFSP.App\MFSP.App.csproj -c Release -r win-x64 --self-contained true -p:Version=$version -o $destination --configfile NuGet.Config
if ($LASTEXITCODE -ne 0) { throw 'Portable publish failed.' }
Copy-Item -LiteralPath PORTABLE_README.txt -Destination (Join-Path $destination 'READ ME FIRST.txt')
$licenseDestination = Join-Path $destination 'licenses'
New-Item -ItemType Directory -Force $licenseDestination | Out-Null
Get-ChildItem -LiteralPath 'artifacts\preview\licenses' -File | Copy-Item -Destination $licenseDestination -Force
foreach ($runtime in @('microsoft.netcore.app.runtime.win-x64', 'microsoft.windowsdesktop.app.runtime.win-x64')) {
    $runtimeRoot = Join-Path $env:NUGET_PACKAGES $runtime
    $runtimeVersion = Get-ChildItem -LiteralPath $runtimeRoot -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    Get-ChildItem -LiteralPath $runtimeVersion.FullName -File | Where-Object { $_.Name -match 'LICENSE|NOTICE' } | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $licenseDestination "$runtime-$($_.Name)") -Force
    }
}
& .\GENERATE_DEMO.ps1 -DestinationRoot $destination
$archive = Join-Path $releaseRoot "$name.zip"
Compress-Archive -LiteralPath $destination -DestinationPath $archive -CompressionLevel Optimal
$hash = Get-FileHash -LiteralPath $archive -Algorithm SHA256
"$($hash.Hash)  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath "$archive.sha256.txt"
Write-Output "Portable folder: $destination"
Write-Output "Portable ZIP: $archive"



