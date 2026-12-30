using System;
using System.IO;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Recover;

namespace Spacetide.Cli
{
    static partial class Fixtures
    {
        static void BinFixture(StringBuilder sb, string root)
        {
            Directory.CreateDirectory(root);
            if (!VolumeInfo.ForPath(root).IsNtfs) { sb.AppendLine("Recycle Bin samples need NTFS."); return; }
            var empty = new RecycleBins(new CleanupItem { Bytes = 0 });
            Check(sb, !empty.Changed(new CleanupItem { Bytes = 0 }) && empty.Changed(new CleanupItem()) &&
                empty.Changed(new CleanupItem { Bytes = 0, Files = 1 }) && empty.Changed(new CleanupItem { Bytes = 1 }) &&
                empty.Changed(new CleanupItem { Bytes = 0, SilentDrives = "X:" }), "empty bin: recheck counts and included drives");
            string bins = Path.Combine(root, "$Recycle.Bin");
            string own = Path.Combine(bins, RecycleBinList.UserSid());
            Directory.CreateDirectory(own);
            string Entry(string name) => Path.Combine(own, name);
            string Note(string key) => Entry("$I" + key);
            string Data(string key) => Entry("$R" + key);
            BinContents Plan() => BinContents.Sample(root, 4);
            void Pair(string key, bool folder = false, string originalPath = null, int bytes = 4)
            {
                File.WriteAllBytes(Note(key), RecoverFixtures.BinNote(2, bytes, DateTime.UtcNow, originalPath ?? Path.GetPathRoot(root) + "test"));
                if (folder) Directory.CreateDirectory(Data(key));
                else File.WriteAllBytes(Data(key), new byte[bytes]);
            }

            string outside = Path.Combine(bins, "other-user", "untouched");
            Write(outside, 12, 1);
            File.WriteAllText(Entry("desktop.ini"), "untouched");
            File.WriteAllText(Data("ORPHAN"), "untouched");
            File.WriteAllText(Note("NODATA"), "untouched");
            Pair("123456.txt");
            Pair("ABCDEF", true);
            Write(Path.Combine(Data("ABCDEF"), @"a\b\file"), 9, 1);
            var plan = Plan();
            Pair("LATER1");
            var progress = new CleanupRunner.Progress();
            Check(sb, plan.Count == 2 && plan.Empty(progress, default) && plan.Gone == 2 && progress.Bytes == 13 && progress.Files == 2 &&
                progress.Handled == 13 && !Directory.Exists(Data("ABCDEF")) && !File.Exists(Data("123456.txt")) &&
                !File.Exists(Note("123456.txt")) && !File.Exists(Note("ABCDEF")), "empty bin: only the approved files and folders, with progress");
            Check(sb, File.Exists(Note("LATER1")) && File.Exists(Data("LATER1")) && File.Exists(outside) &&
                File.Exists(Data("ORPHAN")) && File.Exists(Note("NODATA")) && File.Exists(Entry("desktop.ini")),
                "empty bin: later arrivals, unpaired names, desktop.ini and another user stay");

            Pair("ICON01");
            var shown = new RecycleBins(Plan());
            int told = Volatile.Read(ref ShellOps.BinChangesTold);
            shown.Empty(IntPtr.Zero, new CleanupRunner.Progress(), default);
            Check(sb, shown.Gone == 2 && !File.Exists(Data("ICON01")) && Volatile.Read(ref ShellOps.BinChangesTold) == told + 1 && ShellOps.BinChanged().Wait(20000),
                "empty bin: Windows is asked to look again, so that the icon on the desktop is no longer full");
            Pair("LATER1");

            plan = Plan();
            bool cancelled = false;
            try { plan.Empty(new CleanupRunner.Progress(), new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(sb, cancelled && File.Exists(Data("LATER1")) && File.Exists(Note("LATER1")), "empty bin: stop keeps the pair");
            using (File.Open(Data("LATER1"), FileMode.Open, FileAccess.Read, FileShare.None))
                Check(sb, !plan.Empty(new CleanupRunner.Progress(), default) && plan.Gone == 0 && File.Exists(Note("LATER1")), "empty bin: a locked file keeps its restore note");

            DateTime written = File.GetLastWriteTimeUtc(Data("LATER1")), created = File.GetCreationTimeUtc(Data("LATER1"));
            File.Move(Data("LATER1"), Entry("old"));
            File.WriteAllBytes(Data("LATER1"), new byte[4]);
            File.SetCreationTimeUtc(Data("LATER1"), created);
            File.SetLastWriteTimeUtc(Data("LATER1"), written);
            Check(sb, !plan.Empty(new CleanupRunner.Progress(), default) && File.Exists(Data("LATER1")) && File.Exists(Note("LATER1")),
                "empty bin: a same-size, same-date replacement stays");

            // A partly emptied folder must still be restorable. A second review can finish it.
            Pair("LOCKED", true);
            string busy = Path.Combine(Data("LOCKED"), "busy");
            Write(busy, 5, 2);
            Write(Path.Combine(Data("LOCKED"), "free"), 3, 1);
            using (File.Open(busy, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                progress = new CleanupRunner.Progress();
                Check(sb, !Plan().Empty(progress, default) && File.Exists(busy) && File.Exists(Note("LOCKED")) &&
                    !File.Exists(Path.Combine(Data("LOCKED"), "free")), "empty bin: a partly emptied folder keeps its restore note");
            }
            Pair("RDONLY");
            File.SetAttributes(Data("RDONLY"), FileAttributes.ReadOnly);
            Check(sb, Plan().Empty(new CleanupRunner.Progress(), default) && !Directory.Exists(Data("LOCKED")) &&
                !File.Exists(Note("LOCKED")) && !File.Exists(Data("RDONLY")), "empty bin: retry and read-only contents");

            Pair("SHARED");
            string alias = Path.Combine(root, "other-name");
            HardLink(alias, Data("SHARED"));
            File.SetAttributes(alias, FileAttributes.ReadOnly);
            progress = new CleanupRunner.Progress();
            try
            {
                Check(sb, Plan().Empty(progress, default) && !File.Exists(Data("SHARED")) && File.ReadAllBytes(alias).Length == 4 &&
                    (File.GetAttributes(alias) & FileAttributes.ReadOnly) != 0 && progress.Bytes == 0 && progress.Handled == 4,
                    "empty bin: another hard link keeps its data and attributes, and its space is not counted as freed");
            }
            finally { File.SetAttributes(alias, FileAttributes.Normal); }

            Pair("LINKS4", true);
            const int common = 128;
            string Shared(int folder, int file) => Path.Combine(Data("LINKS4"), folder.ToString(), file.ToString());
            for (int folder = 0; folder < 4; folder++)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Shared(folder, 0)));
                for (int i = 0; i < common; i++)
                {
                    if (folder == 0) Write(Shared(0, i), 7, 1);
                    else if (!FastRefreshCheck.CreateHardLinkW(Shared(folder, i), Shared(0, i), IntPtr.Zero))
                        throw new System.ComponentModel.Win32Exception();
                }
            }
            HardLink(Shared(2, common), outside);
            progress = new CleanupRunner.Progress();
            Check(sb, Plan().Empty(progress, default) && progress.Files == 4 * common + 1 && progress.Bytes == 7 * common &&
                progress.Handled == 4 * 7 * common + 12 && File.ReadAllBytes(outside).Length == 12 &&
                !File.Exists(Note("LINKS4")), "empty bin: names in parallel folders free a shared file only once");

            Pair("RECENT", true);
            string newer = Path.Combine(Data("RECENT"), "newer");
            Write(newer, 4, 1);
            DateTime before = File.GetLastWriteTimeUtc(newer);
            plan = Plan();
            File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddMinutes(1));
            Check(sb, !plan.Empty(new CleanupRunner.Progress(), default) && File.Exists(newer) && File.Exists(Note("RECENT")),
                "empty bin: a child changed since review stays with its restore note");
            File.SetLastWriteTimeUtc(newer, before);
            File.WriteAllText(Data("000000"), "orphan");
            Pair("000001");
            Pair("ZZZZZZ", true);
            Check(sb, Plan().Empty(new CleanupRunner.Progress(), default) && !Directory.Exists(Data("RECENT")) &&
                File.Exists(Data("000000")) && !File.Exists(Data("000001")) && !Directory.Exists(Data("ZZZZZZ")),
                "empty bin: a gap in the names leaves all other pairs usable");

