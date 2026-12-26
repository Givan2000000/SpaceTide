<#
.SYNOPSIS
    Makes the pictures of the README and the user guide again, all of them, from the developer copy
    (.\build.ps1 -Tests builds it). Run it after a change that shows on screen:

        .\docs\screenshots\make.ps1            # every picture
        .\docs\screenshots\make.ps1 search     # only the ones named

    The pictures show made-up drives and made-up photos - nothing of this PC. The moving ones (*.webp) are not made
    here: they are recordings of the same made-up drive.
    Settings and history are read from and written to a scratch folder that is removed afterwards, never the real
    ones. The Rename page lists real files, so a few empty ones are made in that scratch folder and shown under a
    drive letter of their own (subst), which is taken away again.
#>
param([string[]] $Only)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = Split-Path (Split-Path $here -Parent) -Parent
$exe = Join-Path $root 'src\Spacetide\bin\Tests\SpaceTide.exe'
if (-not (Test-Path $exe)) { throw "The developer copy is not built: run .\build.ps1 -Tests first ($exe)." }

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('spacetide-pictures-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $scratch | Out-Null
$env:SPACETIDE_DATA = Join-Path $scratch 'data'
$letter = $null

function Run([string[]] $arguments) {
    $p = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "SpaceTide $($arguments -join ' ') ended with $($p.ExitCode)" }
}

# One window at 1.25x: words stay sharp at the width a page shows them. The made-up drive is a full 476 GB one.
function Shot([string] $name, [string[]] $more) {
    if ($Only -and $Only -notcontains $name) { return }
    $file = Join-Path $here "$name.png"
    $size = if ($more -contains '--size') { @() } else { @('--size', '1500x882', '--scale', '1.25') }
    # --sample-data too, so that an earlier developer build never shows personal data in a picture
    Run (@('--render', "`"$file`"", '--sample-data', '--demo', '--demo-drive', '476', '--fake-drives', '--no-elevate', '--offscreen') + $size + $more)
    if (-not (Test-Path $file)) { throw "$name.png was not made" }
    Write-Host "  $name.png"
}

try {
    # the made-up drive's history, for the Changes page: eight weeks of scans, and a cleanup just before the last one
    Run @('--demo-history', 'demo', '--demo-drive', '476', '--drop', '60', '--out', "`"$(Join-Path $scratch 'history.txt')`"", '--no-elevate')

    Shot 'overview'               @('--view', 'home')
    Shot 'choose-what-to-scan'    @('--view', 'home', '--dialog', 'set')
    Shot 'scanning'               @('--view', 'explore', '--treemap', '--dialog', 'scan')
    Shot 'scanning-slow'          @('--view', 'explore', '--chart', 'sunburst', '--chart-beside', '--dialog', 'scan-slow')
    Shot 'explore'                @('--view', 'explore')
    Shot 'explore-charts'         @('--view', 'explore', '--chart', 'sunburst', '--chart-beside', '--add-charts', 'treemap,foldermap')
    Shot 'explore-sunburst-light' @('--view', 'explore', '--theme', 'light', '--chart', 'sunburst', '--chart-beside')
    foreach ($c in 'foldermap', 'bubbles', 'flow', 'squares', 'scatter', 'cloud', 'timeline', 'sizes') {
        Shot "chart-$c"           @('--view', 'explore', '--chart', $c, '--enlarge')
    }
    Shot 'chart-by-age'           @('--view', 'explore', '--treemap', '--color', 'age', '--enlarge')
    # after the window's warm-up, as a user who opened the app a few seconds ago searches: its time is a search's own
    Shot 'search'                 @('--view', 'search', '--action', '"*.mp4"', '--warm-up')
    Shot 'permission-report'      @('--dialog', 'permissions', '--size', '1270x794', '--scale', '1.25')
    Shot 'largest-files'          @('--view', 'files', '--action', 'video+old')
    Shot 'duplicates'             @('--view', 'dupes', '--action', 'copies')
    Shot 'apps-and-games'         @('--view', 'apps')
    Shot 'cleanup'                @('--view', 'clean')
    Shot 'copy-move'              @('--view', 'copy', '--action', 'preview')
    Shot 'delete'                 @('--view', 'delete', '--action', 'preview')
    Shot 'changes'                @('--view', 'changes', '--action', 'oldest')
    Shot 'schedule'               @('--view', 'settings', '--section', 'schedule', '--schedule', '"every 6"', '--schedule-drives', 'CD')
    # Recover lists made-up deleted files, with a damaged photo chosen; the card shows the pieces a file lies in, and the one being written
    Shot 'recover'                @('--view', 'recover', '--action', 'demo+photo')
    Shot 'recover-locations'      @('--view', 'recover', '--action', 'demo', '--dialog', 'set', '--dialog-target', 'C:\|D:\')
    Shot 'recover-restoring'      @('--view', 'recover', '--action', 'restoring')
    # Drive health: the made-up PC's three drives - an NVMe SSD, a hard disk, a USB drive - and their speed tests
    Shot 'drive-health'           @('--view', 'drives')

    # the Rename page: holiday photos as a camera names them, under a drive letter of their own
    if (-not $Only -or $Only -contains 'rename') {
        $photos = Join-Path $scratch 'photos\Lisbon 2024'
        New-Item -ItemType Directory -Force $photos | Out-Null
        $taken = Get-Date '2024-07-15 09:12:00'
        foreach ($n in 1407, 1421, 1428, 1435, 1442, 1449, 1456, 1463, 1470, 1477, 1484, 1491, 1498, 1505, 1512, 1519, 1526, 1533, 1540, 1547, 1554, 1561, 1568) {
            $f = Join-Path $photos "IMG_20240715_$n.JPG"
            [IO.File]::WriteAllBytes($f, (New-Object byte[] (2400 + $n)))
            (Get-Item $f).LastWriteTime = $taken.AddMinutes($n - 1400)
        }
        foreach ($other in 'Copy of notes.txt', 'holiday_plan.v2.docx', 'tickets.pdf') { [IO.File]::WriteAllBytes((Join-Path $photos $other), (New-Object byte[] 900)) }
        $letter = [char[]]'RSTUVWXYZ' | Where-Object { -not (Test-Path "$($_):\") } | Select-Object -First 1
        if (-not $letter) { throw 'No free drive letter for the Rename picture.' }
        subst "$($letter):" (Join-Path $scratch 'photos') | Out-Null
        Shot 'rename' @('--view', 'rename', '--action', ('"' + "$($letter):\Lisbon 2024" + '|replace:/^IMG_(\d{4})(\d\d)(\d\d)_/=$1-$2-$3 Lisbon |ext' + '"'))
    }
}
finally {
    if ($letter) { subst "$($letter):" /d | Out-Null }
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if ((Test-Path -LiteralPath $scratch) -and (Split-Path (Resolve-Path -LiteralPath $scratch).Path -Parent) -eq $tempRoot -and
        (Split-Path $scratch -Leaf) -match '^spacetide-pictures-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $scratch -Recurse -Force
    }
}
Write-Host "Pictures are in $here."
