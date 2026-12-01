# Builds Quill + the RenderHarness and runs every automated suite:
#   unit tests (Quill.Tests), canvastest, designertest, flowtest, updatetest, reviewtest, deployziptest.
# Exit code 0 only when everything passed. Run before every publish.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\verify.ps1
$ErrorActionPreference = 'Stop'

# No system-wide dotnet on the dev laptop: the SDK is user-scoped, and
# framework-dependent debug exes will not start without DOTNET_ROOT.
$dotnetCandidates = @(
    "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe",
    "$env:ProgramFiles\dotnet\dotnet.exe"
)
$dotnet = $dotnetCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $dotnet) { throw "dotnet.exe not found. Install the .NET 8 SDK (dotnet-install.ps1 -Channel 8.0)." }
$env:DOTNET_ROOT = Split-Path -Parent $dotnet

$repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$failed = @()
$skipped = $false

Write-Host "== build RenderHarness (builds Quill.App + Quill.Core too)"
& $dotnet build (Join-Path $repo 'tools\RenderHarness\RenderHarness.csproj') -c Debug -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "build failed" }

Write-Host "`n== unit tests"
& $dotnet test (Join-Path $repo 'Quill.Tests\Quill.Tests.csproj') --nologo -v q
if ($LASTEXITCODE -ne 0) { $failed += 'unit tests' }

$harness = Get-ChildItem (Join-Path $repo 'tools\RenderHarness\bin\Debug') -Recurse -Filter RenderHarness.exe |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $harness) { throw "RenderHarness.exe not found after build" }

foreach ($suite in 'canvastest', 'designertest', 'flowtest', 'updatetest', 'reviewtest') {
    Write-Host "`n== $suite"
    # No root argument: each suite makes (and afterwards deletes) its own temp storage root.
    $output = & $harness.FullName $suite
    $code = $LASTEXITCODE
    $output | Where-Object { $_ -match '^(FAIL|SKIP|  ->)|passed,' } | ForEach-Object { Write-Host $_ }
    if ($code -ne 0) { $failed += $suite }
    if ($output -match '^SKIP') { $skipped = $true }
}

Write-Host "`n== deployziptest"
# The guards in make-deploy-zip.ps1 (stale exe, reused version, rollback copy), on a scratch copy.
$output = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'tools\test-deploy-zip.ps1')
$code = $LASTEXITCODE
$output | Where-Object { $_ -match '^FAIL|passed,' } | ForEach-Object { Write-Host $_ }
if ($code -ne 0) { $failed += 'deployziptest' }

Write-Host ""
if ($failed.Count -gt 0) {
    Write-Host ("VERIFY FAILED: " + ($failed -join ', ')) -ForegroundColor Red
    exit 1
}
if ($skipped) {
    # Not a failure, but not the whole story either: say so instead of a plain green OK.
    Write-Host "VERIFY OK, WITH SKIPS: the real-mouse-capture checks could not run (no active desktop). Re-run before shipping." -ForegroundColor Yellow
    exit 0
}
Write-Host "VERIFY OK: unit tests + canvastest + designertest + flowtest + updatetest + reviewtest + deployziptest" -ForegroundColor Green
exit 0
