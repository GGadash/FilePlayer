param(
    [Parameter(Mandatory = $true)][string]$DestinationRoot,
    [string]$SourceRoot = (Join-Path $PSScriptRoot 'Files')
)

$ErrorActionPreference = 'Stop'
$destination = [IO.Path]::GetFullPath($DestinationRoot)
$source = [IO.Path]::GetFullPath($SourceRoot)
if (-not (Test-Path -LiteralPath $source -PathType Container)) { throw "Sample source folder was not found: $source" }
if ([IO.Path]::GetPathRoot($destination).TrimEnd('\') -eq $destination.TrimEnd('\')) { throw "Refusing to create a demo at a drive root: $destination" }

New-Item -ItemType Directory -Force -Path $destination | Out-Null
$demoFolder = Join-Path $destination 'Demo'
$mediaFolder = Join-Path $demoFolder 'Media'
if (Test-Path -LiteralPath $demoFolder) { Remove-Item -LiteralPath $demoFolder -Recurse -Force }
New-Item -ItemType Directory -Force -Path $mediaFolder | Out-Null

$audio = @('.m4a', '.mp3', '.wav', '.wma', '.aac', '.flac', '.ogg', '.opus', '.aif', '.aiff', '.ac3')
$video = @('.mp4', '.m4v', '.wmv', '.avi', '.mov', '.mkv', '.webm', '.mpeg', '.mpg', '.m2ts', '.mts', '.ts', '.3gp', '.3g2', '.ogv', '.flv')
$image = @('.jpg', '.jpeg', '.jfif', '.png', '.bmp', '.tif', '.tiff', '.gif', '.ico', '.wdp', '.jxr', '.heic', '.heif', '.webp', '.avif')
$supported = $audio + $video + $image + @('.pdf', '.html', '.htm', '.xhtml', '.url', '.ppt', '.pptx', '.pps', '.ppsx', '.docx', '.xlsx', '.txt', '.text', '.md', '.markdown')
$files = @(Get-ChildItem -LiteralPath $source -File | Sort-Object Name)
if ($files.Count -eq 0) { throw "No sample files were found in: $source" }

$items = foreach ($file in $files) {
    Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $mediaFolder $file.Name) -Force
    $extension = $file.Extension.ToLowerInvariant()
    if ($extension -notin $supported) {
        Write-Warning "Copied unsupported sample without adding it to the playlist: $($file.Name)"
        continue
    }
    $seconds = if ($extension -eq '.pdf') { 8 } elseif ($extension -in @('.html', '.htm', '.xhtml', '.url')) { 20 } else { 10 }
    @{ Id = [guid]::NewGuid().ToString(); Path = "Media/$($file.Name)"; Seconds = $seconds; PlayUntilEnd = ($extension -in ($audio + $video)); Enabled = $true }
}
if (@($items).Count -eq 0) { throw 'No supported sample files were available to create the bundled playlist.' }
@{ Version = 1; Name = 'FilePlayer bundled sample playlist'; Items = @($items) } |
    ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $demoFolder 'Demo.mfsp.json') -Encoding utf8
Write-Output "Bundled $($files.Count) current file(s); playlist contains $(@($items).Count) supported item(s)."
