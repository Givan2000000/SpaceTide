# Run with no arguments to inspect the schedule. Only -Run starts a transfer.
[CmdletBinding()]
param(
    [switch]$Run,
    [switch]$Pair64Only,
    [switch]$Smoke,
    [ValidateSet(16,32)][int]$RobocopyThreads = 16,
    [switch]$Handler,
    [switch]$StaggerFirst,
    [ValidateRange(0,4096)][int]$FirstKiB = 0,
    [string]$Root,
    [string]$ToRoot,
    [string]$Previous,
    [string]$Candidate = "$PSScriptRoot\..\src\NativePaste\bin\Tests\publish\SpaceTideHelper.exe",
    [string]$Driver = "$PSScriptRoot\..\src\Spacetide\bin\Tests\SpaceTide.exe",
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedCandidateSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedPreviousSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedPreviousTransferSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedCandidateTransferSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedDesktopSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedDriverSha256
)

$ErrorActionPreference = 'Stop'
if ($Handler -and ($FirstKiB -or $StaggerFirst)) {
    throw 'The file-manager command takes no developer overrides.'
}
if ($Smoke -and $Pair64Only) { throw 'Use either -Smoke or -Pair64Only.' }
$robocopy = if ($RobocopyThreads -eq 32) { '{robocopyj32}' } else { '{robocopyj}' }
$route = if ($Handler) { 'handler' } else { 'generated' }
if ($FirstKiB -and (!$Pair64Only -or $FirstKiB % 4)) {
    throw 'Use -FirstKiB only with -Pair64Only and a multiple of 4 KiB.'
}
if ($StaggerFirst -and (!$FirstKiB -or $FirstKiB -ge 4096)) {
    throw 'Use -StaggerFirst with a smaller first request between 4 and 4092 KiB.'
}
$launchNote = '  paired launch with parent console, return measured at child exit on a private desktop'
$cases = [ordered]@{
    ten      = @{ Passes = 3; Files = 10;   Folders = 2;  Size = '40.0 KB' }
    flat128  = @{ Passes = 2; Files = 128;  Folders = 1;  Size = '512 KB' }
    pair64   = @{ Passes = 4; Files = 2;    Folders = 1;  Size = '128 MB';  Large = 64 }
    many2048 = @{ Passes = 4; Files = 2048; Folders = 16; Size = '8.00 MB' }
    pair1g   = @{ Passes = 2; Files = 2;    Folders = 1;  Size = '2.00 GB'; Large = 1024 }
}

function New-PasteSchedule {
    foreach ($name in $cases.Keys) {
        if ($Pair64Only -and $name -ne 'pair64') { continue }
        if ($Smoke -and $name -ne 'ten') { continue }
        for ($pass = 1; $pass -le $cases[$name].Passes; $pass++) {
            foreach ($order in 'PNR','PRN','NPR','NRP','RPN','RNP') {
                [pscustomobject]@{ Route = $route; Workload = $name; Pass = $pass; Order = $order; RobocopyThreads = $RobocopyThreads }
            }
            if ($Smoke) { break }
        }
    }
}

function Get-PasteMethods($spec, $order) {
    # A handler list selects the top-level items, even for a tree of folders.
    # Only a synthetic selection of the source folder adds a wrapper directory.
    $layout = if ($Handler -or $spec.Folders -eq 1) { 'files' } else { 'folder' }
    $options = if ($Handler) { 'copy "*{list}" "{to}"' }
               elseif ($layout -eq 'files') { '--bench-paste "{to}" --individual' }
               else { '--bench-paste "{to}"' }
    if ($ToRoot -and !$Handler) { $options += ' --bench-source "{from}"' }
    $probe = if ($FirstKiB) { " --first-kib $FirstKiB" } else { '' }
    if ($StaggerFirst) { $probe += ' --stagger-first' }
    $methods = @{
        P = "Previous helper | $Previous | $options"
        N = "Prototype | $Candidate | $options$probe"
        R = "Robocopy /E /MT:$RobocopyThreads /J | $robocopy | $layout"
    }
    "Warm-up | $robocopy | $layout"
    foreach ($key in $order.ToCharArray()) { $methods[[string]$key] }
}

