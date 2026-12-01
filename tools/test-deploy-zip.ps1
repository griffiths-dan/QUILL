# Checks the guards in tools\make-deploy-zip.ps1 against a scratch copy of the repo layout
# (review 2026-11-30). Nothing in the real deploy\ or dist\ folder is read or written.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\test-deploy-zip.ps1 [-Script <path>]
# -Script points at another copy of make-deploy-zip.ps1 (used once to show the old one fail).
# The "exe" is the small Quill.exe stub the RenderHarness build leaves beside itself: it
# carries the real version resources, which is all the zip script reads from it.
param([string]$Script)
$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if (-not $Script) { $Script = Join-Path $repo 'tools\make-deploy-zip.ps1' }
$stub = Get-ChildItem (Join-Path $repo 'tools\RenderHarness\bin\Debug') -Recurse -Filter Quill.exe -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $stub) { throw "Quill.exe stub not found - build the RenderHarness first (tools\verify.ps1 does)." }

$pass = 0; $fail = 0
function Check([string]$name, [bool]$ok) {
    if ($ok) { Write-Host "PASS $name"; $script:pass++ } else { Write-Host "FAIL $name"; $script:fail++ }
}

$scratch = Join-Path ([IO.Path]::GetTempPath()) ("quill-ziptest-" + [Guid]::NewGuid().ToString('N'))
$tools = Join-Path $scratch 'tools'
$dist = Join-Path $scratch 'dist'
$deploy = Join-Path $scratch 'deploy'
$source = Join-Path $scratch 'Quill.App\Thing.cs'
foreach ($d in $tools, $dist, (Join-Path $deploy 'payload\Quill'), (Split-Path -Parent $source), (Join-Path $scratch 'Quill.Core'), (Join-Path $scratch 'docs')) {
    New-Item -ItemType Directory -Force -Path $d | Out-Null
}
Copy-Item $Script (Join-Path $tools 'make-deploy-zip.ps1')
Set-Content -Path (Join-Path $deploy 'payload\Quill\INSTALL.txt') -Value 'test payload' -Encoding utf8
Set-Content -Path $source -Value '// source' -Encoding utf8
Set-Content -Path (Join-Path $scratch 'docs\quill_help.md') -Value '# help' -Encoding utf8
$exe = Join-Path $dist 'Quill.exe'
Copy-Item $stub.FullName $exe
$version = ((Get-Item $exe).VersionInfo.ProductVersion -split '\+')[0]

# Runs the scratch copy of the script in its own process; returns $true when it exits 0.
function Invoke-Zip {
    # Start-Process, not "&": Windows PowerShell 5.1 turns a child's stderr line into a
    # terminating error here, and a refusal is exactly what some of these checks expect.
    $p = Start-Process powershell -Wait -PassThru -WindowStyle Hidden `
        -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + (Join-Path $tools 'make-deploy-zip.ps1') + '"') `
        -RedirectStandardOutput (Join-Path $scratch 'out.txt') -RedirectStandardError (Join-Path $scratch 'err.txt')
    return ($p.ExitCode -eq 0)
}
function Zips { @(Get-ChildItem $deploy -Filter 'Quill_v*.zip' | ForEach-Object Name) }

try {
    $old = (Get-Date).AddHours(-2)
    $new = (Get-Date).AddHours(-1)

    # 1. Source edited after the exe was published: the zip would carry the old build.
    (Get-Item $exe).LastWriteTime = $old
    (Get-Item $source).LastWriteTime = $new
    $ok = Invoke-Zip
    Check "an exe older than the source is refused" (-not $ok -and (Zips).Count -eq 0)

    # 2. Exe newer than every source file: the zip is built.
    (Get-Item $exe).LastWriteTime = Get-Date
    $ok = Invoke-Zip
    $name = "Quill_v{0}_{1:yyyy-MM-dd}.zip" -f $version, (Get-Date)
    Check "a fresh exe is zipped under its version" ($ok -and (Zips) -contains $name)

    # 3. Same exe again (say INSTALL.txt changed): allowed, still one zip of that version.
    $ok = Invoke-Zip
    Check "the same build can be zipped again" ($ok -and (Zips).Count -eq 1)

    # 4. A different exe with the same version number: refused, the existing zip is untouched.
    $hashBefore = (Get-FileHash (Join-Path $deploy $name)).Hash
    Add-Content -Path $exe -Value 'x' -Encoding ascii
    (Get-Item $exe).LastWriteTime = Get-Date
    $ok = Invoke-Zip
    Check "a different build under the same version is refused" (-not $ok -and (Get-FileHash (Join-Path $deploy $name)).Hash -eq $hashBefore)

    # 5. The newest zip of an earlier version stays as the rollback copy; older ones go.
    Remove-Item (Join-Path $deploy $name) -Force
    Copy-Item $stub.FullName $exe -Force
    (Get-Item $exe).LastWriteTime = Get-Date
    $prev = Join-Path $deploy 'Quill_v0.0.2_2026-01-02.zip'
    $older = Join-Path $deploy 'Quill_v0.0.1_2026-01-01.zip'
    Set-Content -Path $prev -Value 'previous release' -Encoding ascii
    Set-Content -Path $older -Value 'older release' -Encoding ascii
    (Get-Item $prev).LastWriteTime = (Get-Date).AddDays(-10)
    (Get-Item $older).LastWriteTime = (Get-Date).AddDays(-40)
    $ok = Invoke-Zip
    Check "the previous release zip is kept as the rollback copy" ($ok -and (Test-Path $prev))
    Check "zips older than that are removed" ($ok -and -not (Test-Path $older))
}
finally {
    Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "`n$pass passed, $fail failed"
if ($fail -gt 0) { exit 1 }
exit 0
