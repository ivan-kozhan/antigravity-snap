# Uninstall Screen Snip
param(
    [string]$Target = (Join-Path $env:USERPROFILE '.gemini\config\plugins\screen-snip')
)
foreach ($procName in @('ScreenSnip', 'snip-hotkey')) {
    Get-Process -Name $procName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Milliseconds 300

if (Test-Path $Target) {
    Remove-Item $Target -Recurse -Force
    Write-Host "Removed: $Target" -ForegroundColor Green
} else {
    Write-Host "Not installed: $Target" -ForegroundColor Yellow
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
        Write-Host "Removed from DeepSeek Harness: $dshPatch" -ForegroundColor Green
    }
}

Write-Host 'Restart Antigravity / DeepSeek Harness to apply changes.'