function Get-PasteTarget($folder) {
    if (!$ToRoot) { return "$folder\to" }
    return "$ToRoot\$([IO.Path]::GetFileName($folder))\to"
}

function Read-PasteRound($round, $folder, [string[]]$lines) {
    $target = Get-PasteTarget $folder
    $spec = $cases[$round.Workload]
    $labels = @(Get-PasteMethods $spec $round.Order)
    $count = $spec.Files.ToString('N0', [cultureinfo]::InvariantCulture)
    $unit = if ($spec.Folders -eq 1) { 'folder' } else { 'folders' }
    $summary = "Copying $count files ($($spec.Size)) in $($spec.Folders) $unit, made in "
    if ($lines.Count -lt 13 -or !$lines[1].StartsWith($summary) -or
        !$lines[2].StartsWith("  from $folder\from  (") -or !$lines[3].StartsWith("  to   $target  (") -or
        $lines[4].Trim() -ne 'the files are opened without buffering before each run' -or
        $lines -match 'FAILED:|NOT WHOLE:|THE COPY DIFFERS' -or
        ($lines | Where-Object { $_ } | Select-Object -Last 1) -ne 'Every copy holds every file.') {
        throw "Unexpected workload, paths or incomplete copy in $folder"
    }
    $rows = @($lines | Where-Object { $_ -match ' ms to return,' })
    if ($rows.Count -ne 4) { throw "Missing or extra method in $folder" }
    $images = @($lines -cmatch '^  launched image ')
    if ($images.Count -ne 4) { throw 'Missing executable evidence. Rebuild the benchmark driver.' }
    $times = @{}
    for ($i = 0; $i -lt 4; $i++) {
        $expected = $labels[$i].Split('|')[1].Trim()
        if ($expected -eq $robocopy) { $expected = Join-Path ([Environment]::SystemDirectory) 'robocopy.exe' }
        if (![string]::Equals($images[$i], "  launched image $expected", [StringComparison]::OrdinalIgnoreCase)) {
            throw "Unexpected executable at position $i. No timing accepted."
        }
        $label = [regex]::Escape($labels[$i].Split('|')[0].Trim())
        if ($rows[$i] -notmatch "^\s+$label\s+[\d,.]+ s\s+[\d,]+\s+[\d,.]+\s+(\d+\.\d+) ms to return, (\d+\.\d+) ms including flush(?:;|$)") {
            throw "Unexpected timing or order in $folder at position $i"
        }
        $exitMs = [decimal]$Matches[1]
        $flushMs = [decimal]$Matches[2]
        if ($exitMs -le 0 -or $flushMs -lt $exitMs) { throw "Invalid time in $folder" }
        $read = $written = $null
        if ($rows[$i] -match 'whole disk ([\d,.]+) MiB read, ([\d,.]+) MiB written') {
            $read = [decimal]$Matches[1].Replace(',', '')
            if (!$ToRoot) { $written = [decimal]$Matches[2].Replace(',', '') }
        }
        if ($ToRoot -and $rows[$i] -match 'destination disk [\d,.]+ MiB read, ([\d,.]+) MiB written') {
            $written = [decimal]$Matches[1].Replace(',', '')
        }
        if ($i -gt 0) {
            $resident = $commit = $null
            if ($rows[$i] -match 'peak resident (\d+) bytes, peak commit (\d+) bytes') {
                $resident = [long]$Matches[1]
                $commit = [long]$Matches[2]
            }
            $times[[string]$round.Order[$i-1]] = @{
                Exit = $exitMs; Flush = $flushMs; Read = $read; Written = $written
                Resident = $resident; Commit = $commit
            }
        }
    }
    $n = $times.N
    $r = $times.R
    # The counters cover the whole disk. A shortfall matters even though a
    # sufficient count cannot prove which program caused the physical I/O.
    $coverage = if ($spec.Large) {
        $payload = $spec.Files * $spec.Large
        $counters = @($n.Read, $n.Written, $r.Read, $r.Written)
        if ($counters -contains $null) { 'unknown' }
        elseif (@($counters -lt $payload).Count) { 'short' }
        else { 'covered' }
    } else { 'small files' }
    [pscustomobject]@{
        RobocopyThreads = $RobocopyThreads
        Route = $round.Route; Workload = $round.Workload; Pass = $round.Pass; Order = $round.Order
        Launch = if ($lines -contains $launchNote) { 'parent console' } else { 'original' }
        SourceVolume = [IO.Path]::GetPathRoot($folder); TargetVolume = [IO.Path]::GetPathRoot($target)
        CandidateExit = $n.Exit; RobocopyExit = $r.Exit; PreviousExit = $times.P.Exit
        CandidateFlush = $n.Flush; RobocopyFlush = $r.Flush; PreviousFlush = $times.P.Flush
        CandidateReadMiB = $n.Read; CandidateWrittenMiB = $n.Written
        RobocopyReadMiB = $r.Read; RobocopyWrittenMiB = $r.Written
        CandidatePeakResidentBytes = $n.Resident; CandidatePeakCommitBytes = $n.Commit
        RobocopyPeakResidentBytes = $r.Resident; RobocopyPeakCommitBytes = $r.Commit
        PreviousPeakResidentBytes = $times.P.Resident; PreviousPeakCommitBytes = $times.P.Commit
        WholeDiskCounters = $coverage
        ExitMargin = $r.Exit - $n.Exit; FlushMargin = $r.Flush - $n.Flush
    }
}

