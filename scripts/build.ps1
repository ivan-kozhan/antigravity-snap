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

# 2. Install npm dependencies
Step 'npm install'
& npm.cmd install --no-audit --no-fund
if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }

# 3. Prepare output directory
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$out\bin", "$out\server", "$out\ui\dist" | Out-Null

# 4. Compile native helpers
Step 'compile snip-capture.exe'
$captureSources = Get-ChildItem "$repo\src\capture\*.cs" | ForEach-Object { $_.FullName }
& $csc /nologo /optimize+ /target:winexe "/out:$out\bin\snip-capture.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll $captureSources
if ($LASTEXITCODE -ne 0) { throw 'compile snip-capture.exe failed' }

Step 'compile snip-hotkey.exe'
& $csc /nologo /optimize+ /target:winexe "/out:$out\bin\snip-hotkey.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$repo\src\SnipHotkey.cs"
if ($LASTEXITCODE -ne 0) { throw 'compile snip-hotkey.exe failed' }

# 5. Build side-panel UI
Step 'build UI'
& node ui/build.mjs
if ($LASTEXITCODE -ne 0) { throw 'UI build failed' }
Copy-Item "$repo\ui\dist\app.html" "$out\ui\dist\app.html" -Force

# 6. Bundle MCP server into one file (no node_modules needed at runtime)
Step 'bundle MCP server'
& node "$repo\node_modules\esbuild\bin\esbuild" "$repo\server\index.mjs" --bundle --platform=node --format=esm --target=node18 `
    "--outfile=$out\server\index.mjs" `
    "--banner:js=import { createRequire as __cr } from 'node:module'; const require = __cr(import.meta.url);"
if ($LASTEXITCODE -ne 0) { throw 'server bundle failed' }

# 7. Copy static files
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
Write-Host "Build done: $out" -ForegroundColor Green
