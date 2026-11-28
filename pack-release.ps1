# Builds SRRFastLoad in Release and packs it as release\SRRFastLoad-<version>.zip
# with the layout BepInEx\plugins\SRRFastLoad.dll (extract into the game folder).
param([string]$GamePath = "C:\School of Dragons 1")

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet build -c Release -p:GamePath="$GamePath" -p:DeployToGame=false
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

$version = ([xml](Get-Content SRRFastLoad.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$zip = Join-Path $PSScriptRoot "release\SRRFastLoad-$version.zip"
New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
if (Test-Path $zip) { Remove-Item $zip -Force }

# Build the zip by hand: Compress-Archive in Windows PowerShell 5.1 writes "\" into entry
# names, which some extractors do not treat as folders.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$files = [ordered]@{
    "BepInEx/plugins/SRRFastLoad.dll" = "bin\Release\net48\SRRFastLoad.dll"
    "README.md" = "README.md"
    "LICENSE"   = "LICENSE"
}
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($entry in $files.Keys) {
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $PSScriptRoot $files[$entry]), $entry)
    }
} finally { $archive.Dispose() }
Write-Host "Created $zip"
