# Preview unless -Run is present. See docs/copy-benchmarks.md.
[CmdletBinding()]
param(
    [switch]$Run, [switch]$Smoke, [switch]$InteractiveDesktop,
    [ValidateSet('Copy','Move','Both')][string]$Operation = 'Copy',
    [ValidateSet('Tiny','Office','Downloads','Project','Album','Archive','Pair64','Video','Pair1G','Single5G','Project10K')]
    [string[]]$Cases = @('Office','Downloads','Project','Album','Archive','Pair64'),
    [ValidateRange(1,5)][int]$Cycles = 1,
    [switch]$Warm, [switch]$DirectOnly, [switch]$NoTeraCopy, [switch]$CompareMoveVerification, [switch]$SkipMoveFlush,
    # For a hard drive source: other data written to its drive and removed before each run, so the source is
    # read from the disks and not from the drive's own memory of what it wrote last.
    [ValidateRange(0,65536)][int]$AgeSourceMiB,
    [string]$Root, [string]$ToRoot,
    [string]$TeraCopy = "$env:ProgramFiles\TeraCopy\TeraCopy.exe",
    # Windows' own copy, the one File Explorer runs: the path of WindowsCopy.exe, built from windows-copy.cpp
    # beside this script as its first lines say. Without it that program is left out.
    [string]$WindowsCopy,
    # FastCopy's command line program, fcp.exe. Without it that program is left out. Its settings are the ones it
    # comes with, except that it writes no log of the files, which makes it faster.
    [string]$FastCopy,
    # With an odd number of programs each order also runs reversed, so that each program follows every other
    # equally often. -OnePass keeps the forward orders only: each program still runs once in each position.
    [switch]$OnePass,
    [string]$Helper = "$PSScriptRoot\..\src\Launcher\bin\Release\SpaceTide.exe",
    [string]$Driver = "$PSScriptRoot\..\src\Spacetide\bin\Tests\SpaceTide.exe",
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedHelperSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedTransferSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedDesktopSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedDriverSha256
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'copy-storage.ps1')
$profiles = [ordered]@{
    Office    = @('--files',100,'--folders',10,'--profile','office')
    Downloads = @('--files',144,'--folders',12,'--mix','--large-count',2,'--large-mb',64)
    Project   = @('--files',1000,'--folders',50,'--profile','project')
    Album     = @('--files',100,'--folders',5,'--profile','album')
    Archive   = @('--files',498,'--folders',20,'--mix','--large-count',2,'--large-mb',48)
    Pair64    = @('--files',0,'--large-count',2,'--large-mb',64)
    Video     = @('--files',0,'--large-count',1,'--large-mb',1152)
    Pair1G    = @('--files',0,'--large-count',2,'--large-mb',1024)
    Single5G  = @('--files',0,'--large-count',1,'--large-mb',5120)
    Project10K = @('--files',10000,'--folders',100,'--profile','project')
    Tiny      = @('--files',10,'--folders',2,'--bytes',4096)
}
$profiles.Smoke = $profiles.Tiny
if (!$Cases -or @($Cases | Sort-Object -Unique).Count -ne $Cases.Count) { throw 'Select distinct workloads.' }
$workloads = if ($Smoke) { 'Smoke' } else { $profiles.Keys | Where-Object { $Cases -contains $_ } }
$methods = [ordered]@{ SpaceTide = ''; 'Robocopy 16 J' = '{robocopyj}'; 'Robocopy 32 J' = '{robocopyj32}' }
if (!$DirectOnly) { $methods['Robocopy 16'] = '{robocopy16}'; $methods['Robocopy 32'] = '{robocopy32}' }
if (!$NoTeraCopy) { $methods['TeraCopy'] = '' }
if ($WindowsCopy) { $methods['Windows copy'] = '' }
if ($FastCopy) { $methods['FastCopy'] = '' }
$names = @($methods.Keys)
# Each command runs once per position. Also reverse the orders for odd-sized fields.
$pattern = @(0)
for ($i = 1; $i -lt $names.Count; $i++) {
    $pattern += if ($i % 2) { ($i + 1) / 2 } else { $names.Count - $i / 2 }
}
$reversed = $names.Count % 2 -and !$OnePass
$rounds = if ($Smoke) { 1 } else { $Cycles * $names.Count * (1 + $reversed) }
$operations = if ($Operation -eq 'Both') { 'Copy','Move' } else { $Operation }
if ($CompareMoveVerification -and ($Operation -eq 'Copy' -or ($Run -and !$ToRoot))) {
    throw 'Use -CompareMoveVerification with Move or Both and a separate destination disk.'
}
if ($SkipMoveFlush -and ($Operation -ne 'Move' -or $CompareMoveVerification -or ($Run -and !$ToRoot))) {
    throw 'Use -SkipMoveFlush with Move, a separate destination disk and no verification comparison.'
}
$schedule = foreach ($op in $operations) {
  foreach ($task in $workloads) {
    for ($k = 0; $k -lt $rounds; $k++) {
        $order = @($pattern | ForEach-Object { $names[($_ + $k) % $names.Count] })
        if ($reversed -and ($k % (2 * $names.Count)) -ge $names.Count) { [array]::Reverse($order) }
        # Repeat the identical launch order with read-back off. Alternate which mode goes first.
        $modes = if ($CompareMoveVerification -and $op -eq 'Move') { @([bool]($k % 2), !($k % 2)) } else { !$SkipMoveFlush }
        foreach ($verify in $modes) {
            [pscustomobject]@{ Workload=$task; Round=$k+1; Order=$order -join ', '; Operation=$op; VerifyMoves=$verify; SkipMoveFlush=$SkipMoveFlush.IsPresent }
        }
    }
  }
}
if (!$Run) { $schedule; return }

