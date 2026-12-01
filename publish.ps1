# Publishes Quill as a self-contained single-file win-x64 exe into dist\.
# No admin rights or installed runtime needed on the target machine.
$ErrorActionPreference = 'Stop'

# Nothing is assumed on PATH: find dotnet at its known locations.
$dotnetCandidates = @(
    "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe",
    "$env:ProgramFiles\dotnet\dotnet.exe"
)
$dotnet = $dotnetCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $dotnet) { throw "dotnet.exe not found. Install the .NET 8 SDK (dotnet-install.ps1 -Channel 8.0)." }

$repo = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $repo 'dist'

# Publish around a running Quill: Windows lets a running exe be renamed but not
# overwritten, so the live copy steps aside and its window keeps working (the user
# may have unsaved edits in it - never kill it). Stale copies nobody runs any more
# are deleted; the ones still in use simply refuse and stay.
$live = Join-Path $out 'Quill.exe'
Get-ChildItem $out -Filter 'Quill.stale-*.exe' -ErrorAction SilentlyContinue |
    ForEach-Object { try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch { } }
if (Test-Path $live) {
    try { $probe = [IO.File]::Open($live, 'Open', 'ReadWrite', 'None'); $probe.Dispose() }
    catch {
        $stale = "Quill.stale-{0:HHmmss}.exe" -f (Get-Date)
        Rename-Item $live $stale
        Write-Host "Quill is running: the live exe was renamed to $stale (close that window when convenient)."
    }
}

& $dotnet publish (Join-Path $repo 'Quill.App\Quill.App.csproj') `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $out

if ($LASTEXITCODE -ne 0) { throw "publish failed with exit code $LASTEXITCODE" }
Write-Host "`nPublished: $out\Quill.exe"

# The exe that ships is started once on scratch data and closed again (its own copy only):
# right version, a window, its two data folders. A Quill window flashes up for a moment.
Write-Host "`n== check the shipped exe"
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'tools\check-shipped-exe.ps1')
if ($LASTEXITCODE -ne 0) { throw "The published Quill.exe failed its start-up check - do not ship it." }
