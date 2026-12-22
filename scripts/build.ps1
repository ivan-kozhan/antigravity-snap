# Build Screen Snip from source into dist\screen-snip
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$out = Join-Path $repo 'dist\screen-snip'
Set-Location $repo

function Step($msg) { Write-Host "==> $msg" -ForegroundColor Cyan }

# 1. Check tools
if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
    throw 'Node.js not found. Please install Node.js 18+ from https://nodejs.org'
}
$csc = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw '.NET Framework 4 compiler csc.exe not found' }

# Read version metadata from plugin.json
$pluginMeta = Get-Content (Join-Path $repo 'plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$appVersion = $pluginMeta.version
$appProduct = if ($pluginMeta.displayName) { $pluginMeta.displayName } else { 'Screen Snip' }

# Ensure icon exists
$iconPath = Join-Path $repo 'assets\logo.ico'
if (-not (Test-Path $iconPath)) {
    Step 'generate assets\logo.ico'
    & (Join-Path $repo 'scripts\generate-icon.ps1') -OutPath $iconPath
}

# 2. Install npm dependencies if missing
if (-not (Test-Path (Join-Path $repo 'node_modules'))) {
    Step 'npm install'
    & npm.cmd install --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
}

# 3. Prepare output directory
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$out\bin", "$out\server", "$out\ui\dist" | Out-Null

# 4. Generate temporary AssemblyInfo.cs with version metadata
$asmInfoPath = Join-Path $env:TEMP ("ScreenSnip_AssemblyInfo_" + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.cs')
$asmInfo = @"
using System.Reflection;
[assembly: AssemblyTitle("$appProduct")]
[assembly: AssemblyProduct("$appProduct")]
[assembly: AssemblyVersion("$appVersion.0")]
[assembly: AssemblyFileVersion("$appVersion.0")]
"@
[System.IO.File]::WriteAllText($asmInfoPath, $asmInfo, (New-Object System.Text.UTF8Encoding($false)))

try {
    # 5. Compile native binaries
    Step 'compile bin\snip-capture.exe'
    $captureSources = @(Get-ChildItem "$repo\src\capture\*.cs" | ForEach-Object { $_.FullName })
    $captureSources += $asmInfoPath
    & $csc /nologo /optimize+ /target:winexe "/win32icon:$iconPath" "/out:$out\bin\snip-capture.exe" `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll $captureSources
    if ($LASTEXITCODE -ne 0) { throw 'compile snip-capture.exe failed' }

    Step 'compile ScreenSnip.exe'
    & $csc /nologo /optimize+ /target:winexe "/win32icon:$iconPath" "/out:$out\ScreenSnip.exe" `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
        "$repo\src\SnipHotkey.cs" "$repo\src\IntegrationsManager.cs" "$repo\src\IntegrationsDialog.cs" $asmInfoPath
    if ($LASTEXITCODE -ne 0) { throw 'compile ScreenSnip.exe failed' }
}
finally {
    if (Test-Path $asmInfoPath) { Remove-Item $asmInfoPath -Force -ErrorAction SilentlyContinue }
}

# 6. Build side-panel UI
Step 'build UI'
& node ui/build.mjs
if ($LASTEXITCODE -ne 0) { throw 'UI build failed' }
Copy-Item "$repo\ui\dist\app.html" "$out\ui\dist\app.html" -Force

# 7. Bundle MCP server into one file (no node_modules needed at runtime)
Step 'bundle MCP server'
& node "$repo\node_modules\esbuild\bin\esbuild" "$repo\server\index.mjs" --bundle --platform=node --format=esm --target=node18 `
    "--outfile=$out\server\index.mjs" `
    "--banner:js=import { createRequire as __cr } from 'node:module'; const require = __cr(import.meta.url);"
if ($LASTEXITCODE -ne 0) { throw 'server bundle failed' }

# 8. Copy static files
Step 'copy files'
foreach ($f in @('plugin.json', 'mcp_config.json', 'README.md', 'LICENSE')) {
    Copy-Item "$repo\$f" "$out\$f" -Force
}
Copy-Item "$repo\skills" "$out\skills" -Recurse -Force
Copy-Item "$repo\assets" "$out\assets" -Recurse -Force
Copy-Item "$repo\scripts\install.ps1" "$out\install.ps1" -Force
Copy-Item "$repo\scripts\uninstall.ps1" "$out\uninstall.ps1" -Force
Copy-Item "$repo\install.cmd" "$out\install.cmd" -Force
Copy-Item "$repo\uninstall.cmd" "$out\uninstall.cmd" -Force
Copy-Item "$repo\start-standalone.cmd" "$out\start-standalone.cmd" -Force

Write-Host ''
Write-Host "Build done: $out (v$appVersion)" -ForegroundColor Green
