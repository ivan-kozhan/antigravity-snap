# Run ScreenSnip.Tests to verify IntegrationsManager detect/apply/remove against temp directories
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

& dotnet run --project "$repo\src\ScreenSnip.Tests\ScreenSnip.Tests.csproj" -c Release
if ($LASTEXITCODE -ne 0) {
    throw 'Integration tests failed'
}
