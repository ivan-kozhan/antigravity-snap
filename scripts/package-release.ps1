# Build and zip a ready-to-install release package
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
& (Join-Path $repo 'scripts\build.ps1')

$version = (Get-Content (Join-Path $repo 'plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json).version
$zip = Join-Path $repo "dist\screen-snip-v$version-windows.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $repo 'dist\screen-snip') -DestinationPath $zip
Write-Host "Release zip: $zip" -ForegroundColor Green
