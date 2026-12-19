# Regenerates AmigaPcbExplorer/Assets/amigapcb-data.zip from the sibling
# amigapcb-data folder so the board data is bundled into the exe.
# Run after changing the data:  pwsh -File AmigaPcbExplorer/tools/embed-data.ps1
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..\amigapcb-data")).Path
$assets = (Resolve-Path (Join-Path $PSScriptRoot "..\Assets")).Path
$zipPath = Join-Path $assets "amigapcb-data.zip"

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

$fs = [System.IO.File]::Open($zipPath, [System.IO.FileMode]::Create)
$zip = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem $root -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($root.Length + 1).Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $_.FullName, $rel, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally {
    $zip.Dispose()
    $fs.Dispose()
}
"{0}  {1:N0} bytes" -f $zipPath, (Get-Item $zipPath).Length