function Get-NewRoot([string]$path) {
    if ($path -notmatch '^[a-z]:\\' -or $path -match '[{}*?"|]' -or $path.Substring(2).Contains(':')) {
        throw 'Supply an absolute new directory on a local drive.'
    }
    $full = [IO.Path]::GetFullPath($path).TrimEnd('\')
    if ($full.Length -lt 4 -or (Test-Path -LiteralPath $full)) { throw "Folder already exists or is a root: $full" }
    $parent = Get-Item -LiteralPath (Split-Path -Parent $full) -Force
    while ($parent) {
        if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Use a path without links or mount points.' }
        $parent = $parent.Parent
    }
    $full
}

# Check the profile the selected program actually reads. A portable installation
# keeps its settings beside the executable, even if an installed copy also exists.
function Assert-TeraCopySettings {
    $folder = Split-Path -Parent $TeraCopy
    if (!(Test-Path -LiteralPath (Join-Path $folder 'Portable') -PathType Leaf)) {
        $folder = Join-Path $env:APPDATA 'TeraCopy'
    }
    $config = Join-Path $folder 'Options.ini'
    $inTransfer = $false
    $off = $false
    if (Test-Path -LiteralPath $config -PathType Leaf) {
        foreach ($line in (Get-Content -LiteralPath $config)) {
            if ($line -match '^\s*\[') { $inTransfer = $line -match '^\s*\[Transfer\]\s*$' }
            if ($line -notmatch '^\s*TestAlways\s*=') { continue }
            if (!$inTransfer -or $off -or $line -notmatch '^TestAlways=0$') {
                throw 'Ambiguous or enabled TeraCopy automatic testing. Check Options.ini or use -NoTeraCopy.'
            }
            $off = $true
        }
    }
    if (!$off) { throw 'Cannot confirm TeraCopy automatic testing is off. Check Options.ini or use -NoTeraCopy.' }
}

# The packaged app also hosts the user's idle, long-lived Explorer listener.
# Only exempt the exact listener already registered and running before this suite.
# Transfer workers, new processes, visible dialogs and unknown owners still block it.
function Get-IdlePasteListener {
    $key = Get-Item -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue
    if (!$key) { return }
    $command = $key.GetValue('SpaceTidePaste', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    if ($command -isnot [string] -or $command -notmatch '^"([A-Z]:\\[^"]+\\SpaceTide\.exe)" --explorer-paste-keys( --default)?$') { return }
    $exe = $Matches[1]
    $listeners = @(Get-CimInstance Win32_Process -Filter "Name='SpaceTide.exe'" | Where-Object {
        $_.ExecutablePath -eq $exe -and $_.CommandLine -ceq $command
    })
    if ($listeners.Count -eq 1) { $listeners[0] }
}

function Test-OtherCopyJob {
    foreach ($process in (Get-Process -Name $processNames -ErrorAction SilentlyContinue)) {
        if (!$listener -or $process.Id -ne $listener.ProcessId -or $process.MainWindowHandle -ne [IntPtr]::Zero) { return $true }
        $current = Get-IdlePasteListener
        if (!$current -or $current.ProcessId -ne $process.Id -or $current.CreationDate -ne $listener.CreationDate) { return $true }
    }
    return $false
}

function Wait-CopyStorage {
    Assert-PasteStorage
    $streak = 0
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        $samples = Get-CimInstance Win32_PerfFormattedData_PerfDisk_PhysicalDisk
        $cpu = Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'"
        $idle = $null -ne $cpu.PercentProcessorTime -and $cpu.PercentProcessorTime -le 15
        if (Get-Process -Name msbuild,ilc,cl,link -ErrorAction SilentlyContinue) { $idle = $false }
        if ($idle -and (Get-Process -Name SpaceTide -ErrorAction SilentlyContinue)) {
            $otherTests = Get-CimInstance Win32_Process -Filter "Name='SpaceTide.exe'" |
                Where-Object { $_.CommandLine -match '\s--(bench[\w-]*|render[\w-]*|fixtures|[\w-]+-test)(\s|$)' }
            if ($otherTests) { $idle = $false }
        }
        foreach ($disk in $disks) {
            $sample = @($samples | Where-Object { $_.Name -like "$($disk.Number) *" })
            if ($sample.Count -ne 1 -or $sample[0].PercentIdleTime -lt 95 -or
                $sample[0].CurrentDiskQueueLength -ne 0 -or $sample[0].DiskBytesPersec -ge 1MB) { $idle = $false }
        }
        if ($idle) { $streak++ } else { $streak = 0 }
        if ($streak -eq 3) { break }
        Start-Sleep -Seconds 2
    }
    if ($streak -lt 3) { throw 'The CPU, storage, another test or a build is busy. No additional rounds started.' }
    Assert-PasteStorage
    if ($workloads -contains 'Single5G') {
        # The generated source and one destination coexist until the byte check completes.
        $minimum = if ($ToRoot) { 13GB } else { 18GB }
        foreach ($path in $paths) {
            if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($path)).AvailableFreeSpace -lt $minimum) {
                throw 'The 5 GiB case needs room for the source and copy plus 8 GiB free on each drive.'
            }
        }
    }
    foreach ($disk in $disks) {
        $current = Get-Disk -Number $disk.Number
        if ($current.UniqueId -ne $disk.UniqueId -or $current.HealthStatus -ne 'Healthy' -or $current.OperationalStatus -ne 'Online') {
            throw 'Storage changed or is unhealthy.'
        }
    }
    if (Test-OtherCopyJob) { throw 'Close other copy jobs before benchmarking.' }
}