            // NTFS can list a lower-case name before one that sorts first by ordinal value.
            File.WriteAllText(Note("a00000.txt"), "orphan");
            File.WriteAllText(Data("d00000.bin"), "orphan");
            File.WriteAllText(Note("NOCASE.TxT"), "orphan");
            File.WriteAllText(Data("NOCASE.txt"), "orphan");
            Pair("B00000");
            Pair("C00000.jpg", true);
            Pair("E00000.longer");
            plan = Plan();
            Check(sb, plan.Count == 3 && plan.Empty(new CleanupRunner.Progress(), default) && plan.Gone == 3 &&
                !File.Exists(Data("B00000")) && !Directory.Exists(Data("C00000.jpg")) && !File.Exists(Data("E00000.longer")) &&
                File.Exists(Note("a00000.txt")) && File.Exists(Data("d00000.bin")) && File.Exists(Note("NOCASE.TxT")) && File.Exists(Data("NOCASE.txt")),
                "empty bin: out-of-order names and gaps on both sides still require an exact match");

            foreach (int version in new[] { 1, 2 })
            {
                byte[] good = RecoverFixtures.BinNote(version, 7, DateTime.UtcNow, @"c:\résumé\東京");
                byte[] bad = RecoverFixtures.BinNote(version, 7, DateTime.UtcNow, @"C:\test\bad|name");
                Check(sb, RecycleBinList.OnDrive(good, good.Length, 'C', out long bytes, out long when) &&
                    RecycleBinList.Parse(good, good.Length, out string path, out long size, out long at) &&
                    path == @"c:\résumé\東京" && bytes == 7 && size == bytes && when == at &&
                    !RecycleBinList.OnDrive(good, good.Length, 'E', out _, out _) &&
                    !RecycleBinList.OnDrive(bad, bad.Length, 'C', out _, out _) &&
                    !RecycleBinList.Parse(bad, bad.Length, out _, out _, out _),
                    "empty bin: recovery and removal check the entire path in note version " + version);
            }

