using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;
using static Spacetide.Core.FileErasure;

namespace Spacetide.Cli
{
    internal static unsafe class FileErasureFixtures
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            Directory.CreateDirectory(root);
            var contents = Enumerable.Repeat((byte)0x87, BlockSize + 17).ToArray();
            string Make(string name, byte[] bytes)
            {
                string path = Path.Combine(root, name);
                File.WriteAllBytes(path, bytes);
                return path;
            }
            bool Refused(Action action)
            {
                try { action(); return false; }
                catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is ArgumentException || ex is OperationCanceledException) { return true; }
            }
            foreach (var method in new[] { Method.Zero, Method.Random, Method.ThreePass, Method.SevenPass, Method.Gutmann })
            {
                int passes = FixedPasses(method);
                if (passes == 0) passes = 2;
                string path = Make(method.ToString(), contents);
                var target = Review(path);
                using var writer = new Writer(method, passes, true);
                var completed = new int[passes + 1];
                writer.Remove(target, default, (pass, offset) => { if (offset == contents.Length) completed[pass - 1]++; });
                check(!File.Exists(path) && completed.All(n => n == 1), $"{method} writes {passes} full passes, verifies the tail and deletes");
            }
            using var zero = new Writer(Method.Zero, 3);
            using var random = new Writer(Method.Random, 2);
            using var plain = new Writer(Method.Delete, 1);
            foreach (var writer in new[] { zero, random })
            {
                string path = Make("stopped", contents);
                using var stop = new CancellationTokenSource();
                bool stopped = Refused(() => writer.Remove(Review(path), stop.Token, (pass, n) => stop.Cancel()));
                var actual = File.ReadAllBytes(path);
                check(stopped && actual.Length == contents.Length && actual.Skip(BlockSize).All(b => b == 0x87) &&
                    (writer == zero ? actual.Take(BlockSize).All(b => b == 0) : actual.Take(1024).Distinct().Count() > 100),
                    "stopping a " + (writer == zero ? "zero" : "random") + " write keeps the path and untouched tail");
            }
            var empty = Review(Make("empty", Array.Empty<byte>()));
            zero.Remove(empty, default);
            check(!File.Exists(empty.Path), "zero-length file deletion");
            string marked = Make("read-only", contents);
            File.SetAttributes(marked, FileAttributes.ReadOnly);
            string said = null;
            try { zero.Remove(Review(marked), default); }
            catch (IOException ex) { said = ex.Message; }
            check(said == "This file is read-only, so it cannot be overwritten." && File.ReadAllBytes(marked).SequenceEqual(contents) &&
                (File.GetAttributes(marked) & FileAttributes.ReadOnly) != 0, "overwriting a read-only file is refused in words, and it stays as it was");
            plain.Remove(Review(marked), default);
            check(!File.Exists(marked), "a single read-only file is deleted, as it is inside a folder");
            string shared = Directory.CreateDirectory(Path.Combine(root, "Long folder for sharing names")).FullName;
            string leaf = "naïve 收据.txt", reviewedPath = Path.Combine(shared, leaf);
            File.WriteAllBytes(reviewedPath, contents);
            var reviewed = Review(reviewedPath);
            string previous = null;
            ListedPath first = Path.Combine(shared, "first.txt");
            first.Share(ref previous);
            reviewed.ShareFolder(ref previous);
            var paths = new Dictionary<ListedPath, Target> { [reviewed.Key] = reviewed };
            check(reviewed.Key.Text == leaf && reviewed.Name == leaf && reviewed.Path == reviewedPath &&
                ReferenceEquals(previous, reviewed.Key.Folder) && paths[reviewedPath] == reviewed &&
                !paths.ContainsKey(Path.Combine(shared, "Naïve 收据.txt")) && !paths.ContainsKey(Path.Combine(root, leaf)),
                "Delete shares folder text without changing a name, its case or its folder");
            ListedPath whole = reviewedPath;
            var map = new TreeBuilder(8, root.Length + shared.Length + 128, false);
            int top = map.AddNode(-1, root, NodeFlags.Directory);
            int parent = map.AddNode(top, Path.GetFileName(shared), NodeFlags.Directory);
            int fileNode = map.AddNode(parent, leaf, NodeFlags.None);
            var scan = FileTree.Build(map, top, root);
            string lastFolder = null;
            int found = -1;
            ListedPath missing = Path.Combine(shared, "absent.txt");
            missing = missing.Share(ref previous);
            check(reviewed.Key.FindIn(scan, ref lastFolder, ref found) == fileNode && found == parent &&
                missing.FindIn(scan, ref lastFolder, ref found) == -1 && whole.FindIn(scan, ref lastFolder, ref found) == fileNode,
                "Delete locates shared names in the same scan folder as their full paths and leaves missing files off the map");
            paths[whole] = reviewed;
            check(paths.Count == 1 && whole.Equals(reviewed.Key) && reviewed.Key.Equals(whole) &&
                whole.GetHashCode() == reviewed.Key.GetHashCode() && paths.Remove(whole),
                "a whole path looks up, replaces and removes the same reviewed entry");
            File.Move(reviewedPath, reviewedPath + ".old");
            File.WriteAllBytes(reviewedPath, contents);
            check(Refused(() => plain.Remove(reviewed, default)) && File.ReadAllBytes(reviewedPath).SequenceEqual(contents),
                "a reviewed file with a shared folder cannot delete its replacement");
            var stale = Review(Make("stale", contents));
            File.Move(stale.Path, stale.Path + ".old");
            Make("stale", contents);
            check(Refused(() => plain.Remove(stale, default)) && File.ReadAllBytes(stale.Path).SequenceEqual(contents),
                "a replacement at the reviewed path keeps its data");
            var changed = Review(stale.Path);
            File.AppendAllText(stale.Path, "changed");
            check(Refused(() => zero.Remove(changed, default)), "a changed file is refused before writing");
            var current = Review(stale.Path);
            using (var held = File.Open(stale.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
                check(Refused(() => zero.Remove(current, default)), "an in-use file is refused");
            string alias = Make("alias", File.ReadAllBytes(current.Path));
            check(DuplicateFinder.ReplaceWithHardLink(current.Path, alias, out _) && Refused(() => zero.Remove(Review(alias), default)) &&
                File.Exists(alias) && File.Exists(current.Path), "overwriting one name of a hard-linked file is refused");
            string holes = Path.Combine(root, "holes");
            using (var fs = File.Create(holes))
            {
                const uint FSCTL_SET_SPARSE = 0x900C4;
                Native.DeviceIoControl(fs.SafeFileHandle, FSCTL_SET_SPARSE, null, 0, null, 0, out _, IntPtr.Zero);
                fs.SetLength(256L << 20);
            }
            check(current.OnDisk == current.Bytes && Review(alias).OnDisk == 0 && Review(holes) is { Bytes: 256L << 20, OnDisk: < 1L << 20 },
                "what deleting frees: a file's size, nothing for one that has another name, and only what is stored of one with holes");
            string streamed = Make("streams", contents);
            using (var h = Native.CreateFileW(@"\\?\" + streamed + ":extra", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero))
            using (var data = new FileStream(h, FileAccess.Write)) data.WriteByte(7);
            check(Refused(() => zero.Remove(Review(streamed), default)) && File.ReadAllBytes(streamed).SequenceEqual(contents),
                "a named data stream prevents overwriting before any bytes change");
            check(Refused(() => Review(root)) && Refused(() => new Writer(Method.Zero, 0)) && Refused(() => new Writer(Method.Gutmann, 3)),
                "folders, invalid pass counts and shortened presets are refused");
            var progress = new ScanProgress();
            using (var stop = new CancellationTokenSource())
            {
                stop.Cancel();
                check(Refused(() => ReviewFolder(root, progress: progress, stop: stop.Token)) && progress.Method == "",
                    "a stopped Delete review exits before reading the folder");
            }
            CheckFolderReview(root, progress, check);
            CheckPartOfFolder(root, check);
            CheckLastLook(root, check);
            using var rng = RandomNumberGenerator.Create();
            int[] schedule = OverwritePatterns.For(Method.Gutmann, 35, rng);
            int[] center = schedule.Skip(4).Take(27).ToArray();
            check(schedule.Take(4).Concat(schedule.Skip(31)).All(p => p == -1) && center.Distinct().Count() == 22 &&
                center.Count(p => p == 0x924924) == 2 && center.Contains(0x6db6db), "Gutmann retains eight random passes and all 27 middle patterns");
            var pattern = new byte[19];
            OverwritePatterns.Fill(pattern, 0x924924, pattern.Length);
            check(pattern.Select((b, i) => b == new byte[] { 0x92, 0x49, 0x24 }[i % 3]).All(b => b) && BlockSize % 3 == 0,
                "three-byte patterns stay in phase across blocks and a short tail");
            bool Has(NameSearch.Query words, string name) => NameSearch.Matches(new NameSearch.Row { Name = name }, words);
            var complex = new NameSearch.Query(@"^(?<part>ab)\k<part>\.\d+$", true);
            check(Has(complex, "ABab.12") && !Has(complex, "ab.1") && new NameSearch.Query("(", true).Problem != null &&
                Has(new NameSearch.Query("a.b"), "a.b") && !Has(new NameSearch.Query("a.b"), "axb"),
                "list regex supports captures, backreferences and invalid-pattern feedback while plain text stays literal");
            var slow = new NameSearch.Query("^(a+)+$", true);
            check(!Has(slow, new string('a', 2000) + "!") && slow.Problem == NameSearch.Query.TooSlow && !Has(slow, "a"),
                "a timed-out list expression stops the whole filter");
        }

        static void CheckPartOfFolder(string root, Action<bool, string> check)
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, "Part")).FullName, sub = Directory.CreateDirectory(Path.Combine(folder, "a", "b")).FullName;
            Directory.CreateDirectory(Path.Combine(folder, "c"));
            string open = Path.Combine(sub, "open.bin"), beside = Path.Combine(sub, "beside.bin");
            void Fill()
            {
                foreach (string path in new[] { open, beside, Path.Combine(folder, "a", "one.bin"), Path.Combine(folder, "c", "two.bin") }) File.WriteAllBytes(path, new byte[3000]);
            }
            Fill();
            bool More(Target now, Target before) => HoldsMore(now.Folder, now.Folder.Root, before.Folder, before.Folder.Root);
            foreach (bool overwrite in new[] { false, true })
            {
                string how = overwrite ? "overwritten" : "deleted";
                using var writer = overwrite ? new Writer(Method.Zero, 2, true) : null;
                var progress = new FastDelete.Progress();
                if (writer != null) writer.Progress = progress;
                Directory.CreateDirectory(Path.Combine(folder, "c"));
                Fill();
                FastDelete.Result result;
                Target rest;
                using (File.Open(open, FileMode.Open, FileAccess.Read, FileShare.Read))
                    result = RemoveFolder(ReviewFolder(folder), writer, progress, default, out rest);
                check(!result.RootRemoved && File.Exists(open) && !File.Exists(beside) && !Directory.Exists(Path.Combine(folder, "c")) &&
                    result.Stayed.Count == 1 && result.Stayed[0].Path == open && result.Stayed[0].Why == ShellRecycle.InUse && result.Errors == 1,
                    $"a folder {how} in part names the one file in use and not the folders it is in");
                check(progress.Files == 3 && progress.Bytes == 9000 && progress.Errors == 1 && progress.Dirs == 1 && (!overwrite || progress.Written == 4 * 3000 * 3),
                    $"what is counted of a folder {how} in part: 3 of 4 files, and what was to be written of the last is not awaited");
                check(rest?.FileCount == 1 && rest.Bytes == 3000 && rest.SubfolderCount == 2, $"what is left of a folder {how} in part is counted again");
                string added = Path.Combine(sub, "added.bin");
                File.WriteAllText(added, "not reviewed");
                bool refused = false;
                try { RemoveFolder(rest, writer, new FastDelete.Progress(), default, out _); }
                catch (IOException) { refused = true; }
                check(refused && File.Exists(open) && File.Exists(added) && More(ReviewFolder(folder), rest), $"a file put into what is left of a folder {how} in part keeps all of it");
                File.Delete(added);
                check(!More(ReviewFolder(folder), rest), "a folder read again that holds the same is no more than was asked about");
                rest = ReviewFolder(folder);
                check(RemoveFolder(rest, writer, new FastDelete.Progress(), default, out _).RootRemoved && !Directory.Exists(folder), $"a second try takes what was left of a folder {how} in part");
                Directory.CreateDirectory(sub);
            }
            foreach (string name in new[] { "x.bin", "y.bin" }) File.WriteAllBytes(Path.Combine(sub, name), new byte[BlockSize * 4]);
            using (var stop = new CancellationTokenSource())
            using (var writer = new Writer(Method.Gutmann, 35))
            {
                var damaged = new System.Collections.Generic.List<string>();
                writer.Progress = new FastDelete.Progress { Damaged = (path, bytes) => damaged.Add(path) };
                // (35 passes over the first file take long enough to be stopped in)
                using var watch = new Timer(_ => { if (Interlocked.Read(ref writer.Progress.Written) > 0) stop.Cancel(); }, null, 0, 1);
                var all = ReviewFolder(folder);
                RemoveFolder(all, writer, writer.Progress, stop.Token, out var rest);
                watch.Change(Timeout.Infinite, Timeout.Infinite);
                check(damaged.Count == 1 && File.Exists(damaged[0]) && Directory.GetFiles(sub).Length == 2 && rest == null &&
                    RemoveFolder(all, null, new FastDelete.Progress(), default, out _).RootRemoved && !Directory.Exists(folder),
                    "a folder stopped while a file in it was overwritten is deleted in a second try, the damaged file too");
            }
            string single = Path.Combine(root, "damaged.bin");
            File.WriteAllBytes(single, new byte[BlockSize * 2]);
            File.SetLastWriteTimeUtc(single, DateTime.UtcNow.AddHours(-1));   // (written twice within one tick of the clock, its time would stay)
            using (var stop = new CancellationTokenSource())
            using (var writer = new Writer(Method.Zero, 2))
            {
                string damaged = null;
                writer.Progress = new FastDelete.Progress { Damaged = (path, bytes) => damaged = path };
                var target = Review(single);
                string said = null;
                try { writer.Remove(target, stop.Token, (pass, offset) => stop.Cancel()); }
                catch (IOException ex) { said = ex.Message; }
                var now = AfterDamage(single, target.Id, target.Bytes);
                check(damaged == single && writer.Damaged && said.EndsWith("The run was stopped before this item was finished.") && now != null && !now.Same(target),
                    "a file whose overwriting was stopped is reported as damaged");
                writer.Remove(now, default);
                check(!File.Exists(single) && !writer.Damaged, "it can be overwritten and deleted in a second try");
            }
        }

        // Whatever is different anywhere below a folder keeps all of it, whether one thread looks or several.
        static void CheckLastLook(string root, Action<bool, string> check)
        {
            string folder = Path.Combine(root, "Last look"), deep = Path.Combine(folder, "g37", "inner", "deep"), file = Path.Combine(deep, "kept.bin");
            for (int i = 0; i < 60; i++)
            {
                string at = Directory.CreateDirectory(Path.Combine(folder, "g" + i, "inner", "deep")).FullName;
                File.WriteAllBytes(Path.Combine(at, "kept.bin"), new byte[100 + i]);
                File.WriteAllBytes(Path.Combine(folder, "g" + i, "side.bin"), new byte[10]);
            }
            var written = File.GetLastWriteTimeUtc(file);
            string aside = Path.Combine(root, "aside.bin"), other = Path.Combine(deep, "other.bin");
            var target = ReviewFolder(folder);
            bool Goes()
            {
                try { CheckFolder(target, default); return true; }
                catch (IOException) { return false; }
            }
            void Put(int size) { File.WriteAllBytes(file, new byte[size]); File.SetLastWriteTimeUtc(file, written); }
            void Aside() => File.Move(file, aside);
            void Back() { File.Delete(file); File.Move(aside, file); File.SetLastWriteTimeUtc(file, written); }
            var changes = new (string What, Action Do, Action Undo)[]
            {
                ("a file added", () => File.WriteAllBytes(other, new byte[1]), () => File.Delete(other)),
                ("a folder added", () => Directory.CreateDirectory(other), () => Directory.Delete(other)),
                ("a file gone", Aside, Back),
                ("a file of another size", () => Put(5000), () => Put(137)),
                ("a file written again", () => File.SetLastWriteTimeUtc(file, written.AddSeconds(3)), () => File.SetLastWriteTimeUtc(file, written)),
                ("another file of the same name, size and time", () => { Aside(); Put(137); }, Back),
                ("a folder in the place of a file", () => { Aside(); Directory.CreateDirectory(file); }, () => { Directory.Delete(file); File.Move(aside, file); }),
                ("a file renamed", () => File.Move(file, other), () => File.Move(other, file)),
            };
            int before = ScannedDelete.CheckTogether;
            try
            {
                foreach (int together in new[] { int.MaxValue, 16, 1 })
                {
                    ScannedDelete.CheckTogether = together;
                    string how = together == int.MaxValue ? "one folder at a time" : together == 1 ? "all folders at once" : "several folders at once";
                    check(Goes(), "a reviewed folder that nobody touched may go, " + how);
                    foreach (var (what, change, undo) in changes)
                    {
                        change();
                        bool goes = Goes();
                        undo();
                        check(!goes, $"{what} four folders down keeps the whole folder, {how}");
                    }
                    check(Goes(), "and with that undone it may go again, " + how);
                    using var stop = new CancellationTokenSource();
                    stop.Cancel();
                    bool stopped = false;
                    try { CheckFolder(target, stop.Token); }
                    catch (OperationCanceledException) { stopped = true; }
                    check(stopped, "a stop ends the last look, " + how);
                }
            }
            finally { ScannedDelete.CheckTogether = before; }
            Directory.Delete(folder, true);
        }

        static void CheckFolderReview(string root, ScanProgress progress, Action<bool, string> check)
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, "Review")).FullName;
            var child = Directory.CreateDirectory(Path.Combine(folder, "Nested"));
            File.WriteAllText(Path.Combine(child.FullName, "sample.txt"), "test");
            if (!Elevation.IsAdministrator)
            {
                // The temporary folder can inherit a noncanonical ACL that .NET cannot edit.
                var restricted = new DirectorySecurity();
                restricted.SetAccessRuleProtection(true, false);
                using var identity = WindowsIdentity.GetCurrent();
                restricted.AddAccessRule(new FileSystemAccessRule(identity.User, FileSystemRights.FullControl,
                    InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
                var deny = new FileSystemAccessRule(identity.User, FileSystemRights.ListDirectory, AccessControlType.Deny);
                restricted.AddAccessRule(deny);
                child.SetAccessControl(restricted);
                try
                {
                    bool refused = false;
                    try { ReviewFolder(folder, progress: progress); }
                    catch (ScanException ex) { refused = ex.Message.Contains("could not be read in full"); }
                    check(refused && progress.Errors > 0 && progress.Phase == "Scanning folders",
                        "Delete refuses an incomplete folder before building its review");
                }
                finally
                {
                    restricted.RemoveAccessRuleSpecific(deny);
                    child.SetAccessControl(restricted);
                }
            }
            var target = ReviewFolder(folder, progress: progress);
            check(progress.Files == 1 && progress.Dirs == 1 && progress.Errors == 0 && target.FileCount == 1 && target.SubfolderCount == 1,
                "Delete reports the current folder counts and resets progress after an earlier review");
        }
    }
}
