# Install Screen Snip into Antigravity (and auto-wire DeepSeek Harness if present)
# 安装框选截图插件到 Antigravity（若检测到 DeepSeek Harness 会一并接入）
param(
    [string]$Target = (Join-Path $env:USERPROFILE '.gemini\config\plugins\screen-snip'),
    [switch]$SkipDeepSeekHarness
)
$ErrorActionPreference = 'Stop'

$nodeCmd = Get-Command node -ErrorAction SilentlyContinue
if (-not $nodeCmd) {
    Write-Host '未找到 Node.js，请先安装 https://nodejs.org (18+)' -ForegroundColor Red
    Write-Host 'Node.js not found. Please install Node.js 18+ from https://nodejs.org' -ForegroundColor Red
    exit 1
}

# Release package: files are next to this script. Source repo: build first.
$here = $PSScriptRoot
if ((Test-Path "$here\plugin.json") -and (Test-Path "$here\bin\snip-capture.exe")) {
    $pkg = $here
} else {
    $repo = Split-Path -Parent $here
    & (Join-Path $repo 'scripts\build.ps1')
    $pkg = Join-Path $repo 'dist\screen-snip'
}

# Stop running hotkey helper so binaries are not locked
Get-Process -Name 'snip-hotkey' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

New-Item -ItemType Directory -Force -Path $Target | Out-Null
foreach ($item in @('plugin.json', 'mcp_config.json', 'README.md', 'LICENSE', 'start-standalone.cmd', 'bin', 'server', 'ui', 'skills', 'assets')) {
    $srcPath = Join-Path $pkg $item
    if (Test-Path $srcPath) {
        $dst = Join-Path $Target $item
        if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
        Copy-Item $srcPath $dst -Recurse -Force
    }
}

Write-Host ''
Write-Host "已安装到 Antigravity / Installed to: $Target" -ForegroundColor Green

# Auto-wire DeepSeek Harness desktop profile if installed on this PC
$dshPatch = Join-Path $env:USERPROFILE '.dsh\profiles\desktop\cordis.patch.yml'
if (-not $SkipDeepSeekHarness -and (Test-Path $dshPatch)) {
    $patchText = [System.IO.File]::ReadAllText($dshPatch, [System.Text.Encoding]::UTF8)
    if ($patchText -notmatch 'id:\s*mcp-screen-snip') {
        $nodePath = $nodeCmd.Source.Replace('\', '/')
        $targetSlash = $Target.Replace('\', '/')
        $dataDirSlash = (Join-Path $env:USERPROFILE '.gemini\antigravity\plugin_data\screen-snip').Replace('\', '/')
        $entry = @"

- id: mcp-screen-snip
  name: "@deepseek-ai/dsh-mcp-client"
  config:
    serverName: screen_snip
    transport: stdio
    command: $nodePath
    args:
      - $targetSlash/server/index.mjs
      - --data-dir=$dataDirSlash
      - --plugin-root=$targetSlash
      - --host=deepseek-harness
"@
        $updated = $patchText.TrimEnd() + $entry + "`n"
        [System.IO.File]::WriteAllText($dshPatch, $updated, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "已自动接入 DeepSeek Harness / Wired DeepSeek Harness: $dshPatch" -ForegroundColor Green
    } else {
        Write-Host "DeepSeek Harness 已配置过 mcp-screen-snip，无需重复添加。" -ForegroundColor Cyan
    }
}

Write-Host ''
Write-Host '请重启 Antigravity（或 DeepSeek Harness），然后按 Alt + A 开始框选截图。' -ForegroundColor Yellow
Write-Host 'Restart Antigravity (or DeepSeek Harness), then press Alt + A to snip.' -ForegroundColor Yellow
Write-Host '其他 AI 软件也可以直接双击 start-standalone.cmd 启动独立模式。' -ForegroundColor DarkCyan