function Read-CopyResults($round, [string[]]$order, [string[]]$lines) {
    $op = $round.Operation
    $checks = if ($op -eq 'Move') { 'Moves checked against generated bytes and source removal' }
              else { 'Copies checked against the originals and generated bytes' }
    $prep = if ($Warm) { '  the files are read through Windows'' cache before each run' }
            else { '  the files are opened without buffering before each run' }
    $images = @($lines -cmatch '^  launched image ')
    if ($images.Count -ne $order.Count) { throw 'Missing executable evidence. Rebuild the benchmark driver.' }
    $inventory = @($lines -match '^  generated ')
    $rows = @($lines -match ' ms to return,')
    if ($AgeSourceMiB -and $lines -notcontains "  $AgeSourceMiB MiB of other data is written to the source's drive and removed before each run") {
        throw "The source was not aged for $($round.Workload) round $($round.Round)."
    }
    $context = if ($InteractiveDesktop) { 'the interactive desktop' } else { 'a private desktop' }
    if ($lines -notcontains "  paired launch with parent console, return measured at child exit on $context" -or
        $lines -notcontains $prep -or $lines -notcontains "$($checks): $($order.Count)." -or
        $lines -notcontains 'Every copy holds every file.' -or $lines -match 'FAILED:|NOT WHOLE|THE COPY DIFFERS' -or
        $rows.Count -ne $order.Count -or $inventory.Count -ne 1 -or
        $inventory[0] -notmatch "^  generated (\d+) files, (\d+) bytes, (\d+) directories, $op$") {
        throw "Incomplete validation for $($round.Workload) round $($round.Round)."
    }
    $count = [long]$Matches[1]; $bytes = [long]$Matches[2]; $folders = [int]$Matches[3]
    if (!$count -or !$bytes) { throw 'Empty selection.' }
    # Reject a mislabeled run even if the programs copied the generated tree correctly.
    $profile = $profiles[$round.Workload]
    $small = [long]$profile[[array]::IndexOf($profile, '--files') + 1]
    $large = if ($profile -contains '--large-count') { [long]$profile[[array]::IndexOf($profile, '--large-count') + 1] } else { 0L }
    if ($count -ne $small + $large) { throw "Unexpected file count for $($round.Workload)." }
    if ($profile -contains '--bytes' -and $bytes -ne $small * [long]$profile[[array]::IndexOf($profile, '--bytes') + 1]) {
        throw "Unexpected fixed file size for $($round.Workload)."
    }
    if ($large) {
        $payload = $large * [long]$profile[[array]::IndexOf($profile, '--large-mb') + 1] * 1MB
        if ($bytes -lt $payload -or (!$small -and $bytes -ne $payload)) {
            throw "Unexpected large-file size for $($round.Workload)."
        }
    }
    for ($i = 0; $i -lt $order.Count; $i++) {
        $label = [regex]::Escape($order[$i])
        $key = if ($order[$i] -like 'Robocopy *') { 'Robocopy' } else { $order[$i] }
        $actual = $images[$i].Substring('  launched image '.Length)
        if (![string]::Equals($actual, $tools[$key], [StringComparison]::OrdinalIgnoreCase)) {
            throw "Unexpected executable for $($order[$i]). No timing accepted."
        }
        if ($rows[$i] -notmatch "^\s+$label\s+[\d,.]+ s\s+[\d,]+\s+[\d,.]+\s+(\d+\.\d+) ms to return, (\d+\.\d+) ms including flush;") {
            throw "Missing or misplaced timing for $label"
        }
        $exitMs = [decimal]$Matches[1]; $total = [decimal]$Matches[2]
        if ($exitMs -le 0 -or $total -lt $exitMs) { throw 'Invalid timing.' }
        # The shared selection list already exists. Keep the runner's per-launch
        # setup separate from the child process, without changing either clock.
        if ($rows[$i] -notmatch 'setup (\d+\.\d+) ms, launch to exit (\d+\.\d+) ms,') {
            throw "Missing process timing for $label"
        }
        $setupMs = [decimal]$Matches[1]; $processMs = [decimal]$Matches[2]
        # The driver prints return to tenths of a millisecond and both parts to thousandths.
        if ($processMs -le 0 -or [math]::Abs($setupMs + $processMs - $exitMs) -gt 0.051) {
            throw "Inconsistent process timing for $label"
        }
        $commit = $read = $written = $null
        if ($rows[$i] -match 'peak commit (\d+) bytes') { $commit = [long]$Matches[1] }
        if ($rows[$i] -match 'whole disk ([\d,.]+) MiB read, ([\d,.]+) MiB written') {
            $read = [decimal]$Matches[1].Replace(',', '')
            if (!$ToRoot) { $written = [decimal]$Matches[2].Replace(',', '') }
        }
        if ($ToRoot -and $rows[$i] -match 'destination disk [\d,.]+ MiB read, ([\d,.]+) MiB written') {
            $written = [decimal]$Matches[1].Replace(',', '')
        }
        # A cold run reads the selection from its drive. Reject one that found it in memory.
        # A move within a volume reads nothing, and the counter cannot resolve a selection under 4 MiB.
        if (!$Warm -and $bytes -ge 4MB -and ($op -ne 'Move' -or $ToRoot) -and ($null -eq $read -or $read * 1MB -lt 0.9 * $bytes)) {
            throw "$($order[$i]) did not read the selection from its drive. No timing accepted."
        }
        [pscustomobject]@{
            Operation=$op; Route=$route; Input=$inputState; Workload=$round.Workload; VerifyMoves=$round.VerifyMoves; SkipMoveFlush=$round.SkipMoveFlush
            Files=$count; Directories=$folders; Bytes=$bytes; Round=$round.Round; Position=$i+1
            Program=$order[$i]; SHA256=$hashes[$key]
            TransferSHA256=if ($key -eq 'SpaceTide') { $hashes.Transfer }
            SetupMs=$setupMs; LaunchToExitMs=$processMs; ReturnMs=$exitMs; FlushedMs=$total; PeakCommitBytes=$commit
            DiskReadMiB=$read; DiskWrittenMiB=$written; Checked=$true
        }
    }
}