            // Leave a short final block and a locked note in a different block.
            const int loose = 2049;
            for (int i = 0; i < loose; i++) Pair("Q" + i.ToString("D5"));
            plan = Plan();
            string saved = Path.Combine(root, "before-review");
            File.Move(Data("Q02048"), saved);
            File.WriteAllBytes(Data("Q02048"), new byte[4]);
            progress = new CleanupRunner.Progress();
            using (File.Open(Note("Q00065"), FileMode.Open, FileAccess.Read, FileShare.None))
                Check(sb, plan.Count == loose && !plan.Empty(progress, default) && plan.Gone == loose - 2 &&
                    progress.Files == loose - 2 && progress.Bytes == 4 * (loose - 2) &&
                    File.Exists(Note("Q00065")) && File.Exists(Data("Q00065")) && File.Exists(Note("Q02048")) && File.Exists(Data("Q02048")),
                    "empty bin: reading ahead leaves a locked pair and a replacement with their notes");
            File.Delete(Data("Q02048"));
            File.Move(saved, Data("Q02048"));
            plan = Plan();
            Check(sb, plan.Count == 2 && plan.Empty(progress, default) && progress.Files == loose && progress.Bytes == 4 * loose,
                "empty bin: the two remaining pairs are released for a fresh review");

            Pair("LARGER", true);
            const int width = 20000;
            string Wide(string leaf) => Path.Combine(Data("LARGER"), leaf);
            System.Threading.Tasks.Parallel.For(0, width, i => Write(Wide(i.ToString("D5")), 1, 1));
            HardLink(Wide("18300a"), Wide("18300"));
            HardLink(Wide("18300b"), Wide("18300"));
            HardLink(Wide("18360a"), Wide("18300"));
            HardLink(Wide("18360b"), outside);
            progress = new CleanupRunner.Progress();
            Check(sb, Plan().Empty(progress, default) && progress.Files == width + 4 && progress.Bytes == width &&
                progress.Handled == width + 15 && File.ReadAllBytes(outside).Length == 12 &&
                !Directory.Exists(Data("LARGER")) && !File.Exists(Note("LARGER")), "empty bin: a wide folder spans multiple directory batches");

            Pair("ZERO00", originalPath: outside, bytes: 0);
            plan = Plan();
            using (File.Open(Note("ZERO00"), FileMode.Open, FileAccess.Read, FileShare.None))
                Check(sb, !plan.Empty(new CleanupRunner.Progress(), default) && File.Exists(Data("ZERO00")),
                    "empty bin: an unavailable restore record protects its payload");
            progress = new CleanupRunner.Progress();
            Check(sb, plan.Empty(progress, default) && progress.Files == 1 && progress.Bytes == 0 &&
                !File.Exists(Data("ZERO00")) && !File.Exists(Note("ZERO00")) && File.Exists(outside),
                "empty bin: an empty file counts once and its original path is never a target");

