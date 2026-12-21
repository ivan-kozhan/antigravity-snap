# Build and zip a ready-to-install release package
# 构建并打包免编译安装包（上传到 GitHub Releases）
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
& (Join-Path $repo 'scripts\build.ps1')

$version = (Get-Content (Join-Path $repo 'plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json).version
$zip = Join-Path $repo "dist\screen-snip-v$version-windows.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $repo 'dist\screen-snip') -DestinationPath $zip
Write-Host "打包完成 / Release zip: $zip" -ForegroundColor Green