. (Join-Path $PSScriptRoot 'copy-storage.ps1')

$schedule = @(New-PasteSchedule)
if (!$Run) { $schedule; return }
if (!$Root -or !$Previous) { throw 'Supply a new -Root directory and a developer helper for -Previous.' }
$Root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Root).TrimEnd('\')
if ($ToRoot) {
    $ToRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ToRoot).TrimEnd('\')
    if ([IO.Path]::GetPathRoot($Root) -eq [IO.Path]::GetPathRoot($ToRoot) -or (Test-Path -LiteralPath $ToRoot)) {
        throw 'Use a new -ToRoot directory on a different drive.'
    }
}
if (Test-Path -LiteralPath $Root) { throw "Choose a new directory. $Root already exists." }
Assert-PasteStorage
$Driver = (Get-Item -LiteralPath $Driver).FullName
$Previous = (Get-Item -LiteralPath $Previous).FullName
$Candidate = (Get-Item -LiteralPath $Candidate).FullName
$programs = @($Driver, $Previous, $Candidate, (Join-Path ([Environment]::SystemDirectory) 'robocopy.exe'))
$previousLibrary = Get-PasteLibrary $Previous PreviousTransfer $ExpectedPreviousTransferSha256
$candidateLibrary = Get-PasteLibrary $Candidate CandidateTransfer $ExpectedCandidateTransferSha256
$desktop = Get-PasteLibrary $Driver Desktop $ExpectedDesktopSha256
if (($previousLibrary -or $candidateLibrary) -and !$Handler) { throw 'Use -Handler to compare a launcher.' }
if (($previousLibrary -and !$ExpectedPreviousSha256) -or ($candidateLibrary -and !$ExpectedCandidateSha256) -or
    ($desktop -and !$ExpectedDriverSha256)) { throw 'Pin each launcher executable as well as its library.' }
$expected = @($ExpectedDriverSha256, $ExpectedPreviousSha256, $ExpectedCandidateSha256, $null)
if ($previousLibrary) { $programs += $previousLibrary; $expected += $ExpectedPreviousTransferSha256 }
if ($candidateLibrary) { $programs += $candidateLibrary; $expected += $ExpectedCandidateTransferSha256 }
if ($desktop) { $programs += $desktop; $expected += $ExpectedDesktopSha256 }
$streams = @()
$destination = $null
$oldData = $env:SPACETIDE_DATA
try {
    # Hold the exact builds for the entire series. A concurrent rebuild must use a different folder.
    foreach ($program in $programs) { $streams += [IO.File]::OpenRead($program) }
    $builds = @(Get-FileHash -LiteralPath $programs -Algorithm SHA256)
    for ($i = 0; $i -lt $expected.Count; $i++) {
        if ($expected[$i] -and $builds[$i].Hash -ne $expected[$i]) { throw "Unexpected SHA-256 for $($programs[$i])." }
    }
    if ($builds[1].Hash -eq $builds[2].Hash -and $ExpectedPreviousTransferSha256 -eq $ExpectedCandidateTransferSha256) {
        throw 'Previous and candidate contain the same build.'
    }
    New-Item -ItemType Directory -Path $Root | Out-Null
    if ($ToRoot) { $destination = New-Item -ItemType Directory -Path $ToRoot }
    $env:SPACETIDE_DATA = (New-Item -ItemType Directory -Path "$Root\data").FullName
    $builds | Export-Csv "$Root\builds.csv" -NoTypeInformation
    $schedule | Export-Csv "$Root\schedule.csv" -NoTypeInformation
    $results = foreach ($round in $schedule) {
        Assert-PasteStorage
        $name = $round.Workload
        $spec = $cases[$name]
        $folder = "$Root\$name-p$($round.Pass)-$($round.Order)"
        $methods = "$folder.methods.txt"
        Get-PasteMethods $spec $round.Order | Set-Content -LiteralPath $methods -Encoding utf8
        $data = if ($spec.Large) { '--files',0,'--large-count',2,'--large-mb',$spec.Large }
                elseif ($spec.Folders -eq 1) { '--files',$spec.Files,'--bytes',4096,'--flat' }
                else { '--files',$spec.Files,'--bytes',4096,'--folders',$spec.Folders }
        $arguments = @('--bench-copy',$folder) + $data + @('--only','also','--also',$methods,'--repeat',1,
            '--flush-target','--check','--paired-launch','--settle',12,'--out',"$folder.txt")
        if ($ToRoot) { $arguments += @('--to',(Get-PasteTarget $folder)) }
        $arguments | Set-Content -LiteralPath "$folder.args.txt" -Encoding utf8
        $methodLock = [IO.File]::OpenRead($methods)
        $roundDestination = $null
        try {
            if ($ToRoot) {
                $roundDestination = New-Item -ItemType Directory -Path (Split-Path -Parent (Get-PasteTarget $folder))
            }
            & $Driver @arguments | Out-Null
        }
        finally {
            $methodLock.Dispose()
            Remove-EmptyPasteFolder $roundDestination
        }
        if ($LASTEXITCODE -ne 0) { throw "Driver failed with exit code $LASTEXITCODE. See $folder.txt" }
        $lines = Get-Content -LiteralPath "$folder.txt" -Encoding utf8
        if ($lines -notcontains $launchNote) {
            throw "Paired launch was not confirmed. Inspect $folder.txt and run the current driver from a console."
        }
        if ($lines -notcontains 'Copies checked against the originals and generated bytes: 4.') {
            throw "Missing integrity checks. Inspect $folder.txt and use the current developer driver."
        }
        $result = Read-PasteRound $round $folder $lines
        Assert-PasteStorage
        $result | Export-Csv -LiteralPath "$Root\pairs.csv" -Append -NoTypeInformation
        $result
    }
    foreach ($group in $results | Group-Object Workload) {
        [pscustomobject]@{
            RobocopyThreads = $RobocopyThreads
            Route = $route; Workload = $group.Name; Pairs = $group.Count
            FasterAtExit = @($group.Group | Where-Object ExitMargin -gt 0).Count
            FasterThroughFlush = @($group.Group | Where-Object FlushMargin -gt 0).Count
            TiedThroughFlush = @($group.Group | Where-Object FlushMargin -eq 0).Count
            SlowerThroughFlush = @($group.Group | Where-Object FlushMargin -lt 0).Count
            FasterThanPrevious = @($group.Group | Where-Object { $_.CandidateFlush -lt $_.PreviousFlush }).Count
        }
    }
}
finally {
    $env:SPACETIDE_DATA = $oldData
    foreach ($stream in $streams) { $stream.Dispose() }
    Remove-EmptyPasteFolder $destination
}