            Pair("ALIAS1");
            HardLink(Path.Combine(root, "shared-note"), Note("ALIAS1"));
            Pair("WRONG1", originalPath: char.ToUpperInvariant(root[0]) == 'C' ? @"E:\different" : @"C:\different");
            Check(sb, !Plan().Empty(new CleanupRunner.Progress(), default) && File.Exists(Data("ALIAS1")) &&
                File.Exists(Note("ALIAS1")) && File.Exists(Data("WRONG1")) && File.Exists(Note("WRONG1")),
                "empty bin: shared notes and notes from another drive keep both names");
            Pair("BADLEN");
            File.WriteAllBytes(Data("BADLEN"), new byte[5]);
            Pair("BADONE");
            File.WriteAllBytes(Note("BADONE"), new byte[52]);
            // A link goes as what it is, inside an item and as the item itself. What it leads to stays, down to the last file.
            string target = Path.Combine(root, "link-target");
            Write(Path.Combine(target, @"deep\file"), 7, 1);
            File.SetAttributes(Path.Combine(target, @"deep\file"), FileAttributes.ReadOnly);
            Write(Path.Combine(target, "beside"), 3, 1);
            bool Whole() => new FileInfo(Path.Combine(target, @"deep\file")) is { Exists: true, Length: 7, IsReadOnly: true } &&
                new FileInfo(Path.Combine(target, "beside")) is { Exists: true, Length: 3 } && new FileInfo(outside) is { Exists: true, Length: 12 };
            Pair("LINKED", true);
            Write(Path.Combine(Data("LINKED"), "own"), 6, 1);
            string link = Path.Combine(Data("LINKED"), "link");
            Junction(link, target);
            Junction(Data("ISLINK"), Path.GetDirectoryName(outside));
            Pair("ISLINK", true);
            Pair("SWAPT1", true);
            Write(Path.Combine(Data("SWAPT1"), "own"), 5, 1);
            plan = Plan();
            // (its place taken by a link since the review)
            Directory.Move(Data("SWAPT1"), Path.Combine(root, "swapped-before"));
            Junction(Data("SWAPT1"), target);
            try
            {
                progress = new CleanupRunner.Progress();
                Check(sb, !plan.Empty(progress, default) && !Directory.Exists(link) && !Directory.Exists(Data("LINKED")) && !File.Exists(Note("LINKED")) &&
                    !Directory.Exists(Data("ISLINK")) && !File.Exists(Note("ISLINK")) && Whole() && plan.Gone == 2 && progress.Files == 1 && progress.Bytes == 6,
                    "empty bin: links go without anything behind them being touched");
                Check(sb, Directory.Exists(Data("SWAPT1")) && File.Exists(Note("SWAPT1")) && File.Exists(Path.Combine(root, @"swapped-before\own")) && Whole(),
                    "empty bin: a link in the place of a reviewed folder stays");
                Check(sb, File.Exists(Note("BADONE")) && File.Exists(Data("BADONE")) && File.Exists(Note("BADLEN")) && File.Exists(Data("BADLEN")),
                    "empty bin: nothing is removed on a bad note");
            }
            finally
            {
                foreach (string left in new[] { link, Data("ISLINK"), Data("SWAPT1") }) if (Directory.Exists(left)) Directory.Delete(left);
                File.Delete(Note("SWAPT1"));
                File.SetAttributes(Path.Combine(target, @"deep\file"), FileAttributes.Normal);
            }

            plan = Plan();
            string moved = own + "-before";
            Directory.Move(own, moved);
            Directory.CreateDirectory(own);
            Pair("FRESH1");
            Check(sb, !plan.Empty(new CleanupRunner.Progress(), default) && File.Exists(Data("FRESH1")) && File.Exists(Note("FRESH1")),
                "empty bin: a new user directory at the same path is not the reviewed bin");
            Directory.Move(own, own + "-fresh");
            Junction(own, moved);
            try
            {
                Check(sb, !plan.Empty(new CleanupRunner.Progress(), default) && Plan() == null && File.Exists(Note("BADONE")),
                    "empty bin: a redirected user folder is refused before and after review");
            }
            finally { Directory.Delete(own); }
            Directory.Move(moved, own);
            string oldBins = bins + "-before";
            Directory.Move(bins, oldBins);
            Junction(bins, oldBins);
            try
            {
                Check(sb, !plan.Empty(new CleanupRunner.Progress(), default) && Plan() == null,
                    "empty bin: a redirected bin root is refused");
            }
            finally { Directory.Delete(bins); }
        }
    }
}
