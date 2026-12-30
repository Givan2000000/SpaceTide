# Explorer Paste

The optional Explorer Paste chooser runs separately from the transfer. It checks that the
clipboard still holds the same selection. On x64 Windows 10 build 19041 and newer,
the packaged `SpaceTide.exe` starts the transfer through `SpaceTide.Transfer.dll`
without loading WPF in the transfer process. The desktop accepts Explorer
commands when native Paste is unavailable. Both paths share transfer settings, exclusions,
history and move safeguards.

Each invocation captures its own selection and starts independently by default. A separate thread
opens progress on longer jobs. If the Explorer window that started the paste is still active,
the new transfer comes to the front once. Switching to another app leaves focus there. Overlapping native pastes
from the same executable share a visible job list on the same desktop. Selecting a row shows that
worker’s controls, and each row has its own Pause, Resume or Start now and Stop or Close.
Each process retains its own review decisions, progress, pause and cancellation.
A retained report releases its place in the queue as soon as the transfer finishes. The window samples
the files in progress and shows the destination, speed, Pause and Stop. File names and folders
in the window are plain text. The report and error messages can be selected and copied. In Arabic, Persian and Urdu
the window is laid out from right to left. Names, paths and sizes stand between direction marks there
(`TextRuns.Embedded`), which are left out of a copied text. Clean jobs close
automatically unless the user keeps the report open. Skips, errors, interrupted transfers and
metadata problems keep the report visible. Each completed run adds one entry to the copy history.

**Paste with SpaceTide…** asks about matching names regardless of date. **Paste and Replace
with SpaceTide…** authorizes immediate replacement just for this paste. The worker validates
the clipboard sequence. The legacy batch command alone still asks for confirmation.
The engine can process other files during review.
Cancel stops remaining work and keeps completed transfers. The incoming and existing file
identities, sizes and timestamps are checked again before replacement.

## Settings and safeguards

