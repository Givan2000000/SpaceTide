using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core;
using Spacetide.Core.Copy;

namespace Spacetide.Cli
{
    /// <summary>
    /// --bench-copy: the Copy / Move page's engine timed on files made for the purpose, beside the ways Windows
    /// itself copies - its copy call one file at a time and sixteen at once, Explorer's copy (without its window)
    /// and robocopy.  Before each run ask Windows to drop buffered data. Check disk counters separately
    /// to distinguish a cold source from pages the system retained.
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]
    static class CopyBench
    {
        internal sealed class Options
        {
            public int Files = 20000, Bytes = 50, Folders = 20, LargeMb, LargeCount = 1, Threads, LargeAtOnce = -1, Repeat = 1, DirectFrom;
            public bool Mix, Flat, Keep, Check, Warm, Times, Probe, Flushes, FlushTarget, Reverse, PairedLaunch;
            public string To, Only, Also, Profile;
            public bool PairedMove, InteractiveDesktop;
            public int Settle = 3, Age;
        }

        [DllImport("kernel32.dll")]
        static extern bool FreeConsole();

        public static bool Run(StringBuilder sb, string root, Options o)
        {
            if (o.Profile != null && (o.Flat || o.Mix || (o.Profile != "album" && o.Profile != "office" && o.Profile != "project")))
                throw new ArgumentException("Use --profile album, office or project without --flat or --mix.");
            if (o.PairedMove && (!o.PairedLaunch || o.Keep || Directory.Exists(root) || (o.To != null && Directory.Exists(o.To))))
                throw new ArgumentException("Use --paired-move only with --paired-launch and new test folders, without --keep.");
            if (o.InteractiveDesktop && !o.PairedLaunch)
                throw new ArgumentException("--interactive-desktop requires --paired-launch.");
            if (!o.PairedLaunch) return Measure(sb, root, o);
            if (o.Also == null || !string.Equals(o.Only, "also", StringComparison.OrdinalIgnoreCase) ||
                !o.Check || !o.FlushTarget || o.Probe)
                throw new ArgumentException("Use --paired-launch with --only also, --also, --check and --flush-target.");

            // This driver is a GUI executable. Borrow the launching shell's
            // console once, outside the clocks, just as a console driver would.
            if (!Native.AttachConsole(-1))
                throw new IOException("Start the paired comparison from a console.",
                    new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            try { return Measure(sb, root, o); }
            finally { FreeConsole(); }
        }

        static bool Measure(StringBuilder sb, string root, Options o)
        {
            if (o.Also == null) return Measure(sb, root, o, null);
            // Some transfer programs cannot run on a private desktop. Keep the same
            // launch context for every command and record that choice in the report.
            if (o.InteractiveDesktop) return Measure(sb, root, o, "Default");

            // A minimized GUI can still activate itself. Keep every external command on
            // the same private desktop, created before any timer or test data.
            string name = "SpaceTideCopyBench-" + Guid.NewGuid().ToString("N");
            IntPtr desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (desktop == IntPtr.Zero)
                throw new IOException("Cannot isolate the copy benchmark.",
                    new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            try { return Measure(sb, root, o, name); }
            finally { CloseDesktop(desktop); }
        }

        static bool Measure(StringBuilder sb, string root, Options o, string desktop)
        {
            root = Path.GetFullPath(root);
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new InvalidOperationException("The folder must be empty or not exist: " + root);
            string to = o.To == null ? Path.Combine(root, "to") : Path.GetFullPath(o.To);
            if (o.To != null && Directory.Exists(to) && Directory.EnumerateFileSystemEntries(to).Any())
                throw new InvalidOperationException("The folder must be empty or not exist: " + to);
            string source = Path.Combine(root, "from");
            var watch = Stopwatch.StartNew();
            // Fingerprint the generated data before any copier can touch it. Reading
            // it back here would give the first run a different cache history.
            var originals = o.Check ? new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal) : null;
            long bytes = Make(source, o, originals);
            int checkedCopies = 0;
            var expected = o.Check ? Inventory(source) : null;
            long files = o.Files + (o.LargeMb > 0 ? o.LargeCount : 0);
            var drive = VolumeInfo.ForPath(root);
            var driveTo = VolumeInfo.ForPath(to);
            int folders = o.Flat ? 1 : Math.Max(1, Math.Min(o.Folders, o.Files));
            sb.AppendLine($"Copying {files:N0} files ({Format.Bytes(bytes)}) in {folders:N0} {(folders == 1 ? "folder" : "folders")}, made in {watch.Elapsed.TotalSeconds:N1} s");
            sb.AppendLine($"  from {source}  ({drive.Model}, {drive.BusType}, {drive.FileSystem})");
            sb.AppendLine($"  to   {to}  ({driveTo.Model}, {driveTo.BusType}, {driveTo.FileSystem})");
            sb.AppendLine(o.Warm ? "  the files are read through Windows' cache before each run" : "  the files are opened without buffering before each run");
            if (o.Age > 0) sb.AppendLine($"  {o.Age} MiB of other data is written to the source's drive and removed before each run");
            sb.AppendLine();
            if (o.Probe)
            {
                Probe(sb, source, Path.Combine(to, "probe"), o);
                if (!o.Keep) { Remove(root); if (o.To != null) Remove(to); }
                return true;
            }

            bool prepared = false;
            var ways = new List<(string Key, string Name, Func<string, string> Copy)>
            {
                ("spacetide", "SpaceTide, each copy read back from the drive", target => Ours(source, target, o, verify: true, move: false, cached: false)),
                ("single", "SpaceTide, fixed single reads", target => Ours(source, target, o, false, false, false, depth: 1)),
                ("ring2", "SpaceTide, two ring requests", target => Ours(source, target, o, false, false, false, depth: 2)),
                ("ring4", "SpaceTide, four ring requests", target => Ours(source, target, o, false, false, false, depth: 4)),
                ("adaptive", "SpaceTide, adaptive reads", target => Ours(source, target, o, false, false, false, depth: -1)),
                ("adaptivecheck", "SpaceTide, adaptive verified", target => Ours(source, target, o, true, false, false, depth: -1)),
                // Replay the former cold cached-read experiment without preparing any pages.
                ("coldcached", "SpaceTide, cold cached source", target => Ours(source, target, o, false, false, false, prepared: true)),
                ("prime", "SpaceTide, ordinary after read-ahead", target => Ours(source, target, o, false, false, false, prepared: prepared)),
                ("prefetch", "SpaceTide, verified after read-ahead", target => Ours(source, target, o, verify: true, move: false, cached: false)),
                ("verifyafter", "SpaceTide, verify all files at the end", target => Ours(source, target, o, false, false, false, verifyAfter: true)),
                ("noverify", "SpaceTide, copy only", target => Ours(source, target, o, verify: false, move: false, cached: false)),
                ("buffered", "SpaceTide, allow buffered large copies", target => Ours(source, target, o, verify: false, move: false, cached: false, writeBehind: true)),
                // the default since 1.5: done once Windows holds the data, then each file sent to the drive (WriteCheck)
                ("early", "SpaceTide, finishing early", target => Ours(source, target, o, verify: false, move: false, cached: false, writeBehind: true, finishEarly: true)),
                ("robocopyj1", "robocopy /E /J", target => Robocopy(source, target, "/J")),
                ("robocopyj", "robocopy /E /MT:16 /J", target => Robocopy(source, target, "/MT:16 /J")),
                ("cached", "SpaceTide through Windows' cache, read back", target => Ours(source, target, o, verify: true, move: false, cached: true)),
                ("windows", "Windows' copy call, one file at a time", target => Windows(source, target, 1)),
                ("windows16", "Windows' copy call, 16 files at once", target => Windows(source, target, 16)),
                ("explorer", "Explorer's copy, without its window", target => Explorer(source, target)),
                ("robocopy", "robocopy /E /MT:16", target => Robocopy(source, target, "/MT:16")),
                ("robocopy1", "robocopy /E", target => Robocopy(source, target, "")),
            };
            // Each method uses the same generated source. File managers provide a selection
            // before launching a handler, so create it once, outside all timed runs.
            PairedChild child = null;
            if (o.PairedLaunch)
            {
                sb.AppendLine("  paired launch with parent console, return measured at child exit on " +
                    (o.InteractiveDesktop ? "the interactive desktop" : "a private desktop"));
                sb.AppendLine($"  generated {files} files, {bytes} bytes, {expected.Count - files} directories, " +
                    (o.PairedMove ? "move" : "copy"));
            }
            string selection = null;
            if (o.Also != null)
                foreach (string line in File.ReadAllLines(o.Also))
                {
                    var parts = line.Split('|');
                    if (parts.Length < 3 || line.TrimStart().StartsWith("#")) continue;
                    string program = parts[1].Trim(), arguments = string.Join("|", parts.Skip(2)).Trim();
                    // Legacy method files can have a leading !. It no longer opts out of isolation.
                    string name = parts[0].Trim().TrimStart('!');
                    // Use the same launch, output root, tree count and waiting rules for paired prompt tests.
                    // Change just one variable at a time, keeping the tree, retries and exit check identical.
                    string switches = program switch
                    {
                        "{robocopyj1}" => "/MT:1 /J",
                        "{robocopyj}" => "/MT:16 /J",
                        "{robocopyj32}" => "/MT:32 /J",
                        "{robocopy16}" => "/MT:16",
                        "{robocopy32}" => "/MT:32",
                        _ => null
                    };
                    if (switches != null)
                    {
                        if (arguments != "folder" && arguments != "files")
                            throw new ArgumentException("Choose folder or files for the paired copy.");
                        bool folder = arguments == "folder";
                        if (o.PairedMove) switches += " /MOVE";
                        ways.Add(("also", name, target => Other(Path.Combine(Environment.SystemDirectory, "robocopy.exe"),
                            "\"{from}\" \"{to}" + (folder ? "\\from" : "") + "\" /E " + switches + " /NFL /NDL /NJH /NJS /NP /R:0 /W:0",
                            source, target, files, bytes, desktop, child, systemCopy: true, move: o.PairedMove)));
                        continue;
                    }
                    if (arguments.Contains("{list}"))
                        arguments = arguments.Replace("{list}", selection ??= SelectionList(root, source));
                    ways.Add(("also", name, target => Other(program, arguments, source, target, files, bytes, desktop, child, move: o.PairedMove)));
                }
            if (o.Reverse) ways.Reverse();
            var only = o.Only?.Split(',').Select(k => k.Trim().ToLowerInvariant()).ToList();
            bool ok = true;
            bool countDisk = o.FlushTarget && drive.Kind == DriveKind.Fixed && drive.Letter != '\0';
            bool second = countDisk && driveTo.Kind == DriveKind.Fixed && driveTo.Letter != '\0' &&
                !string.Equals(drive.Root, driveTo.Root, StringComparison.OrdinalIgnoreCase);
            sb.AppendLine("                                                        time     files/s      MB/s");
            foreach (var (key, name, copy) in ways)
            {
                if (only != null ? !only.Contains(key) :
                    key == "single" || key == "ring2" || key == "ring4" || key == "adaptive" || key == "adaptivecheck" ||
                    key == "spacetide" || key == "verifyafter" || key == "coldcached" || key == "prime" || key == "prefetch" || key == "cached" || key == "robocopy1" || key == "robocopyj1" || key == "buffered") continue;
                for (int run = 0; run < Math.Max(1, o.Repeat); run++)
                {
                    string target = Path.Combine(to, key);
                    if (Directory.Exists(target))
                    {
                        if (!o.Keep) throw new IOException("A previous copy is still there: " + target);
                        for (int i = 2; Directory.Exists(target); i++) target = Path.Combine(to, key + "-" + i);
                    }
                    // A move consumes the selection. Recreate it outside the clock and compare
                    // every fingerprint with the first generation before starting another mover.
                    if (o.PairedMove && checkedCopies != 0)
                    {
                        var fresh = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
                        if (Make(source, o, fresh) != bytes || fresh.Count != originals.Count ||
                            fresh.Any(pair => !originals.TryGetValue(pair.Key, out var hash) || !hash.SequenceEqual(pair.Value)))
                            throw new IOException("The regenerated move selection differs from the first.");
                    }
                    // The selection goes to the drive first.  One that a move has just made again is still in
                    // Windows' memory, and would otherwise reach the drive after the other data.
                    if (o.Age > 0) { Chill(source); Age(root, o.Age); }
                    Chill(source);
                    if (o.Warm) Warm(source);
                    string preparation = null;
                    if (key == "prefetch" || key == "prime")
                    {
                        watch.Restart();
                        long requested = CopyReadAhead.Warm(Directory.GetFiles(source), CancellationToken.None);
                        prepared = requested > 0;
                        preparation = $"read-ahead {requested >> 20} MiB in {watch.Elapsed.TotalMilliseconds:F1} ms before clock";
                    }
                    // Opening the disk counters can take much longer than a short copy.
                    // Take the CPU baseline only after the counters are ready.
                    var before = countDisk ? DiskBytes(drive.Letter) : null;
                    var targetBefore = second ? DiskBytes(driveTo.Letter) : null;
                    bool others = o.FlushTarget && OthersBefore();
                    using var sample = child = o.PairedLaunch ? new PairedChild(watch) : null;
                    watch.Restart();
                    string note;
                    try { note = copy(target); }
                    catch (Exception ex) { note = "FAILED: " + ex.Message; ok = false; }
                    double seconds = sample?.Seconds ?? watch.Elapsed.TotalSeconds;
                    if (sample != null && !sample.Seconds.HasValue) ok = false;
                    if (note != null && note.StartsWith("FAILED:", StringComparison.Ordinal)) ok = false;
                    if (!ok)
                    {
                        sb.AppendLine($"  {name}: {note ?? "No child exit time."}");
                        sb.AppendLine("Stopped without flushing or removing the test files in " + source + " and " + target);
                        return false;
                    }
                    if (preparation != null) note += "; " + preparation;
                    if (o.FlushTarget && Directory.Exists(target))
                    {
                        double flushStart = sample == null ? 0 : watch.Elapsed.TotalSeconds;
                        // Report both clocks. Send the generated files to the drive before any independent
                        // read-back or removal, even when a program leaves them in the write cache.
                        Settle(target);
                        var elapsed = watch.Elapsed;
                        string meanwhile = others ? OthersSince() : null;
                        var after = before.HasValue ? DiskBytes(drive.Letter) : null;
                        var targetAfter = targetBefore.HasValue ? DiskBytes(driveTo.Letter) : null;
                        note = $"{seconds * 1000:F1} ms to return, {elapsed.TotalMilliseconds:F1} ms including flush" +
                            (note == null ? "" : "; " + note);
                        if (before.HasValue && after.HasValue && before.Value.Disk == after.Value.Disk)
                        {
                            long read = after.Value.Read - before.Value.Read, wrote = after.Value.Wrote - before.Value.Wrote;
                            if (read >= 0 && wrote >= 0)
                                note += $"; whole disk {read / 1048576.0:N1} MiB read, {wrote / 1048576.0:N1} MiB written";
                        }
                        if (targetBefore.HasValue && targetAfter.HasValue && targetBefore.Value.Disk == targetAfter.Value.Disk &&
                            targetAfter.Value.Disk != before?.Disk)
                        {
                            long read = targetAfter.Value.Read - targetBefore.Value.Read;
                            long wrote = targetAfter.Value.Wrote - targetBefore.Value.Wrote;
                            if (read >= 0 && wrote >= 0)
                                note += $"; destination disk {read / 1048576.0:N1} MiB read, {wrote / 1048576.0:N1} MiB written";
                        }
                        note += meanwhile;
                        if (sample != null)
                            note += FormattableString.Invariant($"; setup {sample.Launch * 1000:F3} ms, launch to exit {(seconds - sample.Launch) * 1000:F3} ms, after exit {(flushStart - seconds) * 1000:F3} ms, flush pass {(elapsed.TotalSeconds - flushStart) * 1000:F3} ms");
                    }
                    if (sample != null && sample.Handle != IntPtr.Zero)
                    {
                        sb.AppendLine("  launched image " + sample.Image);
                        var peaks = UI.Controls.MemoryReadout.Peaks(sample.Handle);
                        if (peaks.Resident > 0 && peaks.Commit > 0)
                            note += $"; peak resident {peaks.Resident} bytes, peak commit {peaks.Commit} bytes";
                    }
                    var (count, size) = Count(target);
                    bool whole = count == files && size == bytes;
                    if (whole && o.Check)
                    {
                        if (SameTree(source, target, o, expected, originals, out string problem)) checkedCopies++;
                        else
                        {
                            whole = false;
                            note = "THE COPY DIFFERS. " + problem + " " + note;
                        }
                    }
                    ok &= whole;
                    sb.AppendLine($"  {name,-48} {seconds,8:N2} s {files / seconds,10:N0} {bytes / 1048576.0 / seconds,9:N1}" +
                                  (whole ? "" : $"   NOT WHOLE: {count:N0} files, {Format.Bytes(size)}") + (note != null ? "   " + note : ""));
                    if (!ok)
                    {
                        sb.AppendLine("Copy failed. Kept the generated files for inspection in " + source + " and " + target);
                        return false;
                    }
                    if (!o.Keep) Remove(target);
                    // what Windows still holds of the run before is written out before the next one is timed
                    Thread.Sleep(o.Settle * 1000);
                }
            }

            // moving: within the drive nothing is copied; to another drive it is a copy that is read back
            if (only == null || only.Contains("move"))
            {
                sb.AppendLine();
                string again = Path.Combine(root, "again");
                watch.Restart();
                string note = Ours(source, again, o, verify: true, move: true, cached: false);
                double seconds = watch.Elapsed.TotalSeconds;
                var (count, size) = Count(Path.Combine(again, "from"));
                bool whole = count == files && size == bytes && !Directory.Exists(source);
                ok &= whole;
                sb.AppendLine($"  {"SpaceTide, moved within the drive",-48} {seconds,8:N2} s" + (whole ? "" : "   NOT WHOLE") + "   " + note);
                if (!string.Equals(VolumeInfo.GetVolumeRoot(root), VolumeInfo.GetVolumeRoot(to), StringComparison.OrdinalIgnoreCase))
                {
                    string moved = Path.Combine(to, "moved");
                    Chill(Path.Combine(again, "from"));
                    watch.Restart();
                    note = Ours(Path.Combine(again, "from"), moved, o, verify: true, move: true, cached: false);
                    seconds = watch.Elapsed.TotalSeconds;
                    (count, size) = Count(Path.Combine(moved, "from"));
                    whole = count == files && size == bytes && !Directory.Exists(Path.Combine(again, "from"));
                    ok &= whole;
                    sb.AppendLine($"  {"SpaceTide, moved to the other drive",-48} {seconds,8:N2} s {files / seconds,10:N0} {bytes / 1048576.0 / seconds,9:N1}" +
                                  (whole ? "" : "   NOT WHOLE") + "   " + note);
                    if (!o.Keep) Remove(moved);
                }
            }
            if (!o.Keep)
            {
                Remove(root);
                if (o.To != null) Remove(to);
            }
            sb.AppendLine();
            if (o.PairedMove) sb.AppendLine($"Moves checked against generated bytes and source removal: {checkedCopies}.");
            else if (checkedCopies > 0) sb.AppendLine($"Copies checked against the originals and generated bytes: {checkedCopies}.");
            sb.AppendLine(ok ? "Every copy holds every file." : "A COPY IS NOT WHOLE.");
            return ok;
        }

        // ------------------------------------------------------------------ the files

        const int LargeBlock = 4 << 20;
        const ulong LargeSeed = 0x2545F4914F6CDD1DUL;

        static long Make(string source, Options o, ConcurrentDictionary<string, byte[]> originals)
        {
            Directory.CreateDirectory(source);
            // A selection of loose files must not give a recursive copier an extra empty subfolder.
            int folders = o.Files == 0 ? 0 : o.Flat ? 1 : Math.Max(1, Math.Min(o.Folders, o.Files));
            long total = 0;
            Parallel.For(0, folders, new ParallelOptions { MaxDegreeOfParallelism = 16 }, f =>
            {
                string parent = o.Profile == null ? source : Path.Combine(source, "group " + (f / 5).ToString("D3"));
                string dir = o.Flat ? source : Path.Combine(parent, "folder " + f.ToString("D4"));
                Directory.CreateDirectory(dir);
                using var hash = originals == null ? null : IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var data = new byte[o.Mix || o.Profile != null ? 8 << 20 : Math.Max(o.Bytes, 1)];
                ulong x = 0x9E3779B97F4A7C15UL * (ulong)(f + 1);
                long sum = 0;
                for (int i = f; i < o.Files; i += folders)
                {
                    int size = o.Mix || o.Profile != null ? MixSize(ref x, o.Profile) : o.Bytes;
                    for (int k = 0; k < size; k += 8)
                    {
                        x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                        for (int b = 0; b < 8 && k + b < size; b++) data[k + b] = (byte)(x >> (b * 8));
                    }
                    string path = Path.Combine(dir, "file " + i.ToString("D7") + ".dat");
                    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
                        file.Write(data, 0, size);
                    if (hash != null)
                    {
                        hash.AppendData(data, 0, size);
                        originals[path.Substring(source.Length)] = hash.GetHashAndReset();
                    }
                    sum += size;
                }
                Interlocked.Add(ref total, sum);
            });
            if (o.LargeMb > 0)
            {
                var data = new byte[LargeBlock];
                ulong x = LargeSeed;
                using var hash = originals == null ? null : IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                for (int n = 0; n < o.LargeCount; n++)
                {
                    string path = Path.Combine(source, "large " + n + ".bin");
                    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                        for (int mb = 0; mb < o.LargeMb; mb += 4)
                        {
                            for (int k = 0; k < data.Length; k += 8)
                            {
                                x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                                for (int b = 0; b < 8; b++) data[k + b] = (byte)(x >> (b * 8));
                            }
                            int take = (int)Math.Min(data.Length, (long)(o.LargeMb - mb) << 20);
                            file.Write(data, 0, take);
                            hash?.AppendData(data, 0, take);
                            total += take;
                        }
                    if (hash != null) originals[path.Substring(source.Length)] = hash.GetHashAndReset();
                }
            }
            return total;
        }

        /// <summary>Sizes as a folder of documents, pictures and a few videos has them: half under 4 KB, most of the
        /// rest under 1 MB, one in twenty up to 8 MB.</summary>
        static int MixSize(ref ulong x, string profile)
        {
            x ^= x << 13; x ^= x >> 7; x ^= x << 17;
            uint pick = (uint)(x >> 32) % 100, r = (uint)x;
            // Synthetic sizes, not user content or compressed samples. Keep the same
            // data generator and folder seed for every method and repetition.
            if (profile == "album") return (3 << 20) + (int)(r % (512 << 10));
            if (profile == "project")
                return pick < 80 ? (int)(r % 16384) : pick < 98 ? 16384 + (int)(r % (112 << 10)) :
                    (128 << 10) + (int)(r % (896 << 10));
            if (profile == "office")
                return pick < 60 ? 8192 + (int)(r % (120 << 10)) : pick < 90 ? (128 << 10) + (int)(r % (896 << 10)) :
                    (1 << 20) + (int)(r % (2 << 20));
            if (pick < 50) return (int)(r % 4096);
            if (pick < 80) return 4096 + (int)(r % (60 * 1024));
            if (pick < 95) return 65536 + (int)(r % (960 * 1024));
            return (1 << 20) + (int)(r % (7 << 20));
        }

        static (long Files, long Bytes) Count(string folder)
        {
            if (!Directory.Exists(folder)) return (0, 0);
            long files = 0, bytes = 0;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                files++;
                bytes += file.Length;
            }
            return (files, bytes);
        }

        // Only the top-level entries are selected. Listing descendants as well
        // would transfer them twice. Keep this file outside the generated tree.
        internal static string SelectionList(string root, string source)
        {
            string path = Path.Combine(root, "selection.txt");
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var lines = new StreamWriter(file, new UTF8Encoding(true, true));
            foreach (string item in Directory.EnumerateFileSystemEntries(source)) lines.WriteLine(item);
            return path;
        }

        // Preserve the original layout before running any copier. A missing source cannot shrink
        // the expected set, and a same-size file at another path cannot substitute for the original.
        internal static Dictionary<string, long> Inventory(string root)
        {
            var entries = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var item in new DirectoryInfo(root).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                entries.Add(item.FullName.Substring(root.Length), item is FileInfo f ? f.Length : -1);
            return entries;
        }

        internal static bool SameTree(string a, string b, Options options, Dictionary<string, long> expected,
            IReadOnlyDictionary<string, byte[]> originals, out string problem)
        {
            bool Intact(string root, out string issue)
            {
                if (!Directory.Exists(root)) { issue = "Missing folder " + root; return false; }
                var current = Inventory(root);
                foreach (var item in expected)
                    if (!current.TryGetValue(item.Key, out long size) || size != item.Value)
                    { issue = "Missing or changed entry " + root + item.Key; return false; }
                issue = current.Count == expected.Count ? null : "Unexpected items under " + root;
                return issue == null;
            }

            // A folder paste includes the top folder. A file selection puts its contents directly
            // under the destination. Accept exactly one consistent layout for the whole operation.
            string nested = Path.Combine(b, Path.GetFileName(a));
            if (Directory.Exists(nested))
            {
                if (Directory.EnumerateFileSystemEntries(b).Skip(1).Any())
                { problem = "Unexpected items alongside " + nested; return false; }
                b = nested;
            }
            if ((!options.PairedMove && !Intact(a, out problem)) || !Intact(b, out problem)) return false;
            // Some movers remove the source root, others leave the empty container.
            // Enumerate its parent so an inaccessible source cannot look like a successful move.
            if (options.PairedMove && Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(a), Path.GetFileName(a)).Any() &&
                Directory.EnumerateFileSystemEntries(a).Any())
            { problem = "Items remain at the source after moving."; return false; }
            string failure = null;
            if (originals.Count != expected.Count(item => item.Value >= 0))
            { problem = "The original file count has changed."; return false; }
            Parallel.ForEach(originals, new ParallelOptions { MaxDegreeOfParallelism = 8 },
                () => new Comparison(), (item, state, buffers) =>
            {
                string file = a + item.Key, other = b + item.Key;
                try
                {
                    string issue = null;
                    if (!File.Exists(other)) issue = "Missing or inaccessible " + other;
                    else if (options.PairedMove)
                    {
                        using var stream = File.OpenRead(other);
                        using var sha = SHA256.Create();
                        if (!sha.ComputeHash(stream).SequenceEqual(item.Value)) issue = "Moved bytes differ for " + other;
                    }
                    else
                    {
                        issue = Difference(file, other, options, buffers, item.Value);
                        if (issue == null && !Core.Organize.OrganizeRun.SameContents(file, other, CancellationToken.None, streamsOnly: true))
                            issue = "Named streams differ for " + other;
                    }
                    if (issue != null) Interlocked.CompareExchange(ref failure, issue, null);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)
                {
                    Interlocked.CompareExchange(ref failure, $"Check failed for {other} ({ex.HResult:X8}) {ex.Message}", null);
                }
                return buffers;
            }, buffers => buffers.Dispose());
            problem = failure;
            return failure == null;
        }

        // Retain one pair per checking worker, including when a selection has
        // hundreds of thousands of small files. Only compare the bytes read.
        sealed class Comparison : IDisposable
        {
            internal readonly IncrementalHash Hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            internal byte[] Left, Right;

            internal void Ensure(long size)
            {
                int need = (int)Math.Min(1 << 20, size);
                if (Left != null && Left.Length >= need) return;
                int capacity = 4096;
                while (capacity < need) capacity *= 2;
                Left = new byte[capacity];
                Right = new byte[capacity];
            }

            public void Dispose() => Hash.Dispose();
        }

        // Report what was actually in the two buffers on the first failed comparison.
        // A subsequent read can explain a transient difference but cannot turn it into a pass.
        static unsafe string Difference(string source, string copy, Options options, Comparison buffers, byte[] original)
        {
            using var a = new FileStream(Core.Organize.Organizer.Long(source), FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
            using var b = new FileStream(Core.Organize.Organizer.Long(copy), FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
            if (a.Length != b.Length) return $"{copy} has {b.Length} bytes, expected {a.Length}.";
            buffers.Ensure(a.Length);
            byte[] left = buffers.Left, right = buffers.Right;
            var hash = buffers.Hash;
            for (long at = 0; ; )
            {
                int n = ReadBlock(a, left), m = ReadBlock(b, right);
                if (n != m) return $"{copy} read lengths differ at {at}, expected {n}, got {m}.";
                if (n == 0)
                {
                    if (at != a.Length) return $"{copy} unexpected end at byte {at}.";
                    return hash.GetHashAndReset().SequenceEqual(original) ? null :
                        $"{source} and its copy agree but differ from the generated bytes.";
                }
                hash.AppendData(left, 0, n);
                fixed (byte* x = left, y = right)
                    if (CopyNative.Same(x, y, n)) { at += n; continue; }
                int j = 0;
                while (j < n && left[j] == right[j]) j++;
                if (j == n) return $"{copy} comparison failed at block {at}, buffers now match.";
                long offset = at + j;
                string first = $"{copy} at byte {offset}, source {left[j]:X2}, destination {right[j]:X2}." +
                    GeneratedByte(source, offset, options);
                try
                {
                    a.Position = b.Position = offset;
                    return first + $" Re-read {a.ReadByte():X2} and {b.ReadByte():X2}.";
                }
                catch (IOException ex) { return first + " Re-read failed. " + ex.Message; }
            }
        }

        static int ReadBlock(FileStream file, byte[] block)
        {
            int n = 0;
            while (n < block.Length)
            {
                int read = file.Read(block, n, block.Length - n);
                if (read == 0) break;
                n += read;
            }
            return n;
        }

        // Reconstruct the expected byte independently of both files, only on a failed large-file check.
        static string GeneratedByte(string path, long offset, Options options)
        {
            for (int i = 0; i < options.LargeCount; i++)
            {
                if (Path.GetFileName(path) != "large " + i + ".bin") continue;
                long word = (long)i * ((options.LargeMb + 3L) / 4) * (LargeBlock / 8) + offset / 8;
                ulong x = LargeSeed;
                for (long k = 0; k <= word; k++) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; }
                return $" Generator {(byte)(x >> (int)(offset % 8 * 8)):X2}, chunk {offset / LargeBlock}.";
            }
            return "";
        }

        static void Remove(string folder)
        {
            if (!Directory.Exists(folder)) return;
            try
            {
                Parallel.ForEach(Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length),
                    new ParallelOptions { MaxDegreeOfParallelism = 16 }, dir =>
                    {
                        foreach (string file in Directory.GetFiles(dir)) { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); }
                    });
                Directory.Delete(folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        // What every other program used of the processors while a copy was timed, so that a timing another program
        // ran into can be told from one it did not.  Windows' list of processes is read before the clock starts and
        // after it has stopped, never while it runs.  The program that was timed has ended by then and is not in the
        // second list, and this process is left out; one that started and ended in between is missed.
        [DllImport("ntdll.dll")]
        static extern unsafe int NtQuerySystemInformation(int kind, byte* buffer, int size, out int needed);

        static byte[] _processList = new byte[4 << 20];
        static readonly Dictionary<long, long> _cyclesBefore = new(1024);
        static double _cyclesPerMs;

        /// <summary>Calls <paramref name="each"/> with the id, the processor cycles used so far and the name of every
        /// process (SYSTEM_PROCESS_INFORMATION on x64: CycleTime at 0x18, ImageName at 0x38, UniqueProcessId at 0x50).</summary>
        static unsafe bool Processes(Action<long, long, string> each, bool names)
        {
            const int SystemProcessInformation = 5, LengthMismatch = unchecked((int)0xC0000004);
            for (int tries = 0; tries < 3; tries++)
                fixed (byte* list = _processList)
                {
                    int status = NtQuerySystemInformation(SystemProcessInformation, list, _processList.Length, out int needed);
                    if (status == LengthMismatch) { _processList = new byte[needed + (1 << 20)]; continue; }
                    if (status != 0) return false;
                    for (byte* p = list; ; p += *(uint*)p)
                    {
                        long id = *(long*)(p + 0x50);
                        int length = *(ushort*)(p + 0x38) / 2;
                        string name = names && length > 0 ? new string(*(char**)(p + 0x40), 0, length) : null;
                        each(id, *(long*)(p + 0x18), name);
                        if (*(uint*)p == 0) return true;
                    }
                }
            return false;
        }

        static bool OthersBefore()
        {
            if (IntPtr.Size != 8) return false;
            if (_cyclesPerMs == 0)
            {
                // the time-stamp counter runs at the processor's nominal speed, which is what the cycles are counted in
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                _cyclesPerMs = key?.GetValue("~MHz") is int mhz && mhz > 0 ? mhz * 1000.0 : -1;
            }
            if (_cyclesPerMs < 0) return false;
            _cyclesBefore.Clear();
            return Processes((id, cycles, _) => _cyclesBefore[id] = cycles, names: false);
        }

        static string OthersSince()
        {
            long own = Process.GetCurrentProcess().Id, sum = 0, most = 0;
            string mostName = null;
            if (!Processes((id, cycles, name) =>
                {
                    if (id == 0 || id == own) return;
                    long used = _cyclesBefore.TryGetValue(id, out long before) && cycles >= before ? cycles - before : cycles;
                    sum += used;
                    if (used > most) { most = used; mostName = name; }
                }, names: true)) return null;
            return FormattableString.Invariant($"; other programs {sum / _cyclesPerMs:F1} ms of processor time, most {(mostName ?? "-").Replace(' ', '_')} {most / _cyclesPerMs:F1}");
        }

        // Sample outside the clock, after any cache preparation and before SameTree. This includes
        // unrelated I/O on the device. Missing counters must not invalidate the file comparison.
        static (string Disk, long Read, long Wrote)? DiskBytes(char letter)
        {
            try
            {
                var counters = new PerformanceCounterCategory("PhysicalDisk").ReadCategory();
                var reads = counters["Disk Read Bytes/sec"];
                var writes = counters["Disk Write Bytes/sec"];
                if (reads != null && writes != null)
                    foreach (string disk in reads.Keys)
                        if (disk.Split(' ').Contains(letter + ":", StringComparer.OrdinalIgnoreCase) && writes.Contains(disk))
                            return (disk, reads[disk].RawValue, writes[disk].RawValue);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception ||
                                       ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }
            return null;
        }

        /// <summary>
        /// Writes other data to the source's drive, as the source was written, sends it to the drive and removes it.
        /// A hard drive keeps what it wrote last in its own memory and hands a source made a moment ago back from
        /// there, several times as fast as from its disks - which is not how files that have been on a drive for a
        /// while are read.  After this the source is no longer what the drive wrote last.
        /// </summary>
        static void Age(string root, int megabytes)
        {
            string folder = Path.Combine(root, "other data");
            Directory.CreateDirectory(folder);
            const int each = 8 << 20;
            int files = Math.Max(1, (int)(((long)megabytes << 20) / each));
            Parallel.For(0, files, new ParallelOptions { MaxDegreeOfParallelism = 16 }, f =>
            {
                var data = new byte[each];
                ulong x = 0xD1B54A32D192ED03UL * (ulong)(f + 1);
                for (int k = 0; k < each; k += 8)
                {
                    x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                    for (int b = 0; b < 8; b++) data[k + b] = (byte)(x >> (b * 8));
                }
                using var file = new FileStream(Path.Combine(folder, "other " + f.ToString("D4") + ".dat"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
                file.Write(data, 0, each);
                file.Flush(true);
            });
            Remove(folder);
            if (Directory.Exists(folder)) throw new IOException("The other data could not be removed: " + folder);
            // (the drive finishes with it before the source is read)
            Thread.Sleep(2000);
        }

        /// <summary>
        /// Sends everything under the folder to the drive, at the cost of the writes a program left behind and
        /// not of a wait per file: each file's data and records are written out without waiting for the drive's
        /// own cache, sixteen files at a time, and the drive is then asked once to confirm all of it.
        /// </summary>
        static unsafe void Settle(string folder)
        {
            string last = null;
            Parallel.ForEach(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories), new ParallelOptions { MaxDegreeOfParallelism = 16 }, path =>
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                // (a file system that does not know the request gets the full flush)
                if (CopyRun.NtFlushBuffersFileEx(file.SafeFileHandle.DangerousGetHandle(), 2 /* FLUSH_FLAGS_NO_SYNC */, null, 0, out _) != 0)
                    file.Flush(true);
                Volatile.Write(ref last, path);
            });
            if (last == null) return;
            using var confirmed = new FileStream(last, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            confirmed.Flush(true);
        }

        /// <summary>Open each file without buffering to ask Windows to drop its cached data.</summary>
        static void Chill(string folder)
        {
            const uint GenericRead = 0x80000000, OpenExisting = 3, NoBuffering = 0x20000000;
            Parallel.ForEach(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories), new ParallelOptions { MaxDegreeOfParallelism = 16 }, file =>
            {
                using var h = CreateFileW(Core.Organize.Organizer.Long(file), GenericRead, 7, IntPtr.Zero, OpenExisting, NoBuffering, IntPtr.Zero);
                if (h.IsInvalid)
                    throw new IOException("Could not prepare the source without buffering: " + file,
                        new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            });
        }

        // Repeat runs and direct reads can evict pages. Give each warm run the same
        // starting point outside the clock, including after a previous direct copy.
        static void Warm(string folder)
        {
            var buffer = new byte[1 << 20];
            foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                using var file = File.OpenRead(path);
                while (file.Read(buffer, 0, buffer.Length) > 0) { }
            }
        }

        // ------------------------------------------------------------------ what a file costs

        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern unsafe int memcmp(byte* a, byte* b, UIntPtr count);

        /// <summary>The steps a copy of a small file is made of, each timed alone on every file: what Windows, the
        /// drive's file system and whatever watches files on this PC (an antivirus) charge for each.</summary>
        static unsafe void Probe(StringBuilder sb, string source, string target, Options o)
        {
            int threads = o.Threads > 0 ? o.Threads : 16;
            string[] folders = Directory.GetDirectories(source);
            var names = folders.Select(f => Directory.GetFiles(f).Select(Path.GetFileName).ToArray()).ToArray();
            long files = names.Sum(n => (long)n.Length);
            sb.AppendLine($"What each step costs, {threads} folders at once:                 time     files/s   microseconds a file on its thread");
            const uint read = CopyNative.FILE_READ_DATA | CopyNative.FILE_READ_ATTRIBUTES | CopyNative.SYNCHRONIZE;
            const uint write = CopyNative.FILE_WRITE_DATA | CopyNative.FILE_READ_DATA | CopyNative.FILE_WRITE_ATTRIBUTES | CopyNative.FILE_READ_ATTRIBUTES | CopyNative.DELETE | CopyNative.SYNCHRONIZE;
            const uint plain = CopyNative.FILE_SYNCHRONOUS_IO_NONALERT | CopyNative.FILE_NON_DIRECTORY_FILE;

            void Step(string what, bool toTarget, string sub, Action<IntPtr, string, IntPtr> each)
            {
                long ticks = 0;
                var watch = Stopwatch.StartNew();
                Parallel.For(0, folders.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, f =>
                {
                    string there = Path.Combine(target, sub ?? "x", Path.GetFileName(folders[f]));
                    if (toTarget) Directory.CreateDirectory(there);
                    if (CopyNative.OpenFolder(toTarget ? there : folders[f], out IntPtr folder) != 0) return;
                    IntPtr buffer = Marshal.AllocHGlobal(8192 + 4096);
                    IntPtr aligned = (IntPtr)(((long)buffer + 4095) & ~4095L);
                    long start = Stopwatch.GetTimestamp();
                    foreach (string name in names[f]) each(folder, name, aligned);
                    Interlocked.Add(ref ticks, Stopwatch.GetTimestamp() - start);
                    Marshal.FreeHGlobal(buffer);
                    Core.Native.NtClose(folder);
                });
                double seconds = watch.Elapsed.TotalSeconds;
                sb.AppendLine($"  {what,-58} {seconds,6:N2} s {files / seconds,10:N0} {ticks * 1e6 / Stopwatch.Frequency / files,8:N0}");
            }

            void OpenClose(IntPtr folder, string name, IntPtr buffer)
            {
                if (CopyNative.Create(folder, name, read, 1, CopyNative.FILE_OPEN, plain, 0, 0, out IntPtr h) == 0) Core.Native.NtClose(h);
            }
            void OpenReadClose(IntPtr folder, string name, IntPtr buffer)
            {
                if (CopyNative.Create(folder, name, read, 1, CopyNative.FILE_OPEN, plain, 0, 0, out IntPtr h) != 0) return;
                long at = 0;
                CopyNative.NtReadFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, (byte*)buffer, 8192, &at, IntPtr.Zero);
                Core.Native.NtClose(h);
            }
            int firstAnswer = 1;
            Action<IntPtr, string, IntPtr> Make(int bytes, bool direct, bool dates, bool readBack, int flush) => (folder, name, buffer) =>
            {
                if (CopyNative.Create(folder, name, write, 1, CopyNative.FILE_CREATE, plain | (direct ? CopyNative.FILE_NO_INTERMEDIATE_BUFFERING : 0),
                        0x20, direct ? bytes : 0, out IntPtr h) != 0) return;
                long at = 0;
                if (bytes > 0) CopyNative.NtWriteFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, (byte*)buffer, (uint)bytes, &at, IntPtr.Zero);
                at = 0;
                if (readBack) CopyNative.NtReadFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, (byte*)buffer + 4096, (uint)bytes, &at, IntPtr.Zero);
                if (flush >= 0)
                {
                    int answer = flush == 0 ? CopyNative.NtFlushBuffersFile(h, out _) : CopyRun.NtFlushBuffersFileEx(h, (uint)flush, null, 0, out _);
                    if (answer != 0) Interlocked.CompareExchange(ref firstAnswer, answer, 1);
                }
                if (dates) CopyNative.SetBasic(h, 131000000000000000, 131000000000000000, 0);
                Core.Native.NtClose(h);
            };
            void Delete(IntPtr folder, string name, IntPtr buffer)
            {
                if (CopyNative.Create(folder, name, CopyNative.DELETE | CopyNative.SYNCHRONIZE, 7, CopyNative.FILE_OPEN, plain, 0, 0, out IntPtr h) != 0) return;
                CopyNative.Unlink(h, 0);
                Core.Native.NtClose(h);
            }

            // what checking costs the processor: one thread, pieces of 4 MB as a large file is copied in
            {
                const int piece = 4 << 20, rounds = 256;
                byte* a = (byte*)Core.Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)piece, 0x3000, 4), b = (byte*)Core.Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)piece, 0x3000, 4);
                for (int k = 0; k < piece; k++) a[k] = b[k] = (byte)(k * 31 + (k >> 8));
                double gb = (double)piece * rounds / (1 << 30);
                var watch = Stopwatch.StartNew();
                ulong sum = 0;
                for (int r = 0; r < rounds; r++) sum ^= Core.Duplicates.ContentHash.Hash(a, piece, Core.Duplicates.ContentHash.Preference);
                double hash = watch.Elapsed.TotalSeconds;
                watch.Restart();
                bool same = true;
                for (int r = 0; r < rounds; r++) same &= CopyNative.Same(a, b, piece);
                double compare = watch.Elapsed.TotalSeconds;
                watch.Restart();
                for (int r = 0; r < rounds; r++) same &= memcmp(a, b, (UIntPtr)piece) == 0;
                double c = watch.Elapsed.TotalSeconds;
                watch.Restart();
                for (int r = 0; r < rounds; r++) Buffer.MemoryCopy(a, b, piece, piece);
                double copy = watch.Elapsed.TotalSeconds;
                sb.AppendLine($"One thread, pieces of 4 MiB: checksum {gb / hash:N1} GiB/s, compare (SpaceTide) {gb / compare:N1} GiB/s, compare (C runtime) {gb / c:N1} GiB/s, copy in memory {gb / copy:N1} GiB/s  ({same}, {sum & 0xFF})");
                Core.Native.VirtualFree((IntPtr)a, UIntPtr.Zero, 0x8000);
                Core.Native.VirtualFree((IntPtr)b, UIntPtr.Zero, 0x8000);
                sb.AppendLine();
            }
            Chill(source);
            Step("open a file and close it (not in Windows' memory)", false, null, OpenClose);
            Step("open a file and close it (again)", false, null, OpenClose);
            Chill(source);
            Step("open, read, close (not in Windows' memory)", false, null, OpenReadClose);
            Step("open, read, close (again)", false, null, OpenReadClose);
            Step("make an empty file and close it", true, "a", Make(0, false, false, false, -1));
            Step("make, write 50 bytes through the cache, close", true, "b", Make(50, false, false, false, -1));
            Step("make, write 50 bytes, set its dates, close", true, "c", Make(50, false, true, false, -1));
            Step("make, write 4 KB through the cache, close", true, "d", Make(4096, false, false, false, -1));
            Step("make, write 4 KB past the cache, close", true, "e", Make(4096, true, false, false, -1));
            Step("make, write 4 KB past the cache, read it back, close", true, "f", Make(4096, true, false, true, -1));
            if (o.Flushes)
            {
                Step("make, write 50 bytes, flush (data only), close", true, "g", Make(50, false, false, false, 1));
                sb.AppendLine("      answered 0x" + firstAnswer.ToString("X8")); firstAnswer = 1;
                Step("make, write 50 bytes, flush (no wait for the drive), close", true, "h", Make(50, false, false, false, 2));
                sb.AppendLine("      answered 0x" + firstAnswer.ToString("X8")); firstAnswer = 1;
                Step("make, write 50 bytes, flush, close", true, "i", Make(50, false, false, false, 0));
                sb.AppendLine("      answered 0x" + firstAnswer.ToString("X8")); firstAnswer = 1;
                Step("make, write 4 KB through the cache, flush (data only), close", true, "j", Make(4096, false, false, false, 1));
                sb.AppendLine("      answered 0x" + firstAnswer.ToString("X8")); firstAnswer = 1;
            }
            Step("remove a file", true, "a", Delete);
            sb.AppendLine();
        }

        // ------------------------------------------------------------------ the ways to copy

        static string Ours(string source, string target, Options o, bool verify, bool move, bool cached, bool writeBehind = false, int depth = 0, bool prepared = false, bool verifyAfter = false,
            bool finishEarly = false)
        {
            var watch = Stopwatch.StartNew();
            var plan = CopyPlan.Make(new[] { source }, target, CopyClash.Skip, Math.Min(Environment.ProcessorCount, 16), CancellationToken.None, null, move);
            double listed = watch.Elapsed.TotalSeconds;
            var progress = verifyAfter ? new CopyProgress() : null;
            progress?.SetVerifyAfter(true);
            var result = CopyRun.Run(plan, new CopyOptions { Verify = verify, Move = move, ReadDepth = depth, SourcePrepared = prepared, Threads = o.Threads, LargeAtOnce = o.LargeAtOnce, Cached = cached, DirectFrom = o.DirectFrom, AllowWriteBehind = writeBehind, NameAtOnce = finishEarly, TimeSteps = o.Times }, CancellationToken.None, progress);
            if (verifyAfter && (!result.Verified || progress.FilesChecked() != result.Files || result.Checked != result.Bytes))
                throw new IOException("The final verification did not cover every copy.");
            string note = $"listed in {listed:N2} s, copied in {result.Copying.TotalSeconds:N2} s, finished in {result.Finishing.TotalSeconds:N2} s; " +
                          (result.Workers == 0 ? $"{result.LargeAtOnce} large at once" :
                              $"{result.Workers} at once" + (result.LargeAtOnce > 0 ? $" and {result.LargeAtOnce} large" : "")) + $"; {result.How}";
            if (depth != 0 || result.RingBytes > 0) note += $"; ring {result.RingBytes >> 20} MiB, {result.DepthChanges} depth changes";
            if (writeBehind) note += result.Buffered ? "; large copies buffered" : "; no eligible large copies";
            // (what the copy leaves in Windows' memory is timed by --flush-target, as WriteCheck's work would be)
            if (finishEarly) note += $"; {result.Unconfirmed?.Count ?? 0} files left for the write check";
            if (result.Verified) note += $"; {Format.Bytes(result.Checked)} read back";
            if (o.Times && result.TransferBufferBytes != 0) note += $"; large-file buffers {Format.Bytes(result.TransferBufferBytes)}";
            if (o.Times && result.Spent != null) note += "; " + result.Spent;
            if (move) note += $"; {result.FoldersMoved:N0} folders and {result.Moved:N0} files moved in place, {result.Removed:N0} originals removed";
            if (result.Failed > 0 || result.ErrorCount > 0)
                throw new IOException($"{result.Failed:N0} failed: " + string.Join(" | ", result.Errors.Take(3)).Replace("\n", ": "));
            return note;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CopyFileExW(string existing, string newName, IntPtr progress, IntPtr data, IntPtr cancel, uint flags);

        static string Windows(string source, string target, int atOnce)
        {
            foreach (string dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(target + dir.Substring(source.Length));
            Directory.CreateDirectory(target);
            int failed = 0;
            Parallel.ForEach(Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories), new ParallelOptions { MaxDegreeOfParallelism = atOnce }, file =>
            {
                if (!CopyFileExW(Core.Organize.Organizer.Long(file), Core.Organize.Organizer.Long(target + file.Substring(source.Length)), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1))
                    Interlocked.Increment(ref failed);
            });
            if (failed > 0) throw new IOException(failed.ToString("N0") + " failed");
            return null;
        }

        static string Robocopy(string source, string target, string more)
        {
            Directory.CreateDirectory(target);
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), $"\"{source}\" \"{target}\" /E {more} /NFL /NDL /NJH /NJS /NP /R:0 /W:0")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            };
            using var process = Process.Start(start);
            var output = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            WaitForCopy(process.Handle, source, target);
            output.GetAwaiter().GetResult();
            if (process.ExitCode >= 8) throw new IOException("Robocopy exit code " + process.ExitCode);
            return null;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct STARTUPINFO
        {
            public int Size;
            public string Reserved, Desktop, Title;
            public int X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
            public short Show, Reserved2;
            public IntPtr Reserved3, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_INFORMATION { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);

        [DllImport("user32.dll")]
        static extern bool CloseDesktop(IntPtr desktop);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processSecurity, IntPtr threadSecurity, bool inherit,
            uint flags, IntPtr environment, string directory, ref STARTUPINFO startup, out PROCESS_INFORMATION information);

        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, StringBuilder path, ref int chars);

        [DllImport("kernel32.dll")]
        static extern bool GetExitCodeProcess(IntPtr handle, out uint code);

        [DllImport("kernel32.dll")]
        static extern bool TerminateProcess(IntPtr process, uint exitCode);

        // Directory attributes can still be cached after a device disappears.
        // Reopen the generated folders during long tests, on the same schedule for both tools.
        internal static string FolderProblem(string path)
        {
            int status = CopyNative.OpenFolder(path, out IntPtr folder);
            if (status != 0) return "Cannot reopen " + path + ": " + CopyNative.Message(status);
            CopyNative.Close(ref folder);
            return null;
        }

        static void WaitForCopy(IntPtr process, string source, string target)
        {
            var elapsed = Stopwatch.StartNew();
            try
            {
                while (true)
                {
                    uint wait = WaitForSingleObject(process, 1000);
                    if (wait == 0) return;
                    if (wait != 258) throw new IOException("Could not wait for the benchmark process.");
                    if (elapsed.Elapsed.TotalMinutes >= 30) throw new IOException("Still running after 30 minutes.");
                    string problem = FolderProblem(source) ?? FolderProblem(target);
                    if (problem != null) throw new IOException(problem);
                }
            }
            catch (Exception error)
            {
                // Only the child launched for this run. Never search for processes by name.
                TerminateProcess(process, 1);
                if (WaitForSingleObject(process, 5000) != 0)
                    throw new IOException(error.Message + " Could not confirm the benchmark process stopped.", error);
                throw;
            }
        }

        // Keep the exited child's handle until both clocks have stopped.
        sealed class PairedChild : IDisposable
        {
            internal readonly Stopwatch Clock;
            internal readonly StringBuilder Image = new StringBuilder(32768);
            internal IntPtr Handle;
            internal double Launch;
            internal double? Seconds;

            internal PairedChild(Stopwatch clock) => Clock = clock;

            public void Dispose()
            {
                if (Handle != IntPtr.Zero) CloseHandle(Handle);
                Handle = IntPtr.Zero;
            }
        }

        /// <summary>
        /// Another copy program, started on a private desktop unless explicitly requested.
        /// Paired measurements reject an incomplete
        /// destination at child exit. Only the ordinary diagnostic allows deferred completion.
        /// </summary>
        static string Other(string program, string arguments, string source, string target, long files, long bytes, string desktop, PairedChild sample, bool systemCopy = false, bool move = false)
        {
            if (string.IsNullOrEmpty(desktop)) return "FAILED: missing benchmark desktop";
            if (!File.Exists(program)) return "FAILED: not found: " + program;
            Directory.CreateDirectory(target);
            var line = new StringBuilder("\"" + program + "\" " + arguments.Replace("{from}", source).Replace("{to}", target));
            var startup = new STARTUPINFO { Size = Marshal.SizeOf<STARTUPINFO>(), Desktop = desktop };
            if (desktop == "Default") startup.Flags = 1; // STARTF_USESHOWWINDOW with SW_HIDE
            const uint CreateNoWindow = 0x08000000;
            uint flags = systemCopy && sample == null ? CreateNoWindow : 0;
            if (sample != null) sample.Launch = sample.Clock.Elapsed.TotalSeconds;
            if (!CreateProcessW(program, line, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, null, ref startup, out var started))
                return "FAILED: " + new System.ComponentModel.Win32Exception().Message;
            bool retained = false;
            try
            {
                // Windows may no longer report the image after exit. Ask while the
                // child runs and always wait for it, even if the query failed.
                bool identified = true;
                if (sample != null)
                {
                    int length = sample.Image.Capacity;
                    identified = QueryFullProcessImageNameW(started.Process, 0, sample.Image, ref length) && length > 0;
                }
                WaitForCopy(started.Process, move ? Path.GetDirectoryName(source) : source, target);
                if (sample != null)
                {
                    if (!identified) return "FAILED: could not identify the launched benchmark program";
                    sample.Seconds = sample.Clock.Elapsed.TotalSeconds;
                    sample.Handle = started.Process;
                    retained = true;
                }
                // An empty destination with files copied and no extras has exit status 1 in Robocopy.
                uint expectedExit = systemCopy && files != 0 ? 1u : 0u;
                if (!GetExitCodeProcess(started.Process, out uint code)) return "FAILED: no process exit code";
                if (code != expectedExit) return $"FAILED: process exit code {code}";
            }
            finally
            {
                CloseHandle(started.Thread);
                if (!retained) CloseHandle(started.Process);
            }
            var last = Count(target);
            if (sample != null && (last.Files != files || last.Bytes != bytes))
                return "FAILED: incomplete destination at process exit";
            for (int quiet = 0; (last.Files != files || last.Bytes != bytes) && quiet < 20;)
            {
                Thread.Sleep(100);
                var now = Count(target);
                quiet = now == last ? quiet + 1 : 0;
                last = now;
            }
            return null;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr Window;
            public uint Function;
            [MarshalAs(UnmanagedType.LPWStr)] public string From;
            [MarshalAs(UnmanagedType.LPWStr)] public string To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
            public IntPtr NameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string Title;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperationW(ref SHFILEOPSTRUCT operation);

        /// <summary>The copy Explorer makes, asked for without its window and its questions.</summary>
        static string Explorer(string source, string target)
        {
            const uint Copy = 2;
            const ushort Silent = 0x4, NoConfirmation = 0x10, NoConfirmFolder = 0x200, NoErrorWindow = 0x400;
            int answer = -1;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            var thread = new Thread(() =>
            {
                var operation = new SHFILEOPSTRUCT
                {
                    Function = Copy, From = source + "\0\0", To = target + "\0\0",
                    Flags = Silent | NoConfirmation | NoConfirmFolder | NoErrorWindow,
                };
                answer = SHFileOperationW(ref operation);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (answer != 0) throw new IOException("Explorer exit code " + answer);
            return null;
        }
    }
}
