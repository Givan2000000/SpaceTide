# A launcher can stay byte-identical when either engine changes. Only pin the
# DLL used by this command. A standalone driver or helper needs no companion.
function Get-PasteLibrary([string]$exe, [string]$role, [string]$expectedHash) {
    $desktop = $role -eq 'Desktop'
    $name = if ($desktop) { 'SpaceTide.dll' } else { 'SpaceTide.Transfer.dll' }
    $path = Join-Path (Split-Path -Parent $exe) $name
    if (!$desktop -and [IO.Path]::GetFileName($exe) -ne 'SpaceTide.exe') {
        if ($expectedHash) { throw "Expected $name only for the SpaceTide.exe launcher." }
        if (Test-Path -LiteralPath $path) { throw 'Keep standalone helpers and launcher builds in separate directories.' }
        return
    }
    if ($desktop -and !(Test-Path -LiteralPath $path -PathType Leaf)) {
        if ($expectedHash) { throw "Expected $name beside $exe." }
        return
    }
    if (!$expectedHash) { throw "Supply -Expected${role}Sha256 from the build of $path." }
    (Get-Item -LiteralPath $path -ErrorAction Stop).FullName
}

# Only pass a directory returned by New-Item for this run. The driver removes
# its payload. Never recurse into leftovers from a failed or concurrent job.
function Remove-EmptyPasteFolder([IO.DirectoryInfo]$folder) {
    if (!$folder) { return }
    try {
        for ($parent = $folder; $parent; $parent = $parent.Parent) {
            $parent.Refresh()
            if (!$parent.Exists) { return }
            if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Found a link at $($parent.FullName)"
            }
        }
        $folder.Delete($false)
    }
    catch { Write-Warning "Kept benchmark folder $($folder.FullName). $($_.Exception.Message)" }
}

# Check between rounds, outside both timers. Keep completed reports on a stop.
function Assert-PasteStorage {
    foreach ($path in @($Root, $ToRoot)) {
        if (!$path) { continue }
        $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($path))
        if (!$drive.IsReady -or $drive.AvailableFreeSpace -lt 8GB) {
            throw "The benchmark needs a ready local volume with at least 8 GiB free. Check $path"
        }
    }
    $query = "*[System[(Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= 60000] and " +
        "(Provider[@Name='disk'] or Provider[@Name='Ntfs'] or Provider[@Name='Microsoft-Windows-Ntfs'] or " +
        "Provider[@Name='stornvme'] or Provider[@Name='storahci'] or Provider[@Name='Microsoft-Windows-StorPort'] or " +
        "Provider[@Name='Microsoft-Windows-WHEA-Logger'])]]"
    $log = [System.Diagnostics.Eventing.Reader.EventLogQuery]::new('System', 'LogName', $query)
    $log.ReverseDirection = $true
    $reader = [System.Diagnostics.Eventing.Reader.EventLogReader]::new($log)
    try {
        $eventRecord = $reader.ReadEvent()
        if ($eventRecord) {
            try { throw "Benchmark stopped after a recent Windows storage or hardware warning ($($eventRecord.ProviderName) $($eventRecord.Id)). Check the System log." }
            finally { $eventRecord.Dispose() }
        }
    }
    finally { $reader.Dispose() }
}
