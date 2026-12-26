using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.Cli
{
    /// <summary>
    /// Names and places Windows' own path calls change or refuse, with real files: an end of a dot or a space, a
    /// device's name, half an emoji, folders reached through a link, system items and folders with links in them.
    /// Each is moved or renamed as picked, and Undo brings each back under its own name.
    /// </summary>
    static class OddPathFixtures
    {
        public static void Run(string dir, Action<bool, string> check)
        {
            string previous = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Directory.CreateDirectory(dir);
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "data"));
            try
            {
                OtherDrive(Path.Combine(dir, "other drive"), check);
                Renamed(Path.Combine(dir, "renamed"), check);
                Deleted(Path.Combine(dir, "deleted"), check);
                Remembered(check);
                Longest(Path.Combine(dir, "longest"), check);
                Picked(Path.Combine(dir, "picked"), check);
                var disk = VolumeInfo.ForPath(dir);
                foreach (bool across in new[] { false, true })
                {
                    if (disk.Kind != DriveKind.Fixed || !disk.IsNtfs) break;
                    CopyPlan.OtherDriveForTests = across;
                    string at = Path.Combine(dir, across ? "across" : "same"), how = " (across drives: " + across + ")";
                    Twins(Path.Combine(at, "twins"), how, check);
                    Names(Path.Combine(at, "names"), how, check);
                    SystemItems(Path.Combine(at, "system"), how, check);
                    LinksInside(Path.Combine(at, "links"), across, how, check);
                    ThroughLink(Path.Combine(at, "through"), how, check);
                    Nameless(Path.Combine(at, "nameless"), how, check);
                    Substituted(Path.Combine(at, "letter"), across, how, check);
                    if (across) Folders(Path.Combine(at, "folders"), check);
                }
            }
            finally
            {
                CopyPlan.OtherDriveForTests = false;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", previous);
                // (Directory.Delete cannot name some of these files)
                FastDelete.Delete(dir, 1, new FastDelete.Progress(), default);
            }
        }

        static void Put(string path, string text)
        {
            Directory.CreateDirectory(Organizer.Long(Path.GetDirectoryName(path)));
            using var handle = Native.CreateFileW(Organizer.Long(path), 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero);
            if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            using var file = new FileStream(handle, FileAccess.Write);
            file.Write(Encoding.UTF8.GetBytes(text), 0, text.Length);
        }

        /// <summary>Every file below a folder with what is in it. Links are named, not followed; empty folders are left out.</summary>
        static string Tree(string dir)
        {
            var all = new List<string>();
            void Walk(string folder, string name)
            {
                foreach (var item in new DirectoryInfo(Organizer.Long(folder)).EnumerateFileSystemInfos())
                {
                    string path = folder + "\\" + item.Name;
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) all.Add(name + item.Name + " ->");
                    else if ((item.Attributes & FileAttributes.Directory) != 0) Walk(path, name + item.Name + "\\");
                    else all.Add(name + item.Name + "=" + File.ReadAllText(Organizer.Long(path)));
                }
            }
            Walk(dir, "");
            all.Sort(StringComparer.Ordinal);
            return string.Join("|", all);
        }

        static CopyResult Move(string[] paths, string target)
        {
            Directory.CreateDirectory(target);
            // The success case needs children older than the move. A tie without journal evidence
            // must still refuse Undo, as checked separately by CopyFixtures.TransferUndo.
            if (paths.Any(p => Directory.Exists(Organizer.Long(p)))) System.Threading.Thread.Sleep(20);
            return CopyRun.Run(CopyPlan.Make(paths, target, CopyClash.Skip, 4, default, null, move: true),
                new CopyOptions { Move = true, RecordUndo = true }, default);
        }

        static int Undo(CopyResult moved, out List<string> problems)
        {
            problems = null;
            return moved.UndoKey == null ? -1 :
                OrganizeRun.Undo(Path.Combine(OrganizeRun.LogFolder, moved.UndoKey + ".log"), new OrganizeRun.Progress(), default, out problems);
        }

        /// <summary>Moves the items, and has everything back as it was after Undo.</summary>
        static void ThereAndBack(string root, string[] paths, string target, string there, string what, Action<bool, string> check)
        {
            string before = Tree(root);
            var moved = Move(paths, target);
            string after = Tree(target);
            int back = Undo(moved, out var problems);
            check(moved.Failed == 0 && after == there && back > 0 && problems.Count == 0 && Tree(root) == before,
                what + " (" + back + " back" + (problems?.Count > 0 ? ", " + problems[0] : "") + ")");
        }

        static void Twins(string root, string how, Action<bool, string> check)
        {
            string from = Path.Combine(root, "from");
            foreach (string name in new[] { "file", "file.", "file ", @"folder\x", @"folder.\x" }) Put(from + "\\" + name, "[" + name + "]");
            ThereAndBack(root, new[] { from + @"\file.", from + @"\folder." }, Path.Combine(root, "to"), @"file.=[file.]|folder.\x=[folder.\x]",
                "a picked name that ends in a dot is moved itself, never the one without the dot beside it" + how, check);
            ThereAndBack(root, new[] { from + @"\file ", from + @"\folder.\x" }, Path.Combine(root, "to 2"), @"file =[file ]|x=[folder.\x]",
                "... nor for an end of a space, or for a file in such a folder" + how, check);
        }

        static void Longest(string root, Action<bool, string> check)
        {
            string from = Path.Combine(root, "from"), to = Path.Combine(root, "to"), name = new string('n', 246) + "\U0001F600aaa.txt", folder = new string('f', 255);
            Put(Path.Combine(from, name), "new");
            Put(Path.Combine(to, name), "old");
            var kept = CopyRun.Run(CopyPlan.Make(new[] { Path.Combine(from, name) }, to, CopyClash.KeepBoth, 4, default, null), new CopyOptions(), default);
            string left = CopyPlan.CopyName(to, name, isFolder: false), shown = CopyPlan.CopyName(to, folder, isFolder: true);
            check(kept.Failed == 0 && Tree(to) == new string('n', 246) + " (2).txt=new|" + name + "=old" && left == new string('n', 246) + " (3).txt" && shown == new string('f', 251) + " (2)",
                "a name as long as Windows takes makes room for the number when both files are kept (" + kept.Failed + " failed)");
        }

        static void Names(string root, string how, Action<bool, string> check)
        {
            string from = Path.Combine(root, "from");
            var names = new[] { "nul", "a\uD83D.txt", "\uDE00b.txt", "\U0001F600.txt", "plain.txt" };
            foreach (string name in names) Put(from + "\\" + name, "text");
            ThereAndBack(root, names.Select(name => from + "\\" + name).ToArray(), Path.Combine(root, "to"),
                string.Join("|", names.Select(name => name + "=text").OrderBy(x => x, StringComparer.Ordinal)),
                "a device's name and half an emoji are moved and come back with everything moved beside them" + how, check);
        }

        static void SystemItems(string root, string how, Action<bool, string> check)
        {
            string from = Path.Combine(root, "from"), icon = Path.Combine(from, "own icon");
            Put(Path.Combine(icon, "desktop.ini"), "ini");
            Put(Path.Combine(from, "desktop.ini"), "loose");
            foreach (string file in new[] { Path.Combine(icon, "desktop.ini"), Path.Combine(from, "desktop.ini") })
                File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.System);
            File.SetAttributes(icon, FileAttributes.Directory | FileAttributes.System);
            ThereAndBack(root, new[] { icon, Path.Combine(from, "desktop.ini") }, Path.Combine(root, "to"), @"desktop.ini=loose|own icon\desktop.ini=ini",
                "a folder with an icon of its own and a desktop.ini come back" + how, check);
        }

        static void LinksInside(string root, bool across, string how, Action<bool, string> check)
        {
            string outside = Path.Combine(root, "outside"), folder = Path.Combine(root, @"from\folder");
            Put(Path.Combine(outside, "kept.txt"), "kept");
            Put(Path.Combine(folder, "in.txt"), "in");
            Fixtures.Junction(Path.Combine(folder, "out"), outside);
            Fixtures.Junction(Path.Combine(folder, "round"), folder);
            // (between drives the links themselves stay in the original folder)
            ThereAndBack(root, new[] { folder }, Path.Combine(root, "to"), @"folder\in.txt=in" + (across ? "" : @"|folder\out ->|folder\round ->"),
                "a folder with links in it comes back, and what they lead to stays where it is" + how, check);
        }

        static void ThroughLink(string root, string how, Action<bool, string> check)
        {
            string real = Path.Combine(root, "real"), link = Path.Combine(root, "link"), other = Path.Combine(root, "other");
            Put(Path.Combine(real, "a.txt"), "a");
            Put(Path.Combine(real, @"folder\b.txt"), "b");
            Put(Path.Combine(other, "c.txt"), "c");
            Put(Path.Combine(other, @"deep\d.txt"), "d");
            Fixtures.Junction(link, real);
            bool refused = false;
            try { FileErasure.ReviewUnlessFolder(Path.Combine(link, "a.txt")); }
            catch (IOException) { refused = true; }
            check(refused && FileErasure.Review(Path.Combine(real, "a.txt")).Same(FileErasure.ReviewUnlessFolder(Path.Combine(real, "a.txt"))),
                "Delete accepts the original file and refuses the same file through a junction" + how);
            ThereAndBack(root, new[] { Path.Combine(link, "a.txt"), Path.Combine(link, "folder") }, Path.Combine(root, "to"), @"a.txt=a|folder\b.txt=b",
                "what was moved out of a folder reached through a link comes back" + how, check);
            ThereAndBack(root, new[] { Path.Combine(other, "c.txt"), Path.Combine(other, "deep") }, link, @"a.txt=a|c.txt=c|deep\d.txt=d|folder\b.txt=b",
                "... and what was moved into one" + how, check);
        }

        static void Nameless(string root, string how, Action<bool, string> check)
        {
            string from = Path.Combine(root, "from");
            foreach (string name in new[] { "...", " ", @"beside.txt", @"sub\also.txt" }) Put(from + "\\" + name, "[" + name + "]");
            ThereAndBack(root, new[] { from + @"\...", from + @"\ " }, Path.Combine(root, "to"), " =[ ]|...=[...]",
                "a name of nothing but dots or spaces is moved itself, never the folder it is in" + how, check);
            foreach (string name in new[] { @"folders\...\x", @"folders\ \y", @"folders\z" }) Put(from + "\\" + name, "[" + name + "]");
            ThereAndBack(root, new[] { from + @"\folders\...", from + @"\folders\ " }, Path.Combine(root, "to 2"), @" \y=[folders\ \y]|...\x=[folders\...\x]",
                "... nor for a folder of that name" + how, check);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DefineDosDeviceW(uint flags, string letter, string path);

        /// <summary>A whole "subst" letter is moved: its root ends in a slash, and the folder behind it is gone when nothing stays.</summary>
        static void Substituted(string root, bool across, string how, Action<bool, string> check)
        {
            const uint Remove = 2, Exactly = 4, Quietly = 8;
            var taken = Environment.GetLogicalDrives();
            char letter = Enumerable.Range('M', 14).Select(c => (char)c).LastOrDefault(c => !taken.Contains(c + @":\"));
            if (letter == 0) return;
            foreach (bool stays in new[] { true, false })
            {
                string at = Path.Combine(root, stays ? "part" : "whole"), real = Path.Combine(at, "real"), to = Path.Combine(at, "to");
                foreach (string name in new[] { "a.txt", @"folder\b.txt", @"folder\deep\c.txt" }) Put(real + "\\" + name, name);
                if (stays)
                {
                    Put(Path.Combine(real, "stays.txt"), "mine");
                    Put(Path.Combine(to, letter + @"\stays.txt"), "theirs");
                }
                if (!DefineDosDeviceW(Quietly, letter + ":", real)) return;
                try
                {
                    string before = Tree(real);
                    var moved = Move(new[] { letter + @":\" }, to);
                    string left = Directory.Exists(real) ? Tree(real) : "";
                    int back = Undo(moved, out var problems);
                    check(left == (stays ? "stays.txt=mine" : "") && back > 0 && problems.Count == 0 && Tree(real) == before && !Directory.Exists(real + "folder"),
                        "a whole letter that stands for a folder is moved and comes back into that folder, something staying: " + stays + how +
                        " (" + back + " back" + (problems?.Count > 0 ? ", " + problems[0] : "") + ", left " + left + ")");
                }
                finally { DefineDosDeviceW(Remove | Exactly | Quietly, letter + ":", real); }
            }
        }

        /// <summary>A link to a folder on another drive, where the folder for temporary files is on one.</summary>
        static void OtherDrive(string root, Action<bool, string> check)
        {
            VolumeInfo here = VolumeInfo.ForPath(root), there = VolumeInfo.ForPath(Path.GetTempPath());
            if (there.Root == here.Root || there.Kind != DriveKind.Fixed || !there.IsNtfs || here.Kind != DriveKind.Fixed || !here.IsNtfs) return;
            string far = Path.Combine(Path.GetTempPath(), "SpaceTide-link-" + Guid.NewGuid().ToString("N")), link = Path.Combine(root, "link");
            try
            {
                Put(Path.Combine(far, "a.txt"), "a");
                Put(Path.Combine(far, @"folder\b.txt"), "b");
                Directory.CreateDirectory(root);
                Fixtures.Junction(link, far);
                string before = Tree(far);
                foreach (string to in new[] { Path.Combine(root, "to"), Path.Combine(far, "to") })
                {
                    var moved = Move(new[] { Path.Combine(link, "a.txt"), Path.Combine(link, "folder") }, to);
                    string after = Tree(to);
                    int back = Undo(moved, out var problems);
                    check(moved.Failed == 0 && after == @"a.txt=a|folder\b.txt=b" && back > 0 && problems.Count == 0 && Tree(far) == before,
                        "what was moved out of a link to another drive comes back there, moved to " + (to.StartsWith(far) ? "that" : "this") + " drive (" + back + " back" + (problems?.Count > 0 ? ", " + problems[0] : "") + ")");
                }
            }
            finally { FastDelete.Delete(far, 1, new FastDelete.Progress(), default); }
        }

        /// <summary>Between drives the folders are made anew at both ends.</summary>
        static void Folders(string root, Action<bool, string> check)
        {
            string icon = Path.Combine(root, @"from\own icon"), to = Path.Combine(root, "to"), kept = Path.Combine(to, "kept");
            Put(Path.Combine(icon, "desktop.ini"), "ini");
            Put(Path.Combine(icon, @"in\doc.txt"), "doc");
            Directory.CreateDirectory(Path.Combine(icon, @"empty\deeper"));
            Directory.CreateDirectory(kept);
            Directory.CreateDirectory(Path.Combine(root, @"from\kept"));
            Put(Path.Combine(root, @"from\kept\k.txt"), "k");
            var date = new DateTime(2020, 5, 6, 7, 8, 10, DateTimeKind.Utc);
            string[] all = { icon, Path.Combine(icon, "in"), Path.Combine(icon, "empty"), Path.Combine(icon, @"empty\deeper") };
            foreach (string folder in all)
            {
                Directory.SetCreationTimeUtc(folder, date.AddDays(-1));
                Directory.SetLastWriteTimeUtc(folder, date);
            }
            File.SetAttributes(icon, FileAttributes.Directory | FileAttributes.ReadOnly);
            var moved = Move(new[] { icon, Path.Combine(root, @"from\kept") }, to);
            bool gone = moved.Failed == 0 && !Directory.Exists(icon);
            int back = Undo(moved, out var problems);
            check(gone && back == 3 && problems.Count == 0 && all.All(Directory.Exists) &&
                all.All(folder => Directory.GetLastWriteTimeUtc(folder) == date && Directory.GetCreationTimeUtc(folder) == date.AddDays(-1)) &&
                (File.GetAttributes(icon) & FileAttributes.ReadOnly) != 0,
                "between drives folders come back with their dates, their looks and the empty ones in them (" + back + " back" + (problems?.Count > 0 ? ", " + problems[0] : "") + ", " +
                string.Join(", ", all.Select(folder => Path.GetFileName(folder) + " " + (Directory.Exists(folder) ? Directory.GetLastWriteTimeUtc(folder).ToString("s") : "missing"))) + ")");
            check(!Directory.Exists(Path.Combine(to, "own icon")) && Directory.Exists(kept),
                "... and nothing is left of them where they were, but a folder that was there before stays");
            foreach (string folder in all) if (Directory.Exists(folder)) File.SetAttributes(folder, FileAttributes.Directory);
        }

        static void Deleted(string root, Action<bool, string> check)
        {
            var odd = new[] { "nul", "file.", "file ", @"folder.\x" };
            foreach (string name in odd.Concat(new[] { "file", @"folder\x" })) Put(root + "\\" + name, name);
            using (var writer = new FileErasure.Writer(FileErasure.Method.Delete, 1))
                foreach (string name in odd) writer.Remove(FileErasure.Review(root + "\\" + name), default);
            check(Tree(root) == @"file=file|folder\x=folder\x", "Delete takes a file called nul or with a dot or a space at an end by exactly that name (" + Tree(root) + ")");

            Put(root + @"\folder.\deep \z", "z");
            string before = Tree(root);
            var folder = FileErasure.ReviewFolder(root + @"\folder.");
            string seen = Tree(root);
            using (var writer = new FileErasure.Writer(FileErasure.Method.Delete, 1))
                FileErasure.RemoveFolder(folder, writer, new FastDelete.Progress(), default, out _);
            check(before.Contains(@"folder.\deep \z=z") && seen == before && Tree(root) == @"file=file|folder\x=folder\x",
                "... and a folder with a dot at its end with all that is in it, never the one without the dot (" + Tree(root) + ")");

            var why = new List<string>();
            foreach (string name in new[] { "nul", new string('n', 255) })
            {
                Put(root + "\\" + name, "kept");
                ShellRecycle.Run(new[] { root + "\\" + name }, IntPtr.Zero, null, failed: (path, reason) => why.Add(reason));
            }
            check(why.Count == 2 && why.All(ShellRecycle.OnlyForGood) && Tree(root).Split('|').Length == 4,
                "a name the Recycle Bin never takes is said to be one that can only be deleted permanently (" + string.Join(" / ", why) + ")");
        }

        /// <summary>What the "Add files or folders" window makes of a path that is dropped, typed or pasted.</summary>
        static void Picked(string root, Action<bool, string> check)
        {
            foreach (string name in new[] { "report", "report.", "report ", @"folder\x", @"folder.\y", "..." }) Put(root + "\\" + name, name);
            foreach (var (given, path, folder) in new[]
            {
                (root + @"\report.", root + @"\report.", false), (root + @"\report ", root + @"\report ", false), (root + @"\report", root + @"\report", false),
                (root + @"\folder.", root + @"\folder.", true), (root + @"\folder.\y", root + @"\folder.\y", false), (root + @"\...", root + @"\...", false),
                ("  \"" + root + "\\folder\\\" ", root + @"\folder", true), (root.Replace('\\', '/') + "/folder/../report", root + @"\report", false),
            })
            {
                var got = UI.Views.FindFilesDialog.Inspect(given);
                check(got.Path == path && got.Folder == folder, "Add takes the item that was given: \"" + Path.GetFileName(path.TrimEnd('.', ' ')) + "\" (" + got.Path + ")");
            }
            foreach (var (folder, file) in new[] { ("folder.", "y"), ("folder", "x") })
            {
                var tree = Core.Scanning.ScanEngine.Scan(new Core.Scanning.ScanOptions { Path = root + "\\" + folder }, new Core.Scanning.ScanProgress(), default);
                check(tree.RootPath == root + "\\" + folder && tree.Files[tree.Root] == 1 && tree.FindByPath(root + "\\" + folder + "\\" + file) > 0,
                    "a scan of \"" + folder + "\" reads that folder and not the one beside it (" + tree.RootPath + ")");
            }
        }

        static void Remembered(Action<bool, string> check)
        {
            string path = "X:\\folder\\a\uD83D.txt", file;
            using (var history = new FileHistory("Explore"))
            {
                history.Record(FileHistory.Recycled, path, 5);
                file = history.LogFile;
            }
            var items = FileHistory.RecycledItems(file);
            check(items.Count == 1 && items[0].Path == path && FileHistory.ReadRemoval(file, default).First == path && LogItems.Parse(File.ReadAllLines(file)[1], false).Path == path,
                "a recycled file with half an emoji in its name is written down exactly, so Undo finds it in the bin");
            FileHistory.NoteRestored(file, new List<(string Path, long Size)> { (path, 5) });
            check(FileHistory.RecycledItems(file).Count == 0, "... and once back, it is not looked for again");
        }

        static void Renamed(string root, Action<bool, string> check)
        {
            RenameList List(params string[] paths) => RenameList.Empty.Plus(paths, int.MaxValue, out _, true).Refresh(p => null, p => null, default, null);
            string half = Path.Combine(root, "half"), real = Path.Combine(root, "real"), link = Path.Combine(root, "link");
            Put(half + "\\a\uD83D.txt", "one");
            string before = Tree(half);
            string log = RenameRun.Apply(RenamePlan.Make(List(half + "\\a\uD83D.txt"), new[] { new Rule(RuleKind.Name) { Text = "x" } }, ClashMode.Skip),
                "Half an emoji", new OrganizeRun.Progress(), default);
            string named = Tree(half);
            int back = log == null ? -1 : OrganizeRun.Undo(log, new OrganizeRun.Progress(), default, out _);
            check(named == "x.txt=one" && back == 1 && Tree(half) == before, "rename: a name with half an emoji in it comes back exactly");

            Put(Path.Combine(real, @"folder\b.txt"), "b");
            Fixtures.Junction(link, real);
            before = Tree(real);
            var plan = RenamePlan.Make(List(Path.Combine(link, "folder")), new[] { new Rule(RuleKind.Name) { Text = "new" } }, ClashMode.Skip);
            log = RenameRun.Apply(plan, "Through a link", new OrganizeRun.Progress(), default);
            named = Tree(real);
            back = log == null ? -1 : OrganizeRun.Undo(log, new OrganizeRun.Progress(), default, out _);
            check(plan.State[0] == FileState.Renamed && named == @"new\b.txt=b" && back == 1 && Tree(real) == before,
                "rename: a folder in a folder reached through a link is renamed and comes back (" + (plan.Note[0] ?? "done") + ")");

            plan = RenamePlan.Make(List(Path.Combine(link, "folder")), new[] { new Rule(RuleKind.Name) { Text = "new" } }, ClashMode.Skip);
            log = RenameRun.Apply(plan, "A program's folder", new OrganizeRun.Progress(), default, Safety.RenameFolderCheck(new[] { (Path.Combine(real, "folder"), "Game") }));
            check(log == null && plan.State[0] == FileState.Failed && plan.Note[0] == string.Format(SafetyReasons.Installation, "Game") && Tree(real) == before,
                "rename: a program's folder keeps its name through a link too (" + (plan.Note[0] ?? "done") + ")");
        }
    }
}