function Invoke-CopyRound($round) {
    Wait-CopyStorage
    if (!$NoTeraCopy) { Assert-TeraCopySettings }
    $op = $round.Operation
    $order = $round.Order -split ', '
    $name = "$op-$($round.Workload)-$($round.Round)"
    if (!$round.VerifyMoves) { $name += '-NoReadBack' }
    # The settings SpaceTide comes with. A copy may finish as soon as Windows holds the files, as the other programs' do.
    @('PasteAsks=False','PasteVerify=False','CopyWaitForDrive=False','CopyThreads=0',
        "VerifyMoves=$($round.VerifyMoves)","SkipMoveFlush=$($round.SkipMoveFlush)") |
        Set-Content -LiteralPath "$env:SPACETIDE_DATA\settings.ini" -Encoding ascii
    $folder = "$Root\$name"
    $data = $profiles[$round.Workload]
    $arguments = @('--no-elevate','--bench-copy',$folder) + $data + @('--only','also','--also',"$folder.methods",
        '--paired-launch','--check','--flush-target','--settle',2,'--out',"$folder.txt")
    if ($op -eq 'Move') { $arguments += '--paired-move' }
    if ($InteractiveDesktop) { $arguments += '--interactive-desktop' }
    if ($Warm) { $arguments += '--warm' }
    if ($AgeSourceMiB) { $arguments += @('--age-source',$AgeSourceMiB) }
    if ($ToRoot) { $arguments += @('--to',"$ToRoot\$name") }
    # All commands use the same desktop, including GUI programs.
    $commands = foreach ($label in $order) {
        if ($label -eq 'SpaceTide') { "$label | $Helper | $op " + '"*{list}" "{to}"' }
        elseif ($label -eq 'TeraCopy') { "$label | $TeraCopy | $op " + '"*{list}" "{to}" /SkipAll /Close' }
        elseif ($label -eq 'FastCopy') {
            # The backslash after the target keeps a single folder's own name, as the other programs do.
            $mode = if ($op -eq 'Move') { 'move' } else { 'force_copy' }
            "$label | $FastCopy | /cmd=$mode /verify=FALSE /filelog=FALSE " + '/srcfile="{list}" /to="{to}\"'
        }
        elseif ($label -eq 'Windows copy') { "$label | $WindowsCopy | $op " + '"*{list}" "{to}"' }
        else { "$label | $($methods[$label]) | files" }
    }
    $commands | Set-Content -LiteralPath "$folder.methods" -Encoding utf8
    Write-Host "$name  $($round.Order)"
    $methodLock = [IO.File]::OpenRead("$folder.methods")
    try {
        & $Driver @arguments | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Driver failed. Inspect $folder.txt" }
    }
    finally { $methodLock.Dispose() }
    Assert-PasteStorage
    if (Test-OtherCopyJob) { throw 'A copy process remained open.' }
    if (!$NoTeraCopy) { Assert-TeraCopySettings }
    if ($op -eq 'Move' -and $ToRoot) {
        # Refuse to report a faster time for a command that ignored the requested setting.
        $record = (Get-Content -LiteralPath "$env:SPACETIDE_DATA\copies.log" -Encoding utf8 -Tail 1) -split "`t"
        $flags = if ($round.VerifyMoves) { 'v' } elseif ($round.SkipMoveFlush) { 'f' } else { '' }
        if ($record.Count -lt 16 -or $record[2] -ne 'm' -or $record[4] -ne $flags -or
            $record[14] -ne "$ToRoot\$name\also") { throw "Cannot confirm move verification and write confirmation for $name." }
    }
    Read-CopyResults $round $order (Get-Content -LiteralPath "$folder.txt" -Encoding utf8)
}

