# Install Screen Snip into Antigravity (and auto-wire DeepSeek Harness if present)
param(
    [string]$Target = (Join-Path $env:USERPROFILE '.gemini\config\plugins\screen-snip'),
    [switch]$SkipDeepSeekHarness
)
$ErrorActionPreference = 'Stop'

$nodeCmd = Get-Command node -ErrorAction SilentlyContinue
if (-not $nodeCmd) {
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
foreach ($procName in @('ScreenSnip', 'snip-hotkey')) {
    Get-Process -Name $procName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Milliseconds 300

New-Item -ItemType Directory -Force -Path $Target | Out-Null
foreach ($item in @('ScreenSnip.exe', 'plugin.json', 'mcp_config.json', 'README.md', 'LICENSE', 'start-standalone.cmd', 'bin', 'server', 'ui', 'skills', 'assets')) {
    $srcPath = Join-Path $pkg $item
    if (Test-Path $srcPath) {
        $dst = Join-Path $Target $item
        if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
        Copy-Item $srcPath $dst -Recurse -Force
    }
}

Write-Host ''
Write-Host "Installed to Antigravity: $Target" -ForegroundColor Green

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
        Write-Host "Wired DeepSeek Harness: $dshPatch" -ForegroundColor Green
    } else {
        Write-Host 'DeepSeek Harness already has mcp-screen-snip configured; skipping.' -ForegroundColor Cyan
    }
}

Write-Host ''
Write-Host 'Restart Antigravity (or DeepSeek Harness), then press Alt + A to snip.' -ForegroundColor Yellow
Write-Host 'For other AI apps, double-click start-standalone.cmd to run in standalone mode.' -ForegroundColor DarkCyan
