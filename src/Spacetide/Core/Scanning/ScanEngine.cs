using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Scanning
{
    /// <summary>Chooses the fastest available scanner for a path.</summary>
    public static partial class ScanEngine
    {
        public static bool CanUseMft(VolumeInfo vol) => CanUseMftIfElevated(vol) && Elevation.IsAdministrator;

        /// <summary>True when the volume supports MFT scanning once the app runs as administrator.</summary>
        public static bool CanUseMftIfElevated(VolumeInfo vol) =>
            vol != null && vol.IsNtfs && vol.Letter != '\0' && vol.Kind != DriveKind.Network;

        /// <summary>A FAT or exFAT drive read directly (<see cref="FatScanner"/>) - also a Fast scan, also as administrator.</summary>
        public static bool CanReadFat(VolumeInfo vol) => FatScanner.Supports(vol) && Elevation.IsAdministrator;

        /// <summary>Fast scan of any kind is possible on this drive once the app runs as administrator.</summary>
        public static bool CanFastScanIfElevated(VolumeInfo vol) => CanUseMftIfElevated(vol) || FatScanner.Supports(vol) && !vol.FromProgram;

        // NTFS can only supply a whole volume index. A folder request must never start
        // that read or open a saved drive index, even if Fast scan is explicitly on.
        // The direct FAT reader can start at a subfolder.
        internal static bool ListsFolder(string path, VolumeInfo vol) =>
            CanUseMftIfElevated(vol) && !DirectoryScanner.IsVolumeRoot(path, vol);

        internal const string FolderReason = "SpaceTide scans selected NTFS folders without reading the whole drive.",
            SwitchedOff = "Fast scan is switched off", NeedsAdministrator = "SpaceTide needs to run as administrator for a Fast scan",
            ProgramReason = "Fast scan cannot read drives that come from a program, such as Google Drive",
            DiskReason = "Fast scan cannot read FAT drives that are encrypted or spread over several disks",
            SystemReason = "Fast scan reads NTFS, exFAT and FAT drives on this PC", FailedReason = "Fast scan could not read this drive: ";

        internal const string FullForSpace = "A full scan was performed because the drive's used space changed more than expected.",
            FullForMuch = "A full scan was performed because many files and folders had changed.",
            FullForRecord = "A full scan was performed because there was no complete record of what had changed.",
            FullWhenDue = "A full scan was performed because SpaceTide does one from time to time to keep the results exact.",
            FullForOther = "A full scan was performed because a quick refresh was not possible.";

        /// <summary>Why a place was read in full although a refresh was asked for, for whoever reads it.  The exact reason that
        /// <see cref="Refresh"/> gives stays in the record of the scan.</summary>
        internal static string WhyFull(string reason) =>
            reason == null ? FullForOther
            : reason.StartsWith(DirectoryScanner.UsedSpace, StringComparison.Ordinal) ? FullForSpace
            : reason is DirectoryScanner.MostChanged or NtfsMftScanner.TooMuch ? FullForMuch
            : reason == DirectoryScanner.FullScanDue ? FullWhenDue
            : reason.Contains("change journal") || reason.Contains("change-journal") || reason.Contains("record of changes") ? FullForRecord
            : FullForOther;

        /// <summary>Why this place was read by a standard scan, for the record of the scan.</summary>
        /// <param name="noDisk">Fast scan found no plain disk behind a FAT drive.</param>
        static string WhyStandard(string path, VolumeInfo vol, ScanMethod method, bool noDisk) =>
            ListsFolder(path, vol) ? FolderReason : method == ScanMethod.Enumerate ? SwitchedOff : vol.FromProgram ? ProgramReason
            : noDisk ? DiskReason : !CanFastScanIfElevated(vol) ? SystemReason : Elevation.IsAdministrator ? null : NeedsAdministrator;

        /// <summary>
        /// Why a scan of <paramref name="path"/> will be a standard scan - the slow one - as the end of a sentence for
        /// the window ("Fast scan is switched off"); null when it will be a Fast scan.  Of several drives and folders,
        /// the first that is not read by Fast scan answers.  The window shows this before and while it scans, so that
        /// a slow scan is never mistaken for a fast one.
        /// </summary>
        public static string WhyNotFast(string path, ScanMethod method)
        {
            // A Linux distro is neither kind: the distro lists itself, whatever Fast scan is set to (and asking about
            // its "drive" here would start it).  Of a scan of nothing else, there is nothing slow to explain.
            var all = ScanSet.Parts(path);
            var parts = all.Where(p => !Wsl.IsBridgePath(p)).ToList();
            if (parts.Count == 0 && all.Length > 0) return null;
            if (method == ScanMethod.Enumerate) return WhyNotFast((VolumeInfo)null, method);
            foreach (string part in parts)
            {
                VolumeInfo vol;
                try
                {
                    string folder = NormalizePath(part);
                    vol = VolumeInfo.ForPath(folder);
                    if (ListsFolder(folder, vol)) return FolderReason;
                }
                catch { continue; }   // not there: the scan itself says so
                string why = WhyNotFast(vol, method);
                if (why != null) return why;
            }
            return null;
        }

        /// <summary>The same for one drive (the cards of the Overview page say how each drive will be read).
        /// <paramref name="asAdministrator"/>: answer as for a copy of the app that has administrator rights.
        /// <paramref name="say"/> puts the reason into the reader's language (the UI passes its word list in).</summary>
        public static string WhyNotFast(VolumeInfo vol, ScanMethod method, bool asAdministrator = false, Func<string, string> say = null)
        {
            string Say(string english) => say == null ? english : say(english);
            if (method == ScanMethod.Enumerate) return Say(SwitchedOff);
            if (vol == null) return null;
            if (CanFastScanIfElevated(vol))
                return Elevation.IsAdministrator || asAdministrator ? null : Say(NeedsAdministrator);
            if (vol.FromProgram) return Say(ProgramReason);
            string what = vol.Kind == DriveKind.Network ? Say("a network drive")
                        : vol.Letter == '\0' ? Say("a drive without a letter")
                        : string.IsNullOrEmpty(vol.FileSystem) ? Say("not NTFS, exFAT or FAT") : vol.FileSystemName;
            return string.Format(Say("Fast scan cannot read {0} ({1}): it reads NTFS, exFAT and FAT drives"), vol.Root.TrimEnd('\\'), what);
        }

        /// <summary>A whole drive that was read by a standard scan although Fast scan can read it now: the scan was made without
        /// administrator rights, before SpaceTide was started with them or by the copy that starts with Windows.  A refresh from
        /// Windows' record of changes would leave it a standard scan for days, without the folders only an administrator can open.
        /// Not where Fast scan was tried and failed.</summary>
        internal static bool FastScanDue(FileTree tree, ScanMethod method, bool? administrator = null) =>
            tree != null && !tree.IsSet && method != ScanMethod.Enumerate && (administrator ?? Elevation.IsAdministrator) &&
            (tree.CheckFrom.JournalId != 0 || tree.FullIndex.RefreshStartFile != null) && tree.FileSystem == "NTFS" && ScanSet.IsDriveRoot(tree.RootPath) && Format.ScanName(tree.ScanMethod) == "Standard scan" &&
            !FastScanFailed(tree);

        /// <summary>Whether Fast scan could not read the drive when this scan was made (a saved scan has it with its drive).</summary>
        internal static bool FastScanFailed(FileTree tree) => tree.FastScanFailed || tree.FactsByDrive?.Values.Any(f => f.FastScanFailed) == true;

        public static string NormalizePath(string path)
        {
            string p = path.Trim().Trim('"').Trim();
            // "C:" alone means "current directory on C:" to GetFullPath - users mean the drive root.
            if (p.Length == 2 && p[1] == ':') p += "\\";
            string full = Copy.CopyPlan.Full(p);
            if (full.Length == 2 && full[1] == ':') full += "\\";
            string root = Path.GetPathRoot(full) ?? "";
            if (full.Length > root.Length) full = full.TrimEnd('\\');
            return full;
        }

        /// <summary>Set by the window: it tidies memory up itself, after the results of a scan are on screen.</summary>
        public static bool DeferTidyUp;

        public static FileTree Scan(ScanOptions o, ScanProgress p, CancellationToken ct)
        {
            var held = p.Pause?.Held ?? TimeSpan.Zero;
            FileTree FullScan() => StuckCalls.Apart(ct, () => ScanEngine.FullScan(o, p, ct));
            if (o.HistoryName == null) return LeaveOutPause(FullScan(), p, held, measured: true);
            using var run = new ScanHistory(o.HistoryName, o.Path);
            try
            {
                var tree = LeaveOutPause(FullScan(), p, held, measured: true);
                run.Finish(tree.Unanswered ? "Partial" : tree.StoppedParts != null ? "Stopped" : tree.MissingParts.Length == 0 ? "Completed" : "Partial", ScanHistory.Summary(tree));
                return tree;
            }
            catch (OperationCanceledException) { run.Finish("Stopped", ProgressSummary(p)); throw; }
            catch (ScanUnavailableException ex) { run.Finish("Unavailable", ex.Message); throw; }
            catch (Exception ex) { run.Finish("Failed", ex.Message); throw; }
        }

        /// <summary>Takes the time a scan was paused out of the times measured during it: <see cref="FileTree.Elapsed"/>
        /// when <paramref name="measured"/> (a refresh that found nothing new keeps the earlier scan's), and the time of
        /// the check of the change journal.</summary>
        static FileTree LeaveOutPause(FileTree tree, ScanProgress p, TimeSpan heldBefore, bool measured)
        {
            var held = (p.Pause?.Held ?? TimeSpan.Zero) - heldBefore;
            if (tree == null || held <= TimeSpan.Zero) return tree;
            TimeSpan Less(TimeSpan t) => t > held ? t - held : TimeSpan.Zero;
            if (measured) tree.Elapsed = Less(tree.Elapsed);
            if (tree.LastRefreshElapsed is TimeSpan refresh) tree.LastRefreshElapsed = Less(refresh);
            return tree;
        }

        static string ProgressSummary(ScanProgress p) =>
            $"{p.Phase}. {Interlocked.Read(ref p.Files):N0} files, {Interlocked.Read(ref p.Dirs):N0} folders reported.";

        // Held results are refreshed only when a local patch is possible. Never start an
        // additional drive scan in the background just to update a page that isn't open.
        internal static FileTree UpdateFolders(FileTree old, ScanOptions options, ScanProgress progress, CancellationToken stop) =>
            IgnoredPaths.Current.Apply(StuckCalls.Apart(stop, () => DirectoryScanner.RefreshChanges(old.FullIndex, options, progress, stop)));

        /// <summary>Whether one folder of a scan can be read again without the others: the scan says on which drive it is, and that
        /// this is one of this PC.</summary>
        internal static bool CanRescan(FileTree tree, string folder)
        {
            var facts = tree.LiveSession == null ? tree.FullIndex.FactsByDrive : null;
            string drive = facts?.Keys.Where(key => ScanSet.Contains(key, folder)).OrderByDescending(key => key.Length).FirstOrDefault();
            return drive != null && !facts[drive].External;
        }

        // A whole drive among the places scanned is read again as in a full scan, by its fastest way. So is a drive whose index is
        // read quicker in one sweep than record by record: listing the folder instead would lose what the next refresh starts from.
        static bool RereadsPlace(ScanOptions o)
        {
            if (o.Rescan == null) return false;
            var old = o.PreviousSet.FullIndex;
            return (old.Parts ?? new[] { old.Target }).Any(place => ScanSet.IsDriveRoot(place) && ScanSet.Contains(o.Rescan, place)) ||
                old.CheckFrom.Mft != null && o.Method != ScanMethod.Enumerate && CanUseMft(VolumeInfo.ForPath(old.RootPath));
        }

        static FileTree FullScan(ScanOptions o, ScanProgress p, CancellationToken ct)
        {
            if (o.Background) p.WorkerPriority = ThreadPriority.BelowNormal;
            FileTree tree;
            try
            {
                tree = o.ChangedPaths != null && o.PreviousSet != null && !RereadsPlace(o)
                    ? DirectoryScanner.RefreshChanges(o.PreviousSet.FullIndex, o, p, ct) : null;
                tree ??= ScanCore(o, p, ct);
                if (p.Live?.Parts.Length == 1) p.Live.Parts[0].Ready = tree;
            }
            catch (ScanUnavailableException)
            {
                if (p.Live?.Parts.Length == 1) p.Live.Parts[0].Unavailable = true;
                throw;
            }
            if (!DeferTidyUp)
            {
                var gc = System.Diagnostics.Stopwatch.StartNew();
                tree.TrimWorkingSet();
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
                tree.Notes.Add($"Memory tidy-up after the scan: {gc.ElapsedMilliseconds:N0} ms");
            }
            return IgnoredPaths.Current.Apply(tree);
        }

        /// <summary>
        /// Brings an earlier scan up to date from the drive's change journal: a standard scan by listing only the
        /// folders that changed, a Fast scan by reading only the index records that changed.
        /// Returns null with a reason when that is not possible (the caller then does a full <see cref="Scan"/>), and
        /// <paramref name="old"/> itself when nothing changed.
        /// </summary>
        public static FileTree Refresh(FileTree old, ScanOptions o, ScanProgress p, CancellationToken ct, out string whyNot)
        {
            var held = p.Pause?.Held ?? TimeSpan.Zero;
            FileTree Core(out string why)
            {
                var index = old?.FullIndex;
                string reason = null;
                FileTree refreshed;
                index?.OpenRefreshStart();
                // (where nothing changed the scan itself moves on in Windows' record: two refreshes of one scan take turns)
                var turns = index?.CheckFrom;
                while (turns != null && !Monitor.TryEnter(turns, 50)) ct.ThrowIfCancellationRequested();
                try { refreshed = StuckCalls.Apart(ct, () => RefreshCore(index, o, p, ct, out reason)); }
                finally { if (turns != null) Monitor.Exit(turns); }
                why = reason;
                bool unchanged = refreshed != null && refreshed == index;
                LeaveOutPause(refreshed, p, held, measured: !unchanged);
                if (unchanged)
                {
                    // (with an ignore list the scan on screen is a view of the one that was checked)
                    old.LastRefreshElapsed = refreshed.LastRefreshElapsed;
                    old.ScannedAt = refreshed.ScannedAt;
                }
                return IgnoredPaths.Current.Apply(unchanged ? old : refreshed);
            }
            if (o.HistoryName == null) return Core(out whyNot);
            using var run = new ScanHistory(o.HistoryName, old?.Target ?? o.Path);
            try
            {
                var tree = Core(out whyNot);
                string detail = tree == null ? WhyFull(whyNot) + (whyNot == null ? "" : Environment.NewLine + "Details: " + whyNot)
                    : ScanHistory.Found(tree, ReferenceEquals(tree, old)) + ScanHistory.Summary(tree);
                run.Finish(tree == null ? "Refresh unavailable" : tree.Unanswered ? "Partial" : tree.StoppedParts != null ? "Stopped" : tree.MissingParts.Length > 0 ? "Partial" : "Completed", detail);
                return tree;
            }
            catch (OperationCanceledException) { run.Finish("Stopped", ProgressSummary(p)); throw; }
            catch (ScanUnavailableException ex) { run.Finish("Unavailable", ex.Message); throw; }
            catch (Exception ex) { run.Finish("Failed", ex.Message); throw; }
        }

        static void RecordSource(FileTree tree, string path, VolumeInfo vol, ScanSource source)
        {
            if (vol.IsLocal && source.Identity != default)
            {
                // Picking a second location can keep this first one just like a member of a set.
                var facts = Summary(tree, source);
                if (!DirectoryScanner.IsVolumeRoot(path, vol)) facts.RecordFolder(path);
                facts.Serial = vol.Serial;
                tree.FactsByDrive = new Dictionary<string, FileTree.DriveFacts>(StringComparer.OrdinalIgnoreCase) { [vol.Root] = facts };
            }
        }

        static FileTree RefreshCore(FileTree old, ScanOptions o, ScanProgress p, CancellationToken ct, out string whyNot)
        {
            if (o.Background) p.WorkerPriority = ThreadPriority.BelowNormal;
            whyNot = null;
            // Older saved scans of a folder could contain the entire drive. Never
            // refresh a wider index when the request is for just one of its folders.
            if (old != null && !string.Equals(old.Target, o.Path, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(old.Target, ScanSet.Canonical(o.Path), StringComparison.OrdinalIgnoreCase))
            {
                whyNot = "the selected locations changed";
                return null;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using var source = old == null || old.IsSet || Wsl.IsBridgePath(old.RootPath) ? null : new ScanSource(old.RootPath);
            try
            {
                if (old != null && old.IsSet)
                {
                    if (old.RefreshDrives == null || !o.KeepRefreshState ||
                        o.Rescan != null && !old.RefreshDrives.ContainsKey(VolumeKey(o.Rescan)))
                    {
                        whyNot = "the set has no live drive scans to refresh";
                        return null;
                    }
                    return ScanSetCore(old.Target, o, p, ct, old);
                }
                if (old != null && Wsl.IsBridgePath(old.RootPath)) { whyNot = "a Linux distro is always listed again in full"; return null; }
                if (old == null) { whyNot = "there is no scan to refresh"; return null; }
                if (!source.Present) throw ScanUnavailableException.ForPath(old.RootPath);
                var vol = VolumeInfo.ForPath(old.RootPath);
                FileTree tree, from = old.CheckFrom;   // (what SpaceTide changed since is in Windows' record, too)
                if (from.Mft != null)
                {
                    // a Fast scan: only the index records that changed are read again
                    if (o.Method == ScanMethod.Enumerate) { whyNot = "Fast scan is switched off"; return null; }
                    if (!CanUseMft(vol)) { whyNot = "Fast scan needs administrator rights"; return null; }
                    tree = NtfsMftScanner.Refresh(from, vol, p, ct, o.Metric, o.RecentDays, out whyNot, source.Verify, o.Rescan);
                }
                else
                {
                    int threads = o.Threads > 0 ? o.Threads : vol.RecommendedThreads;
                    tree = DirectoryScanner.Refresh(from, vol, threads, p, ct, o.Metric, o.RecentDays, out whyNot, source.Verify, o.Rescan);
                    if (tree != null) tree.WhyStandard ??= old.WhyStandard;
                    if (tree != null) tree.FastScanFailed = FastScanFailed(old);   // (else the next refresh would try it again, in vain)
                }
                ct.ThrowIfCancellationRequested();
                if (!ReferenceEquals(tree, old)) source.Verify();  // an unchanged scan was checked just before its journal position advanced
                if (tree != null && !ReferenceEquals(tree, old)) RecordSource(tree, old.RootPath, vol, source);
                if (tree != null) tree.LastRefreshElapsed = clock.Elapsed;
                if (tree != null && !ReferenceEquals(tree, old) && !DeferTidyUp)
                {
                    tree.TrimWorkingSet();
                    System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect();
                }
                return tree;
            }
            catch (OperationCanceledException) { throw; }
            catch (ScanUnavailableException) { throw; }
            catch (Exception ex)
            {
                ct.ThrowIfCancellationRequested();
                source?.Verify();
                whyNot = "the refresh failed (" + ex.Message + ")";
                return null;
            }
        }

        static FileTree ScanCore(ScanOptions o, ScanProgress p, CancellationToken ct)
        {
            if (ScanSet.IsSet(o.Path))
            {
                string target = ScanSet.Canonical(o.Path);
                if (ScanSet.IsSet(target)) return ScanSetCore(target, o, p, ct, o.PreviousSet);
                o = Clone(o, target);   // what was left is one folder (the others were inside it): a plain scan of it
            }
            string path = NormalizePath(o.Path);
            if (IgnoredPaths.Current.Hides(path)) throw new ScanException(IgnoredPaths.Reason);
            if (Wsl.IsBridgePath(path))
            {
                if (p.Live != null) p.Live.For(path).Progress = p;
                // inside a Linux distro: the distro lists itself (see WslScanner for why not folder by folder)
                var linux = WslScanner.Scan(path, p, ct, o.Metric, o.RecentDays);
                linux.RequestedPath = path;
                return linux;
            }
            using var source = new ScanSource(path);
            if (!source.Present) throw ScanUnavailableException.ForPath(path);
            try
            {
                var vol = VolumeInfo.ForPath(path);
                var tree = ScanMounted(path, source, vol, o, p, ct);
                RecordSource(tree, path, vol, source);
                return tree;
            }
            finally
            {
                ct.ThrowIfCancellationRequested();
                source.Verify();
            }
        }

        static FileTree.DriveFacts Summary(FileTree tree, ScanSource source)
        {
            var facts = FileTree.DriveFacts.Of(new List<FileTree> { tree }, tree.Elapsed, tree.FastScanFailed);
            facts.Identity = source.Identity;
            return facts;
        }

        static FileTree ScanMounted(string path, ScanSource source, VolumeInfo vol, ScanOptions o, ScanProgress p, CancellationToken ct)
        {
            if (p.Live != null)
            {
                var part = p.Live.For(path);
                part.Volume = vol;
                part.Progress = p;
            }
            string note = null, tree0Note = null, failed = null;

            var method = ListsFolder(path, vol) ? ScanMethod.Enumerate : o.Method;
            if (method == ScanMethod.Mft && !CanUseMft(vol) && !CanReadFat(vol) && !vol.FromProgram)
                throw new ScanException(CanFastScanIfElevated(vol)
                    ? "Fast scan needs administrator rights."
                    : string.Format(ScanException.NotFastFileSystem, vol.FileSystem));

            if (method != ScanMethod.Enumerate && CanReadFat(vol))
            {
                // a FAT or exFAT drive, read directly; anything that does not add up there is read the standard way
                try
                {
                    var tree = FatScanner.Scan(path, vol, p, ct, o.Metric, o.RecentDays);
                    tree.RequestedPath = path;
                    return tree;
                }
                catch (OperationCanceledException) { throw; }
                catch (FatNotFaster ex)
                {
                    tree0Note = "Standard scan: " + ex.Message + ".";   // nothing failed: no warning
                }
                catch (Exception ex)
                {
                    ct.ThrowIfCancellationRequested();
                    source.Verify();
                    note = "Fast scan of the " + vol.FileSystem + " drive failed (" + (failed = ex.Message) + "); used a standard scan instead.";
                    p.Phase = "Switching to a standard scan";
                }
            }

            if (method != ScanMethod.Enumerate && CanUseMft(vol))
            {
                try
                {
                    var tree = RefreshSavedDrive(vol, o, p, ct, out _) ?? NtfsMftScanner.Scan(vol, p, ct, o.Metric, o.RecentDays, o.KeepRefreshState);
                    tree.RequestedPath = path;
                    return tree;
                }
                catch (OperationCanceledException) { throw; }
                catch (ScanUnavailableException) { throw; }
                catch (Exception ex) when (o.Method == ScanMethod.Auto)
                {
                    ct.ThrowIfCancellationRequested();
                    source.Verify();
                    note = "Fast MFT scan failed (" + (failed = ex.Message) + "); used directory enumeration instead.";
                    p.Phase = "Switching to a standard scan";
                }
                catch (Exception ex)
                {
                    // Fast scan was asked for by name: say what to do, and keep the technical reason for the log
                    throw new ScanException("Fast scan could not read this drive. Set \"How drives are scanned\" to Automatic in Settings and scan again.", ex);
                }
            }

            int threads = o.Threads > 0 ? o.Threads : vol.RecommendedThreads;
            var t = DirectoryScanner.Scan(path, vol, threads, p, ct, o.Metric, o.RecentDays, o.RequireCompleteListing);
            t.RequestedPath = path;
            t.WhyStandard = failed != null ? FailedReason + failed : WhyStandard(path, vol, o.Method, tree0Note != null);
            if (tree0Note != null) t.Notes.Insert(0, tree0Note);
            if (note != null)
            {
                t.Notes.Insert(0, note);
                t.FastScanFailed = true;    // the window says so: otherwise a slow scan under "Fast scan on" would be a riddle
            }
            return t;
        }

        static ScanOptions Clone(ScanOptions o, string path) => new ScanOptions
        {
            Path = path,
            Method = o.Method,
            Threads = o.Threads,
            Metric = o.Metric,
            RecentDays = o.RecentDays,
            KeepRefreshState = o.KeepRefreshState,
            UseSavedDriveIndex = o.UseSavedDriveIndex,
        };

        static FileTree RefreshSavedDrive(VolumeInfo vol, ScanOptions o, ScanProgress p, CancellationToken ct, out string whyNot)
        {
            whyNot = null;
            if (!o.UseSavedDriveIndex || !o.KeepRefreshState || vol.SeekPenalty != true && !(o.Background && NtfsMftScanner.SaveEveryIndex)) return null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            p.Phase = "Opening the saved drive index";
            var saved = ScanCache.LoadDriveBaseline(vol.Root, o.Metric, o.RecentDays);
            if (saved == null) return null;
            o.Opened = saved;
            ct.ThrowIfCancellationRequested();
            var tree = NtfsMftScanner.Refresh(saved, vol, p, ct, o.Metric, o.RecentDays, out whyNot);
            if (tree == null)
            {
                Interlocked.Exchange(ref p.BytesRead, 0);
                return null;
            }
            tree.FromCache = false;
            tree.Elapsed = clock.Elapsed;
            tree.LastRefreshElapsed = tree.Elapsed;
            if (ReferenceEquals(tree, saved)) tree.Notes.Clear(); // those timings described the earlier full read
            tree.Notes.Add("Saved NTFS index checked against the change journal. " + tree.RefreshNote);
            return tree;
        }

        // ------------------------------------------------------------------ several drives and folders at once

        /// <summary>
        /// A scan of several drives and folders as one: every drive is read at the same time as the others (each by
        /// its fastest way), folders on a drive in turn, and the results are put together under one
        /// invisible top entry.  Folders that are not there are left out and named in <see cref="FileTree.MissingParts"/>.
        /// A stop ends it with nothing, or (<see cref="ScanProgress.KeepFinished"/>) with the places read to the end, and so
        /// does a drive that gives no sign of life: the others never wait for it for long.
        /// </summary>
        static FileTree ScanSetCore(string target, ScanOptions o, ScanProgress p, CancellationToken ct, FileTree previous)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var drives = p.Live?.Drives ?? new DriveSelection();
            var started = drives.Started == default ? DateTime.Now : drives.Started;
            if (p.Live != null) p.Live.SetStarted = started;
            var folders = ScanSet.Parts(target);
            var missing = new List<string>();
            var present = new List<string>();
            // (a distro is asked once, by its scan; a drive that does not say it at once falls silent below)
            // Check a reused volume alongside the existing presence probes. A sleeping or unplugged drive
            // must not delay every other drive, nor inherit results from the previous occupant of its letter.
            var keptRoots = drives.KeptRoots;
            if (o.LeaveOut != null) previous ??= o.EarlierSet;
            var source = previous?.FullIndex;
            bool reuse = previous?.FactsByDrive != null && previous.Metric == o.Metric && previous.RecentDays == o.RecentDays &&
                (o.ExtendSelection || (o.ChangedPaths != null || o.LeaveOut != null) && string.Equals(previous.Target, target, StringComparison.OrdinalIgnoreCase));
            bool Leaves(string path) => o.LeaveOut?.Contains(path, StringComparer.OrdinalIgnoreCase) == true;
            var candidates = reuse ? new HashSet<string>(previous.Parts ?? new[] { previous.Target }, StringComparer.OrdinalIgnoreCase) : null;
            // (one that was not read to the end is read again, but not beside the scan that reads it now)
            if (reuse && previous.StoppedParts != null) candidates.ExceptWith(previous.StoppedParts.Where(path => !Leaves(path)));
            var verified = new bool[folders.Length];
            var volumes = new string[folders.Length];
            // (a drive that another scan is reading is not asked, busy as it is)
            bool HasBefore(string f, int i) => verified[i] = reuse && candidates.Contains(f) && previous.FactsByDrive.ContainsKey(volumes[i] = VolumeKey(f)) && source.FindByPath(f) >= 0;
            var asked = folders.Select((f, i) => Leaves(f) ? Task.FromResult(HasBefore(f, i)) : Wsl.IsBridgePath(f) ? Task.FromResult(true) : Task.Run(() =>
            {
                if (!Directory.Exists(f)) return false;
                string drive = volumes[i] = VolumeKey(f);
                if (reuse && (keptRoots == null || keptRoots.Contains(f)) && candidates.Contains(f) &&
                    previous.FactsByDrive.TryGetValue(drive, out var facts) &&
                    (o.ChangedPaths != null ? !o.ChangedPaths.Any(path => ScanSet.Contains(f, path) || ScanSet.Contains(path, f)) : o.LeaveOut == null))
                    verified[i] = SameLocation(f, drive, facts);
                return true;
            })).ToArray();
            Task.WaitAll(asked, 2000, ct);
            var keptPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var driveOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < folders.Length; i++)
            {
                bool ready = asked[i].IsCompleted;
                bool there = !ready || asked[i].Result;
                string path = folders[i];
                if (there) driveOf[path] = ready ? volumes[i] ?? VolumeKey(path) : Path.GetPathRoot(path);
                if (ready && verified[i] && source.FindByPath(path) >= 0) keptPaths.Add(path);
                (there ? present : missing).Add(folders[i]);
                if (!there && p.Live != null) p.Live.For(folders[i]).Unavailable = true;
            }
            if (present.Count == 0)
                throw new ScanUnavailableException(folders.Length == 2
                    ? string.Format(ScanException.NeitherThere, folders[0], folders[1])
                    : string.Format(ScanException.NoneThere, folders.Length));

            // One job per drive. Canonicalization already removed descendants of selected drive roots.
            var groups = present.GroupBy(f => driveOf[f], StringComparer.OrdinalIgnoreCase).Select(g => (Drive: g.Key, Paths: g.ToList())).ToList();
            // As before, an operation confined to another location need not wake a network share
            // or start a Linux distribution. Never reuse those on a change of selection.
            if (reuse && !o.ExtendSelection && o.ChangedPaths != null)
                foreach (var group in groups)
                    if (previous.FactsByDrive.TryGetValue(group.Drive, out var prior) && prior.External &&
                        group.Paths.All(path => candidates.Contains(path) && source.FindByPath(path) >= 0 &&
                            !o.ChangedPaths.Any(change => ScanSet.Contains(path, change) || ScanSet.Contains(change, path))))
                        keptPaths.UnionWith(group.Paths);
            var progress = new ScanProgress[groups.Count];
            var results = new GroupResult[groups.Count];
            var baselines = o.PreviousDrives;
            if (o.PreviousSet != null && previous.RefreshDrives != null && string.Equals(previous.Target, target, StringComparison.OrdinalIgnoreCase))
            {
                baselines = new Dictionary<string, FileTree>(previous.RefreshDrives, StringComparer.OrdinalIgnoreCase);
                if (o.PreviousDrives != null)
                    foreach (var drive in o.PreviousDrives)
                        if (!baselines.ContainsKey(drive.Key)) baselines.Add(drive.Key, drive.Value);
            }
            if (o.Rescan != null) baselines = baselines?.Where(drive => !ScanSet.Contains(o.Rescan, drive.Key))
                .ToDictionary(drive => drive.Key, drive => drive.Value, StringComparer.OrdinalIgnoreCase);   // (all of the drive is read from the start)
            // Keep independent roots apart until the drive's reader has finished. A reader passed on to
            // another selection owns only its requested work, never cached parts of the old selection.
            var work = groups.Select(g => g.Paths.Where(path => !keptPaths.Contains(path)).ToList()).ToList();
            var kept = work.Select(paths => paths.Count == 0).ToArray();
            var cached = new GroupResult[groups.Count];
            if (keptPaths.Count != 0)
                p.ReadingTarget = string.Join("|", work.SelectMany(paths => paths));
            var jobs = new Task[groups.Count];
            var pulses = new Pulse[groups.Count];
            var stops = new CancellationTokenSource[groups.Count];
            var names = groups.Select(g => g.Drive.TrimEnd('\\')).ToArray();
            bool Keeps() => ct.IsCancellationRequested && p.KeepFinished;
            if (StuckCalls.Mine is StuckCalls calls) calls.GoesOn = true;   // (the drive watches its own calls)
            try
            {
                for (int g = 0; g < groups.Count; g++)
                {
                    string drive = groups[g].Drive;
                    var paths = work[g];
                    if (paths.Count != groups[g].Paths.Count)
                        cached[g] = Kept(groups[g].Paths.Where(keptPaths.Contains), source, p.Live);
                    if (kept[g])
                    {
                        results[g] = cached[g];
                        progress[g] = new ScanProgress();
                        pulses[g] = new Pulse(progress[g]);
                        jobs[g] = Task.CompletedTask;
                        continue;
                    }
                    if (drives.Jobs.TryGetValue(drive, out var job) && paths.SequenceEqual(job.Paths, StringComparer.OrdinalIgnoreCase))
                        job.Attach(p, ct);
                    else
                    {
                        job?.Release();
                        drives.Jobs[drive] = job = new DriveJob(paths, o, p, ct, baselines);
                    }
                    jobs[g] = job.Worker;
                    progress[g] = job.Progress;
                    results[g] = job.Result;
                    pulses[g] = job.Pulse;
                    stops[g] = job.Stop;
                }
                lock (drives)
                {
                    drives.Pause = p.Pause;
                    drives.Started = started;
                    drives.Options = o;
                    if (keptPaths.Count != 0)
                    {
                        drives.KeptFrom = previous;
                        drives.KeptRoots = keptPaths;
                    }
                    drives.Open = !ct.IsCancellationRequested;
                }
                bool waits = true;
                while (waits && !Task.WaitAll(jobs, 100))
                {
                    if (drives.Passed) break;
                    // A drive that gives no sign of life is left behind with its thread, sooner after a stop, and the others are kept.
                    bool stopped = ct.IsCancellationRequested, silent = true;
                    waits = false;
                    for (int g = 0; g < jobs.Length; g++)
                    {
                        if (jobs[g].IsCompleted) continue;
                        int quiet = pulses[g].Quiet(!stopped && p.Pause?.Paused == true);
                        silent &= quiet >= Pulse.Noted;
                        if (p.Live != null) foreach (string path in work[g]) p.Live.For(path).Silent = quiet >= Pulse.Noted;
                        if (!stopped && !pulses[g].Left && quiet >= pulses[g].Limit(groups[g].Drive, results[g].Volume))
                        {
                            lock (drives)
                            {
                                if (drives.Passed) break;
                                pulses[g].Left = true;
                            }
                            stops[g].Cancel();
                        }
                        waits |= !pulses[g].Left && !(stopped && quiet >= Pulse.Stopped);
                    }
                    AddUp(p, progress, names, jobs, o.Say, silent && !stopped);
                }
            }
            catch (AggregateException) when (Keeps()) { }   // a drive that failed as the stop came was not read to the end
            catch (AggregateException ex)
            {
                ct.ThrowIfCancellationRequested();
                var first = ex.Flatten().InnerExceptions.FirstOrDefault();
                if (first is OperationCanceledException) throw first;
                throw new ScanException(string.Format(ScanException.Failed, first?.Message ?? ex.Message), first);
            }
            finally { drives.Release(); }
            if (drives.Passed) throw new OperationCanceledException(ct);
            for (int g = 0; g < jobs.Length; g++) Pulse.Remember(groups[g].Drive, pulses[g].Left);
            AddUp(p, progress, names, jobs, o.Say);
            string[] unread = null;
            bool unanswered = !ct.IsCancellationRequested && pulses.Any(x => x.Left);
            if (ct.IsCancellationRequested || unanswered)
            {
                if (!p.KeepFinished && !unanswered) throw new OperationCanceledException(ct);
                bool Same(FileTree set) => set != null && string.Equals(set.Target, target, StringComparison.OrdinalIgnoreCase);
                if (!o.ExtendSelection) previous = Same(previous) ? previous : Same(o.EarlierSet) ? o.EarlierSet : null;
                source = previous?.FullIndex;
                unread = FillStopped(work, jobs, results, kept, o, previous, o.ExtendSelection && keptPaths.Count > 0);
                if (unanswered && unread == null) unread = FillStopped(work, jobs, results, kept, o, null) ?? throw new ScanUnavailableException("The drive or server did not answer.");
                if (unread == null) throw new OperationCanceledException(ct);
                if (unread.Length == 0) unread = null;   // the stop came too late to leave anything out
            }
            for (int g = 0; g < groups.Count; g++)
                if (cached[g] != null && work[g].Count > 0) results[g].Parts.AddRange(cached[g].Parts);
            int version = source?.Version ?? 0;

            p.Drives = "";
            p.Phase = "Putting the results together";
            var parts = new List<(FileTree Tree, int Node, string Path)>();
            var notes = new List<string>();
            foreach (var r in results)
            {
                parts.AddRange(r.Parts);
                missing.AddRange(r.Failed);
                notes.AddRange(r.Notes);
            }
            if (parts.Count == 0)
            {
                string message = notes.Count > 0 ? string.Format(ScanException.NoneRead, notes[0]) : "None of the folders of this scan could be read.";
                if (results.All(r => r.Unavailable == r.Failed.Count)) throw new ScanUnavailableException(message);
                throw new ScanException(message);
            }
            parts.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
            long readMs = sw.ElapsedMilliseconds;
            FileTree tree;
            try { tree = FileTree.Combine(parts, target, o.Metric, o.RecentDays); }
            catch (FileTree.ChangedException ex) when (unread != null) { throw new OperationCanceledException(ex.Message, ex, ct); }
            // (what was on screen changed while its part was copied: the change stays, as after any stop)
            if (unread != null && source != null && source.Version != version) throw new OperationCanceledException(ct);
            long combineMs = sw.ElapsedMilliseconds - readMs;

            // what each drive brought: its trees' figures, or for a drive kept as it was, what it brought before
            var facts = new Dictionary<string, FileTree.DriveFacts>(StringComparer.OrdinalIgnoreCase);
            for (int g = 0; g < groups.Count; g++)
            {
                string drive = groups[g].Drive;
                var r = results[g];
                var earlier = previous?.FactsByDrive != null && previous.FactsByDrive.TryGetValue(drive, out var old) ? old : null;
                if (kept[g] && earlier != null && (cached[g] == null || earlier.Folders == null))
                {
                    facts[drive] = earlier;
                    continue;
                }
                var fresh = r.Parts.Where(x => !ReferenceEquals(x.Tree, source)).Select(x => x.Tree).Distinct().ToList();
                var summary = facts[drive] = FileTree.DriveFacts.Of(fresh,
                    kept[g] ? TimeOf(previous, drive) : progress[g].DriveElapsed, r.FastScanFailed);
                summary.Serial = r.Volume?.Serial ?? earlier?.Serial ?? 0;
                summary.External = r.Volume != null ? !r.Volume.IsLocal : cached[g] == null && Wsl.IsBridgePath(groups[g].Paths[0]);
                summary.Folders = r.Folders;
                if (cached[g] != null)
                {
                    // (of folders on the network and in Linux it is not kept what each of them brought)
                    var known = cached[g].Parts.Where(part => earlier?.Folders?.ContainsKey(part.Path) == true).ToList();
                    if (known.Count > 0) summary.Folders ??= new Dictionary<string, FileTree.DriveFacts>(StringComparer.OrdinalIgnoreCase);
                    foreach (var part in known) summary.Folders.Add(part.Path, earlier.Folders[part.Path]);
                    summary.AddFolders(known.Select(part => earlier.Folders[part.Path]));
                    summary.With(source, cached[g].Parts.Except(known).Select(part => part.Node).ToArray());
                }
                if (unread != null)
                    summary.With(source, r.Parts.Where(x => ReferenceEquals(x.Tree, source) && !keptPaths.Contains(x.Path)).Select(x => x.Node).ToArray());
            }
            AddFigures(tree, facts);
            var trees = parts.Select(x => x.Tree).Where(t => !ReferenceEquals(t, source)).Distinct().ToList();
            foreach (var drive in trees.Where(t => t.Mft != null))
            {
                drive.TrimWorkingSet();
                drive.ScannedAt = started;   // (the time the history has it under)
                tree.RefreshDrives ??= new Dictionary<string, FileTree>(StringComparer.OrdinalIgnoreCase);
                tree.RefreshDrives[drive.VolumeRoot] = drive;
            }
            // A retained drive keeps the tree its next journal check starts from.
            if (previous?.CheckFrom is { Mft: not null } start && o.KeepRefreshState && keptPaths.Contains(previous.Target))
                tree.KeepDrive(previous.VolumeRoot, start, matches: start == previous);
            if (previous != null)
                for (int g = 0; g < groups.Count; g++)
                    if (kept[g]) tree.KeepDrive(previous, groups[g].Drive);
            tree.RefreshDrivesVersion = tree.Version;
            // a stopped scan is as old as the oldest of what it shows
            tree.ScannedAt = (unread != null || o.ExtendSelection || o.LeaveOut != null) && parts.Any(x => ReferenceEquals(x.Tree, source)) ? previous.ScannedAt : started;
            // a drive kept as it was was last read in full when the scan before was
            tree.FullScanAt = parts.Any(x => ReferenceEquals(x.Tree, source)) ? previous.FullScanAt : started;
            if (tree.ScannedAt != started || unread != null)
                tree.PartTimes = parts.ToDictionary(x => x.Path, x => ReferenceEquals(x.Tree, source) ? source.RecordedOf(x.Path) : started, StringComparer.OrdinalIgnoreCase);
            tree.StoppedParts = unread;
            tree.Unanswered = unanswered && unread != null;
            tree.Elapsed = sw.Elapsed;
            tree.DriveTimes = groups.Where((g, i) => unread == null || results[i].Parts.Count > 0).Select(g => (g.Drive, facts[g.Drive].Time)).ToArray();
            tree.MissingParts = missing.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToArray();
            AddSpace(tree, parts);
            tree.Notes.Add($"Scan of {parts.Count} folders on {groups.Count} drives, read at the same time: {readMs:N0} ms; put together as one in {combineMs:N0} ms");
            tree.Notes.AddRange(notes);
            foreach (var t in trees)
            {
                // An unchanged drive returns its earlier tree. Its full-read timings belong to the earlier scan.
                if (baselines != null && baselines.TryGetValue(t.VolumeRoot, out var before) && ReferenceEquals(before, t)) continue;
                foreach (var n in t.Notes) tree.Notes.Add(t.RootPath + ": " + n);
            }
            if (unread != null) tree.Notes.Add("Stopped before these were read to the end: " + string.Join(", ", unread));
            var gone = unread == null ? tree.MissingParts : tree.MissingParts.Except(unread, StringComparer.OrdinalIgnoreCase).ToArray();
            if (gone.Length > 0) tree.Notes.Add("Not scanned (not found): " + string.Join(", ", gone));
            if (keptPaths.Count != 0 && unread == null)
                tree.Notes.Add((o.ExtendSelection ? "Kept from the previous selection: " : o.LeaveOut != null ? "Kept as they were, as another scan was reading them: " : "Kept as they were, as SpaceTide changed nothing on them: ") + string.Join(", ", folders.Where(keptPaths.Contains)));
            foreach (var r in results) r.Parts.Clear();
            return tree;
        }

        /// <summary>What the drives of a set brought, and the figures of all of them together.</summary>
        static void AddFigures(FileTree tree, Dictionary<string, FileTree.DriveFacts> facts)
        {
            tree.FactsByDrive = facts;
            // (a Linux distro among them does not make the scan of the drives a different kind)
            var methods = facts.Values.SelectMany(f => f.Methods).Where(m => m != WslScanner.Method).Distinct().ToList();
            if (methods.Count == 0) methods.Add(WslScanner.Method);
            // Fast scans of NTFS and of FAT drives together are still all Fast scan (the name starts as the NTFS one does)
            bool Fast(string m) => m.StartsWith("NTFS MFT", StringComparison.Ordinal) || m == FatScanner.Method;
            tree.ScanMethod = methods.All(m => m.StartsWith("NTFS MFT", StringComparison.Ordinal)) ? methods[0]
                            : methods.Count == 1 ? methods[0]
                            : methods.All(Fast) ? "NTFS MFT and FAT direct"
                            : MixedMethod;
            tree.FileSystem = string.Join(", ", facts.Values.SelectMany(f => f.FileSystems).Distinct(StringComparer.OrdinalIgnoreCase));
            tree.DeniedCount = facts.Values.Sum(f => f.Denied);
            tree.OrphanCount = facts.Values.Sum(f => f.Orphans);
            tree.HardLinkCount = facts.Values.Sum(f => f.HardLinks);
            tree.HardLinkDuplicateBytes = facts.Values.Sum(f => f.HardLinkBytes);
            tree.ScanThreads = facts.Values.Max(f => f.Threads);
            tree.FastScanFailed = facts.Values.Any(f => f.FastScanFailed);
        }

        /// <summary>How full the drives of a set are.</summary>
        static void AddSpace(FileTree tree, List<(FileTree Tree, int Node, string Path)> parts)
        {
            // (a set, the one before or a newer one, has it for each of its places)
            static long Used(FileTree from, int node, string path)
            {
                if (!from.IsSet) return Math.Max(0, from.VolumeTotalBytes - from.VolumeFreeBytes);
                if (from.PartUsedBytes != null)
                    foreach (var part in from.PartUsedBytes)
                        if (part.Value > 0 && ScanSet.Contains(part.Key, path)) return part.Value;
                var (total, free) = from.Capacity(node);
                return Math.Max(0, total - free);
            }
            tree.PartUsedBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in parts)
            {
                tree.PartUsedBytes[x.Path] = Used(x.Tree, x.Node, x.Path);
                var space = x.Tree.Capacity(x.Node);
                if (space.Total <= 0) continue;
                tree.DriveSpace ??= new Dictionary<int, (long, long)>();
                tree.DriveSpace[tree.FindByPath(x.Path)] = space;
            }
        }

        static TimeSpan TimeOf(FileTree set, string drive) =>
            !set.IsSet ? set.Elapsed : set.DriveTimes?.FirstOrDefault(d => string.Equals(d.Drive, drive, StringComparison.OrdinalIgnoreCase)).Elapsed ?? TimeSpan.Zero;

        /// <summary>After a stop: every place that was not read to the end is put in as <paramref name="earlier"/> has it, or
        /// counts as missing when that scan has none of it either (never half of it). Returns those places, or null when no
        /// place was read to the end, so that the earlier scan is as good.</summary>
        static string[] FillStopped(List<List<string>> groups, Task[] jobs, GroupResult[] results, bool[] kept, ScanOptions o, FileTree earlier, bool any = false)
        {
            if (earlier != null && (earlier.Metric != o.Metric || earlier.RecentDays != o.RecentDays)) return null;
            var source = earlier?.FullIndex;
            var unread = new List<string>();
            for (int g = 0; g < groups.Count; g++)
            {
                if (kept[g]) continue;
                // (a thread that was left behind keeps its own list)
                if (jobs[g].Status != TaskStatus.RanToCompletion) results[g] = new GroupResult();
                var r = results[g];
                var ended = new HashSet<string>(r.Parts.Select(x => x.Path).Concat(r.Failed), StringComparer.OrdinalIgnoreCase);
                any |= r.Parts.Count > 0;
                bool own = r.Parts.Count > 0;
                foreach (string path in groups[g])
                {
                    if (ended.Contains(path)) continue;
                    unread.Add(path);
                    int node = source?.FindByPath(path) ?? -1;
                    if (node >= 0 && source.IsDir(node)) r.Parts.Add((source, node, path));
                    else r.Failed.Add(path);
                }
                kept[g] = !own && r.Parts.Count > 0;
            }
            return any ? unread.ToArray() : null;
        }

        // A match authorizes reuse only for a root outside the reported changes or a selection
        // change. A folder timestamp alone cannot tell us what changed in its descendants.
        static bool SameLocation(string path, string drive, FileTree.DriveFacts facts)
        {
            if (string.Equals(path.TrimEnd('\\'), drive.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                return facts.Serial != 0 && Native.GetVolumeInformationW(Path.GetPathRoot(path), null, 0, out uint serial, out _, out _, null, 0) &&
                    serial == facts.Serial;
            if (facts.Folders == null || !facts.Folders.TryGetValue(path, out var folder)) return false;
            using var now = new ScanSource(path);
            return now.Present && now.Identity != default && now.Identity == folder.Identity;
        }

        static GroupResult Kept(IEnumerable<string> paths, FileTree source, LiveScan live)
        {
            var r = new GroupResult();
            foreach (string path in paths)
            {
                r.Parts.Add((source, source.FindByPath(path), path));
                if (live == null) continue;
                var part = live.For(path);
                part.Ready = source;
                part.LastIndex = null;
                part.Previous = null;
                part.Overlay = default;
            }
            return r;
        }

#if TESTS
        internal static Func<string, string> DriveForTests;     // folders of one drive stand for several
        internal static int SilentForTests;                     // for how long a drive may say nothing, in ms
        internal static Action<string> StartedForTests;         // before a place of a set is read
#endif
        /// <summary>The drive a folder is on (folders on one drive are read together).</summary>
        internal static string VolumeKey(string folder)
        {
#if TESTS
            if (DriveForTests != null) return DriveForTests(folder);
#endif
            if (Wsl.TryParse(folder, out string distro, out _)) return Wsl.BridgeRoot + distro + "\\";
            try { return VolumeInfo.GetVolumeRoot(folder); }
            catch { return Path.GetPathRoot(folder) ?? folder; }
        }

        // A drive can only enumerate one of its scan roots at a time. Recheck the user's choice
        // between roots, keeping their original order when no waiting root was requested.
        static IEnumerable<string> InRequestOrder(List<string> paths, LiveScan live)
        {
            if (live == null || paths.Count < 2) return paths;
            return Remaining();

            IEnumerable<string> Remaining()
            {
                var ordered = paths;
                string previous = null;
                for (int i = 0; i < ordered.Count; i++)
                {
                    string focus = live.PreferredPath;
                    if (focus != null && focus != previous)
                    {
                        int next = ordered.FindIndex(i, p => ScanSet.Contains(p, focus));
                        if (next > i)
                        {
                            if (ordered == paths) ordered = new List<string>(paths);
                            string requested = ordered[next];
                            ordered.RemoveAt(next);
                            ordered.Insert(i, requested);
                        }
                    }
                    previous = focus;
                    yield return ordered[i];
                }
            }
        }

        /// <summary>Whether a drive of a set still gives signs of life: something was read, or its threads ran.</summary>
        internal sealed class Pulse
        {
            internal const int Noted = 2500, Stopped = 1000;    // (from when it is said, and what is enough once the scan was stopped)
            static readonly HashSet<string> _silent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // those that did not answer last time
            readonly ScanProgress _progress;
            internal volatile StuckCalls Calls;
            internal volatile bool Left;
            long _reached = -1;
            ulong _work;
            int _since;

            internal Pulse(ScanProgress progress) { _progress = progress; }

            /// <summary>For how long now there was none, in ms.</summary>
            internal int Quiet(bool paused)
            {
                const ulong Asleep = 100_000_000;   // (under that a thread only looked whether there was an answer)
                long reached = Interlocked.Read(ref _progress.Files) + Interlocked.Read(ref _progress.Dirs) + Interlocked.Read(ref _progress.BytesRead);
                ulong work = Calls?.Work() ?? 0;
                if (paused || reached != _reached || work < _work || work - _work > Asleep) (_reached, _work, _since) = (reached, work, Environment.TickCount);
                return Environment.TickCount - _since;
            }

            /// <summary>How long the others wait for it: a disk that turns, or a server, may have to wake up first.</summary>
            internal int Limit(string drive, VolumeInfo vol)
            {
                if (Wsl.IsBridgePath(drive)) return int.MaxValue;   // (a distro starts first, and says nothing meanwhile)
#if TESTS
                if (SilentForTests > 0) return SilentForTests;
#endif
                lock (_silent)
                    return _silent.Contains(drive) ? 4000 : vol != null && (vol.SeekPenalty == true || vol.Kind == DriveKind.Network) ? 25_000 : 10_000;
            }

            internal static void Remember(string drive, bool silent)
            {
                lock (_silent) if (silent) _silent.Add(drive); else _silent.Remove(drive);
            }
        }

        internal sealed class GroupResult
        {
            public volatile VolumeInfo Volume;
            public Dictionary<string, FileTree.DriveFacts> Folders;
            public readonly List<(FileTree Tree, int Node, string Path)> Parts = new List<(FileTree Tree, int Node, string Path)>();
            public readonly List<string> Failed = new List<string>();
            public readonly List<string> Notes = new List<string>();
            public bool FastScanFailed;
            public int Unavailable;
        }

        /// <summary>The folders of one drive: one Fast scan for all of them when it can be used, else one standard scan each.</summary>
        static void ScanGroup(GroupResult r, List<string> folders, ScanOptions o, ScanProgress p, CancellationToken ct, DriveJob stopAll,
            Dictionary<string, FileTree> baselines)
        {
            var sources = new Dictionary<string, ScanSource>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!Wsl.IsBridgePath(folders[0]))
                    foreach (string path in folders) sources.Add(path, new ScanSource(path));
                ReadGroup(r, folders, o, p, ct, stopAll, baselines, sources);
            }
            finally { foreach (var source in sources.Values) source.Dispose(); }
        }

        static void ReadGroup(GroupResult r, List<string> folders, ScanOptions o, ScanProgress p, CancellationToken ct, DriveJob stopAll,
            Dictionary<string, FileTree> baselines, Dictionary<string, ScanSource> sources)
        {
            // Stop reaches the linked drive tokens one at a time. A result that
            // arrives in between must not replace this part of the earlier scan.
            void CheckStop()
            {
                ct.ThrowIfCancellationRequested();
                stopAll.CheckStop();
            }
            void Ready(FileTree tree, int node, string path)
            {
                CheckStop();
                if (sources.TryGetValue(path, out var source) && !source.Available())
                {
                    Failed(path, unavailable: true);
                    return;
                }
                CheckStop();
                if (r.Volume?.IsLocal == true && node == tree.Root && source != null && source.Identity != default &&
                    !DirectoryScanner.IsVolumeRoot(path, r.Volume))
                {
                    var facts = Summary(tree, source);
                    facts.FastScanFailed |= r.FastScanFailed;
                    (r.Folders ??= new Dictionary<string, FileTree.DriveFacts>(StringComparer.OrdinalIgnoreCase)).Add(path, facts);
                }
                r.Parts.Add((tree, node, path));
                if (p.Live != null)
                {
                    var part = p.Live.For(path);
                    part.Ready = tree;
                    part.LastIndex = null;
                    part.Previous = null;
                    part.Overlay = default;
                    p.Live.PartFinished?.Invoke(tree, node, path, p.Live.SetStarted);
                }
                tree.TrimWorkingSet();
            }
            void Failed(string path, bool unavailable = false)
            {
                CheckStop();
                if (unavailable) r.Unavailable++;
                r.Failed.Add(path);
                if (p.Live != null) p.Live.For(path).Unavailable = true;
            }
            void Started(string path, bool enumerating = false)
            {
#if TESTS
                StartedForTests?.Invoke(path);
#endif
                if (p.Live == null) return;
                var part = p.Live.For(path);
                if (enumerating) Interlocked.Exchange(ref part.EnumerationStartBytes, Interlocked.Read(ref p.Bytes));
                part.Progress = p;
            }
            if (Wsl.IsBridgePath(folders[0]))
            {
                // folders of one Linux distro: each listed by the distro itself
                foreach (string f in InRequestOrder(folders, p.Live))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        Started(f);
                        var t = WslScanner.Scan(f, p, ct, o.Metric, o.RecentDays);
                        Ready(t, t.Root, f);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        Failed(f);
                        r.Notes.Add(f + " could not be scanned: " + ex.Message);
                    }
                }
                return;
            }
            var vol = r.Volume = VolumeInfo.ForPath(folders[0]);
            if (p.Live != null)
                foreach (var path in folders) p.Live.For(path).Volume = vol;
            var rest = folders;
            string failed = null;
            bool noDisk = false;
            var method = ListsFolder(folders[0], vol) ? ScanMethod.Enumerate : o.Method;
            if (method != ScanMethod.Enumerate && CanUseMft(vol))
            {
                try
                {
                    foreach (string f in folders) Started(f);
                    // Only build an extra index on a spinning disk. If a single-drive scan already supplied
                    // one, let the journal check it even on an SSD before falling back to a full read.
                    bool keep = o.KeepRefreshState && vol.SeekPenalty == true;
                    FileTree t = null;
                    if (o.KeepRefreshState && baselines != null && baselines.TryGetValue(vol.Root, out var old) &&
                        old.Metric == o.Metric && old.RecentDays == o.RecentDays)
                    {
                        t = NtfsMftScanner.Refresh(old.FullIndex, vol, p, ct, o.Metric, o.RecentDays, out string why,
                            rescan: o.Rescan != null && ScanSet.Contains(vol.Root, o.Rescan) ? o.Rescan : null);
                        r.Notes.Add(vol.Root + (t != null ? " checked against the change journal. " + t.RefreshNote
                                                         : " read in full: " + why + "."));
                        if (t == null) Interlocked.Exchange(ref p.BytesRead, 0);
                    }
                    else if (keep)
                    {
                        t = RefreshSavedDrive(vol, o, p, ct, out string why);
                        if (t == null && why != null) r.Notes.Add(vol.Root + " read in full: " + why + ".");
                    }
                    if (t == null) t = NtfsMftScanner.Scan(vol, p, ct, o.Metric, o.RecentDays, keep);
                    rest = new List<string>();
                    foreach (string f in folders)
                    {
                        int node = t.FindByPath(f);
                        if (node >= 0 && t.IsDir(node)) Ready(t, node, f);
                        else rest.Add(f);   // reached through a link, say: listed the standard way below
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (ScanUnavailableException ex)
                {
                    foreach (string path in folders) Failed(path, unavailable: true);
                    r.Notes.Add(ex.Message);
                    return;
                }
                catch (Exception ex)
                {
                    ct.ThrowIfCancellationRequested();
                    r.Notes.Add("Fast scan of " + vol.Root + " failed (" + (failed = ex.Message) + "); used a standard scan instead.");
                    r.FastScanFailed = true;
                    rest = folders;
                }
            }
            else if (method != ScanMethod.Enumerate && CanReadFat(vol))
            {
                // a FAT or exFAT drive: each folder read directly on its own (finding one reads only the folders on the way)
                rest = new List<string>();
                foreach (string f in InRequestOrder(folders, p.Live))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        Started(f);
                        var t = FatScanner.Scan(f, vol, p, ct, o.Metric, o.RecentDays);
                        Ready(t, t.Root, f);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (FatNotFaster ex)
                    {
                        r.Notes.Add(f + ": standard scan - " + ex.Message + ".");
                        noDisk = true;
                        rest.Add(f);
                    }
                    catch (Exception ex)
                    {
                        ct.ThrowIfCancellationRequested();
                        r.Notes.Add("Fast scan of " + f + " failed (" + (failed = ex.Message) + "); used a standard scan instead.");
                        r.FastScanFailed = true;
                        rest.Add(f);
                    }
                }
            }
            else if (method == ScanMethod.Mft)
                r.Notes.Add("Fast scan cannot read " + vol.Root + " (" + (CanFastScanIfElevated(vol) ? "it needs administrator rights" : vol.FileSystem + ": not NTFS, exFAT or FAT") + "); used a standard scan.");
            int threads = o.Threads > 0 ? o.Threads : vol.RecommendedThreads;
            foreach (string f in InRequestOrder(rest, p.Live))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    Started(f, enumerating: true);
                    var t = DirectoryScanner.Scan(f, vol, threads, p, ct, o.Metric, o.RecentDays);
                    t.WhyStandard = failed != null ? FailedReason + failed : WhyStandard(f, vol, o.Method, noDisk);
                    Ready(t, t.Root, f);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    ct.ThrowIfCancellationRequested();
                    Failed(f, ex is ScanUnavailableException || !sources[f].Available());
                    r.Notes.Add(f + " could not be scanned: " + ex.Message);
                }
            }
        }

        /// <summary>The method of a scan whose drives were read some by Fast scan, some by a standard scan.</summary>
        public const string MixedMethod = "Standard scan and Fast scan";

        static bool IsFast(string method) => method.StartsWith("NTFS MFT", StringComparison.Ordinal) || method == FatScanner.Method;

        /// <summary>The progress of every drive, added up, for the window.</summary>
        static void AddUp(ScanProgress p, ScanProgress[] parts, string[] names, Task[] jobs, Func<string, string> say, bool silent = false)
        {
            string Say(string english) => say == null ? english : say(english);
            int drives = parts.Length, reading = 0;
            long files = 0, dirs = 0, bytes = 0, read = 0, toRead = 0;
            int errors = 0;
            string current = null, phase = null;
            for (int i = 0; i < drives; i++)
            {
                var x = parts[i];
                files += Interlocked.Read(ref x.Files);
                dirs += Interlocked.Read(ref x.Dirs);
                bytes += Interlocked.Read(ref x.Bytes);
                read += Interlocked.Read(ref x.BytesRead);
                toRead += Interlocked.Read(ref x.BytesToRead);
                errors += Volatile.Read(ref x.Errors);
                string path = x.CurrentPath;
                if (jobs[i].IsCompleted) continue;
                reading++;
                if (current == null && !string.IsNullOrEmpty(path)) current = path;
                phase ??= x.Phase;
            }
            Interlocked.Exchange(ref p.Files, files);
            Interlocked.Exchange(ref p.Dirs, dirs);
            Interlocked.Exchange(ref p.Bytes, bytes);
            Interlocked.Exchange(ref p.BytesRead, read);
            // (not done before the last drive is, also when nobody knows how much is on that one)
            Interlocked.Exchange(ref p.BytesToRead, toRead > 0 && jobs.Any(job => !job.IsCompleted) ? Math.Max(toRead, read + read / 99 + 1) : toRead);
            Interlocked.Exchange(ref p.Errors, errors);
            p.CurrentPath = current ?? "";
            p.Phase = silent ? string.Format(ScanProgress.NoAnswer, string.Join(", ", names.Where((name, i) => !jobs[i].IsCompleted)))
                : reading > 1 ? string.Format(ScanProgress.DrivesAtOnce, reading) : phase ?? "Scanning";
            if (drives == 1) { p.Method = parts[0].Method; return; }

            // the way the drives are read so far: all Fast scan, all standard, or some of each
            var methods = parts.Select(x => x.Method).Where(m => !string.IsNullOrEmpty(m)).Distinct().ToList();
            p.Method = methods.Count == 0 ? ""
                     : methods.All(IsFast) ? (methods.Count == 1 ? methods[0] : "NTFS MFT and FAT direct")
                     : methods.Any(IsFast) ? MixedMethod
                     : methods[0];

            // the drives still being read, each with how far it has got
            var going = new List<string>();
            for (int i = 0; i < drives; i++)
            {
                if (jobs[i].IsCompleted) continue;
                double f = parts[i].Fraction;
                going.Add(names[i] + " " + (f >= 1 ? Say("finishing") : f >= 0 ? Format.Percent((int)(f * 100) / 100.0, 0)
                                          : string.Format(Say("{0} files"), Format.Count(Interlocked.Read(ref parts[i].Files)))));
            }
            int done = drives - going.Count;
            p.Drives = going.Count == 0 ? ""
                     : done > 0 ? string.Format(Say("Still reading {0}, {1} of {2} drives done"), string.Join(", ", going), done, drives)
                     : string.Format(Say("Still reading {0}"), string.Join(", ", going));
        }
    }
}
