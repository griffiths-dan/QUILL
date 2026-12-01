# Starts the exe that actually ships (dist\Quill.exe, the Release single-file build) on a
# scratch data folder and checks that it opens: the right version in its window title, and
# its two data folders made beside the scratch root. Then closes that one copy again.
# verify.ps1 only exercises Debug builds; a break that shows only in the single-file exe
# (the data folder taken from the exe's path, the embedded Help) was caught by hand or not
# at all (review 2026-11-30, C17). publish.ps1 runs this as its last step.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-shipped-exe.ps1
# It only ever starts and stops its OWN process (by id). A Quill the user has open is never touched.
$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exe = Join-Path $repo 'dist\Quill.exe'
if (-not (Test-Path $exe)) { throw "dist\Quill.exe not found - run publish.ps1 first." }

$csproj = Get-Content (Join-Path $repo 'Quill.App\Quill.App.csproj') -Raw
if ($csproj -notmatch '<Version>([^<]+)</Version>') { throw "No <Version> in Quill.App.csproj" }
$expected = $Matches[1].Trim()
$built = ((Get-Item $exe).VersionInfo.ProductVersion -split '\+')[0]

$pass = 0; $fail = 0
function Check([string]$name, [bool]$ok) {
    if ($ok) { Write-Host "PASS $name"; $script:pass++ } else { Write-Host "FAIL $name"; $script:fail++ }
}

Check "dist\Quill.exe is version $expected (it is $built)" ($built -eq $expected)

$scratch = Join-Path ([IO.Path]::GetTempPath()) ("quill-shipcheck-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $scratch | Out-Null
$previous = $env:QUILL_STORAGE_ROOT
$env:QUILL_STORAGE_ROOT = $scratch
$process = $null
try {
    $process = Start-Process $exe -PassThru
    $title = ''
    for ($i = 0; $i -lt 60; $i++) {          # up to 30 s: a single-file exe unpacks on first start
        Start-Sleep -Milliseconds 500
        $process.Refresh()
        if ($process.HasExited) { break }
        $title = $process.MainWindowTitle
        if ($title) { break }
    }
    Check "the shipped exe opens a window" (-not $process.HasExited -and [bool]$title)
    Check "its title shows the version (`"$title`")" ($title -eq "Quill $expected")
    Start-Sleep -Milliseconds 500
    $process.Refresh()
    Check "it is still running and answering" (-not $process.HasExited -and $process.Responding)
    Check "it made Quill Settings and Shared Templates in its data folder" `
        ((Test-Path (Join-Path $scratch 'Quill Settings')) -and (Test-Path (Join-Path $scratch 'Shared Templates')))
}
finally {
    $env:QUILL_STORAGE_ROOT = $previous
    if ($process -and -not $process.HasExited) {
        [void]$process.CloseMainWindow()
        if (-not $process.WaitForExit(5000)) { $process.Kill() }
    }
    Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "`n$pass passed, $fail failed"
if ($fail -gt 0) { exit 1 }
exit 0
