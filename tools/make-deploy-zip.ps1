# Builds deploy\Quill_v<Version>_<yyyy-MM-dd>.zip = deploy\payload\ + dist\Quill.exe.
#
# deploy\payload\Quill\ holds everything that ships beside the exe (INSTALL.txt, Drivers\,
# the printer-computer setup scripts). Edit it there. The first run seeds it from the
# newest existing zip, so the payload never lives only inside the last build's output.
# It refuses an exe older than the source it is built from, and a second, different build
# under a version number that already has a zip. Once the new zip verifies, the newest zip
# of an earlier version is kept as the rollback copy and the ones before it are removed.
# tools\test-deploy-zip.ps1 checks those guards on a scratch copy. If the thumb
# drive (E:\ by default) is plugged in, the zip is copied there and hash-verified; older
# Quill zips on the drive are listed, never deleted. Copying happens ONLY with -ToDrive:
# a zip on the drive is what gets installed, so building one must never ship it by accident.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-deploy-zip.ps1 [-ToDrive [-Drive E:\]]
param([switch]$ToDrive, [string]$Drive = 'E:\')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exe = Join-Path $repo 'dist\Quill.exe'
if (-not (Test-Path $exe)) { throw "dist\Quill.exe not found - run publish.ps1 first." }

# The exe must be newer than everything it is built from. A fix that was verified but not
# published would otherwise ship the OLD exe under today's date (review 2026-11-30).
$exeTime = (Get-Item $exe).LastWriteTime
$sources = @(Get-ChildItem (Join-Path $repo 'Quill.App'), (Join-Path $repo 'Quill.Core') -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' })
$help = Join-Path $repo 'docs\quill_help.md'
if (Test-Path $help) { $sources += Get-Item $help }
$newer = $sources | Where-Object { $_.LastWriteTime -gt $exeTime } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($newer) {
    throw ("dist\Quill.exe ({0:yyyy-MM-dd HH:mm}) is older than {1} ({2:yyyy-MM-dd HH:mm}). Run tools\verify.ps1, then publish.ps1, then this script." -f `
        $exeTime, $newer.FullName.Substring($repo.Length + 1), $newer.LastWriteTime)
}

$deploy = Join-Path $repo 'deploy'
$payload = Join-Path $deploy 'payload'
if (-not (Test-Path (Join-Path $payload 'Quill\INSTALL.txt'))) {
    $seed = Get-ChildItem $deploy -Filter 'Quill_v*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $seed) { throw "deploy\payload\Quill is missing and there is no Quill_v*.zip to seed it from." }
    [IO.Compression.ZipFile]::ExtractToDirectory($seed.FullName, $payload)
    Remove-Item (Join-Path $payload 'Quill\Quill.exe') -Force -ErrorAction SilentlyContinue
    Write-Host "Seeded deploy\payload from $($seed.Name)"
}

# The zip is named after the version actually baked into the exe, not the csproj text.
$version = ((Get-Item $exe).VersionInfo.ProductVersion -split '\+')[0]
$name = "Quill_v{0}_{1:yyyy-MM-dd}.zip" -f $version, (Get-Date)
$target = Join-Path $deploy $name

# One version number, one build. A zip of this version that holds a DIFFERENT Quill.exe
# means the code changed without a <Version> bump: two builds would both be "v$version".
$exeHash = (Get-FileHash $exe -Algorithm SHA256).Hash
foreach ($existing in Get-ChildItem $deploy -Filter "Quill_v${version}_*.zip") {
    $z = [IO.Compression.ZipFile]::OpenRead($existing.FullName)
    try {
        $entry = $z.GetEntry('Quill/Quill.exe')
        if (-not $entry) { continue }
        $s = $entry.Open()
        try { $existingHash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($s)) -replace '-' }
        finally { $s.Dispose() }
    } finally { $z.Dispose() }
    if ($existingHash -ne $exeHash) {
        throw "$($existing.Name) already holds a different Quill.exe for v$version. Bump <Version> in Quill.App\Quill.App.csproj, publish again, then run this script."
    }
}

$work = "$target.tmp"
if (Test-Path $work) { Remove-Item $work -Force }

[IO.Compression.ZipFile]::CreateFromDirectory($payload, $work, 'Optimal', $false)
$zip = [IO.Compression.ZipFile]::Open($work, 'Update')
try { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $exe, 'Quill/Quill.exe', 'Optimal') }
finally { $zip.Dispose() }

# Verify by content, not just size: the exe inside the zip must hash the same as dist\.
$zip = [IO.Compression.ZipFile]::OpenRead($work)
try {
    $count = $zip.Entries.Count
    $stream = $zip.GetEntry('Quill/Quill.exe').Open()
    try { $inZip = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($stream)) -replace '-' }
    finally { $stream.Dispose() }
} finally { $zip.Dispose() }
if ($inZip -ne (Get-FileHash $exe -Algorithm SHA256).Hash) { Remove-Item $work -Force; throw "Quill.exe inside the zip does not match dist\Quill.exe" }

Move-Item $work $target -Force
# Keep the newest zip of an earlier version as the rollback copy; remove the ones before it.
$earlier = @(Get-ChildItem $deploy -Filter 'Quill_v*.zip' |
    Where-Object { $_.FullName -ne $target -and $_.Name -notlike "Quill_v${version}_*" } | Sort-Object LastWriteTime -Descending)
$keep = $earlier | Select-Object -First 1
Get-ChildItem $deploy -Filter 'Quill_v*.zip' |
    Where-Object { $_.FullName -ne $target -and (-not $keep -or $_.FullName -ne $keep.FullName) } | Remove-Item -Force
Write-Host "Built $target ($count entries, Quill $version)"
if ($keep) { Write-Host "Kept $($keep.Name) as the rollback copy." }

if (-not $ToDrive) {
    Write-Host "Not copied to the thumb drive (pass -ToDrive when the build is cleared to ship)."
} elseif (Test-Path $Drive) {
    $dest = Join-Path $Drive $name
    Copy-Item $target $dest -Force
    if ((Get-FileHash $target -Algorithm SHA256).Hash -ne (Get-FileHash $dest -Algorithm SHA256).Hash) { throw "hash mismatch after copying to $Drive" }
    Write-Host "Copied to $dest (SHA256 verified)"
    $stale = Get-ChildItem $Drive -Filter 'Quill_*.zip' | Where-Object { $_.Name -ne $name }
    if ($stale) { Write-Host ("Older Quill zips still on the drive (delete by hand if superseded): " + (($stale | ForEach-Object Name) -join ', ')) }
} else {
    Write-Host "Thumb drive $Drive not plugged in - zip NOT copied. Re-run this script when it is."
}
