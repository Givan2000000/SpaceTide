using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>
    /// The developer copy's commands: checks of the scanners on this PC, benchmarks, tools and the automated tests.
    /// Only the copy <c>.\build.ps1 -Tests</c> builds (bin\Tests) has this file; the app leaves it out to stay small
    /// and names these commands only to say where they are (<see cref="DeveloperCommands"/>).
    /// </summary>
    public static partial class CommandLine
    {
        static partial void AddDeveloperCommands(Dictionary<string, Command> c)
        {
            DeveloperCopy = true;

            // checks of the scanners, on this PC
            c["--selftest"] = new Command { Usage = "[--drive C]   (administrator) Fast scan vs. standard scan vs. the drive's used space", Run = SelfTestCommand };
            c["--verify-refresh"] = new Command { Usage = "<folder> [--wait 0] [--rounds 1]   refresh vs. full standard scan, entry by entry", Run = VerifyRefresh };
            c["--verify-set-refresh"] = new Command { Usage = "<folder on one drive> <folder on another>   a set checked again after a change on one drive: the other keeps its part; the result equals a full scan",
                Run = (a, sb) => SetRefreshCheck.Run(sb, a.Required("a folder on one drive"), a.Second("a folder on another drive")) };
            c["--verify-set-starts"] = new Command { Usage = "<drives, such as D:\\|G:\\>   (administrator; only reads) after SpaceTide changed a scan, the next check still reads just what changed on the hard disks",
                Run = (a, sb) => SetRefreshCheck.Starts(sb, a.Required("two drives or more, such as D:\\|G:\\")) };
            c["--verify-fast-refresh"] = new Command { Usage = "[--drive C] [--wait 2] [--rounds 4] [--folder <read again alone>] [--dry <folder>]   (administrator) Fast refresh vs. full Fast scan", Run = VerifyFastRefresh };
            c["--bench"] = new Command { Usage = "[folder] [--method auto|mft|enum] [--threads N] [--repeat 1] [--raw-mft]   time a scan. --raw-mft skips NTFS record queries", Run = Bench };
            c["--bench-explore-order"] = new Command { Usage = "[--files 200000] [--repeat 7]   order a wide folder by logical and on-disk size and check every row",
                Run = (a, sb) => Benchmarks.ExploreOrder(sb, a.Int("--files", 200000), a.Int("--repeat", 7)) };
            c["--bench-permissions"] = new Command { Usage = "<folder> [--repeat 5]   time live permission reads, account lookup and report filters",
                Run = (a, sb) => PermissionBench.Run(sb, a.Required("a folder"), a.Int("--repeat", 5)) };
            c["--compare"] = new Command { Usage = "[folder]   scanner totals vs. a plain FindFirstFileEx walk", Run = Compare };
            c["--test-tree"] = new Command { Usage = "<folder> [--method auto|mft|enum]   a scan's folder tree vs. the same worked out one entry at a time", Run = TestTree };

            // tests (no administrator rights needed; they touch only the folder they are given)
            c["--fixtures"] = new Command { Usage = "<empty folder> [--keep]   all tests, remove generated files unless --keep is set", Run = RunFixtures };
            c["--test-archives"] = new Command { Usage = "<empty folder>   the tests of ZIP files, other archives and servers alone, as --fixtures has them",
                Run = (a, sb) => { bool all = true; FarFolderFixtures.Run(a.Required("an empty folder"), (passed, what) => { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); }); return all; } };
            c["--test-duplicates"] = new Command { Usage = "<empty folder>   the tests of the duplicate search alone, as --fixtures has them",
                Run = (a, sb) =>
                {
                    bool all = true;
                    void Check(bool passed, string what) { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); }
                    string folder = a.Required("an empty folder");
                    DuplicateLiveFixtures.Run(System.IO.Path.Combine(folder, "live"), Check);
                    DuplicateSamplesFixtures.Run(System.IO.Path.Combine(folder, "samples"), Check);
                    return all;
                } };
            c["--test-cleaning-lists"] = new Command { Usage = "<empty folder>   the tests of the cleaning lists alone, as --fixtures has them",
                Run = (a, sb) =>
                {
                    bool all = true;
                    WinappFixtures.Run(a.Required("an empty folder"), (passed, what) => { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); });
                    return all;
                } };
            c["--test-rename"] = new Command { Usage = "<empty folder>   the tests of Rename alone, as --fixtures has them",
                Run = (a, sb) => { bool all = true; RenameFixtures.Run(sb, a.Required("an empty folder"), (passed, what) => { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); }); return all; } };
            c["--test-undo"] = new Command { Usage = "<empty folder> [--other <folder on another drive>] [--rounds 150]   the tests of Undo through later changes and of packed records alone, as --fixtures has them; with a second drive for the moves",
                Run = (a, sb) =>
                {
                    bool all = true;
                    UndoFixtures.Run(a.Required("an empty folder"), a.Value("--other"), a.Int("--rounds", 150), (passed, what) => { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); });
                    return all;
                } };
            c["--cloud-folder"] = new Command { Usage = "<folder>   be a cloud service in that folder for --test-cloud: orders come by standard input",
                Run = (a, sb) => CloudFolder.Serve(a.Required("a folder"), Console.In, Console.Out) };
            c["--test-cloud"] = new Command { Usage = "<empty folder>   the tests of files in OneDrive, Dropbox and Box alone, as --fixtures has them",
                Run = (a, sb) =>
                {
                    bool all = true;
                    CloudFixtures.Run(a.Required("an empty folder"), (passed, what) => { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); });
                    return all;
                } };
            c["--bench-changes"] = new Command { Usage = "[--files 5000000] [--changed 50000] [--scans 0]   how long recording a scan and comparing two take, on a made-up drive in memory", Run = (a, sb) => ChangeHistoryFixtures.Bench(sb, a.Int("--files", 5000000), a.Int("--changed", 50000), a.Int("--scans", 0)) };
            c["--test-changes"] = new Command { Usage = "<empty folder> [--times 4]   the tests of the scan history and the Disk changes page alone, as --fixtures has them; a thinned history begins at so many times of a day", Run = (a, sb) => Fixtures.Changes(sb, a.Required("an empty folder"), a.Int("--times", 4)) };
            c["--bench-rescan"] = new Command { Usage = "<folder> --folder <a folder in it> [--rounds 5]   how long one folder of a scan read again takes beside a full scan and a refresh (standard scans, only reads)",
                Run = (a, sb) => Fixtures.RescanTimes(sb, a.Required("a folder"), a.Value("--folder"), a.Int("--rounds", 5)) };
            c["--test-drives"] = new Command { Usage = "<empty folder>   the tests of drive health and the speed test alone, as --fixtures has them", Run = (a, sb) =>
                {
                    bool all = true;
                    DriveFixtures.Run(sb, a.Required("an empty folder"), (passed, what) => { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); });
                    return all;
                } };
            c["--test-charts"] = new Command { Usage = "<empty folder>   the tests of the charts and their colors, the themes and the portable preferences alone, as --fixtures has them", Run = (a, sb) =>
                {
                    bool all = true;
                    string root = a.Required("an empty folder");
                    void Check(bool passed, string what) { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); }
                    ThemeFixtures.Run(sb, System.IO.Path.Combine(root, "looks"), Check);
                    ChartFixtures.Run(sb, System.IO.Path.Combine(root, "charts"), Check);
                    PageChartFixtures.Run(System.IO.Path.Combine(root, "page-charts"), Check);
                    SentenceFixtures.Run(Check);
                    PreferenceFixtures.Run(System.IO.Path.Combine(root, "preferences"), Check);
                    return all;
                } };
            c["--last-check"] = new Command { Usage = "<drive>   (administrator; only reads) Windows' latest reports about checking it (chkdsk), and how long finding them takes", Run = (a, sb) =>
                {
                    var time = System.Diagnostics.Stopwatch.StartNew();
                    var checks = Core.Drives.VolumeCheck.Read(a.Required("a drive").Substring(0, 1) + @":\");
                    sb.AppendLine($"{checks.Count} reports in {time.Elapsed.TotalMilliseconds:N1} ms, {Core.Drives.VolumeCheck.Endings.Value.Count} endings known to Windows");
                    foreach (var check in checks) sb.AppendLine($"{check.When:g}  {check.Result}  {check.Text.Length:N0} characters");
                    return checks.Count > 0;
                } };
            c["--test-search"] = new Command { Usage = "<empty folder>   the tests of the search, the Largest files list, dates as each region writes them and the languages alone, as --fixtures has them", Run = (a, sb) => Fixtures.Search(sb, a.Required("an empty folder")) };
            c["--test-rescan"] = new Command { Usage = "<empty folder>   the tests of one folder read again alone, as --fixtures has them", Run = (a, sb) => Fixtures.Rescan(sb, a.Required("an empty folder")) };
            c["--test-share"] = new Command { Usage = "<empty local folder> --share <empty network folder>   check transfers and error handling on an SMB share",
                Run = (a, sb) => CopyFixtures.Network(sb, a.Required("an empty local folder"), a.Value("--share")) };
            c["--test-mft"] = new Command { Usage = "Fast scan and Fast refresh on a made-up index (no files are touched)", Run = TestMft };
            c["--history-check"] = new Command { Usage = "<folder of SCSNAP1 .snap files> <empty folder>   legacy scan history re-saved in the current format and read back (sizes, times)", Run = HistoryCheckCommand };
            c["--test-background"] = new Command { Usage = "<folder> [--standard] [--often] [--rounds 2]   a saved scan of the folder (--standard: made as without administrator rights; --often: as with a schedule of several times a day), brought up to date twice or more the way the app does it with its window closed (time, memory, bytes read and written; into SPACETIDE_DATA)", Run = (a, sb) => BackgroundChecks.Check(sb, a.Required("a folder"), a.Has("--standard"), a.Int("--rounds", 2), a.Has("--often")) };
            c["--test-schedule"] = new Command { Usage = "<empty folder>   the tests of what scheduled scans record alone, as --fixtures has them", Run = (a, sb) =>
                {
                    bool all = true;
                    ScheduleRecordFixtures.Run(a.Required("an empty folder"), (passed, what) => { all &= passed; sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what); });
                    return all;
                } };
            c["--test-tray"] = new Command { Usage = "the notification-area icon, added and removed again", Run = (a, sb) => BackgroundChecks.Tray(sb) };
            c["--demo-history"] = new Command { Usage = "<folder> [--weeks 8] [--scans 26] [--drop GB] [--folders-only]   example scan history for screenshots (into SPACETIDE_DATA)", Run = DemoHistoryCommand };

            // developer tools
            c["--bench-cache"] = new Command { Usage = "<folder> [--delete-after]   save and reload a scan, compare every entry", Run = BenchCache };
            c["--bench-saved"] = new Command { Usage = "<saved scan> <folder to write to> [--repeat 7]   writes a saved scan again and opens it, in the format before this one and in this one in turn, and compares them byte for byte; the file itself is only read",
                Run = (a, sb) => Benchmarks.SavedForms(sb, a.Required("a saved scan"), a.Next() ?? throw new ArgumentException("--bench-saved needs a folder to write to."), Math.Max(1, a.Int("--repeat", 7))) };
            c["--bench-listener"] = new Command { Usage = "[--exe <SpaceTide.exe>] [--before <SpaceTide.exe>] [--repeat 7] [--settle 5] [--warm] [--ask 2] [--wake]   the File Explorer paste listener's memory once it waits, started as at sign-in but under a name of its own, without Ctrl+V or a change to File Explorer's registration; developer builds only (--exe: another build, such as the x64 launcher; --before: an earlier build, started in turn; --warm: then the Ask each time question prepared, as copying files prepares it; --ask: then that many of its questions, timed until drawn; both on a desktop of the bench's own; --wake: started as a paste starts it when none is there)",
                Run = (a, sb) => ListenerBench.Run(sb, a.Value("--exe"), a.Value("--before"), Math.Max(1, a.Int("--repeat", 7)), Math.Max(0, a.Int("--settle", 5)), Math.Max(0, a.Int("--ask", 0)), a.Has("--warm"), a.Has("--wake")) };
            c["--bench-dupes"] = new Command { Usage = "<folder> [--also \"<folder>|<folder>\"] [--min 1048576] [--with-system] [--drive-reads] [--threads N] [--probes N] [--early] [--samples] [--check] [--repeat-search] [--reverse] [--hash-speeds]   a timed duplicate search (--check verifies every reported copy; --drive-reads: as the app does, straight from the drive as an administrator where that is faster; --threads, --probes: so many readers for whole files and for the first look, to compare; --early: samples first, as the page does; --samples: nothing after them; --hash-speeds: time the supported algorithms in memory)", Run = BenchDupes };
            c["--check-fat"] = new Command { Usage = "<drive> [--fresh]   (administrator) Fast scan of a FAT or exFAT drive vs. the standard scan: the same entries? how much faster? (--fresh makes and removes one small file to see whether a new file is read)", Run = (a, sb) => FatCheck.Run(sb, a.Required("a drive, such as E:"), a.Has("--fresh")) };
            c["--find-deleted"] = new Command { Usage = "<drive|all> [--sample 200]   a trial, read-only: what is in the Recycle Bin, when things were deleted, and (administrator) which deleted files the drive's own records still name, whether their clusters are free, and what a sample of them holds", Run = (a, sb) => FindDeleted.Run(sb, a.Required("a drive, such as C:, or all"), a.Int("--sample", 200)) };
            c["--recover-deleted"] = new Command { Usage = "<drive> [--name \"*.jpg\"] [--max 200] [--to <folder on another drive>] [--in-part]   (administrator) the deleted files that can be given back whole: each is read from the drive in full and judged by what it holds; with --to, those that pass are written there and read back. --in-part: also the files that are no longer whole - what is left of each, into a folder of its own (\"Not complete\")", Run = (a, sb) => RecoverDeleted.Run(sb, a.Required("a drive, such as D:"), a.Value("--name"), a.Int("--max", 200), a.Value("--to"), a.Has("--in-part")) };
            c["--put-back"] = new Command { Usage = "<where it was>   one item of your Recycle Bin moved back to where it came from", Run = (a, sb) => RecoverDeleted.PutBack(sb, a.Required("the path the item had")) };
            c["--verify-undelete"] = new Command { Usage = "<new or empty folder> [--wait 60] [--to <folder on another drive>] [--restore-point] [--free-space]   undelete from start to finish with files of its own: recycled and put back; (administrator) written, deleted for good, found again, rebuilt and compared byte for byte. --restore-point: Windows is asked to make a restore point of the drive after the files are written and before they are deleted, the files the drive no longer holds are taken from it, and the point is removed again (it takes space on the drive while it is there; where the space set aside for restore points is full, Windows drops the oldest to make room). --free-space: where the files lay is searched as \"Search free space\" searches a whole drive, and each file that did not come back by its record is accounted for - found there byte for byte, erased, another file's, or still there and not found", Run = (a, sb) => UndeleteCheck.Run(sb, a.Required("a new or empty folder on the drive to test"), a.Int("--wait", 60), a.Value("--to"), a.Has("--restore-point"), a.Has("--free-space")) };
            c["--search-free-space"] = new Command { Usage = "<drive> [--max-gb 0] [--to <folder on another drive>] [--one-at-a-time] [--reads-at-once N] [--bridge-kb N] [--checkers N]   (administrator) every free cluster of the drive read for files that lie there whole, with no record left; with --to, written there; --one-at-a-time: one stretch read after another, --reads-at-once: so many stretches asked for at once, --bridge-kb: runs of clusters in use of up to N KB between free ones read along; --checkers: on so many threads the beginnings of files are followed up - to compare ways of reading. Reads only", Run = (a, sb) => FreeSpaceCheck.Search(sb, a.Required("a drive, such as D:"), a.Int("--max-gb", 0), a.Value("--to"), a.Has("--one-at-a-time"), a.Int("--bridge-kb", -1), a.Int("--checkers", 0), a.Int("--reads-at-once", 0)) };
            c["--free-space-trial"] = new Command { Usage = "<folder> [--per-type 20] [--max-mb 64] [--checkers N]   how well the search of free space finds real files: files that are there are laid out in memory as the free space of a made-up drive, and each must be found with its exact length and bytes; files are only read", Run = (a, sb) => FreeSpaceCheck.Trial(sb, a.Required("a folder"), a.Int("--per-type", 20), a.Int("--max-mb", 64), a.Int("--checkers", 0)) };
            c["--restore-points"] = new Command { Usage = "<drive> [--max 2000]   (administrator) the restore points Windows keeps of a drive, and how many of the drive's deleted files they still hold; reads only", Run = (a, sb) => RestorePointsCheck.Run(sb, a.Required("a drive, such as C:"), a.Int("--max", 2000)) };
            c["--check-files"] = new Command { Usage = "<folder> [--per-type 40] [--max-mb 2048] [--damage] [--list] [--only mp3,flac,...]   what the Recover page's checks say of files that are there and whole (each \"not complete\" is a mistake of the check), and with --damage how often they notice a cluster blanked or written over; files are only read", Run = (a, sb) => FileCheckTrial.Run(sb, a.Required("a folder"), a.Int("--per-type", 40), a.Int("--max-mb", 2048), a.Has("--damage"), a.Has("--list"), a.Value("--only")) };
            c["--check-drive-reads"] = new Command { Usage = "<folder> [--sample 2000] [--also \"file|file\"]   (administrator) the duplicate search's direct drive reads vs. normal reads: the same bytes? how much faster?", Run = (a, sb) => DriveReadCheck.Run(sb, a.Required("a folder"), a.Int("--sample", 2000), a.Value("--also")) };
            c["--check-raised"] = new Command { Usage = "<X:,Y:> --to <folder>   (administrator) test drives, whose label begins with TIDETEST, get other names and their own back; a program is started with the desktop's rights", Run = (a, sb) => RaisedCheck.Run(sb, a.Required("test drives, such as X:,Y:"), a.Value("--to") ?? System.IO.Path.GetTempPath()) };
            c["--bench-dupe-open"] = new Command { Usage = "<folder> [--sample 4000]   a duplicate search's first look at a file: read both ends vs. only ask where its data lies", Run = (a, sb) => DupeOpenBench.Run(sb, a.Required("a folder"), a.Int("--sample", 4000)) };
            c["--bench-open"] = new Command { Usage = "<folder> [--sample 30000]   cost of the Windows calls a scan is made of", Run = BenchOpen };
            c["--bench-read"] = new Command { Usage = "<folder> [--mb 3072]   the drive's read speed, read the way Fast scan reads", Run = BenchRead };
            c["--bench-delete"] = new Command { Usage = "<empty folder> [--files 20000]   parallel vs. one-at-a-time delete", Run = BenchDelete };
            c["--bench-rename"] = new Command { Usage = "<empty folder> [--files 20000] [--folders 1]   the Rename page's engine timed: reading the folders, planning, renaming and undoing (through the folder and the plain way)", Run = (a, sb) => RenameBench.Run(sb, a.Required("an empty folder"), a.Int("--files", 20000), a.Int("--folders", 1)) };
            c["--bench-rename-scan"] = new Command { Usage = "<folder> [--repeat 3] [--make 0] [--each 100]   everything a scan of the folder holds, added to Rename as a drive is from the picker: how long until the list is there, the names from a rule, memory; only reads (--make: a tree of so many folders is made first in a new folder, and removed)", Run = (a, sb) => RenameScanBench.Run(sb, a.Required("a folder"), a.Method, Math.Max(1, a.Int("--repeat", 3)), a.Int("--make", 0), a.Int("--each", 100)) };
            c["--bench-add-folder"] = new Command { Usage = "<folder> [--repeat 3]   a folder added to Rename with its files and folders at every depth: read again on Add as before, against filled from the read that counted it; time, memory held and memory after; only reads", Run = (a, sb) => AddFolderBench.Run(sb, a.Required("a folder"), a.Int("--repeat", 3)) };
            c["--bench-list-refresh"] = new Command { Usage = "<drive or folder to scan> --list <folder in it>   Refresh on Copy / Move with a large folder listed: listed whole again, against taken from the scan that Windows' record of changes brings up to date; only reads", Run = (a, sb) => ListRefreshBench.Run(sb, a.Required("a drive or folder"), a.Value("--list")) };
            c["--bench-cleaning-lists"] = new Command { Usage = "<folder> [--repeat 2] [--every]   what the rules of the Winapp2.ini and Winapp3.ini in a folder come to on this PC, and how long that takes; only reads", Run = (a, sb) => WinappBench.Run(sb, a.Required("the folder with Winapp2.ini and Winapp3.ini"), a.Int("--repeat", 2), a.Has("--every")) };
            c["--bench-cleanup"] = new Command { Usage = "[--repeat 3]   how long the Cleanup page takes to measure what this PC could clean: every item at once as the page does, and each alone; only reads", Run = (a, sb) => CleanupBench.Run(sb, a.Int("--repeat", 3)) };
            c["--bench-organize"] = new Command { Usage = "<empty folder> [--files 20000] [--folders 20]   the plan of a sorting move worked out for files made for the purpose, with the page's checks: what each change of the choices costs", Run = (a, sb) => OrganizeBench.Run(sb, a.Required("an empty folder"), a.Int("--files", 20000), a.Int("--folders", 20)) };
            c["--bench-unpack"] = new Command { Usage = "<empty folder> --archives <a.zip|b.7z> [--only spacetide,explorer,tar] [--also <file>] [--repeat 5] [--settle 1] [--keep]   unpacking these archives, beside File Explorer and tar; --also: other programs to time, a line each in a text file: name | program | its arguments with {from} and {to}", Run = (a, sb) => UnpackBench.Run(sb, a.Required("an empty folder"), a.Value("--archives"), a.Value("--only"), a.Value("--also"), a.Int("--repeat", 5), a.Int("--settle", 1), a.Has("--keep")) };
            c["--bench-copy"] = new Command { Usage = "<empty folder> [--to <empty folder on another drive>] [--files 20000] [--bytes 50] [--mix] [--profile project|album|office] [--folders 20] [--flat] [--large-mb 0] [--large-count 1] [--only spacetide,noverify,verifyafter,buffered,cached,single,ring2,ring4,adaptive,adaptivecheck,coldcached,prime,prefetch,windows,windows16,explorer,robocopy,robocopyj,robocopyj1,robocopy1,move] [--threads N] [--large-at-once N] [--repeat 1] [--warm] [--check] [--flush-target] [--paired-launch] [--paired-move] [--interactive-desktop] [--reverse] [--times] [--probe] [--also <file>] [--settle 3] [--age-source MiB] [--keep]   the Copy / Move page's engine timed on files made for the purpose, beside Windows' copy call, Explorer's copy (without its window) and robocopy; --flat: put all files directly in the source folder for individual picks; --mix: sizes as a folder of documents and pictures has them; --warm: read the sources through Windows' cache before each run; noverify is ordinary copy, robocopyj uses /MT:16 /J, robocopyj1 uses /J, spacetide verifies during copying, verifyafter checks the whole job at the end, coldcached replays cached reads without preparation, prime and prefetch time source preparation separately for the respective modes; --check: compare each copy with the original files and generated bytes; --profile: generate a repeatable size distribution in nested folders; --paired-move: regenerate sources for move commands and check hashes and source removal, requires --paired-launch; --interactive-desktop: allow paired programs that require the current desktop (windows may appear); --paired-launch: for --only also with --check and --flush-target, share the parent console and measure return at process exit; --reverse: reverse the order of copy methods; --flush-target: also time flushing all destination files before checking or deleting them; --times: where a small file's time goes; --probe: instead, what each step of a small file's copy costs on this PC; --also: other copy programs to time too, a line each in a text file: name | program | its arguments with {from} and {to} (a private desktop by default); --settle: seconds to wait between runs; --age-source: write that much other data to the source's drive and remove it before each run, so a hard drive reads the source from its disks and not from its own memory of what it wrote last", Run = (a, sb) => CopyBench.Run(sb, a.Required("an empty folder"), new CopyBench.Options { To = a.Value("--to"), Files = a.Int("--files", 20000), Bytes = a.Int("--bytes", 50), Mix = a.Has("--mix"), Profile = a.Value("--profile"), PairedMove = a.Has("--paired-move"), Folders = a.Int("--folders", 20), Flat = a.Has("--flat"), LargeMb = a.Int("--large-mb", 0), LargeCount = a.Int("--large-count", 1), Only = a.Value("--only"), Threads = a.Int("--threads", 0), LargeAtOnce = a.Int("--large-at-once", -1), Repeat = a.Int("--repeat", 1), Warm = a.Has("--warm"), Check = a.Has("--check"), Keep = a.Has("--keep"), Times = a.Has("--times"), Probe = a.Has("--probe"), Flushes = a.Has("--flushes"), FlushTarget = a.Has("--flush-target"), PairedLaunch = a.Has("--paired-launch"), InteractiveDesktop = a.Has("--interactive-desktop"), Reverse = a.Has("--reverse"), DirectFrom = a.Int("--direct-from", 0), Also = a.Value("--also"), Settle = a.Int("--settle", 3), Age = Math.Max(0, a.Int("--age-source", 0)) }) };
            c["--update-check"] = new Command { Usage = "[<address>] [--app SpaceTide] [--signed <file>] [--timeout 10000]   the question about a newer version asked once, as the app asks it (default https://www.spacetide.app/version.txt): what it found, its time, processor time and memory; whether this copy and --signed <file> are signed by the publisher, and how long that takes to tell", Run = (a, sb) => UpdateCheckRun.Run(sb, a.Target(Core.UpdateCheck.Address), a.Value("--app", Branding.AppName), a.Value("--signed"), a.Int("--timeout", 10000)) };
            c["--bench-fat"] = new Command { Usage = "[--folders 20000] [--files 300000]   a Fast scan of large made-up exFAT and FAT32 volumes in memory: reads, bytes, the scan's own time, and worked-out device times", Run = (a, sb) => FatBench.Run(sb, a.Int("--folders", 20000), a.Int("--files", 300000)) };
            c["--bench-free-space"] = new Command { Usage = "[--gb 10] [--reads-at-once 32] [--from-file <file>]   the search of free space timed on a made-up drive whose free space lies as on an SSD (holes of 40 clusters, 4% free): its own time with so many stretches asked for at once (as on an SSD; 0: one after another); its reads cost nothing (zeros), or with --from-file are reads of that file past Windows' cache (a file of a few GB on the drive to time, not zeros). The file is only read", Run = (a, sb) => FreeSpaceCheck.Bench(sb, a.Int("--gb", 10), a.Int("--reads-at-once", Core.Recover.DeletedSearch.ReadsAtOnceSsd), a.Value("--from-file")) };
            c["--bench-mft"] = new Command { Usage = "[--records 2000000] [--repeat 3] [--file <folder>] [--readers N] [--deleted] [--sparse] [--run-clusters N]   a Fast scan of a large made-up NTFS index in memory: the scan's own work after the drive is read, step by step; --file: also written to a file in that folder and read from there as a drive is read (that drive's time, no administrator rights needed), each scan compared with the one from memory; --readers: as many readers as a PC with fewer processors uses; --deleted: groups of deleted records, also timed and checked by undelete. --sparse leaves small islands of live records throughout the index. --run-clusters splits the index map into runs of N clusters", Run = (a, sb) => MftBench.Run(sb, a.Int("--records", 2000000), a.Int("--repeat", 3), a.Value("--file"), a.Int("--readers", 0), a.Has("--deleted"), a.Has("--sparse"), a.Int("--run-clusters", 0)) };
            c["--bench-search"] = new Command { Usage = "[--names 3000000] [--only sort|long]   Search timed on made-up names: words, patterns and regular expressions, on all cores. --only: just the orders of a long list, or the expressions on long names", Run = (a, sb) => SearchBench.Run(sb, a.Int("--names", 3000000), a.Value("--only")) };
            c["--probe-id"] = new Command { Usage = "<folder>   how a folder opens by name and by file id", Run = ProbeId };
            c["--dev-folders"] = new Command { Usage = "[folder]   the project build folders the Cleanup page would list", Run = DevFolders };
            c["--apps"] = new Command { Usage = "[folder]   how each installed app's folder was found", Run = Apps };
            c["--recycle"] = new Command { Usage = "<file>   move one file to the Recycle Bin and check it arrived", Run = Recycle };
            c["--make-icon"] = new Command { Usage = "<file.ico>   draw the app icon (and a 256 px PNG next to it)", Run = MakeIcon };
        }

        static bool SelfTestCommand(Args a, StringBuilder sb) => SelfTest.Run(sb, a.Drive);

        static bool VerifyRefresh(Args a, StringBuilder sb) =>
            RefreshCheck.Run(sb, a.Required("a folder"), a.Int("--wait", 0), a.Int("--rounds", 1));

        static bool VerifyFastRefresh(Args a, StringBuilder sb) =>
            FastRefreshCheck.Run(sb, a.Drive, a.Int("--wait", 2), a.Int("--rounds", 4), a.Value("--dry"), a.Value("--folder"));

        static bool Bench(Args a, StringBuilder sb)
        {
            int repeat = a.Int("--repeat", 1);
            bool raw = a.Has("--raw-mft");
            if (raw && a.Method == ScanMethod.Enumerate)
                throw new ArgumentException("--raw-mft requires an NTFS Fast scan.");
            if (raw) sb.AppendLine("NTFS record queries disabled. Check the scan method and read route below.");
            try
            {
                NtfsMftScanner.RawMftBenchmark = raw;
                for (int i = 0; i < repeat; i++)
                    Benchmarks.Scan(sb, a.Target("C:\\"), raw ? ScanMethod.Mft : a.Method, a.Int("--threads", 0), i + 1);
                return true;
            }
            finally { NtfsMftScanner.RawMftBenchmark = false; }
        }

        static bool Compare(Args a, StringBuilder sb) =>
            Benchmarks.Compare(sb, a.Target(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

        static bool TestTree(Args a, StringBuilder sb)
        {
            var t = ScanReport.Scan(a.Required("a folder"), a.Method);
            string wrong = t.CheckStructure();
            sb.AppendLine($"{t.Count:N0} entries, {t.ReachableCount:N0} reachable: " +
                          (wrong == "" ? "children and traversal are the same as worked out one entry at a time -> PASS" : "FAIL - " + wrong));
            foreach (var note in t.Notes.Where(n => n.StartsWith("Phases"))) sb.AppendLine(note);
            return wrong == "";
        }

        static bool RunFixtures(Args a, StringBuilder sb) => Fixtures.Run(sb, a.Required("an empty folder for the test files"), a.Has("--keep"));

        static bool TestMft(Args a, StringBuilder sb) =>
            SyntheticMft.Run(sb, (passed, what) => sb.AppendLine((passed ? "PASS  " : "FAIL  ") + what)) == 0;

        static bool HistoryCheckCommand(Args a, StringBuilder sb) =>
            HistoryCheck.Run(sb, a.Required("a folder of SCSNAP1 .snap files"), a.Second("an empty scratch folder as its second argument"));

        static bool DemoHistoryCommand(Args a, StringBuilder sb) =>
            DemoHistory.Run(sb, a.Required("a folder"), a.Int("--weeks", 8), a.Int("--scans", 26), a.Long("--drop", 0), a.Int("--demo-drive", 931), a.Has("--folders-only"));

        static bool BenchCache(Args a, StringBuilder sb) => Benchmarks.SavedScan(sb, a.Required("a folder"), a.Has("--delete-after"));

        static bool BenchDupes(Args a, StringBuilder sb) =>
            Benchmarks.Duplicates(sb, a.Required("a folder"), a.Long("--min", 1L << 20), a.Has("--with-system"), a.Has("--drive-reads"), a.Int("--threads", 0), a.Has("--check"), a.Has("--repeat-search"), a.Has("--reverse"), a.Has("--hash-speeds"), a.Has("--early"), a.Has("--samples"), a.Int("--probes", 0), a.Value("--also"));

        static bool BenchOpen(Args a, StringBuilder sb) =>
            OpenBench.Run(sb, ScanReport.Scan(a.Required("a folder"), ScanMethod.Enumerate), a.Int("--sample", 30000));

        static bool BenchRead(Args a, StringBuilder sb)
        {
            ReadBench.Run(sb, ScanReport.Scan(a.Required("a folder"), ScanMethod.Enumerate), a.Long("--mb", 3072));
            return true;
        }

        static bool BenchDelete(Args a, StringBuilder sb)
        {
            Fixtures.BenchDelete(sb, a.Required("an empty folder"), a.Int("--files", 20000));
            return true;
        }

        static bool ProbeId(Args a, StringBuilder sb)
        {
            OpenBench.Probe(sb, a.Required("a folder"));
            return true;
        }

        static bool DevFolders(Args a, StringBuilder sb)
        {
            Inspect.DevFolders(sb, a.Target("C:\\"));
            return true;
        }

        static bool Apps(Args a, StringBuilder sb)
        {
            Inspect.Apps(sb, a.Target());
            return true;
        }

        static bool Recycle(Args a, StringBuilder sb) => Inspect.Recycle(sb, a.Required("a file"));

        static bool MakeIcon(Args a, StringBuilder sb)
        {
            string file = a.Required("an .ico file name");
            IconMaker.Make(file);
            IconMaker.MakePng(Path.ChangeExtension(file, ".png"), 256);
            sb.AppendLine("Icon written to " + file);
            return true;
        }
    }
}
