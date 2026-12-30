# How SpaceTide works

SpaceTide builds a searchable map of your files. Disk usage, Search, charts and file tools can
use the same scan. A saved scan shows what was on the drive when it was recorded. Before
changing files, SpaceTide checks the items on disk.

[Scanning](#two-scanners) | [Search](#browsing-during-a-scan) | [Duplicates](#finding-duplicates) |
[Rename](#renaming-many-files-fast) | [Copy and move](#copying-and-moving-fast) |
[Recovery](#finding-and-restoring-deleted-files) | [Local data](#what-is-stored-on-your-pc)

## Two scanners

| Scan | Where to use it | What SpaceTide reads |
| --- | --- | --- |
| Standard | Accessible folders, drives and network shares | Names, sizes, dates and attributes that Windows makes available to your account |
| Fast | Supported local drives with administrator access | Filesystem records, including the NTFS Master File Table where applicable |

When you select one or more folders on an NTFS drive, SpaceTide lists the files and
subfolders inside each selection. It reads the full NTFS file table only when you
select the whole drive.

On supported NTFS drives, **Refresh** can use the Windows change journal to find what
changed. SpaceTide checks the affected records and folders. If the journal has a gap or
the saved scan belongs to a different volume, it may need to scan again.

**Size** counts the bytes in a file. **Size on disk** reflects the space allocated to it.
Compression, sparse files and allocation units can make these values differ. Multiple hard
links can point to the same data. Removing just one name may free no space. Games and
installed apps can also share folders, so adding their separate estimates can count data twice.

## Browsing during a scan

As folders become available, you can open them in Disk usage or search the names already
found. Totals, rankings and charts can change until the scan finishes. Search filters
narrow the results by criteria such as file type, size and date. A missing result during
a scan may simply mean SpaceTide has yet to reach the folder.

If you open a freshly pasted file with **SpaceTide…** in File Explorer and the live
scan has already passed its folder, Disk usage checks the file on disk and reads that
folder again. The scan continues. Its final index can be older than the folder
listing, so Disk usage checks the selected path again and uses the usual journal
refresh or folder scan if needed. Stopping the scan or choosing another file
cancels the pending selection.

### Memory while browsing a large scan

Disk usage, its search and Largest files use the same saved scan. Creating a fresh scan can use
more memory than browsing a saved one. [The benchmarks](benchmarks.md#browsing-a-saved-scan)
gives the peak for a saved scan of three million entries as private working set, the
memory resident for SpaceTide alone, and including shared and mapped pages.

## Finding duplicates

SpaceTide groups files by size, checks samples and hashes the full contents of the
remaining candidates. Large files whose samples are the same are listed first and compared in
full afterwards. A set that turns out to be different is taken off the list. On NTFS drives it can
reuse a previous result for the same file version. Before removing a duplicate or replacing it
with a hard link, SpaceTide compares the open files byte for byte, including named streams.
With **Compare full contents** turned off the search ends with the samples. The comparison before
removing stays.

Google Drive for desktop shows files that may not be on the PC. It keeps a record of each one beside
it, with the MD5 checksum Google has. SpaceTide compares those checksums, so nothing is downloaded and no
sign-in is needed. A checksum counts only while the size and the date in the record are those of the file.
After you change a file, its record keeps the old checksum until the change is uploaded, and says that the
contents are waiting. SpaceTide leaves such a file out, even if a program gave it its old date back. Before
removing a copy, SpaceTide reads the records of both files again.

A file on another drive can have the same size as one in Google Drive. If that one is available offline, SpaceTide
compares a few samples first, which it can read without downloading anything. Only where they are the same does it
read the other file in full to work out its checksum. If the one in Google Drive is only in the cloud, the
other file is always read in full, after everything else has been compared.

OneDrive, Dropbox and Box mark each file that is only in the cloud, and reading such a file downloads it. A search
leaves those files out. A file can also leave the PC after the scan. So SpaceTide opens a file first, looks at
its mark, and only then reads it: a file that is open cannot leave. The same check comes before a copy is
removed, so a file that is only in the cloud is neither read nor removed there.

**Folders** works out which folders hold the same files from a finished search, without reading
the files again. How alike two folders are is the size of what is the same, as a share of
everything in the two, where a file in both counts once and a changed file counts with its larger
size. Only two folders in which nothing differs are 100% alike. Files below the smallest size of
the search count as the same by name, size and last change, and the page says so. Before the same
files of one folder go to the list of Delete, their contents are compared byte for byte. Files
that are only in the cloud are not read, since that would download them.

### Choosing a content hash

**Auto** selects a supported algorithm for the amount of data being checked. The choices
include XXH64, XXH3 and ChainHash. Changing the setting affects new jobs. These hashes
help compare content. They do not authenticate a file's origin.

### Native Search and NTFS reads

On supported 64-bit systems, SpaceTide can use native code to read groups of NTFS
records, match names and patterns in Search and Largest files, and pick the first
results of a list sorted by name. Hashing and byte comparison can use vector
instructions when the processor and Windows support them.

The desktop checks the acceleration library against the digest stored in the build.
It uses the built-in routines if the library is missing, does not match or lacks a
function. The built-in matcher also handles names and patterns the native code
cannot check.

## Renaming many files, fast

SpaceTide previews the batch so you can check names, numbering and conflicts before
applying changes. If a name becomes occupied between preview and execution, the
operation can stop or skip that item. Undo uses the recorded changes in reverse order
and checks that it can safely restore the original names and locations.

### Clearing a drive in Rename

Rename can list every file and folder on a drive, each with a preview of its new name.
**Clear list** drops that list and returns its memory to Windows without renaming
anything. [The benchmarks](benchmarks.md#browsing-a-saved-scan) show how much it frees.

## Copying and moving, fast

File Explorer can start a transfer without opening the main window. In the app,
Copy / Move uses the same engine. Both use the transfer preferences in Settings.
SpaceTide requests access that excludes other writers while it reads a source.
If an application still has the file open for writing, close it and retry that item.

### Pasting in an open folder

Choosing **Ask each time** or **Always use SpaceTide** starts a standard-user helper
and adds it to that account’s sign-in programs. In the x64 package, the helper
receives Explorer’s filesystem Paste command for Ctrl+V, right-click Paste and the
toolbar. This path registers no hotkey. The standalone desktop build without the
extension uses a Ctrl+V shortcut limited to a focused Explorer file view.

The x64 package registers its own per-user drag-and-drop handler. Explorer asks
these handlers for the default command on filesystem Paste. This behavior and
the order in which handlers run can vary with Windows and other extensions.
SpaceTide checks the built-in Copy or Move command against the clipboard’s file
list and preferred action. If the listener has stopped, the extension checks that
this copy of SpaceTide still owns the registration and that Paste is still turned on
for this account, and starts it again. It can start only the helper beside the
extension. The first start after a restart of Windows can take a moment. If the
helper is not ready within a few seconds, Explorer keeps the paste. Otherwise the extension checks the window
and clipboard again and passes the destination and clipboard sequence to the
listener. No transfer runs in Explorer.
**System paste** invokes the folder’s Paste verb outside Explorer so SpaceTide
cannot intercept its own handoff. Turning off integration stops the listener and
removes this installation’s registrations. Other tools keep their settings.

Startup migrates old Copy, Move and Paste menu entries only for this installation.
Settings also checks the eight old per-user command locations for another portable
copy. Its **Remove** button checks the original label, icon, command, selection
mode and registry structure again before deletion. It never launches the old
program.

The listener reads the file list and cut flag under one clipboard lock and checks
the sequence again before handing off. The worker checks the sequence too.
**Always use SpaceTide** skips decoding the list for preview and starts immediately.
Otherwise the chooser is owned by the requesting Explorer window. The worker starts
after the choice and before the progress window. Errors, skips and requested reports
stay visible.

While it waits, the helper keeps its memory small. It loads the parts that draw
windows only for the **Ask each time** chooser, and starts loading them when files
are copied, so the chooser still opens at once. With **Always use SpaceTide** it
never loads them.

### Checking folder locations

A short folder link can point to a much longer path. SpaceTide asks Windows for
the full location when identifying protected folders or checking which volume
holds a move destination.

### Scheduling transfers

**Auto** is the default for Explorer. Pastes that use the same physical drive take
turns, and pastes on separate drives run together. A copy pasted into its own folder takes
no turn: it starts at once, as File Explorer's does, and each copy takes the next free
number as it starts. A paste reserves the disks of its sources and destination together.
Drive letters on one disk share its turn. The shares and mapped drives of one server
share a turn too, so a server that does not answer holds up no paste with another. A
volume that Windows does not place on a single disk keeps a turn for its own letter.
**Parallel** starts every paste at once without opening a scheduling mutex. A fixed job
limit uses slots instead. After a wait, moves recheck the identities of the selected items
and destination.

Only jobs that need a window register a panel. The first panel skips window
enumeration and the group timer. Another panel requests the shared list. Each worker
retains its own controls, conflict decisions and history entry. The list draws a
progress bar under each job, amber while it is paused.

**Show activity** reads a job's files from the plan it is copying, and draws only the rows in
view, so a list of a million files costs no more than one of ten. **Skip this file** marks
the file in the plan: a worker passes it by, or stops between two pieces of it and removes
what it had written, and the original is never touched.

Each running job also posts, in a small shared memory block of its own, where it is copying
and which items. A new paste reads those blocks and leaves out the items already on their
way to the same folder, so pasting twice never copies a file over its own copy in progress.
The block closes with the job, so once a job has ended nothing of it is left behind.

In the desktop app, **New transfer** opens a separate list. Only overlapping jobs need
a path index. A direct copy or move can share the file-change slot with another direct
transfer when their writes are independent of each other's inputs and outputs. Moves
with a preview, renames, deletes and undo still take the slot exclusively.

**Auto** adjusts how many files it works on at once according to the storage device,
file sizes and verification settings. Large files can be read and written in overlapping
stages using a bounded set of buffers. On some NTFS drives, writing very small files
directly can use more disk space. SpaceTide limits that trade-off in large mixed folders:
the extra space is at most 1/256 of the size of the ordinary files.

When you paste a large file between internal NVMe SSDs, or just one or two medium-sized
ones, several threads copy the file at once, each a block at a time. Windows normally takes
the blocks of a new file one after the other. SpaceTide therefore marks the unfinished file
as sparse, gives it its full length and writes its last sector first, so that every block
can go straight to its place. It takes the mark off once the whole file is written, and only
then does the file get its name. If a drive refuses any of this, one thread copies that file
again from the start.

When you copy a few medium-sized files on NVMe drives, SpaceTide can read the
next block while it writes the current one. It writes the blocks in order.
If you stop a copy, it waits for any pending reads and writes and removes the unfinished file.
When the drive or server no longer answers, SpaceTide cancels the read or write it waits for, so
that Stop does not depend on it.

When a folder mixes large and small files, Auto can start both sizes together.
On NVMe drives, it can limit how many small files it copies at once when the
large files account for most of the data. When copying many small files across
folders, Auto can also use fewer workers so they spend less time waiting for
Windows to update the same directories. A manual file limit still takes precedence.

For a move between local NVMe drives without read-back, smaller blocks let
more reads finish while Windows confirms the other files. Two streams still
share an 8 MiB buffer budget in this case.

When copying or moving from an internal hard drive to an SSD, Auto tries to read
nearby files together. It does the same for a copy within one hard drive that
finishes early, since Windows can take the writes into memory while the drive reads.
SpaceTide asks Windows where each file's data begins on the disk and hands the files
out in that order to reduce head movement. It usually reads up to eight files at a
time and can read a file of up to 4 MiB in a single request. For a large file it
requests the next blocks while writing the current one. Asking where a file begins
reads nothing of the file. If the drive is slow to answer, SpaceTide stops asking
and continues in folder order. When copying to an internal NVMe SSD, SpaceTide
can write small files directly to the SSD while the larger files are still copying.

If Windows still holds a file in memory, SpaceTide can read it there. This helps
when copying from a hard drive and when copying within or between NVMe SSDs.
For files that take several reads, SpaceTide can sample a few places to see if
the data is still in memory. Once a sample needs the drive, it stops sampling
ordinary files for the rest of the job. It always reads the whole file, and
verification still reads back the destination.

A file that several threads copy is read through Windows' memory without taking samples.
What is there already needs no drive, and SpaceTide asks for the rest in whole blocks.
One transfer uses only a small part of the free memory for this, so that what your other
programs keep there stays. After that it reads past Windows' memory, straight from the drive.

Windows remembers what a program reads and writes through its memory just after starting,
and loads it again the next time the program starts. For a program that copies files, that
would be the files of the last copy, and the next paste would wait for them. SpaceTide's
paste helper marks these reads and writes as low priority, which Windows does not remember.
It asks for data that still has to come from the drive beforehand, at the usual priority,
so the copy itself is not slowed down.

A copy within one hard drive that waits for the drive, or replaces files, takes one
file at a time, with long runs of reading before writing. For a batch of small files
from an SSD, Auto can give an internal hard drive several writes at once so it can
choose which to do next. Once such a copy has finished early, SpaceTide sends the drive
the data of all its files in the order they were copied, then their entries in the file
system, and has it confirm everything together. The drive's head moves less than if each
file were sent and confirmed by itself. USB drives and network folders keep their own limits.

On a move with read-back enabled, Auto can check more files at once when the large
files account for most of the data. SpaceTide still waits for the requested checks and
write confirmation before removing originals.

### Pausing or removing one item

With more than one item, the progress card lists each one with its own **Pause** and
**Remove**. The engine keeps a small state for each item and one flag that says whether
any item has been paused or removed. Until then, a worker checks only that flag, once
for each batch of small files and once for each file. A paused item's unstarted batches
go back into the queue, and the workers take them again when it resumes. Removing an
item drops its unstarted files and stops a large file that is being written. The partial
copy is deleted. Delete keeps one state per item and changes it with a single
compare-and-swap, so an item cannot be held back at the moment it starts.

### When names match

**Paste with SpaceTide…** and **Always use SpaceTide** ask before replacing files.
Compare sizes and dates, then choose **Keep both**, **Replace**, **Skip file** or **Stop**.
**Enter** skips the file, so a key pressed by habit never replaces one.
**Paste and Replace with SpaceTide…** authorizes replacement without another prompt
for this clipboard selection and this transfer only. The older batch command on its
own still asks. Both paths retain the engine’s file identity checks.
Keeping both gives the incoming file a numbered name. Unrelated files can finish while
you decide. SpaceTide checks the reviewed files again before replacement. Stop ends
remaining work and keeps completed transfers.

When Windows provides folder identities, SpaceTide checks them again as it opens
each batch. A folder replaced after the list was made can otherwise send files
to a different location. SpaceTide also checks newly created destination folders
for links that redirect the transfer.

For a replacement, the planner records the source and destination identities,
sizes, write times and change times. The engine checks the incoming file through
its open handle and checks the destination again before publishing. If a file
has changed, the transfer skips the replacement or reports a failure. On local
NTFS with modern Windows it holds the existing file against writers until rename.
On systems that require closing it first, the final check and rename are separate
operations. Same-drive moves deny competing rename handles and check the identity
of a whole folder before moving it.

### Checking the end of a copy

**Auto verify** reads back the destination and checks its contents and exact length.
Depending on the transfer, SpaceTide compares bytes directly or checks a digest of each
complete block. Verification includes the final partial block. A mismatch blocks
replacement or removal of the original.

A copy that replaces files is checked file by file, so that an old file goes only once the
new one is good. Any other copy is checked in one more pass once all of it is copied, while
it still holds its turn on the drive. **Verify all files after copying** asks for that pass,
or leaves it out, for one job. The worker takes the final checkbox state after it has
finished copying. The paste chooser starts from **Auto verify**. A change there travels with
that paste’s clipboard sequence and leaves the saved default alone. The pass reuses the worker buffers
and the original plan, with a record of any names numbered at write time. It opens only
successfully copied pairs for reading, checks source size and modification time, and
compares lengths, data and supported named streams. The data of both is compared directly,
piece by piece, including the short last piece. This pass compares the files as they are then. It leaves both in place
on failure and cannot restore an overwritten file. A read may come from the Windows cache.
Checking contents and waiting for the drive to confirm a write are separate operations.

### Concurrent folder copies

An isolated job and a burst of jobs share the same transfer engine. On a local
NVMe destination, ordinary file workers can create empty folders as they go.
The final pass still checks errors and sets folder dates after all children exist.
For long trees of tiny files, Auto limits the number of workers competing to
update directories. With verification on, it caps ordinary copies at eight
workers on these trees. With verification off and large files in the mix, two
nonblocking, session-local markers on the destination volume let simultaneous
jobs use up to eight, three and then one ordinary worker each. Large files have
their own pipelines. Explicit file limits, moves and other drive types are not
affected.

The threshold is 64 folders and 512 ordinary files averaging at most 16 KiB.
The markers only affect Auto. They do not delay the start of another job.

### Move checks before removing originals

A move between drives copies the files first. Nothing is removed until these checks pass:

- **Contents.** By default, each copy is read back and compared with its original, as
  described under [Checking the end of a copy](#checking-the-end-of-a-copy).
- **Protected locations.** SpaceTide does not move what Windows or a program needs where
  it is. A paste from File Explorer can start before SpaceTide has finished loading the
  list of Windows' special folders. A move that replaces nothing then starts copying while
  that check finishes, and a refusal stops any copying still under way. Every other move,
  and always one that replaces files, is checked before anything is copied.
- **Write confirmation.** A new file can be written out without waiting for the drive when
  its folder is confirmed to be on the destination drive. Before the first original is
  removed, SpaceTide checks that drive again and waits for it to confirm everything
  written, unless write confirmation is turned off (see the table below).
- **Each file.** Every original and its copy are checked again for name, identity, length
  and named streams. A copy reaches its full length only with its last write, so the
  length check also shows that the whole file arrived.

On a move between drives, SpaceTide can keep a limited number of originals and their
copies open together until removal. Other programs cannot write to either file then.
If it has to reopen a pair, it compares the contents again before deleting the original.
This check still runs when routine verification is off, because a file can change
without changing its length or displayed date.
If a check fails, that original stays where it is. If you stop a move, the files already
copied get a moment to finish theirs. SpaceTide then removes the copies of the others, so
that each file is in one place. It removes a copy only while the original is open and
unchanged. Where that is not possible, because the copy replaced an older file or the drive
does not answer, both stay and the report says so. Undo records a numbered copy under its
final name, including when **Keep both** was selected for the whole move.

### Moving and undoing moves

A move within one volume can often change a name or location without copying the data.
For a move between drives, SpaceTide copies the file first.

| Cross-drive move setting | What happens before the original is removed |
| --- | --- |
| Default | SpaceTide reads the destination back and waits for write confirmation. |
| Verification off | SpaceTide still checks length and waits for write confirmation. Silent corruption may go undetected. |
| Verification and write confirmation off | Eligible new files can move without routine read-back or write confirmation. A crash or power loss can cost you both copies. |

A failed move can leave files in both places. Review the transfer report before deleting
anything. Undo applies only to eligible operations for which SpaceTide can still identify
the files and restore their original locations.

**Keep Undo history for moves** starts on in **Settings → History and data →
Action log and Undo**. Turning it off skips identity capture for Undo and the
detailed journal for future moves from the app, Explorer and file managers.
The transfer summary shows that Undo was off. This option leaves existing
records, copy behavior and move safety checks alone.

With Undo on, eligible moves on fixed NTFS volumes record identities from
the open handles used in the move. It writes a single local journal after
the run, using only successful moves without replacements. A key in the
summary links it to the matching journal. The history reader only matches
known local journals. Either record may expire independently. The app can
also show a journal as a separate row if its summary has expired.

Undo checks both volumes, the file ID, size, timestamps including NTFS change
time, and the paths. A same-volume folder move stays a single rename. Undo
checks its descendants before moving it back. When a child's NTFS change
time equals the rename time, Undo requires proof that the child's last
change preceded the move. New whole-folder records can include the NTFS
journal ID and its position before the first rename. If the journal cannot
resolve a tie, including for older records, Undo leaves the folder in place.
File moves and cross-drive transfers do not need this extra information.

Across volumes the existing organizer stages, verifies and publishes the restored
file without replacement before removing the moved copy. Completed entries are
recorded for retries. The journal contains no file contents. It cannot recover
overwritten data.

The same files can be renamed or moved again later, each time with a record of its own.
Undo of an earlier run follows them through the later ones. It lists the runs that have to
go back first and undoes the newest first. Before anything moves, it checks each step
against the drive and names what cannot go back, with the reason. An item that changed, that
is missing or whose old name is taken stays where it is, and so does everything that depends
on it. Nothing is overwritten or deleted to make room.

### Write caching

Like File Explorer, SpaceTide can finish a new copy to an internal drive as soon as
Windows holds the data. Windows writes it to the drive in the background. SpaceTide
can send those writes in batches, then has the drive confirm the files and
names any file it refuses. On an NVMe SSD it can write directly to the drive
and wait for confirmation in the background.

A copy to a drive you can unplug never finishes early, whether it is a USB stick, a memory
card or an external drive on USB, Thunderbolt, eSATA or FireWire. SpaceTide says it is done
once the drive has stored every file, and names each one it could not store. Windows tells
SpaceTide which drives can be unplugged. A Thunderbolt or eSATA drive set to **Better
performance** in Windows counts as an internal one, so use **Safely Remove Hardware** before
you unplug it.

Moves wait as well, unless their write confirmation is skipped. A power loss right after a
copy that finished early can damage it. To make every copy wait, turn on **Wait until each
copy is on the drive** in **Settings → Copy / Move**. **Fast copy** can then still finish one
copy early.

### Files that need administrator rights

Copies and moves run with the rights of your Windows account. When a folder or a file needs
administrator rights, SpaceTide says which one and asks. After your OK, Windows asks for its
permission, and SpaceTide does the transfer itself with those rights. They are for that one
transfer only and end with it. This is the same when you paste in File Explorer, with or
without **Ask each time**, when you paste or drop inside SpaceTide, and on **Copy / Move**. A
new folder or file, a pasted picture and files taken out of an archive go into such a folder in
the same way.

If only some of the files need administrator rights, SpaceTide copies the others first and then
asks for the rest. Programs with administrator rights do not see every connected network drive.
For those, SpaceTide offers to let File Explorer do the paste.

### Verified transfers and network shares

Network shares vary in their support for caching, named streams and write confirmation.
A server controls how it stores acknowledged writes. Read-back checks the contents
available at that time. It cannot guarantee recovery after a later hardware failure.

## Cleaning lists

Cleanup can use two lists of the [Winapp2 project](https://github.com/MoscaDotTo/Winapp2), `winapp2.ini` and
`winapp3.ini`. Both are off at first, and neither comes with SpaceTide. Turning one on downloads it from the project's
page on GitHub. While one is on, SpaceTide asks GitHub for a newer one once a week when you open Cleanup. **Update the lists
every week** turns that off. The request contains nothing about you, your license or what was found.

A list is only data to SpaceTide. It decides itself what a rule may do:

- A rule counts only if the program it is for is found on the PC. A rule with a condition SpaceTide does not know is left
  out as a whole.
- Everything SpaceTide protects from deleting is protected from the lists too: Windows' own files, main folders such as
  Documents, and your ignore list. Beyond that, it follows no rule for a whole drive or a folder that many programs share, and none for
  passwords, keys, the settings of apps from the Microsoft Store, or text you have not saved yet, such as the open tabs of Notepad.
- Links to other folders are not followed.
- The files are listed before the question. Only those are deleted, and one that was changed or replaced since then stays.

In the registry, SpaceTide removes only what programs remember below `Software`. What decides how Windows starts, which
program opens a file, what is installed and who may do what is never touched. All entries of a cleanup are first saved to a
file that Windows can read back, in `%LOCALAPPDATA%\SpaceTide\registry-backups`. If that file cannot be written and read
again, nothing is removed.

## Moving items to the Recycle Bin

Windows deletes an item permanently when the Recycle Bin cannot take it, for example
because the drive has no bin or the path is too long. SpaceTide has Windows say for each
item whether it goes to the bin. If it does not, SpaceTide stops before that item is
touched. The item stays where it is, with the reason, and the others go to the bin.
SpaceTide deletes it permanently only if you say so.

## Emptying the Recycle Bin

Both editions can empty your bin from Cleanup, and from Delete once you have moved something there. The
full installer can also add **Empty with SpaceTide…** to the Recycle Bin's menu. It asks and shows
its progress in a small window of its own, without opening SpaceTide. Installing the shortcut never deletes anything, and Windows keeps its own command.

SpaceTide checks what is in the bin before asking for confirmation and checks the count and size again
before it starts. If the bin has grown, you get another chance to review it. In a cleanup with other
items, the bin goes last and stays untouched if it has grown.

On local NTFS drives, SpaceTide can match each item in your bin to the record Windows uses to restore
it. When the list accounts for the whole bin, SpaceTide reads each folder in batches and can empty
separate folders in parallel. In a large folder on an SSD it can check the next files while removing
the previous ones. Within that batch it handles hard links in order, counting the space freed only
when a file loses its last name.

SpaceTide checks each opened item before removing it and leaves later arrivals alone. It can remove
a link without following it. If a link has replaced a folder you reviewed, that link stays in the bin.
It removes a restore record only after removing its contents. If you stop halfway through a folder,
what remains still has its record. Files already removed are gone permanently.

If SpaceTide cannot match the whole list, it uses the Windows operation instead. Once SpaceTide has
started removing items itself, it never asks Windows to empty what remains.

## Finding and restoring deleted files

The Recycle Bin can restore an item when its data and original location are available
and the original name is free. Permanent deletion cannot be undone. A deleted file's
name and size may remain visible after its contents have been overwritten or discarded.
Save recovered files to a different physical drive and check them before relying on them.
Opening a deleted file before it is restored uses a temporary, read-only copy on a drive that is
not being searched. SpaceTide deletes the copy later.
See the [recovery guide](user-guide.md#recover-deleted-files).

## Drive health and speed

SpaceTide displays the readings exposed by a drive and its controller. A USB enclosure
can limit the information available. Temperature, background activity and write caches
can all affect sustained transfer speeds.

Windows gives the health of most built-in drives to every program. A SATA drive in a USB case or a multi-bay
enclosure (DAS) is asked through the chip of the case, with the standard commands for that. Windows lets only an
administrator send them. SpaceTide sends just the ones that read. They change nothing on the drive, and one that rests
is not woken for it.

Each drive is read on its own. One that takes long to answer does not keep the others from
the list, and one that never does is listed as that.

The speed test goes past Windows' own memory and measures the drive itself. It works in one file that it makes for this
and removes afterwards, so none of your files are touched. The test across a whole hard disk only reads. If a program
keeps part of a drive in memory, SpaceTide says that this is what was measured.

SpaceTide does not check or repair a drive's file system. Windows does that (chkdsk) and leaves a report on the drive,
and SpaceTide shows what it says.

## Checking for a newer version

In a signed copy, open **Settings → General → Updates**. **Check now** works even when **Check automatically**
is off. It reports whether you have the current version, a newer one is available, Windows is offline or the check
failed. Checking asks www.spacetide.app for a small text file listing the latest versions. The request includes
no license key, installation number, version or setting. Automatic checks run after startup and once a day while
the app stays minimized or in the system tray.

A new version appears as an **Update** button in the title bar while the main window has focus and is idle. Its card
opens below the button by itself, until you have closed it once. There is no toast, no sound, and nothing outside the
window. **Not now** puts it away until the next start. **Skip this version**
keeps it out of automatic offers until a later release. **Show again** in Settings clears the skip.
**Don’t show again** turns off automatic checks. You can still check manually without changing those preferences.

Every buyer gets the same installer, with their license key in its file name. Setup keeps the key in `SpaceTide.key`
beside the program. It also makes a random installation
number in `SpaceTide.install`. Upgrades keep the number. Uninstalling removes it. When setup has finished,
the app sends the key, number and version once, so the website can count the installation. The website answers
with the start of the email address of the purchase. The app keeps it on this PC and shows it in **About**. The software
works offline. The number contains no information about your hardware, files or account.

**Download and install** sends the key and number in the request body. The website checks that the license is
still valid. It counts installations and downloads separately, storing only a hash of the number. A portable
copy or a full installation without a key offers the download page. SpaceTide Free uses its own download
and needs no key.

If the shop confirms during setup or a download that access has been revoked, SpaceTide pauses automatic
checks for that key. It saves a local marker based on a hash of the key. **Check now** still works.
Checking the version alone cannot tell whether access has changed. When setup confirms the key again or
SpaceTide verifies a new download for it, automatic checks resume if you had them turned on.

Before starting an installer, SpaceTide checks its publisher’s signature, edition and the exact version you chose.
A full update must also match the version and SHA-256 supplied by the website. SpaceTide holds the checked file
open so it cannot change before launch. If you leave the window during the download, return and choose
**Install now** when ready. Setup waits for running tasks to finish. Windows asks for permission, then setup
replaces SpaceTide and opens it again. Settings and saved scans stay. If the download fails, choose **Try again**.

A copy you build from source is unsigned. It never checks for updates or reports installations. Build the
newer source to update it.

## What is stored on your PC

Installed and portable copies share saved scans, history and PC settings in
`%LOCALAPPDATA%\SpaceTide` for the current Windows user. A portable copy saves display
preferences beside the program in `SpaceTide.preferences.ini`. Only recognized appearance,
language, region and layout options and reusable Rename presets travel. The Explorer helper reads its permission to
run from Windows. Copying preferences cannot turn it on or change how moves are verified.

An older portable `Data` folder stays intact. You can import its history if you know it came
from this PC. SpaceTide checks the snapshots and their dependencies, skips duplicates and
keeps existing files. Scans, history and diagnostic reports can include personal file names
and paths. Review them before sharing.

## The program itself

The Windows desktop uses WPF. Explorer transfers can run in a separate process at
the user's normal privilege level. The two share settings and transfer history.
See [build instructions](../README.md#build-it-yourself), the [user guide](user-guide.md),
[scan benchmarks](benchmarks.md) and [copy and move benchmarks](copy-benchmarks.md)
for requirements, controls and measured results.
