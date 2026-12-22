param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('patch', 'minor', 'major')]
    [string]$Bump
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$pluginPath = Join-Path $repo 'plugin.json'
$pkgPath = Join-Path $repo 'package.json'
$readmePath = Join-Path $repo 'README.md'

$plugin = Get-Content $pluginPath -Raw -Encoding UTF8 | ConvertFrom-Json
$parts = $plugin.version.Split('.') | ForEach-Object { [int]$_ }
switch ($Bump) {
    'major' { $parts[0]++; $parts[1] = 0; $parts[2] = 0 }
    'minor' { $parts[1]++; $parts[2] = 0 }
    'patch' { $parts[2]++ }
}
$newVersion = "$($parts[0]).$($parts[1]).$($parts[2])"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

foreach ($path in @($pluginPath, $pkgPath)) {
    $text = [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
    $updated = [regex]::Replace($text, '("version"\s*:\s*")\d+\.\d+\.\d+(")', "`${1}$newVersion`${2}", 1)
    [System.IO.File]::WriteAllText($path, $updated, $utf8NoBom)
}

if (Test-Path $readmePath) {
    $readme = [System.IO.File]::ReadAllText($readmePath, [System.Text.Encoding]::UTF8)
    $updatedReadme = [regex]::Replace($readme, 'version-\d+\.\d+\.\d+-', "version-$newVersion-")
    $updatedReadme = [regex]::Replace($updatedReadme, 'Version \d+\.\d+\.\d+', "Version $newVersion")
    [System.IO.File]::WriteAllText($readmePath, $updatedReadme, $utf8NoBom)
}

Write-Output $newVersion
