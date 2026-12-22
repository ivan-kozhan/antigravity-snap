# Build Screen Snip Windows Installer (Inno Setup) and portable .zip
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

function Step($msg) { Write-Host "==> $msg" -ForegroundColor Cyan }

# 1. Build app into dist\screen-snip
& (Join-Path $repo 'scripts\build.ps1')
if ($LASTEXITCODE -ne 0) { throw 'scripts\build.ps1 failed' }

$pluginMeta = Get-Content (Join-Path $repo 'plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$version = $pluginMeta.version

# 2. Locate Inno Setup 6 compiler (ISCC.exe)
$iscc = @(
    (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
    'C:\Program Files\Inno Setup 6\ISCC.exe',
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if (-not $iscc) {
    Write-Host 'Inno Setup 6 (ISCC.exe) not found.' -ForegroundColor Red
    Write-Host 'Install it with: winget install --id JRSoftware.InnoSetup -e' -ForegroundColor Yellow
    exit 1
}

# 3. Compile Inno Setup installer
Step "compile ScreenSnip-Setup-v$version.exe"
& $iscc "/DAppVersion=$version" (Join-Path $repo 'installer\ScreenSnip.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed' }

$installerPath = Join-Path $repo "dist\ScreenSnip-Setup-v$version.exe"
if (-not (Test-Path $installerPath)) {
    throw "Expected installer not found: $installerPath"
}

# Optional Authenticode signing hook (e.g. $env:SIGN_CMD = 'signtool sign /fd SHA256 ...')
if ($env:SIGN_CMD) {
    Step 'sign installer'
    & cmd.exe /c "$env:SIGN_CMD `"$installerPath`""
    if ($LASTEXITCODE -ne 0) { throw 'Signing failed' }
}

# 4. Build portable zip
$zipPath = Join-Path $repo "dist\screen-snip-v$version-windows.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Step "create screen-snip-v$version-windows.zip"
Compress-Archive -Path (Join-Path $repo 'dist\screen-snip\*') -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host ''
Write-Host "Installer: $installerPath" -ForegroundColor Green
Write-Host "Portable:  $zipPath" -ForegroundColor Green
