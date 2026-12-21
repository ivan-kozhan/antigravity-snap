# Uninstall Screen Snip / 卸载框选截图插件
param(
    [string]$Target = (Join-Path $env:USERPROFILE '.gemini\config\plugins\screen-snip')
)
Get-Process -Name 'snip-hotkey' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

if (Test-Path $Target) {
    Remove-Item $Target -Recurse -Force
    Write-Host "已移除插件目录 / Removed: $Target" -ForegroundColor Green
} else {
    Write-Host "未找到插件目录 / Not installed: $Target" -ForegroundColor Yellow
}

$dshPatch = Join-Path $env:USERPROFILE '.dsh\profiles\desktop\cordis.patch.yml'
if (Test-Path $dshPatch) {
    $patchText = [System.IO.File]::ReadAllText($dshPatch, [System.Text.Encoding]::UTF8)
    if ($patchText -match 'id:\s*mcp-screen-snip') {
        $cleaned = [System.Text.RegularExpressions.Regex]::Replace(
            $patchText,
            '(?ms)\r?\n?- id: mcp-screen-snip\r?\n(?:  .*\r?\n?)*',
            ''
        ).TrimEnd() + "`n"
        [System.IO.File]::WriteAllText($dshPatch, $cleaned, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "已从 DeepSeek Harness 移除配置 / Removed from DeepSeek Harness: $dshPatch" -ForegroundColor Green
    }
}

Write-Host '请重启 Antigravity / DeepSeek Harness 使其生效。'
