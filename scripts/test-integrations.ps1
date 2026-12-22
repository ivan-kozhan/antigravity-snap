# Compile IntegrationsManager in isolation and verify detect/apply/remove against temp directories
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$tmp = Join-Path $env:TEMP ("screen-snip-int-test-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

try {
    $dll = Join-Path $tmp 'IntegrationsTest.dll'
    & $csc /nologo /target:library "/out:$dll" /r:System.Web.Extensions.dll "$repo\src\IntegrationsManager.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Compilation of IntegrationsManager.cs failed' }
    Add-Type -Path $dll

    $fakeApp = Join-Path $tmp 'app'
    $fakeData = Join-Path $tmp 'data'
    $fakeHome = Join-Path $tmp 'home'
    $fakeAppData = Join-Path $tmp 'appdata'
    New-Item -ItemType Directory -Force -Path "$fakeApp\server", "$fakeApp\skills\snip", "$fakeApp\assets", $fakeData | Out-Null
    '{}' | Set-Content "$fakeApp\plugin.json" -Encoding UTF8
    '// server' | Set-Content "$fakeApp\server\index.mjs" -Encoding UTF8
    'skill' | Set-Content "$fakeApp\skills\snip\SKILL.md" -Encoding UTF8
    '<svg/>' | Set-Content "$fakeApp\assets\logo.svg" -Encoding UTF8

    # Create host markers for all 5 hosts (with pre-existing configs to verify non-destructive merge)
    New-Item -ItemType Directory -Force -Path "$fakeHome\.gemini", "$fakeHome\.dsh\profiles\desktop", "$fakeAppData\Claude", "$fakeHome\.cursor", "$fakeHome\.codeium\windsurf" | Out-Null
    "- id: existing-plugin`n  name: keep-me`n" | Set-Content "$fakeHome\.dsh\profiles\desktop\cordis.patch.yml" -Encoding UTF8
    '{"mcpServers":{"other":{"command":"echo"}}}' | Set-Content "$fakeAppData\Claude\claude_desktop_config.json" -Encoding UTF8
    '{"mcpServers":{"other":{"command":"echo"}}}' | Set-Content "$fakeHome\.cursor\mcp.json" -Encoding UTF8
    '{"mcpServers":{"other":{"command":"echo"}}}' | Set-Content "$fakeHome\.codeium\windsurf\mcp_config.json" -Encoding UTF8

    $before = [ScreenSnipHotkey.IntegrationsManager]::GetStatuses($fakeApp, $fakeData, $fakeHome, $fakeAppData)
    if ($before.Count -ne 5) { throw "Expected 5 hosts, got $($before.Count)" }
    foreach ($s in $before) {
        if (-not $s.Detected) { throw "Expected $($s.Id) detected" }
        if ($s.Configured) { throw "Expected $($s.Id) not yet configured" }
    }

    # Apply all 5 twice (idempotency check)
    $ids = [string[]]@('antigravity', 'deepseek', 'claude', 'cursor', 'windsurf')
    [void][ScreenSnipHotkey.IntegrationsManager]::ApplyMany($ids, $fakeApp, $fakeData, $fakeHome, $fakeAppData)
    [void][ScreenSnipHotkey.IntegrationsManager]::ApplyMany($ids, $fakeApp, $fakeData, $fakeHome, $fakeAppData)

    $after = [ScreenSnipHotkey.IntegrationsManager]::GetStatuses($fakeApp, $fakeData, $fakeHome, $fakeAppData)
    foreach ($s in $after) {
        if (-not $s.Configured) { throw "Expected $($s.Id) configured after ApplyMany" }
    }

    # Verify DeepSeek YAML only has one entry and preserves existing-plugin
    $dshText = Get-Content "$fakeHome\.dsh\profiles\desktop\cordis.patch.yml" -Raw
    if (([regex]::Matches($dshText, 'id:\s*mcp-screen-snip')).Count -ne 1) { throw 'DeepSeek entry duplicated or missing' }
    if ($dshText -notmatch 'existing-plugin') { throw 'DeepSeek existing-plugin lost' }

    # Verify JSON configs preserve "other" server
    foreach ($jsonPath in @("$fakeAppData\Claude\claude_desktop_config.json", "$fakeHome\.cursor\mcp.json", "$fakeHome\.codeium\windsurf\mcp_config.json")) {
        $obj = Get-Content $jsonPath -Raw | ConvertFrom-Json
        if (-not $obj.mcpServers.other) { throw "Existing server lost in $jsonPath" }
        if (-not $obj.mcpServers.'screen-snip') { throw "screen-snip missing in $jsonPath" }
    }

    # Remove all and verify clean state + preserved user configs
    [void][ScreenSnipHotkey.IntegrationsManager]::RemoveAll($fakeHome, $fakeAppData)
    $cleaned = [ScreenSnipHotkey.IntegrationsManager]::GetStatuses($fakeApp, $fakeData, $fakeHome, $fakeAppData)
    foreach ($s in $cleaned) {
        if ($s.Configured) { throw "Expected $($s.Id) unconfigured after RemoveAll" }
    }
    foreach ($jsonPath in @("$fakeAppData\Claude\claude_desktop_config.json", "$fakeHome\.cursor\mcp.json", "$fakeHome\.codeium\windsurf\mcp_config.json")) {
        $obj = Get-Content $jsonPath -Raw | ConvertFrom-Json
        if (-not $obj.mcpServers.other) { throw "Existing server lost on remove in $jsonPath" }
        if ($obj.mcpServers.'screen-snip') { throw "screen-snip still present in $jsonPath" }
    }

    Write-Host 'ALL INTEGRATION TESTS PASSED' -ForegroundColor Green
}
finally {
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