**Settings → Copy / Move → File Explorer** controls the paste handler. **Copy / Move** controls preferences stored in
`settings.ini`. With no `PasteJobs` entry, Auto reserves the physical disks of the selected drive
letters together (a letter with no single disk keeps a lane of its own) and treats UNC paths and mapped
network drives as a single lane. Parallel (`PasteJobs=-1`) starts immediately without a scheduling mutex.
Fixed limits are 1, 2 and 4 jobs.
Start now overrides the wait for that job only. A job can wait for its turn before its destination
folder exists. `CopyThreads` limits concurrent files per transfer. Auto (the default)
chooses by drive type, verification and workload. The optional limits are 1, 2, 4, 8, 16, 24
and 32. Large transfers can use separate reader and writer threads within a job.
Between local NVMe drives, several threads can copy one large file at once.
The helper links the [native hashing routines](../NativeHash) directly and uses the desktop's
`HashAlgorithm` setting for verified transfers. Auto selects by CPU features and block size.
**Always use SpaceTide** skips the chooser and starts a normal SpaceTide paste.
The sign-in command stores this choice. Turning **Copy and move in File Explorer** off in Settings removes that command
and the per-user shell handler.
Explorer Paste always skips the destination prompt. `PasteAsks` still opens that prompt
for external commands. `PasteVerify` is **Auto verify**: copies are read back,
and the window's check box saves it. `PasteReport` keeps the report open after success. `PasteShowFiles` opens the window with
**Show activity** as the last transfer left it. `PasteTheme` takes SpaceTide's look (the default), follows Windows
or selects Light or Dark. `PasteBar` takes the **Progress bars** of SpaceTide (the default) or selects Automatic,
Sweep, Blocks, Chomper, Still or System (Windows' own). High Contrast takes priority.

Setup and the uninstaller ask to let a running or queued transfer finish and close neither.

**Verify moves between drives**
starts on. Only an explicit `VerifyMoves=False` permits skipping routine read-back. A Cut paste can
enable verification for this clipboard selection, which also requires write confirmation.
A clipboard override cannot turn off required move verification. The same transfer engine records
[eligible moves for Undo](../../docs/user-guide.md#undo-a-move) in the app’s local history. Disabling verification risks
losing the original if the new file is corrupt. Writes still have to succeed. A separate
opt-in, `SkipMoveFlush=True`, allows removal before write confirmation for new files
written directly between fixed NTFS drives. This requires verification off. A crash
or delayed write failure can then lose data. Replacements keep their write checks.

For external file manager commands only, `/OverwriteOlder` or `PasteReplaceOlder=True` opts into
replacing older files without a prompt. Explorer ignores this option.

`CopyWaitForDrive=True` is the **Wait until each copy is on the drive** setting, for both
SpaceTide and Explorer. Without it, a new file copied to an NTFS drive inside the PC (not
one on USB or the network) goes through Windows' cache and is done once Windows holds it,
as File Explorer's copies are; to an NVMe SSD it is written past the cache, as fast there, and
only the wait for each file is skipped. After the copy, SpaceTide opens each such file again and
flushes it, and names every file whose flush fails. A crash or power loss before then can
damage that copy. Replacements, verified copies, moves and copies to USB or network drives
wait for the drive whatever the setting says. With `CopyWaitForDrive=True`, the **Fast copy**
check box lets one copy finish early, and the legacy `PasteNameAtOnce=True` lets immediate
pastes skip the final flush of large files written past the cache. Neither permits replacing
a file early, bypassing read-back verification or removing an original.

A path explicitly handed to the helper that is on the ignore list appears in the failure report.
Ignored contents inside a selected folder stay excluded. A missing settings file uses defaults.
If an existing settings file cannot be read, Paste stops before copying so it cannot silently lose
exclusions or the request to verify copies.

In a copy that waits for the drive, each large file written past the cache needs its own
successful flush before it receives its final name. A failed flush leaves that file unpublished.

## File manager commands

A file manager can pass a selection and destination directly to the x64 launcher.
For the separate helper build, substitute `SpaceTideHelper.exe` for `SpaceTide.exe`.

~~~text
SpaceTide.exe copy <item or *list>... <folder>
SpaceTide.exe move <item or *list>... <folder>
SpaceTide.exe copy <item or *list>... <folder> /OverwriteOlder
~~~

An item is a full path. `*list` names a text file with one full path on each line (UTF-8 or UTF-16,
with or without a mark, else the system's code page), which is how such programs hand over a long
selection: `copy *{list} {target}`. `/OverwriteOlder` is the version that replaces older files
without asking. The copy starts as it does from Paste. A line the helper cannot read ends it with
exit code 2 and nothing copied.

What needs administrator rights is asked for once the rest is copied. Windows then starts the helper
again with those rights, for the remaining files alone (`/Rest:`, which only SpaceTide writes), and the
first one ends with its exit code.

## Build the helper

Install the Visual Studio x64 C++ tools, Windows SDK, .NET Framework 4.8 SDK and .NET 10 SDK.
From the repository root, build the desktop benchmark driver, packaged launcher and separate
test helper. These commands leave Explorer settings alone.

~~~powershell
.\build.ps1 -Tests
.\src\Launcher\build.ps1 -Tests
.\src\NativePaste\build.ps1 -Tests
.\src\NativePaste\build.ps1
~~~

The helper uses the C# compiler shipped with Visual Studio to collect the string literals
in the active build. Keep each translation key as a complete literal. For a choice between
two labels, put the full wording in each branch. The packer validates the desktop translation
files and embeds matching labels for all languages. Rebuild with `build.ps1` after changing
labels so the generated resources match the sources.

## Run the checks

A short paste ends before its window is due, so it must not load the window system, COM or the shell first. The
fixtures start a paste as people do and fail if it does, or if it no longer copies in the fastest way for its files.
Run them after every change here, to the window or to the settings.

Run the developer fixtures on a local NVMe drive with NTFS, in an empty folder. The command
uses generated files and simulated clipboard data. It keeps settings separate from
your normal profile.

~~~powershell
$root = (New-Item -ItemType Directory -Path ("src\NativePaste\bin\run-" + [guid]::NewGuid())).FullName
$previous = $env:SPACETIDE_DATA
try {
    $env:SPACETIDE_DATA = Join-Path $root 'data'
    & .\src\NativePaste\bin\Tests\publish\SpaceTideHelper.exe --fixtures "$root\fixtures" | Out-Null
    if ($LASTEXITCODE) { throw "Check $root\fixtures\fixtures.txt" }
}
finally { $env:SPACETIDE_DATA = $previous }
~~~

The helper removes its generated test files on exit and keeps `fixtures.txt`.
Append `--keep` to the fixture command to retain the samples for debugging.

See [copy and move benchmarks](../../docs/copy-benchmarks.md) for the workloads,
comparison settings, validation and results. Review local reports for file names
and paths before sharing them.
