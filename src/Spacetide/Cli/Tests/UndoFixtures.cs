using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.Cli
{
    /// <summary>
    /// Undo of a run that later ones build on: files renamed, moved and sorted several times, on one drive and to another,
    /// then any of these runs undone.  What can go back does, with everything that stands in its way; what cannot is named
    /// beforehand and stays; and whatever happens no file is lost.  And records that take less space once they are finished.
    /// </summary>
    static class UndoFixtures
    {
        /// <param name="near">An empty folder.</param>
        /// <param name="other">One on another drive; null: moves there are done on this one as they would be to another.</param>
        public static void Run(string near, string other, int rounds, Action<bool, string> check)
        {
            string savedData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var savedLimit = OrganizeRun.HistoryLimit;
            string far = other == null ? Path.Combine(near, "far") : Path.Combine(other, "undo-" + Guid.NewGuid().ToString("N"));
            try
            {
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(near, "data"));
                OrganizeRun.HistoryLimit = default;
                Directory.CreateDirectory(Path.Combine(near, "near"));
                Directory.CreateDirectory(far);
                var bench = new Bench(Path.Combine(near, "near"), far, other != null, check);
                bench.Chains();
                bench.Folders();
                bench.CutOff();
                bench.AnyOrder(rounds, meddled: false);
                bench.AnyOrder(rounds / 3, meddled: true);
                Packed(Path.Combine(near, "packed"), check);
            }
            finally
            {
                OrganizeRun.HistoryLimit = savedLimit;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", savedData);
                if (other != null) Directory.Delete(far, true);
            }
        }

        static Organizer.BY_HANDLE_FILE_INFORMATION Info(string path)
        {
            using var handle = Native.CreateFileW(Organizer.Long(path), Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING,
                Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (!Organizer.GetFileInformationByHandle(handle, out var info)) throw new IOException("not there: " + path);
            return info;
        }

        static long Joined(uint high, uint low) => (long)high << 32 | low;

        static bool Free(string path) => !File.Exists(path) && !Directory.Exists(path);

        /// <summary>One rename after the other in one run: from, to, from, to, …</summary>
        static string Renamed(params string[] pairs)
        {
            var log = new UndoLog("Renamed " + pairs.Length / 2, UndoLog.Renames);
            for (int i = 0; i < pairs.Length; i += 2)
            {
                var info = Info(pairs[i]);
                bool folder = (info.Attributes & (uint)FileAttributes.Directory) != 0;
                long size = folder ? 0 : Joined(info.SizeHigh, info.SizeLow);
                var how = RenameRun.Plain(pairs[i], pairs[i + 1], size, info.LastWriteTime, info.CreationTime, Joined(info.IndexHigh, info.IndexLow), out int error, out var now, folder);
                if (how != RenameRun.Outcome.Done) throw new IOException(pairs[i] + " to " + pairs[i + 1] + ": " + how + " " + error);
                log.Write(string.Join("\t", "move", pairs[i], pairs[i + 1], size, now.LastWriteTime, now.CreationTime, Joined(now.IndexHigh, now.IndexLow)) + (folder ? "\tdirectory" : ""));
            }
            Thread.Sleep(1);   // (records are in order by their time)
            return log.Finish();
        }

        static string Moved(string target, bool elsewhere, params string[] paths)
        {
            Directory.CreateDirectory(target);
            CopyPlan.OtherDriveForTests = elsewhere;
            try
            {
                var plan = CopyPlan.Make(paths, target, CopyClash.Skip, 4, default, null, move: true);
                var moved = CopyRun.Run(plan, new CopyOptions { Move = true, RecordUndo = true }, default);
                if (moved.Failed != 0) throw new IOException("not moved to " + target + ": " + string.Join("; ", moved.Errors));
                Thread.Sleep(1);
                return moved.UndoKey == null ? null : Path.Combine(OrganizeRun.LogFolder, moved.UndoKey + ".log");
            }
            finally { CopyPlan.OtherDriveForTests = false; }
        }

        static string Sorted(string target, params string[] files)
        {
            var sources = files.Select(path => new FileInfo(path)).Select(file => new Source { Path = file.FullName, Size = file.Length, Modified = file.LastWriteTimeUtc.ToFileTimeUtc() }).ToArray();
            var plan = Organizer.Move(sources, new MoveRule { Destination = target }, ClashMode.Skip, Organizer.World.Real(path => null));
            string log = OrganizeRun.Apply(plan, "Sorted", new OrganizeRun.Progress(), default);
            Thread.Sleep(1);
            return log;
        }

        static string Shown(OrganizeRun.WayBack way) => way.Can + " of " + way.Items + ", " +
            string.Join(" | ", way.Parts.Select(part => "run " + part.Run + " lines " + string.Join(",", part.Lines))) + string.Concat(way.Problems.Select(problem => "; " + problem));

        /// <summary>Two folders, on two drives or as if they were, and the runs between them.  "@name" is in the far one.</summary>
        sealed class Bench
        {
            readonly string _near, _far;
            readonly bool _twoDrives;
            readonly Action<bool, string> _check;
            string _here, _there;
            int _count;

            internal Bench(string near, string far, bool twoDrives, Action<bool, string> check) => (_near, _far, _twoDrives, _check) = (near, far, twoDrives, check);

            void New(params string[] files)
            {
                _here = Path.Combine(_near, (++_count).ToString());
                _there = Path.Combine(_far, _count.ToString());
                Directory.CreateDirectory(_here);
                Directory.CreateDirectory(_there);
                if (Directory.Exists(OrganizeRun.LogFolder))
                    foreach (string record in Directory.GetFiles(OrganizeRun.LogFolder)) File.Delete(record);
                Write(files);
            }

            string At(string name) => name[0] == '@' ? Path.Combine(_there, name.Substring(1)) : Path.Combine(_here, name);

            /// <summary>Each file holds the name it began with.</summary>
            void Write(params string[] files)
            {
                foreach (string name in files)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(At(name)));
                    File.WriteAllText(At(name), name);
                }
            }

            string Rename(params string[] pairs) => Renamed(pairs.Select(At).ToArray());
            string Move(string target, params string[] names) => Moved(At(target), !_twoDrives && names.Any(name => name[0] == '@' != (target[0] == '@')), names.Select(At).ToArray());
            string Sort(string target, params string[] names) => Sorted(At(target), names.Select(At).ToArray());
            static int Undone(string record) => OrganizeRun.Undo(record, new OrganizeRun.Progress(), default, out _);

            static IEnumerable<string> Files(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories);

            /// <summary>What is where. A file that is where it began stands there with its name alone.</summary>
            string Now() => string.Join(" ", new[] { _here, _there }.SelectMany(root => Files(root).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).Select(path =>
            {
                string name = path.Substring(root.Length + 1), holds = File.ReadAllText(path);
                return (root == _there ? "@" : "") + name + (holds == name ? "" : "=" + holds);
            })));

            /// <summary>Undoes the run: how many items go back, of how many, and in how many runs; and what is where after it.</summary>
            void Back(string what, string record, int can, int items, int runs, string expected, string problem = null)
            {
                var way = OrganizeRun.FindWayBack(record, default);
                string planned = Shown(way);
                bool foreseen = way.Can == can && way.Items == items && way.Parts.Count == runs && (problem == null ? way.Problems.Count == 0 : way.Problems.Count > 0 && way.Problems.All(said => said.Contains(problem)));
                int back = OrganizeRun.Undo(way, new OrganizeRun.Progress(), default, out var problems);
                string now = Now();
                _check(foreseen && back == can && now == expected && can == items == !File.Exists(record) && problems.Count == (problem == null ? 0 : items - can),
                    $"undo in steps: {what} ({planned}; {back} back: {now})");
            }

            internal void Chains()
            {
                New("a", "b");
                string first = Rename("a", "a1", "b", "b1");
                Back("one run alone", first, 2, 2, 1, "a b");
                New("a", "b");
                first = Rename("a", "a1", "b", "b1");
                Rename("a1", "a2");
                Rename("a2", "a3");
                Back("the names two later runs gave go first", first, 2, 2, 3, "a b");
                New("a", "b");
                first = Rename("a", "a1");
                Rename("a1", "a2", "b", "b2");
                Back("a later run gives back only what is in the way", first, 1, 1, 2, "a b2=b");
                New("a", "b");
                first = Rename("a", "a1");
                Rename("b", "a");
                Back("a later run that took the old name gives it back", first, 1, 1, 2, "a b");
                New("a", "b", "c");
                first = Rename("a", "a1");
                Rename("b", "a");
                Rename("a", "b2");
                Rename("c", "a");
                Back("a name taken twice: only the last one is in the way", first, 1, 1, 2, "a b2=b c");
                New("a", "b");
                first = Rename("a", "a1");
                Rename("b", "b1");
                Back("a later run that has nothing to do with it stays", first, 1, 1, 1, "a b1=b");
                New("a");
                first = Rename("a", "a1");
                Write("a");
                Back("a name another program took stays its", first, 0, 1, 1, "a a1=a", "its old name is now taken");
                New("a", "b");
                first = Rename("a", "x", "b", "a", "x", "b");
                Back("two names swapped", first, 3, 3, 1, "a b");
                New("a");
                first = Rename("a", "A");
                Back("only its capitals", first, 1, 1, 1, "a");
                New("a", "b");
                first = Rename("a", "a1", "b", "b1");
                File.Delete(At("a1"));
                Back("one was deleted: that is said beforehand, the other goes back", first, 1, 2, 1, "b", "this file no longer exists");
                New("a");
                first = Rename("a", "a1");
                Rename("a1", "a2");
                File.WriteAllText(At("a2"), "edited since");
                Back("edited after the second run: neither goes back", first, 0, 1, 1, "a2=edited since", "a2: this file was changed or replaced since then");

                New("s\\a", "s\\b");
                first = Move("t", "s\\a", "s\\b");
                string second = Move("@u", "t\\a");
                Move("v", "@u\\a");
                Back("moved to another drive and to a third place", first, 2, 2, 3, "s\\a s\\b");
                New("s\\a", "s\\b");
                first = Move("t", "s\\a", "s\\b");
                second = Move("@u", "t\\a");
                Back("the later run undone by itself", second, 1, 1, 1, "t\\a=s\\a t\\b=s\\b");
                Back("… and then the first one", first, 2, 2, 1, "s\\a s\\b");
                New("a");
                first = Move("t", "a");
                Undone(Move("@u", "t\\a"));
                File.WriteAllText(At("t\\a"), "b");
                Back("edited after the later run was undone", first, 0, 1, 1, "t\\a=b", "this file was changed or replaced since then");
                New("a", "b");
                first = Sort("t", "a", "b");
                Sort("t\\u", "t\\a");
                Back("sorted into folders twice", first, 2, 2, 2, "a b");
                _check(!Directory.Exists(At("t")), "undo in steps: … and the folders made for it are gone");
            }

            internal void Folders()
            {
                New("f\\a", "f\\b");
                string first = Rename("f\\a", "f\\a1");
                string second = Rename("f", "g");
                Back("a folder renamed since is followed", first, 1, 1, 1, "g\\a=f\\a g\\b=f\\b");
                Back("… and gets its own name back", second, 1, 1, 1, "f\\a f\\b");
                New("f\\a", "f\\b");
                first = Move("t", "f\\a");
                Rename("f", "g");
                Back("the folder it came from has another name: that goes back first", first, 1, 1, 2, "f\\a f\\b");
                New("f\\a", "f\\b", "c");
                first = Move("t", "f");
                Move("t\\f", "c");
                Back("a file moved into a moved folder goes out of it first", first, 1, 1, 2, "c f\\a f\\b");
                New("f\\a", "f\\b");
                first = Move("t", "f");
                Undone(Move("@u", "t\\f\\a"));
                Back("a file of it was on another drive and is back", first, 1, 1, 1, "f\\a f\\b");
                New("f\\a", "f\\b");
                first = Move("t", "f");
                Undone(Move("@u", "t\\f\\a"));
                Write("t\\f\\c");
                Back("a file somebody put into the moved folder keeps it there", first, 0, 1, 1, "t\\f\\a=f\\a t\\f\\b=f\\b t\\f\\c", "the contents of this folder changed after the move");
                New("f\\a", "f\\b");
                first = Rename("f", "g");
                second = Rename("g\\a", "g\\x");
                Rename("g\\x", "g\\y");
                Back("names given within a renamed folder stay", first, 1, 1, 1, "f\\b f\\y=f\\a");
                Back("… and go back by themselves", second, 1, 1, 2, "f\\a f\\b");
                New("f\\a");
                first = Rename("f\\a", "f\\b", "f", "g");
                Back("an item and its folder in one run", first, 2, 2, 1, "f\\a");
                New("f\\a", "f\\s\\b");
                first = Rename("f", "g");
                Move("@2", "g");
                Back("a renamed folder that went to another drive", first, 1, 1, 2, "f\\a f\\s\\b");
                New("f\\a", "f\\s\\b");
                first = Move("t", "f");
                Undone(Move("@3", "t\\f"));
                Back("a moved folder that was on another drive", first, 1, 1, 1, "f\\a f\\s\\b");
            }

            internal void CutOff()
            {
                // The program ends before the run is on record as undone: everything is found in place.
                New("f\\a", "b");
                string first = Move("t", "f", "b"), record = File.ReadAllText(first);
                Undone(first);
                File.Delete(Path.ChangeExtension(first, ".undone"));
                File.WriteAllText(first, record);
                var progress = new OrganizeRun.Progress();
                var way = OrganizeRun.FindWayBack(first, default);
                int back = OrganizeRun.Undo(way, progress, default, out var problems);
                _check(way.Can == 2 && back == 0 && progress.AlreadyBack == 2 && problems.Count == 0 && !File.Exists(first) && Now() == "b f\\a",
                    "undo in steps: cut off before it was noted, the next one finds everything in place");

                New("a", "b");
                first = Rename("a", "a1", "b", "b1");
                Rename("a1", "a2");
                using (var stop = new CancellationTokenSource())
                {
                    Action<string, IReadOnlyDictionary<string, string>> after = (journal, items) => stop.Cancel();
                    OrganizeRun.Undone += after;
                    try { back = OrganizeRun.Undo(OrganizeRun.FindWayBack(first, default), new OrganizeRun.Progress(), stop.Token, out _); }
                    finally { OrganizeRun.Undone -= after; }
                }
                _check(back == 0 && Now() == "a1=a b1=b" && File.Exists(first), "undo in steps: stopped once the later run is back, the asked one is as it was");
                Back("… and goes back the next time", first, 2, 2, 1, "a b");

                New("a", "b");
                first = Rename("a", "a1", "b", "b1");
                Rename("a1", "a2");
                way = OrganizeRun.FindWayBack(first, default);
                using (new FileStream(At("a2"), FileMode.Open, FileAccess.Read, FileShare.Read))
                    back = OrganizeRun.Undo(way, new OrganizeRun.Progress(), default, out problems);
                _check(back == 1 && Now() == "a2=a b" && problems.Count == 1 && File.Exists(first), "undo in steps: a file in use stays, and only that one");
                Back("… and goes back once it is free", first, 1, 1, 2, "a b");

                foreach (bool recorded in new[] { false, true })
                {
                    New("s\\a", "s\\b");
                    first = Move("@t", "s\\a", "s\\b");
                    int count = 0;
                    Action end = () => { if (++count == 2) throw new InvalidOperationException("cut off"); };
                    if (recorded) OrganizeRun.BeforeCopyRecordForTests = end;
                    else OrganizeRun.AfterCopyForTests = end;
                    try { back = OrganizeRun.Undo(OrganizeRun.FindWayBack(first, default), new OrganizeRun.Progress(), default, out problems); }
                    finally { OrganizeRun.BeforeCopyRecordForTests = OrganizeRun.AfterCopyForTests = null; }
                    if (!_twoDrives) continue;   // (nothing is copied within a drive)
                    string now = Now();
                    _check(back == 1 && now.Contains("s\\b") && now.Contains("@t\\a=s\\a"), "undo in steps: cut off at the second of two files from another drive" + (recorded ? ", its copy in place" : "") + " (" + now + ")");
                    if (!recorded) Back("… and the next one goes on", first, 1, 1, 1, "s\\a s\\b");
                }
            }

            /// <summary>Any runs, undone in any order: nothing is ever lost, and in the end every file is where it was, with its dates.</summary>
            internal void AnyOrder(int rounds, bool meddled)
            {
                int undone = 0, stayed = 0;
                string wrong = null;
                for (int round = 0; round < rounds && wrong == null; round++)
                {
                    New();
                    var random = new Random(round + (meddled ? 100000 : 0));
                    string[] roots = { _here, _there };
                    int written = 0;
                    string Any(IReadOnlyList<string> list) => list[random.Next(list.Count)];
                    string Letter() => "abcde"[random.Next(5)].ToString();
                    List<string> AllFiles() => roots.SelectMany(Files).ToList();
                    List<string> AllFolders() => roots.SelectMany(root => Directory.GetDirectories(root, "*", SearchOption.AllDirectories)).ToList();
                    string Held() => string.Join(",", AllFiles().Select(File.ReadAllText).OrderBy(text => text, StringComparer.Ordinal));
                    string Tree() => string.Join("\n", AllFiles().Select(path => (path, info: Info(path))).Select(file => file.path + " " + File.ReadAllText(file.path) + " " + file.info.CreationTime + " " + file.info.LastWriteTime)
                        .OrderBy(line => line, StringComparer.OrdinalIgnoreCase));
                    for (int i = 0; i < 12; i++)
                    {
                        string folder = Any(roots);
                        for (int deep = random.Next(3); deep > 0; deep--) folder = Path.Combine(folder, "FGH"[random.Next(3)].ToString());
                        Directory.CreateDirectory(folder);
                        string file = Path.Combine(folder, Letter());
                        if (!Free(file)) continue;
                        File.WriteAllText(file, "#" + ++written);
                        File.SetLastWriteTimeUtc(file, new DateTime(2020, 1, 1).AddMinutes(random.Next(1000000)));
                        File.SetCreationTimeUtc(file, new DateTime(2019, 1, 1).AddMinutes(random.Next(100000)));
                    }
                    string start = Tree();
                    var runs = new List<string>();
                    for (int run = random.Next(2, 9); run > 0; run--)
                    {
                        var files = AllFiles();
                        var folders = AllFolders();
                        int kind = random.Next(6);
                        string record = null;
                        if (kind < 3)
                        {
                            bool folder = kind == 2 && folders.Count > 0;
                            string from = folder ? Any(folders) : Any(files), to = Path.Combine(Path.GetDirectoryName(from), folder ? "FGHI"[random.Next(4)].ToString() : Letter());
                            string between = Path.Combine(Path.GetDirectoryName(from), "~");
                            if (Free(to)) record = Renamed(from, to);
                            else if (!folder && from != to && File.Exists(to)) record = Renamed(from, between, to, from, between, to);
                        }
                        else
                        {
                            var all = kind == 5 ? files : files.Concat(folders).ToList();
                            string target = folders.Count == 0 || random.Next(4) == 0 ? Path.Combine(Any(roots), "New" + run) : Any(folders);
                            var picked = new[] { Any(all), Any(all) }.Distinct().ToList();
                            bool Across(string path) => path.StartsWith(_there, StringComparison.OrdinalIgnoreCase) != target.StartsWith(_there, StringComparison.OrdinalIgnoreCase);
                            // (folders with nothing in them leave no record when they go to another drive)
                            bool Hollow(string path) => Directory.Exists(path) && new[] { path }.Concat(Directory.GetDirectories(path, "*", SearchOption.AllDirectories)).Any(at => !Directory.EnumerateFileSystemEntries(at).Any());
                            picked.RemoveAll(path => picked.Any(one => one != path && Safety.Holds(one, path)));
                            picked.RemoveAll(path => path == target || Safety.Holds(path, target) || Path.GetDirectoryName(path) == target || Across(path) && Hollow(path));
                            if (picked.Count == 0 || picked.Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count() < picked.Count) continue;
                            record = kind == 5 ? Sorted(target, picked.ToArray()) : Moved(target, !_twoDrives && picked.Any(Across), picked.ToArray());
                        }
                        if (record != null) runs.Add(record);
                    }
                    bool changed = false;
                    var order = runs.OrderBy(record => random.Next()).ToList();
                    foreach (string record in order.Where(File.Exists))
                    {
                        if (meddled && random.Next(2) == 0)   // somebody else edits a file, or writes a new one
                        {
                            string file = Any(AllFiles()), beside = Path.Combine(Path.GetDirectoryName(file), Letter());
                            if (random.Next(2) == 0) File.WriteAllText(file, "#" + ++written);
                            else if (Free(beside)) File.WriteAllText(beside, "#" + ++written);
                            changed = true;
                        }
                        string held = Held();
                        var way = OrganizeRun.FindWayBack(record, default);
                        var progress = new OrganizeRun.Progress();
                        int back = OrganizeRun.Undo(way, progress, default, out var problems);
                        undone += back;
                        if (Held() != held) { wrong = "something was lost"; break; }
                        // (an earlier run undone before this one can have its file back at the name: that one stays)
                        if (!changed && problems.Count > 0 && problems.All(problem => problem.Contains("its old name is now taken")) &&
                            order.TakeWhile(other => other != record).Any(other => runs.IndexOf(other) < runs.IndexOf(record))) { stayed++; changed = true; }
                        if (changed || way.Can == way.Items && problems.Count == 0 && back + progress.AlreadyBack >= way.Items && !File.Exists(record)) continue;
                        wrong = "something stayed: " + Shown(way) + "; " + string.Join("; ", problems);
                        break;
                    }
                    if (wrong == null && !changed && Tree() != start) wrong = "not everything is where it was";
                    if (wrong != null) { wrong += " (round " + round + ")"; break; }
                    Directory.Delete(_here, true);
                    Directory.Delete(_there, true);
                }
                _check(wrong == null && undone > rounds, "undo in steps: any runs in any order" + (meddled ? ", with files edited and written in between: nothing is lost" : " put every file back where it was, with its dates") +
                    $" ({rounds} rounds, {undone:N0} items went back, {stayed} times an earlier file had the name again)" + (wrong == null ? "" : ": " + wrong));
            }
        }

        /// <summary>Finished records take less space, and nobody who reads them can tell.</summary>
        static void Packed(string dir, Action<bool, string> check)
        {
            const int many = 1500;
            Directory.CreateDirectory(dir);
            if (Directory.Exists(OrganizeRun.LogFolder))
                foreach (string old in Directory.GetFiles(OrganizeRun.LogFolder)) File.Delete(old);
            string Name(string what, int i) => Path.Combine(dir, what + " " + i + ".jpg");
            for (int i = 0; i < many; i++) File.WriteAllText(Name("photo", i), "x");
            string file = Renamed(Enumerable.Range(0, many).SelectMany(i => new[] { Name("photo", i), Name("holiday in the mountains", i) }).ToArray());
            string Hash()
            {
                using var stream = File.OpenRead(file);
                using var sha = SHA256.Create();
                return Convert.ToBase64String(sha.ComputeHash(stream));
            }
            static int Pack(TimeSpan rested) => UndoPack.All(rested, () => false);
            string hash = Hash();
            var (size, wrote, made) = (new FileInfo(file).Length, File.GetLastWriteTimeUtc(file), File.GetCreationTimeUtc(file));
            var before = OrganizeRun.ReadHistoryRun(file);
            check(Pack(TimeSpan.FromMinutes(10)) == 0 && UndoPack.OnDisk(file) >= size, "undo records: one written a moment ago stays as it is");
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete))
                check(Pack(TimeSpan.Zero) == 0, "undo records: one in use is left alone");
            File.WriteAllText(file + ".packing", "cut off");
            int packed = Pack(TimeSpan.Zero);
            if (packed == 0 && UndoPack.OnDisk(file) >= size)
            {
                check(Hash() == hash, "undo records: a drive or Windows that cannot pack them keeps them as they are");
                return;
            }
            var after = OrganizeRun.ReadHistoryRun(file);
            check(packed == 1 && UndoPack.OnDisk(file) < size / 3 && Hash() == hash && new FileInfo(file).Length == size && File.GetLastWriteTimeUtc(file) == wrote && File.GetCreationTimeUtc(file) == made,
                $"undo records: a packed one is the same file with the same dates ({size:N0} bytes take {UndoPack.OnDisk(file):N0})");
            check(!File.Exists(file + ".packing") && Directory.GetFiles(OrganizeRun.LogFolder).Length == 1 && Pack(TimeSpan.Zero) == 0, "undo records: nothing is left over, and none is packed twice");
            check(after.Files == many && after.Title == before.Title && after.When == before.When && after.Took == before.Took && OrganizeRun.HistoryBytes() == UndoPack.OnDisk(file),
                "undo records: the action log reads a packed one as before");
            File.WriteAllText(Name("photo", 7), "in the way");
            int back = OrganizeRun.Undo(file, new OrganizeRun.Progress(), default, out var problems);
            check(back == many - 1 && problems.Count == 1 && OrganizeRun.ReadHistoryRun(file).Restored == back && Pack(TimeSpan.Zero) == 1 && OrganizeRun.ReadHistoryRun(file).Restored == back,
                $"undo records: Undo works from a packed one and notes in it what is back ({back}, {problems.Count})");
            File.Delete(Name("photo", 7));
            check(OrganizeRun.Undo(OrganizeRun.FindWayBack(file, default), new OrganizeRun.Progress(), default, out problems) == 1 && problems.Count == 0 &&
                File.Exists(Path.ChangeExtension(file, ".undone")) && Directory.GetFiles(dir, "photo*").Length == many, "undo records: … and the last one goes back too");
        }
    }
}
