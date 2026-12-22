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
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw '.NET SDK not found. Please install .NET 10 SDK from https://dotnet.microsoft.com'
}

# Read version metadata from plugin.json
$pluginMeta = Get-Content (Join-Path $repo 'plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$appVersion = $pluginMeta.version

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

# 4. Publish WPF .NET projects
Step 'publish bin\snip-capture.exe'
& dotnet publish "$repo\src\ScreenSnip.Capture\ScreenSnip.Capture.csproj" `
    -c Release `
    -o "$out\bin" `
    "-p:Version=$appVersion" `
    "-p:DebugSymbols=false" `
    "-p:DebugType=None"
if ($LASTEXITCODE -ne 0) { throw 'publish snip-capture.exe failed' }

Step 'publish ScreenSnip.exe'
& dotnet publish "$repo\src\ScreenSnip\ScreenSnip.csproj" `
    -c Release `
    -o "$out" `
    "-p:Version=$appVersion" `
    "-p:DebugSymbols=false" `
    "-p:DebugType=None"
if ($LASTEXITCODE -ne 0) { throw 'publish ScreenSnip.exe failed' }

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

Write-Host ''
Write-Host "Build done: $out (v$appVersion)" -ForegroundColor Green
