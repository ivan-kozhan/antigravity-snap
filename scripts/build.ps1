# Build Screen Snip from source into dist\screen-snip
# 从源码构建插件，输出到 dist\screen-snip
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$out = Join-Path $repo 'dist\screen-snip'
Set-Location $repo

function Step($msg) { Write-Host "==> $msg" -ForegroundColor Cyan }

# 1. Check tools / 检查环境
if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
    throw '未找到 Node.js，请先安装 https://nodejs.org (18+) / Node.js not found, please install Node.js 18+'
}
$csc = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw '未找到 .NET Framework 4 编译器 csc.exe / csc.exe not found' }

# 2. Install npm dependencies / 安装依赖
Step 'npm install'
& npm.cmd install --no-audit --no-fund
if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }

# 3. Prepare output / 准备输出目录
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$out\bin", "$out\server", "$out\ui\dist" | Out-Null

# 4. Compile native helpers / 编译原生程序
foreach ($name in @('SnipCapture', 'SnipHotkey')) {
    $exe = if ($name -eq 'SnipCapture') { 'snip-capture.exe' } else { 'snip-hotkey.exe' }
    Step "compile $exe"
    & $csc /nologo /optimize+ /target:winexe "/out:$out\bin\$exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$repo\src\$name.cs"
    if ($LASTEXITCODE -ne 0) { throw "compile $exe failed" }
}

# 5. Build side-panel UI / 打包面板 UI
Step 'build UI'
& node ui/build.mjs
if ($LASTEXITCODE -ne 0) { throw 'UI build failed' }
Copy-Item "$repo\ui\dist\app.html" "$out\ui\dist\app.html" -Force

# 6. Bundle MCP server into one file (no node_modules needed at runtime)
#    把 MCP 服务打包成单文件，运行时不需要 node_modules
Step 'bundle MCP server'
& node "$repo\node_modules\esbuild\bin\esbuild" "$repo\server\index.mjs" --bundle --platform=node --format=esm --target=node18 `
    "--outfile=$out\server\index.mjs" `
    "--banner:js=import { createRequire as __cr } from 'node:module'; const require = __cr(import.meta.url);"
if ($LASTEXITCODE -ne 0) { throw 'server bundle failed' }

# 7. Copy static files / 复制其余文件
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
Write-Host "构建完成 / Build done: $out" -ForegroundColor Green