function Get-Median($values) {
    $sorted = @($values | Sort-Object)
    $mid = [int][math]::Floor($sorted.Count / 2)
    ($sorted[$mid] + $sorted[$sorted.Count - 1 - $mid]) / 2
}



# All headings and labels come from the fixed schedule. Raw reports containing paths stay local.
function Write-CopyChart($summary) {
    $html = @'
<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>SpaceTide file transfers</title>
<style>
*{box-sizing:border-box}body{margin:auto;padding:4vw;max-width:1120px;background:#f6f8fa;color:#142d41;font:16px/1.5 system-ui}
h1{font-size:clamp(24px,4vw,34px);letter-spacing:-.03em;margin:0}p{color:#455e70;margin:.5em 0}
div{overflow-x:auto;margin:1.35rem 0;background:white;border:1px solid #d5dfe7}
table{border-collapse:collapse;font-variant-numeric:tabular-nums;font-size:clamp(13px,2vw,15px);width:100%}
th,td{text-align:right;padding:14px 12px;border-bottom:1px solid #e1e7ec;white-space:nowrap}
thead{background:#203c50;color:white}th{font-weight:600}th:first-child{text-align:left}
small{display:block;font-weight:400;color:#597184}strong{color:#036354;background:#daf5ee;padding:4px 6px}
@media screen and (max-width:760px){
thead{position:absolute;clip-path:inset(50%);width:1px;height:1px;overflow:hidden}
table,tbody,tr,th{display:block}tbody th{background:#203c50;color:white;white-space:normal}small{color:#e2ecf5}
td{display:flex;justify-content:space-between;font-size:15px;padding:8px 12px;align-items:center}
td::before{content:attr(data-name);font-size:14px;color:#425d71}}
@media print{body{background:white}table{font-size:11px}td,th{padding:8px 5px}*{print-color-adjust:exact}}
</style>
'@
    $html += "<h1>$route transfers</h1><p>Median time in milliseconds, including launch and final flush. Lower is faster. Best time in each row highlighted.</p>"
    $html += '<div><table><thead><tr><th scope="col">Test</th>'
    foreach ($name in $names) {
        $label = $name -replace 'Robocopy (\d+)', 'Robocopy<br>/MT:$1' -replace ' J$', ' /J'
        $html += "<th scope='col'>$label</th>"
    }
    $html += '</tr></thead><tbody>'
    foreach ($group in ($summary | Group-Object Operation,Workload,VerifyMoves)) {
        $rows = $group.Group
        $first = $rows[0]
        $selection = switch ($first.Workload) {
            'Tiny' { 'ten 4 KiB files' }
            'Single5G' { 'one 5 GiB file' }
            'Pair1G' { 'two 1 GiB files' }
            'Pair64' { 'two 64 MiB files' }
            'Project10K' { '10,000 project files' }
            default { $first.Workload }
        }
        $title = "$($first.Operation) $selection"
        if ($first.Operation -eq 'Move' -and $ToRoot) {
            $title += if ($first.SkipMoveFlush) { ' (write confirmation skipped)' }
                      elseif ($first.VerifyMoves) { ' (verification on)' } else { ' (verification off)' }
        }
        $count = if ($first.Files -eq 1) { '1 file' } else { "$($first.Files) files" }
        $html += "<tr><th scope='row'>$title<small>$count, $([math]::Round($first.Bytes/1MB,1)) MiB</small></th>"
        $best = ($rows | Measure-Object FlushedMs -Minimum).Minimum
        foreach ($name in $names) {
            $value = ($rows | Where-Object Program -eq $name).FlushedMs
            $time = '{0:N2}' -f $value
            if ($value -eq $best) { $time = "<strong>$time</strong>" }
            $label = $name -replace 'Robocopy (\d+)', 'Robocopy /MT:$1' -replace ' J$', ' /J'
            $html += "<td data-name='$label'>$time</td>"
        }
        $html += '</tr>'
    }
    $html += "</tbody></table></div><p>$rounds rounds per test. $inputState. All outputs passed independent checks.</p>"
    if ($ToRoot -and $Operation -ne 'Copy') {
        if ($SkipMoveFlush) {
            $html += '<p>SpaceTide skipped verification and write confirmation before deleting originals. A power failure could cause data loss. The benchmark flushed all output after exit. Other commands used their usual move policies.</p>'
        } else {
            $html += '<p>SpaceTide waited for write confirmation before deleting originals. Other commands used their usual move policies.</p>'
        }
    }
    $html += '<p>SpaceTide uses Auto. Optional copy verification and background writes are off. Robocopy uses /E and adds /MOVE for moves. See rounds.csv for process times, return times and every round. See programs.csv for versions.</p></html>'
    $html | Set-Content -LiteralPath "$Root\report.html" -Encoding utf8
}

$Root = Get-NewRoot $Root
if ($ToRoot) { $ToRoot = Get-NewRoot $ToRoot }
$paths = @($Root)
if ($ToRoot) { $paths += $ToRoot }
$disks = foreach ($path in $paths) {
    $volume = Get-Volume -DriveLetter $path[0]
    if ($volume.DriveType -ne 'Fixed' -or $volume.HealthStatus -ne 'Healthy') { throw 'Use healthy local fixed volumes.' }
    Get-Partition -DriveLetter $path[0] | Get-Disk
}
if ($ToRoot -and $disks[0].Number -eq $disks[1].Number) { throw 'Use separate physical disks for cross-drive runs.' }
$route = if ($ToRoot) { 'Cross-drive' } else { 'Same drive' }
$inputState = if ($Warm) { 'Warmed' } else { 'Unbuffered preparation' }
if ($AgeSourceMiB) { $inputState += ", $AgeSourceMiB MiB of other data written to the source drive before each run" }
$Driver = (Get-Item -LiteralPath $Driver).FullName
$Helper = (Get-Item -LiteralPath $Helper).FullName
# Custom builds must be pinned independently of the selected executable.
# Refuse accidental substitutions before creating the test tree or launching anything.
if (!$ExpectedHelperSha256) {
    throw 'Supply -ExpectedHelperSha256 from the transfer program build.'
}
if (!$ExpectedDriverSha256 -and $Driver -ne [IO.Path]::GetFullPath("$PSScriptRoot\..\src\Spacetide\bin\Tests\SpaceTide.exe")) {
    throw 'A custom driver requires -ExpectedDriverSha256 from its build.'
}
$expected = @{ SpaceTide=$ExpectedHelperSha256; Driver=$ExpectedDriverSha256 }
$hashes = @{}
$tools = [ordered]@{ Driver=$Driver; SpaceTide=$Helper; Robocopy=(Join-Path ([Environment]::SystemDirectory) 'robocopy.exe') }
$transfer = Get-PasteLibrary $Helper Transfer $ExpectedTransferSha256
$desktop = Get-PasteLibrary $Driver Desktop $ExpectedDesktopSha256
if ($transfer) { $tools.Transfer = $transfer; $expected.Transfer = $ExpectedTransferSha256 }
if ($desktop) { $tools.Desktop = $desktop; $expected.Desktop = $ExpectedDesktopSha256 }
$processNames = @([IO.Path]::GetFileNameWithoutExtension($Helper),'robocopy')
$listener = Get-IdlePasteListener
if (!$NoTeraCopy) {
    $TeraCopy = (Get-Item -LiteralPath $TeraCopy).FullName
    $tools.TeraCopy = $TeraCopy
    $processNames += [IO.Path]::GetFileNameWithoutExtension($TeraCopy)
    Assert-TeraCopySettings
}
if ($WindowsCopy) {
    $WindowsCopy = (Get-Item -LiteralPath $WindowsCopy).FullName
    $tools['Windows copy'] = $WindowsCopy
    $processNames += [IO.Path]::GetFileNameWithoutExtension($WindowsCopy)
}
if ($FastCopy) {
    $FastCopy = (Get-Item -LiteralPath $FastCopy).FullName
    $tools.FastCopy = $FastCopy
    $processNames += [IO.Path]::GetFileNameWithoutExtension($FastCopy)
}
$handles = @()
$destination = $null
$previousData = $env:SPACETIDE_DATA
try {
    Assert-PasteStorage
    $versions = foreach ($key in $tools.Keys) {
        $path = $tools[$key]
        $handles += [IO.File]::OpenRead($path)
        $version = (Get-Item -LiteralPath $path).VersionInfo.FileVersion
        if ($key -eq 'TeraCopy' -and !$version) {
            $manifest = Join-Path (Split-Path -Parent $path) AppxManifest.xml
            if (Test-Path -LiteralPath $manifest) { $version = ([xml](Get-Content -LiteralPath $manifest -Raw)).Package.Identity.Version }
        }
        $hashes[$key] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($expected[$key] -and $hashes[$key] -ne $expected[$key]) {
            throw "Unexpected SHA-256 for $key. No benchmark started."
        }
        [pscustomobject]@{ Program=$key; Version=$version; SHA256=$hashes[$key]; Path=$path }
    }
    New-Item -ItemType Directory -Path $Root | Out-Null
    if ($ToRoot) { $destination = New-Item -ItemType Directory -Path $ToRoot }
    $env:SPACETIDE_DATA = (New-Item -ItemType Directory -Path "$Root\preferences").FullName
    $versions | Export-Csv -LiteralPath "$Root\programs.csv" -NoTypeInformation
    $schedule | Export-Csv -LiteralPath "$Root\schedule.csv" -NoTypeInformation
    if (!$Smoke) {
        foreach ($op in $operations) {
            $warmup = [pscustomobject]@{ Workload='Smoke'; Round=0; Operation=$op; Order=$names -join ', '; VerifyMoves=!$SkipMoveFlush; SkipMoveFlush=$SkipMoveFlush.IsPresent }
            Invoke-CopyRound $warmup | Out-Null
        }
    }
    $all = foreach ($round in $schedule) {
        $rows = @(Invoke-CopyRound $round)
        $rows | Export-Csv -LiteralPath "$Root\rounds.csv" -Append -NoTypeInformation
        $rows
    }
    if ($all.Count -ne @($schedule).Count * $names.Count) { throw 'Missing measurements.' }
    $summary = foreach ($group in ($all | Group-Object Operation,Workload,VerifyMoves,Program)) {
        $items = $group.Group
        $first = $items[0]
        if ($items.Count -ne $rounds -or @($items.Bytes | Select-Object -Unique).Count -ne 1) { throw 'Unequal workloads.' }
        [pscustomobject]@{
            Operation=$first.Operation; Route=$route; Workload=$first.Workload; Files=$first.Files; VerifyMoves=$first.VerifyMoves; SkipMoveFlush=$first.SkipMoveFlush
            Directories=$first.Directories; Bytes=$first.Bytes; Program=$first.Program; Rounds=$items.Count
            SetupMs=Get-Median $items.SetupMs; LaunchToExitMs=Get-Median $items.LaunchToExitMs
            ReturnMs=Get-Median $items.ReturnMs; FlushedMs=Get-Median $items.FlushedMs
            MinFlushedMs=($items.FlushedMs | Measure-Object -Minimum).Minimum
            MaxFlushedMs=($items.FlushedMs | Measure-Object -Maximum).Maximum
        }
    }
    $summary | Export-Csv -LiteralPath "$Root\summary.csv" -NoTypeInformation
    if (!$Smoke) { Write-CopyChart $summary }
    $summary
}
finally {
    $env:SPACETIDE_DATA = $previousData
    foreach ($handle in $handles) { $handle.Dispose() }
    Remove-EmptyPasteFolder $destination
}
