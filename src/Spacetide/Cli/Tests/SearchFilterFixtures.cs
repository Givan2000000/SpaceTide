using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// What Search finds when it is asked more than words - a size, a date, a kind, a folder, not this, either of these
    /// (<c>NameSearch.Filters.cs</c>): each against the same question asked of every entry of the made-up drive one at
    /// a time, in the plainest way there is.
    /// </summary>
    static class SearchFilterFixtures
    {
        /// <summary>--find and --export on a folder of a few files made here: what is listed, and what the files hold.</summary>
        static void CommandLine(string dir, Action<bool, string> check)
        {
            string inner = System.IO.Path.Combine(dir, "Trip", "Day 1");
            System.IO.Directory.CreateDirectory(inner);
            void Make(string path, int bytes) => System.IO.File.WriteAllBytes(path, new byte[bytes]);
            Make(System.IO.Path.Combine(dir, "notes.txt"), 10);
            Make(System.IO.Path.Combine(dir, "Trip", "plan, final.txt"), 3000);
            Make(System.IO.Path.Combine(inner, "IMG_0001.jpg"), 200000);
            Make(System.IO.Path.Combine(inner, "IMG_0002.jpg"), 300000);
            Make(System.IO.Path.Combine(inner, "clip.mp4"), 500000);
            System.IO.File.SetLastWriteTime(System.IO.Path.Combine(inner, "clip.mp4"), new DateTime(2018, 3, 5));
            bool Listed(string folder, string query, params string[] names) =>
                FindFilesDialog.ListedNames(folder, query).SequenceEqual(names);
            check(Listed(dir, "folder:", "Trip") && Listed(dir, "file:", "notes.txt") && Listed(dir, "size:empty") &&
                Listed(inner, "date:2018", "clip.mp4") && Listed(inner, @"path:Trip\DayX") &&
                Listed(inner, "size:>250kb /^IMG/", "IMG_0002.jpg") && Listed(inner, "pic: size:<250kb /^img/", "IMG_0001.jpg") && Listed(inner, "date:2018 /p/", "clip.mp4"),
                "the Add picker checks kind, size, modified date and path before a scan, including size with a pattern");
            check(Listed(dir, "/^Trip$/", "Trip") && Listed(dir, "size:>=0 /^Trip$/") && Listed(dir, "size:>=0 /^notes/", "notes.txt"),
                "a folder of unknown size matches its name alone, but cannot satisfy a size test");
            var walked = new List<PlaceFinder.Found>();
            var finder = new PlaceFinder(new[] { dir }, new NameSearch.Query("day trip clip"), NameSearch.Kind.All);
            var either = new PlaceFinder(new[] { dir }, new NameSearch.Query("trip|day|clip"), NameSearch.Kind.All);
            System.Threading.Tasks.Task.Run(() => finder.Walk((some, _) => walked.AddRange(some), default)).Wait();
            bool all = walked.Count == 0;   // (every word has to be in the one name)
            System.Threading.Tasks.Task.Run(() => either.Walk((some, _) => walked.AddRange(some), default)).Wait();
            check(all && walked.Select(one => one.Name).SequenceEqual(new[] { "Trip", "Day 1", "clip.mp4" }) && either.Total == 3 && walked[2].Size == 500000 && walked[0].Size == -1,
                "folders without a scan are gone through level by level, so what is near the top comes first");
            string[] Paths(string text) => UI.Controls.PickFrame.PathsIn(text);
            check(Paths("Photos") == null && Paths("Photos 2019; D:\\Films") == null && Paths("C") == null && Paths("C:").Single() == "C:\\" && Paths("D:\\Photos").Single() == "D:\\Photos" &&
                Paths("\"D:\\My photos\"\r\n\\\\server\\share").Length == 2, "only whole paths are taken for paths, never a word");
            string notes = System.IO.Path.Combine(dir, "notes.txt");
            System.IO.File.SetAttributes(notes, System.IO.FileAttributes.Hidden);
            var hidden = Spacetide.Core.Organize.Organizer.FilesIn(dir, true, "is:hidden", 10, out _, default);
            check(Listed(dir, "is:hidden", "notes.txt") && Listed(dir, "!is:hidden", "Trip") &&
                hidden.Count == 1 && hidden[0].Path == notes, "the picker and Move and sort use attributes from the folder listing");
            string[] Lines(string file) => System.IO.File.ReadAllLines(file);

            var said = new StringBuilder();
            check(FindFiles.Find(said, "is:hidden ext:txt", dir, 0, null, NameSearch.Kind.Files, Spacetide.Core.Scanning.ScanMethod.Enumerate) &&
                said.ToString().Contains("notes.txt") && !said.ToString().Contains("final.txt"), "--find filters the scan by attribute and extension together");
            said.Clear();
            bool found = FindFiles.Find(said, "*.jpg|*.mp4 size:>250kb", dir, 0, null, NameSearch.Kind.All, Spacetide.Core.Scanning.ScanMethod.Enumerate);
            string table = said.ToString();
            check(found && table.Contains("IMG_0002.jpg") && table.Contains("clip.mp4") && !table.Contains("IMG_0001.jpg") && !table.Contains("notes.txt") && table.Contains("2 found") &&
                  table.IndexOf("clip.mp4", StringComparison.Ordinal) < table.IndexOf("IMG_0002.jpg", StringComparison.Ordinal),
                "--find lists what Search would find below a folder, the largest of equal matches first (*.jpg|*.mp4 size:>250kb: the two over 250 KB)");
            string csv = System.IO.Path.Combine(dir, "found.csv");
            said.Clear();
            bool written = FindFiles.Find(said, "trip\\ file:", dir, 0, csv, NameSearch.Kind.All, Spacetide.Core.Scanning.ScanMethod.Enumerate);
            var rows = written ? Lines(csv) : new string[0];
            check(written && rows.Length == 5 && rows[0].StartsWith("Path,Size (bytes)") && rows.Any(r => r.StartsWith("\"" + System.IO.Path.Combine(dir, "Trip", "plan, final.txt") + "\",3000,")) &&
                  rows.Count(r => r.Contains(".jpg,")) == 2 && said.ToString().Contains("4 found"),
                "--find --csv writes every match to a file, a name with a comma in quotes (the four files below Trip)");
            said.Clear();
            check(!FindFiles.Find(said, "size:huge", dir, 0, null, NameSearch.Kind.All, Spacetide.Core.Scanning.ScanMethod.Enumerate) && said.ToString().Contains("size:>1gb") &&
                  !FindFiles.Find(said, "", dir, 0, null, NameSearch.Kind.All, Spacetide.Core.Scanning.ScanMethod.Enumerate) && said.ToString().Contains("--find needs"),
                "--find says what a filter needs, and what to write when nothing is asked");
            string folders = System.IO.Path.Combine(dir, "folders.csv"), files = System.IO.Path.Combine(dir, "files.csv");
            said.Clear();
            bool exported = FindFiles.Export(said, folders, dir, false, Spacetide.Core.Scanning.ScanMethod.Enumerate) && FindFiles.Export(said, files, dir, true, Spacetide.Core.Scanning.ScanMethod.Enumerate);
            var folderRows = exported ? Lines(folders) : new string[0];
            var fileRows = exported ? Lines(files) : new string[0];
            // (the two files written just before are in the folder too by the time it is listed again)
            check(exported && folderRows.Length == 4 && folderRows[1].StartsWith(dir + ",") && folderRows.Any(r => r.StartsWith(inner + ",1000000,")) &&
                  fileRows.Length >= 6 && fileRows.Count(r => r.Contains("\\Trip\\")) == 4 && !FindFiles.Export(said, null, dir, false, Spacetide.Core.Scanning.ScanMethod.Enumerate) &&
                  !FindFiles.Export(said, dir, null, false, Spacetide.Core.Scanning.ScanMethod.Enumerate) && !FindFiles.Export(said, @"C:\", null, false, Spacetide.Core.Scanning.ScanMethod.Enumerate),
                $"--export writes every folder with its sizes, or with --files every file ({folderRows.Length - 1} folders, {fileRows.Length - 1} files); a folder given as the file is refused");
        }

        /// <summary>Names that came from a Mac have an e and an accent where Windows writes one letter: what is typed finds both.</summary>
        static void Accents(string dir, Action<bool, string> check)
        {
            const string one = "Caf\u00e9 one.txt", mac = "Cafe\u0301 mac.txt", plain = "Cafe plain.txt", russian = "\u0438\u0306od.txt", korean = "\u1112\u1161\u11ab.txt";
            string trip = System.IO.Path.Combine(dir, "E\u0301te\u0301");
            System.IO.Directory.CreateDirectory(trip);
            foreach (string name in new[] { one, mac, plain, russian, korean }) System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name), "x");
            System.IO.File.WriteAllText(System.IO.Path.Combine(trip, "beach.txt"), "x");
            var tree = Spacetide.Core.Scanning.ScanEngine.Scan(new Spacetide.Core.Scanning.ScanOptions { Path = dir, Method = Spacetide.Core.Scanning.ScanMethod.Enumerate },
                new Spacetide.Core.Scanning.ScanProgress(), System.Threading.CancellationToken.None);
            var wrong = new List<string>();
            void Finds(string typed, params string[] names)
            {
                var q = new NameSearch.Query(typed);
                var want = names.OrderBy(name => name, StringComparer.Ordinal).ToArray();
                void Same(string where, IEnumerable<string> found)
                {
                    var got = found.OrderBy(name => name, StringComparer.Ordinal).ToArray();
                    if (!got.SequenceEqual(want)) wrong.Add($"{where} \"{typed}\": {string.Join(", ", got)}");
                }
                Same("scan", NameSearch.Find(tree, q, NameSearch.Kind.Files, 100, out _).Select(tree.GetName));
                Same("largest", LargestFilesView.Collect(tree, tree.Root, 0, (0, long.MaxValue), q, default, out _, out _).Select(tree.GetName));
                Same("rows", new[] { one, mac, plain, russian, korean }.Select(name => System.IO.Path.Combine(dir, name)).Concat(new[] { System.IO.Path.Combine(trip, "beach.txt") })
                    .Where(path => NameSearch.Matches(new NameSearch.Row { Name = System.IO.Path.GetFileName(path), Folder = System.IO.Path.GetDirectoryName(path) }, q)).Select(System.IO.Path.GetFileName));
            }
            Finds("caf\u00e9", one, mac);
            Finds("CAFE\u0301", one, mac);
            Finds("\"caf\u00e9 m\"", mac);
            Finds("cafe", mac, plain);
            Finds("caf !\u00e9", plain);
            Finds("caf !\u00e9|one", one, plain);
            Finds("caf !e\u0301|mac", mac, plain);
            Finds("!path:\u00e9t\u00e9|plain", one, mac, plain, russian, korean);
            Finds("path:\u00e9t\u00e9 /beach/", "beach.txt");
            Finds("!path:\u00e9t\u00e9 /beach/", Array.Empty<string>());
            Finds("beach !path:\u00e9t\u00e9", Array.Empty<string>());
            Finds("caf\u00e9*", one, mac);
            Finds("caf\u00e9|plain", one, mac, plain);
            Finds("doc:caf\u00e9", one, mac);
            Finds("\u0439od", russian);
            Finds("\ud55c", korean);
            Finds("path:\u00e9t\u00e9", "beach.txt");
            Finds("caf\u00e9 \ud83c", Array.Empty<string>());
            check(wrong.Count == 0, "a letter with an accent is found however a name has it stored, in a scan, in Largest files and in a list" + (wrong.Count == 0 ? "" : " - not: " + string.Join("; ", wrong)));
            var typedOne = new NameSearch.Query("caf\u00e9");
            var marks = NameSearch.Marks(mac, typedOne);
            check(marks.Count == 1 && marks[0].Start == 0 && marks[0].Length == 5 && NameSearch.Marks(one, typedOne).Single().Length == 4, "and marked with its accent");
            check(NameSearch.Rank(one.ToCharArray(), 0, one.Length, typedOne.EveryForm) == 1, "a name that begins with it still comes first");
            foreach (string name in new[] { mac, russian, korean }) System.IO.File.Delete(System.IO.Path.Combine(dir, name));
            System.IO.Directory.Delete(trip, true);
            var usual = Spacetide.Core.Scanning.ScanEngine.Scan(new Spacetide.Core.Scanning.ScanOptions { Path = dir, Method = Spacetide.Core.Scanning.ScanMethod.Enumerate },
                new Spacetide.Core.Scanning.ScanProgress(), System.Threading.CancellationToken.None);
            check(ReferenceEquals(typedOne.For(usual), typedOne) && !ReferenceEquals(typedOne.For(tree), typedOne), "a scan without such names is searched as before");
        }

        public static void Run(StringBuilder sb, string dir, Action<bool, string> check)
        {
            SearchBatches(check);
            SecondNames(check);
            var sizes = new UI.Controls.SizePicker();
            var duplicates = new UI.Controls.SizePicker(minimumOnly: true);
            sizes.SetPresetForTest(UI.Controls.SizePicker.Megabyte);
            check(sizes.TryRange(out long min, out long max) && duplicates.TryRange(out long threshold, out _) &&
                min == threshold && min == 1048576 && max == long.MaxValue,
                "size picker: Delete's 1 MB preset and Duplicate files share the same threshold");
            sizes.SetCustomForTest(UI.Controls.SizePicker.Comparison.Between, "170", "172");
            check(sizes.TryRange(out min, out max) && min == 170 && max == 172, "size picker: custom ranges include both bounds");
            sizes.SetCustomForTest(UI.Controls.SizePicker.Comparison.Exactly, "171");
            check(sizes.TryRange(out min, out max) && min == 171 && max == 171, "size picker: Exactly matches one byte count");
            sizes.SetCustomForTest(UI.Controls.SizePicker.Comparison.Between, "172", "170");
            check(!sizes.TryRange(out _, out _), "size picker: a reversed range is rejected");
            check(UI.Controls.SizePicker.TryBounds(UI.Controls.SizePicker.Comparison.AtLeast, "1,5", 1024, "", 1, out min, out _) &&
                min == 1536, "size picker: a decimal amount is converted using the selected unit");
            CommandLine(dir, check);
            Accents(System.IO.Path.Combine(dir, "Accents"), check);
            Attributes(check);
            ScopedSearchAndLookup(check);
            MemoryFilesApart(check);
            KeptScopes(check);
            DrivesAskedOnce(check);
            var paths = new[] { @"X:\one file.txt", null, @"x:\two.txt", @"Y:\nested\more\", @"Y:\", @"\\host\share\" };
            string Lines(params string[] items) => string.Join(Environment.NewLine, items);
            check(PathCopy.Format(paths, PathCopy.Form.Full) == Lines(paths[0], paths[2], paths[3], paths[4], paths[5]) &&
                  PathCopy.Format(paths.Take(3), PathCopy.Form.Quoted) == Lines("\"X:\\one file.txt\"", "\"x:\\two.txt\"") &&
                  PathCopy.Format(paths, PathCopy.Form.Name) == Lines("one file.txt", "two.txt", "more", paths[4], paths[5]) &&
                  PathCopy.Format(paths, PathCopy.Form.Parent) == Lines(@"X:\", @"Y:\nested", paths[4], paths[5]),
                  "copy paths preserves order and drive and share roots, quotes each selection and deduplicates parents");
            RefinedRootSearch(check);
            RepeatedCaptureSpans(check);
            RegexEdits(check);
            Rows(check);
            FastRegexSpans(check);
            UnicodeRegexScopes(check);
            LimitedFolderOrder(check);
            LongLists(check);
            BroadSearch(check);
            SearchOrder(check);
            CombinedPaths(check);
            sb.AppendLine("-- search: sizes, dates, kinds, folders, not, either --");
            var t = DemoTree.Make(DateTime.Now);
            var reach = t.Reachable();
            var metric = t.MetricArray;
            // every entry a search goes through, asked one at a time
            List<int> Plain(Func<int, bool> ok) => Enumerable.Range(0, t.Count)
                .Where(n => reach[n] && n != t.Root && (t.Flags[n] & NodeFlags.Virtual) == 0 && ok(n)).ToList();
            string Name(int n) => t.GetName(n);
            bool Has(string text, string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
            // an entry's path the long way: its folder's path, a backslash, its name
            string Whole(int n)
            {
                string folder = t.GetPath(t.Parent[n]);
                return (folder.EndsWith("\\") ? folder : folder + "\\") + Name(n);
            }
            void Same(string query, Func<int, bool> ok, string what, bool some = true)
            {
                var q = new NameSearch.Query(query);
                var found = NameSearch.Find(t, q, NameSearch.Kind.All, int.MaxValue, out int total);
                var plain = Plain(ok);
                check(q.Problem == null && total == plain.Count && (total > 0 || !some) && new HashSet<int>(found).SetEquals(plain),
                    $"{query}  finds {what} ({total:N0} found, {plain.Count:N0} asked one at a time)" + (q.Problem != null ? " - " + q.Problem : ""));
            }

            const long KB = 1L << 10, MB = 1L << 20, GB = 1L << 30;
            Same("size:>1gb", n => metric[n] > GB, "what is larger than 1 GB");
            Same("size:10mb..50mb", n => metric[n] >= 10 * MB && metric[n] <= 50 * MB, "what is 10 to 50 MB");
            Same(@"video: size:>1mb /\d/", n => FileTypes.Of(t, n) == FileCategory.Video && metric[n] > MB && Name(n).Any(char.IsDigit), "videos above 1 MB by an expression");
            Same(@"folder: /s$/", n => t.IsDir(n) && Name(n).EndsWith("s", StringComparison.OrdinalIgnoreCase), "folders by an expression");
            Same("size:<=4kb file:", n => metric[n] <= 4 * KB && !t.IsDir(n), "files of 4 KB or less");
            Same("size:1.5gb", n => metric[n] >= 3 * GB / 2, "what is 1.5 GB or more");
            Same("ext:mp4;mkv", n => Name(n).EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) || Name(n).EndsWith(".mkv", StringComparison.OrdinalIgnoreCase), "names that end in .mp4 or .mkv");
            Same("video:", n => FileTypes.Of(t, n) == FileCategory.Video, "every video");
            Same("video: !*.mp4", n => FileTypes.Of(t, n) == FileCategory.Video && !Name(n).EndsWith(".mp4", StringComparison.OrdinalIgnoreCase), "videos that are not MP4");
            Same("pic: size:>1mb", n => FileTypes.Of(t, n) == FileCategory.Images && metric[n] > MB, "pictures over 1 MB", some: false);
            Same("steam|ubuntu", n => Has(Name(n), "steam") || Has(Name(n), "ubuntu"), "names with either word");
            Same("steam | ubuntu disk", n => (Has(Name(n), "steam") || Has(Name(n), "ubuntu")) && Has(Name(n), "disk"), "either word, and another", some: false);
            Same("a !e", n => Has(Name(n), "a") && !Has(Name(n), "e"), "names with a and without e");
            Same("folder:a", n => t.IsDir(n) && Has(Name(n), "a"), "folders with a in the name");
            Same("path:steam", n => Has(Whole(n), "steam"), "everything with steam anywhere in its path");
            var dated = new NameSearch.Query("date:7days path:steam");
            var initial = dated.MemoFor(t);
            var later = dated.WithoutPathCache();
            check(later.Extra[0][0].Min == dated.Extra[0][0].Min && later.Extra[0][0].Min > 0 &&
                  !ReferenceEquals(initial, later.MemoFor(t)),
                "later pages retain the original relative date cutoff and use a separate path cache");
            Same("steam\\", n => Has(Whole(n), "steam\\"), "everything below a folder whose name ends in steam");
            Same("!path:steam *.dll", n => !Has(Whole(n), "steam") && Name(n).EndsWith(".dll", StringComparison.OrdinalIgnoreCase), "DLLs that are not below steam", some: false);
            Same("steam\\ size:>100mb", n => Has(Whole(n), "steam\\") && metric[n] > 100 * MB, "what is over 100 MB below steam", some: false);
            // a folder and the start of a name in it, and a pattern for the names in a folder: taken from the drive itself
            int deep = Plain(n => !t.IsDir(n) && t.Parent[n] != t.Root && Name(n).Length > 3 && Name(n).IndexOf('.') > 0).First();
            string folderName = Name(t.Parent[deep]), start = Name(deep).Substring(0, 3), ext = Name(deep).Substring(Name(deep).LastIndexOf('.'));
            string quoted = folderName.IndexOf(' ') >= 0 ? "\"" + folderName + "\\" + start + "\"" : folderName + "\\" + start;
            Same(quoted, n => Has(Whole(n), folderName + "\\" + start), "what is in that folder and starts so, or lies below a folder that does");
            string pattern = (folderName.IndexOf(' ') >= 0 ? "\"" + folderName + "\\*" + ext + "\"" : folderName + "\\*" + ext);
            Same(pattern, n => t.Parent[n] != t.Root && Has(t.GetPath(t.Parent[n]) + "\\", folderName + "\\") && t.GetPath(t.Parent[n]).EndsWith(folderName, StringComparison.OrdinalIgnoreCase) &&
                               Name(n).EndsWith(ext, StringComparison.OrdinalIgnoreCase), "the names in that folder that end so");
            // wildcards behind a filter, as in a pattern that stands alone: for a whole name
            bool Like(string text, string pattern) => System.Text.RegularExpressions.Regex.IsMatch(text, "^" + pattern + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
            string Quoted(string query) => query.IndexOf(' ') >= 0 ? "\"" + query + "\"" : query;
            string above = Name(t.Parent[t.Parent[deep]]).TrimEnd('\\'), begins = above.Substring(0, Math.Min(3, above.Length));
            Same("file:*" + ext, n => !t.IsDir(n) && Like(Name(n), ".*" + System.Text.RegularExpressions.Regex.Escape(ext)), "files that end so");
            Same("video:*.mp4", n => FileTypes.Of(t, n) == FileCategory.Video && Like(Name(n), @".*\.mp4"), "videos that end in .mp4");
            Same("folder:s*", n => t.IsDir(n) && Like(Name(n), "s.*"), "folders whose name starts with s");
            Same("folder:????", n => t.IsDir(n) && Name(n).Length == 4, "folders with a name of four letters");
            Same("!folder:* !file:*a*", n => !t.IsDir(n) && !Has(Name(n), "a"), "files without an a, asked the other way round");
            Same("path:s*m", n => Whole(n).Split('\\').Any(p => Like(p, "s.*m")), "everything in a folder whose whole name is s...m, and what is named so itself", some: false);
            Same(Quoted("path:" + folderName.Substring(0, 2) + "*"), n => Whole(n).Split('\\').Any(p => p.StartsWith(folderName.Substring(0, 2), StringComparison.OrdinalIgnoreCase)),
                "everything in a folder whose name starts so, and what starts so itself");
            Same(Quoted(begins + "*\\" + folderName + "\\"), n => Like(Whole(n), ".*" + System.Text.RegularExpressions.Regex.Escape(begins) + @".*\\" + System.Text.RegularExpressions.Regex.Escape(folderName) + @"\\.*"),
                "everything below that folder, wherever it lies below one whose name holds the start of the other");
            Same(Quoted(t.RootPath.TrimEnd('\\') + "\\*\\" + folderName + "\\*" + ext), n => Like(t.GetPath(t.Parent[n]), System.Text.RegularExpressions.Regex.Escape(t.RootPath.TrimEnd('\\')) + @"\\.*\\" + System.Text.RegularExpressions.Regex.Escape(folderName)) &&
                                                                                                     Like(Name(n), ".*" + System.Text.RegularExpressions.Regex.Escape(ext)),
                "the names that end so in that folder, by a path with wildcards", some: false);
            long year = new DateTime(DateTime.Now.Year, 1, 1, 0, 0, 0, DateTimeKind.Local).ToFileTimeUtc();
            // (a year of the western calendar; RegionFixtures has the others)
            RegionFixtures.In("en-US", () =>
            {
                Same("date:thisyear", n => t.Modified[n] >= year, "what was changed this year", some: false);
                return true;
            });
            Same("date:<" + DateTime.Now.Year, n => t.Modified[n] > 0 && t.Modified[n] < year, "what was last changed before this year", some: false);
            long week = DateTime.Now.AddDays(-7).ToFileTimeUtc();
            var recent = NameSearch.Find(t, new NameSearch.Query("date:7days"), NameSearch.Kind.All, int.MaxValue, out int recentTotal);
            // (the clock moved between the two: an entry changed in that moment may be on either side)
            check(recent.All(n => t.Modified[n] >= week) && Math.Abs(recentTotal - Plain(n => t.Modified[n] >= week).Count) <= 1, $"date:7days  finds what was changed in the last seven days ({recentTotal:N0})");

            // the stretches of time, by a clock that stands still
            var now = new DateTime(2026, 3, 18, 15, 30, 0, DateTimeKind.Local);
            long At(int y, int m, int d, int h = 0, int min = 0) => new DateTime(y, m, d, h, min, 0, DateTimeKind.Local).ToFileTimeUtc();
            bool Time(string v, long from, long to) => NameSearch.DateRange(v, now, out long a, out long b) && a == from && b == to;
            check(Time("2024-03-10", At(2024, 3, 10), At(2024, 3, 11) - 1) &&
                  Time("2024-11-03", At(2024, 11, 3), At(2024, 11, 4) - 1),
                "calendar searches run from one local midnight to the next, including days with a daylight saving change");
            check(Time("today", At(2026, 3, 18), At(2026, 3, 19) - 1) && Time("yesterday", At(2026, 3, 17), At(2026, 3, 18) - 1) && RegionFixtures.In("en-US", () =>
                  Time("thismonth", At(2026, 3, 1), At(2026, 4, 1) - 1) && Time("lastmonth", At(2026, 2, 1), At(2026, 3, 1) - 1) &&
                  Time("thisyear", At(2026, 1, 1), At(2027, 1, 1) - 1) && Time("lastyear", At(2025, 1, 1), At(2026, 1, 1) - 1)),
                "today, yesterday, thismonth, lastmonth, thisyear and lastyear are whole days, months and years of this PC's clock");
            check(Time("2024", At(2024, 1, 1), At(2025, 1, 1) - 1) && Time("2024-06", At(2024, 6, 1), At(2024, 7, 1) - 1) && Time("2024-06-30", At(2024, 6, 30), At(2024, 7, 1) - 1) &&
                  Time("2024/02", At(2024, 2, 1), At(2024, 3, 1) - 1) && Time("2023..2024-06", At(2023, 1, 1), At(2024, 7, 1) - 1),
                "a year, a month or a day as written (2024, 2024-06, 2024-06-30), and from one to another (2023..2024-06)");
            check(Time(">2024", At(2025, 1, 1), long.MaxValue) && Time(">=2024", At(2024, 1, 1), long.MaxValue) && Time("<2024-06", 1, At(2024, 6, 1) - 1) && Time("<=2024-06", 1, At(2024, 7, 1) - 1),
                "after, from, before and up to a stretch of time (> >= < <=)");
            long soon = At(2026, 3, 18, 15, 35);   // (the five minutes another clock may be ahead)
            check(Time("7days", At(2026, 3, 11, 15, 30), soon) && Time("last2weeks", At(2026, 3, 4, 15, 30), soon) && Time("6months", At(2025, 9, 18, 15, 30), soon) &&
                  Time("1year", At(2025, 3, 18, 15, 30), soon) && Time("3hours", At(2026, 3, 18, 12, 30), soon) && Time("<1year", 1, At(2025, 3, 18, 15, 30) - 1) &&
                  Time(">=7days", At(2026, 3, 11, 15, 30), long.MaxValue),
                "7days, last2weeks, 6months, 1year, 3hours reach back from now, without what is dated in the future; <1year is what is older than that");
            // the next nights in which this PC's clocks go forward and back (none where they never change)
            var zone = TimeZoneInfo.Local;
            var hours = new List<DateTime>();
            for (var h = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc); h.Year == 2026; h = h.AddHours(1))
                if (zone.GetUtcOffset(h) != zone.GetUtcOffset(h.AddHours(-1))) hours.Add(h);
            bool HoursBack(DateTime utc, int n) => NameSearch.DateRange(n + "hours", utc.ToLocalTime(), out long a, out long b) &&
                a == utc.AddHours(-n).ToFileTimeUtc() && b == (utc + Format.ClockError).ToFileTimeUtc();
            check(hours.All(h => Enumerable.Range(1, 4).All(n => HoursBack(h.AddMinutes(30), n) && HoursBack(h.AddMinutes(90), n))) && HoursBack(now.ToUniversalTime(), 3),
                $"1hours to 4hours reach that many hours back, also just after the clocks changed ({hours.Count} changes a year here)");
            bool NoTime(string v) => !NameSearch.DateRange(v, now, out _, out _);
            check(NoTime("") && NoTime("soon") && NoTime("2024-13") && NoTime("2024-02-30") && NoTime("24") && NoTime(">7days") && NoTime("2025..2024") && NoTime("99999years"),
                "what is no time is not read as one (soon, 2024-13, 2024-02-30, 24, >7days, 2025..2024)");

            bool Bytes(string v, long from, long to) => NameSearch.SizeRange(v, out long a, out long b) && a == from && b == to;
            check(Bytes(">1gb", GB + 1, long.MaxValue) && Bytes(">=1gb", GB, long.MaxValue) && Bytes("<500kb", 0, 500 * KB - 1) && Bytes("<=500 KB", 0, 500 * KB) &&
                  Bytes("10mb..50mb", 10 * MB, 50 * MB) && Bytes("1,5g", 3 * GB / 2, long.MaxValue) && Bytes("2048", 2048, long.MaxValue) && Bytes("empty", 0, 0) && Bytes("2t", 2L << 40, long.MaxValue),
                "sizes as written: >1gb, >=1gb, <500kb, <=500 KB, 10mb..50mb, 1,5g, 2048 (bytes), empty, 2t - 1 KB is 1,024 bytes");
            bool NoSize(string v) => !NameSearch.SizeRange(v, out _, out _);
            check(Bytes("1.1kb", 1127, long.MaxValue) && Bytes(">=1.1kb", 1127, long.MaxValue) &&
                Bytes("<1.1kb", 0, 1126) && Bytes("<0.1", 0, 0) && Bytes("1.1kb..1.2kb", 1127, 1228) &&
                NoSize("=1.1kb") && NoSize("1.1..1.9") && NoSize(">9223372036854775807"),
                "fractional byte limits agree with the custom size picker and exclude impossible ranges");
            check(NoSize("") && NoSize("big") && NoSize("10xb") && NoSize("50mb..10mb") && NoSize(">") && NoSize("<0") && NoSize("99999999999tb"),
                "what is no size is not read as one (big, 10xb, 50mb..10mb, <0)");

            // a filter that cannot be read says so, in words, and finds nothing; a drive letter is no filter
            string Said(string query)
            {
                var q = new NameSearch.Query(query);
                NameSearch.Find(t, q, NameSearch.Kind.All, 10, out int n);
                return n == 0 && !q.IsEmpty && !q.HasFilters ? q.Problem ?? "" : "found " + n;
            }
            check(Said("colour:red").Contains("no \"colour:\" filter") && Said("colour:red").Contains("size:") && Said("size:big").Contains("size:>1gb") && Said("date:soon a").Contains("date:today") &&
                  Said("dm:soon").Contains("dm:today") && Said("ext:").Contains("ext:mp4") && Said("path:").Contains("path:"),
                "a filter that cannot be read says what it needs: " + Said("colour:red") + " / " + Said("size:big") + " / " + Said("dm:soon"));
            check(new NameSearch.Query("c:\\").Problem == null && new NameSearch.Query("C:").Problem == null && new NameSearch.Query("\"a:b\"").Problem == null &&
                  new NameSearch.Query("!").IsEmpty && new NameSearch.Query("|").IsEmpty && new NameSearch.Query(" | ! \"\" ").IsEmpty && !new NameSearch.Query("size:>1").IsEmpty,
                "a drive letter (C:, c:\\) and what stands in quotes are no filters; a lone ! or | asks nothing");

            // on names alone: quotes, not, either - and what cannot be known from a name is taken to hold
            bool In(string name, string query) => NameSearch.Matches(name.ToCharArray(), 0, name.Length, new NameSearch.Query(query));
            check(In("My cat.jpg", "\"my cat\"") && !In("cat my.jpg", "\"my cat\"") && In("cat my.jpg", "my cat") && In("My cat.jpg", "\"my cat\" jpg") && !In("My cat.jpg", "\"my cat\" png"),
                "\"two words\" are found together, in that order, with the space");
            check(In("dog.jpg", "!cat") && !In("cat.jpg", "!cat") && In("!cat.jpg", "\"!cat\"") && !In("cat.jpg", "\"!cat\"") && In("a.txt", "!*.jpg") && !In("a.jpg", "!*.jpg") && !In("a b.txt", "!\"a b\""),
                "!word leaves out what has it; a name that starts with ! is found in quotes");
            check(In("cat.jpg", "cat|dog") && In("dog.jpg", "cat|dog") && !In("cow.jpg", "cat|dog") && In("dog.png", "cat|dog *.png|*.gif") && !In("dog.jpg", "cat|dog *.png|*.gif") && In("a.gif", "*.png | *.gif") &&
                  In("x.mkv", "ext:mp4|ext:mkv") && In("x.MP4", "ext:.mp4,mkv") && !In("x.mp4x", "ext:mp4") && !In("mp4", "ext:mp4") && In("clip.mkv", "video:") && In("clip.mkv", "video:cl") && !In("clip.mkv", "video:x") && !In("clip.txt", "video:"),
                "a|b is either, with or without spaces around the |; ext: and video: are told from the name");
            check(In("clip.mkv", "kind:video") && !In("clip.txt", "kind:video") && In("clip.mkv", "Type:Video") && In("a.pdf", "type:pdf") && In("a.jpg", "kind:png,jpg") &&
                  !In("a.pdf", "!type:pdf") && Said("kind:").Contains("no \"kind:\" filter"),
                "kind: and type: take a kind (kind:video) or an ending (type:pdf)");
            check(In("a.mp4", "size:>1gb a") && In("a.mp4", "!size:>1gb a") && !In("b.mp4", "size:>1gb a") && In("a.mp4", "date:today") && In("a.mp4", "path:nowhere") && In("a.mp4", "folder:"),
                "asked of a name alone, a size, a date or a folder is taken to hold (the list marks what the name shows)");

            // a file of a folder just listed, with what the listing said (the filter of Move and sort)
            long when = At(2026, 3, 10);
            bool Listed(string query, string name = "holiday.mp4", long size = 2 * MB, string folder = @"C:\Users\Kim\Downloads") =>
                NameSearch.Matches(name.ToCharArray(), 0, name.Length, new NameSearch.Query(query), size, when, folder);
            check(Listed("size:=2mb") && !Listed("size:=2mb", size: 2 * MB + 1) &&
                Listed(@"size:1mb..3mb /^holiday\.(mp4|mkv)$/") && !Listed(@"size:<1mb /^holiday\.mp4$/") &&
                !Listed(@"size:=2mb /^other/"), "exact sizes and inclusive ranges combine with full name expressions");
            check(Listed(@"video: date:2026-03 path:downloads /^holi/") && !Listed(@"pic: /^holi/") && !Listed(@"date:2025 /^holi/") && !Listed(@"path:windows /^holi/") && Listed(@"!pic: /^holi/") &&
                Listed(@"  size:>1mb   /y\.mp4$/  ") && NameSearch.ExpressionAt("trip /^holi/") == 0 && NameSearch.ExpressionAt("video: trip /a/") == 0 && NameSearch.ExpressionAt("/a b/") == 0 &&
                NameSearch.ExpressionAt("video: /a /b/") == 7 && !new NameSearch.Query("trip /^holi/").IsRegex && new NameSearch.Query("nosuch:7 /a/").Problem != null && new NameSearch.Query("video: /(/").Problem != null,
                "any filters can stand before an expression, and nothing else can");
            check(Listed("size:>1mb") && !Listed("size:>1gb") && Listed("!size:>1gb") && Listed("date:2026-03") && !Listed("date:2025") && Listed("file:") && !Listed("folder:") &&
                  Listed("downloads\\") && Listed("downloads\\hol") && !Listed("downloads\\day") && Listed("downloads\\*.mp4") && !Listed("downloads\\*.mkv") && Listed("kim\\") && !Listed("documents\\") &&
                  Listed("path:users") && Listed("path:holiday") && !Listed("path:windows") && Listed("c:\\users") && !Listed("d:\\"),
                "a file of a folder just listed is asked the same, by what the listing says: its size, its date and its folder");
            check(Listed("file:*.mp4") && !Listed("file:*.mkv") && !Listed("file:holi*y") && Listed("video:hol*") && !Listed("folder:*") && Listed("path:down*") && !Listed("path:own*") &&
                  Listed("path:hol*") && Listed("users\\*\\") && Listed("users\\*\\hol") && Listed("us*\\downloads\\") && Listed("us*\\downloads\\*.mp4") && !Listed("us*\\downloads\\*.mkv") &&
                  !Listed("us*\\documents\\") && !Listed("us*\\kim\\hol"),
                "... and wildcards behind file:, a kind and path:, or in the folders of a path");

            // a filter clicked in the guide joins what is typed, and takes the place of another one of its sort
            string Joined(string typed, string filter) => UI.Views.SearchGuide.Joined(typed, filter);
            check(Joined("", "size:>1gb") == "size:>1gb" && Joined("report", "size:>1gb") == "report size:>1gb" && Joined("report size:<5kb", "size:>1gb") == "report size:>1gb" &&
                  Joined("file: report", "folder:") == "folder: report" && Joined("video:|pic: a", "doc:|zip:|exe:|code:") == "doc:|zip:|exe:|code: a" && Joined("video: a", "size:1gb") == "video: a size:1gb" &&
                  Joined("a is:hidden", "is:hidden") == "a is:hidden" && Joined("is:hidden", "is:system") == "is:hidden is:system" && Joined("!size:>1gb", "size:1gb") == "!size:>1gb size:1gb",
                "a filter of the guide joins what is typed; another size or kind gives way to it");

            // what the list marks: the words that are there, of either side of a |; nothing of what a ! leaves out
            string Marked(string name, string query) => string.Join(" ", NameSearch.Marks(name, new NameSearch.Query(query)).Select(m => name.Substring(m.Start, m.Length)));
            check(In("*draft.txt", "*.txt") && In("a*bc", "a*") && In("a*bc", "a*?c") && !In("a*bc", "a*?d") &&
                Marked("*draft.txt", "*.txt") == ".txt" && Marked("a*bc", "a*") == "a" && Marked("a*bc", "a*?c") == "a bc",
                "a star in a name cannot turn a wildcard into a literal or highlight the wildcard itself");
            check(Marked("My cat.jpg", "cat|dog") == "cat" && Marked("dog and cat.jpg", "cat|dog") == "dog cat" && Marked("My cat.jpg", "!dog cat") == "cat" && Marked("My cat.jpg", "!cat") == "" &&
                  Marked("My cat.jpg", "size:>1 cat") == "cat" && Marked("clip one.mkv", "video:clip") == "clip" && Marked("My cat.jpg", "\"my cat\"") == "My cat" && Marked("a.jpg", "*.jpg|*.png") == ".jpg" &&
                  Marked("clip one.mkv", "video:*.mkv") == ".mkv" && Marked("clip one.mkv", "file:clip*") == "clip",
                "the list marks the words that are in the name: " + Marked("dog and cat.jpg", "cat|dog") + " / " + Marked("My cat.jpg", "\"my cat\""));

            // the order of what was found is the order it had: the best match first, then the largest
            var best = NameSearch.Find(t, new NameSearch.Query("steam size:>0"), NameSearch.Kind.All, 5, out _);
            var bestPlain = NameSearch.Find(t, new NameSearch.Query("steam"), NameSearch.Kind.All, int.MaxValue, out _).Where(n => metric[n] > 0).Take(5).ToList();
            check(best.Count > 0 && best.SequenceEqual(bestPlain), "with a filter, the best match still comes first");
        }

        /// <summary>A file with several names (hard links) is found by each of them, wherever it is looked for.  Its space is counted once,
        /// and what asks for a size finds it at that name alone: the others are no empty files.</summary>
        static void SecondNames(Action<bool, string> check)
        {
            const int others = 9000;   // (enough for the fast loop over the names)
            var b = new TreeBuilder(others + 8, others * 16, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory), system = b.AddNode(root, "System", NodeFlags.Directory), store = b.AddNode(root, "Store", NodeFlags.Directory);
            int counted = b.AddNode(system, "notepad.exe", NodeFlags.HardLink), second = b.AddNode(store, "notepad.exe", NodeFlags.LinkDuplicate);
            int empty = b.AddNode(store, "notepad empty.txt", NodeFlags.None);
            b.Size[counted] = b.Alloc[counted] = 4096;
            for (int i = 0; i < others; i++)
            {
                int node = b.AddNode(root, "Page " + i + ".txt", NodeFlags.None);
                b.Size[node] = b.Alloc[node] = 100;
            }
            var tree = FileTree.Build(b, root, @"X:\");
            string Found(string text, bool managed, NameSearch.FolderScope scope = null)
            {
                var hits = NameSearch.FindIn(tree, scope, new NameSearch.Query(text) { ManagedOnly = managed }, NameSearch.Kind.Files, 100, out int total);
                return total + ": " + string.Join(", ", hits.Select(n => n == counted ? "counted" : n == second ? "second" : n == empty ? "empty" : "other").OrderBy(name => name));
            }
            foreach (bool managed in new[] { false, true })
            {
                string loop = managed ? " (one by one)" : "";
                foreach (string text in new[] { "notepad exe", "notepad.exe", "note*.exe", "*pad.exe", "/^note.*exe$/", "path:X: notepad.exe" })
                    check(Found(text, managed) == "2: counted, second", $"\"{text}\" finds a file under both of its names{loop}: {Found(text, managed)}");
                check(Found("notepad.exe", managed, NameSearch.FolderScope.Below(tree, store)) == "1: second", $"a search in the folder of a file's second name finds it there{loop}");
                foreach (var (text, wanted) in new[] { ("notepad size:>1kb", "1: counted"), ("notepad size:<1kb", "1: empty"), ("notepad size:empty", "1: empty"), ("notepad !size:empty", "1: counted"),
                    ("notepad !size:>1kb", "1: empty"), ("notepad ext:exe|size:empty", "3: counted, empty, second") })
                    check(Found(text, managed) == wanted, $"\"{text}\" goes by the name a file's space is counted at{loop}: {Found(text, managed)}");
            }
            var small = UI.Views.ToolFileSource.BySize(tree, null, 0, 10, default);
            var below = UI.Views.ToolFileSource.BySize(tree, NameSearch.FolderScope.Below(tree, store), 0, 10, default);
            check(Found("notepad", false, small) == "1: empty" && Found("notepad", false, below) == "1: empty", "nor does the size filter of a list take a second name for an empty file");
            var weighed = UI.Views.SearchView.Weigh(tree, new List<int> { counted, second }, default);
            check(weighed.Files == 2 && weighed.Bytes == 4096, $"both names count, and the file's size once ({weighed.Files}, {weighed.Bytes})");
        }

        static void SearchBatches(Action<bool, string> check)
        {
            const int count = 8293; // Two full batches and a tail, below the word cache threshold.
            var b = new TreeBuilder(count + 1, count * 32, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            var mask = new bool[count + 1];
            string[] samples = { "report", "myReport", "REPORT FINAL", "myreport report", "e4report",
                "012345678901234report", "0123456789012345report", "a_report.doc", "myréport",
                "caféReport", "Αθήνα report", "写真.MP4", "IMG_202305.mp4", "img_20xx05", "*.mp4",
                new string('x', 250) + "report", "e", "e.e", "E2", "eÉg", "report2.txt", "é_report", "写真 report",
                "*draft.mp4", "e*report", "*写真.MP4", "*other report", "report*more", "report*report", "r*port",
                "report" + new string('e', 249) };
            for (int i = 0; i < count; i++)
            {
                NodeFlags flags = i % 29 == 0 ? NodeFlags.Virtual : i % 17 == 0 ? NodeFlags.LinkDuplicate :
                    i % 7 == 0 ? NodeFlags.Directory : NodeFlags.None;
                int node = b.AddNode(root, samples[i % samples.Length], flags);
                b.Size[node] = b.Alloc[node] = i + 1;
                mask[node] = i % 3 != 0;
            }
            var tree = FileTree.Build(b, root, @"X:\");
            bool same = true, accelerated = false;
            foreach (string text in new[] { "e", "report", "REPORT final", "report !*.txt", "report size:>1kb",
                "*.mp4", "img_20??05*", "*?port", "e*", "xx", "0123", "_", "zzz", "É", "写真",
                "É report", "e report", "caf?report*", "*?report", "*report*", "*report*.txt",
                "r*port", "report?*txt", "??report", "é*report*", "写真*report", "*report* !*.txt",
                "*e*", "r*p*rt", "*e?*t", "**", "r**t", "report*.txt", "*repo*?t*" })
            foreach (var kind in new[] { NameSearch.Kind.All, NameSearch.Kind.Files, NameSearch.Kind.Folders })
            {
                var order = kind == NameSearch.Kind.Files ? NameSearch.Order.Size : NameSearch.Order.Best;
                var within = kind == NameSearch.Kind.All ? null : mask;
                var q = new NameSearch.Query(text);
                var actual = NameSearch.Find(tree, q, kind, count, out int hits, order: order, within: within);
                accelerated |= q.UsedNative;
                if ((text == "*report*" || text == "r*p*rt") && NativeAcceleration.HasExport("SearchPatterns"))
                    same &= q.UsedNative;
                var reference = new NameSearch.Query(text) { ManagedOnly = true };
                var expected = NameSearch.Find(tree, reference, kind, count, out int total, order: order, within: within);
                same &= hits == total && actual.SequenceEqual(expected);
            }
            check(same && (!NativeAcceleration.Expected || accelerated),
                "batched search matches every managed result in order across scopes, flags, wildcards, long and Unicode names");
            var bits = new uint[(count >> 5) + 1];
            for (int i = 0; i <= count; i++) if (mask[i]) bits[i >> 5] |= 1u << i;
            var scoped = new NameSearch.Query("é report");
            var matches = NameSearch.FindIn(tree, new NameSearch.FolderScope { Bits = bits }, scoped,
                NameSearch.Kind.Files, count, out int scopedCount);
            var plain = NameSearch.Find(tree, new NameSearch.Query("é report") { ManagedOnly = true },
                NameSearch.Kind.Files, count, out int plainCount, within: mask);
            check(scopedCount > 0 && scopedCount == plainCount && matches.SequenceEqual(plain) &&
                (!NativeAcceleration.Expected || scoped.UsedNative),
                $"a later required word filters only the selected scope ({scopedCount} and {plainCount}, native {scoped.UsedNative})");
            foreach (string pattern in new[] { "report", "rep", "*report*", "r*port", "*?port", "*report*.txt", "é report" })
            foreach (int limit in new[] { 0, 17, int.MaxValue })
            {
                var q = new NameSearch.Query(pattern);
                var top = LargestFilesView.Collect(tree, root, 0, (0, long.MaxValue), q, default,
                    out long bytes, out int matched, limit);
                var reference = LargestFilesView.Collect(tree, root, 0, (0, long.MaxValue),
                    new NameSearch.Query(pattern) { ManagedOnly = true }, default, out long totalBytes, out int all, limit);
                check(matched > 0 && matched == all && bytes == totalBytes && top.SequenceEqual(reference) &&
                    (!NativeAcceleration.Expected || q.UsedNative), $"Largest files preserves names and totals for {pattern} with limit {limit}");
            }
        }

        static void Attributes(Action<bool, string> check)
        {
            var b = new TreeBuilder(12, 160, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            int folder = b.AddNode(root, "Downloads", NodeFlags.Hidden | NodeFlags.Directory);
            int config = b.AddNode(folder, ".config", NodeFlags.Hidden | NodeFlags.ReadOnly);
            int image = b.AddNode(folder, "写真.jpg", NodeFlags.Offline);
            int archive = b.AddNode(folder, "data.vhd", NodeFlags.Sparse);
            int text = b.AddNode(folder, "README", NodeFlags.Compressed);
            int secret = b.AddNode(folder, ".notes.txt", NodeFlags.Encrypted);
            int system = b.AddNode(root, "system.bin", NodeFlags.System);
            b.Size[archive] = b.Alloc[archive] = 1L << 30;
            var tree = FileTree.Build(b, root, @"X:\");
            void Finds(string query, params int[] expected)
            {
                var q = new NameSearch.Query(query);
                var hits = NameSearch.Find(tree, q, NameSearch.Kind.All, 100, out int total);
                check(q.Problem == null && total == expected.Length && new HashSet<int>(hits).SetEquals(expected),
                    query + " matches the expected scan entries");
            }
            Finds("is:hidden", folder, config);
            Finds("IS:READONLY file:", config);
            Finds("is:noext", config, text);
            Finds("is:noext !is:hidden", text);
            Finds("is:offline|is:encrypted", image, secret);
            Finds("is:system", system);
            Finds("is:compressed", text);
            Finds("is:sparse size:=1gb", archive);
            Finds("*.jpg !is:offline");
            check(new NameSearch.Query("is:").Problem?.Contains("is:hidden") == true &&
                new NameSearch.Query("!is:unknown").Problem?.Contains("is:noext") == true, "invalid attributes explain the supported choices");
        }

        static void BroadSearch(Action<bool, string> check)
        {
            const int count = 100_003;
            var b = new TreeBuilder(count + 3, count * 15, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            int a = b.AddNode(root, "first", NodeFlags.Directory);
            int z = b.AddNode(root, "last", NodeFlags.Directory);
            for (int i = 0; i < count; i++)
            {
                int id = b.AddNode(i % 2 == 0 ? a : z, (i % 3 == 0 ? "日本" : "") + "item" + i, NodeFlags.None);
                b.Size[id] = b.Alloc[id] = 1 + i * 71 % count;
                b.Modified[id] = 1 + i * 23 % count;
            }
            // A preview owns these columns after the builder has released its other buffers.
            var t = FileTree.Build(b, root, @"X:\", preferFileBacked: false);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            check(t.GetName(3) == "日本item0" && t.GetName(4) == "item1" && t.Parent[4] == z && t.Modified[4] == 24 &&
                t.Files[root] == count, "large live previews retain both name buffers, parents and timestamps");

            var query = new NameSearch.Query("item");
            foreach (NameSearch.Order order in Enum.GetValues(typeof(NameSearch.Order)))
            foreach (bool descending in new[] { false, true })
            {
                List<int> Find(int limit, out int total) =>
                    NameSearch.Find(t, query, NameSearch.Kind.Files, limit, out total, order: order, descending: descending);
                var all = Find(int.MaxValue, out int found);
                bool same = found == count && all.Count == count;
                foreach (int limit in new[] { 0, 1, 333, 2048, 4097 })
                {
                    var page = Find(limit, out int total);
                    same &= total == count && page.SequenceEqual(all.Take(limit));
                }
                check(same, $"broad search counts and pages agree with full {order} ordering, descending={descending}");
            }

            // Equal sizes keep scan order across workers, even at a page boundary.
            for (int id = 3; id < t.Count; id++) t.Alloc[id] = id % 7;
            var expected = Enumerable.Range(3, count).OrderByDescending(id => t.Alloc[id]).ToList();
            foreach (int limit in new[] { 0, 1, 1000, int.MaxValue })
            {
                var top = UI.Views.LargestFilesView.Collect(t, root, 0, (0, long.MaxValue), query,
                    default, out long bytes, out int matched, limit);
                check(top.SequenceEqual(expected.Take(limit)) && matched == count && bytes == expected.Sum(id => t.Alloc[id]),
                    $"Largest files preserves ties, counts and bytes with a limit of {limit}");
            }

            // Cross several worker boundaries and both compact size encodings.
            // The folder also has gaps from unselected siblings and a removed file.
            for (int id = 3; id < t.Count; id++)
            {
                long value = id % 13 == 0 ? (1L << 43) + id % 5 : id % 11 == 0 ? 1L << 36 : (id % 7) * 4096L;
                t.Alloc[id] = value;
            }
            // Exercise both compact encodings and the overflow table in the complete search
            // order. Ties may exchange places, but every file and every size must be present.
            foreach (bool descending in new[] { false, true })
            {
                var all = NameSearch.Find(t, query, NameSearch.Kind.Files, int.MaxValue, out int found,
                    order: NameSearch.Order.Size, descending: descending);
                var sizes = Enumerable.Range(3, count).Select(id => t.Alloc[id]).OrderBy(size => size);
                check(found == count && all.Count == count && all.Distinct().Count() == count &&
                    all.Select(id => t.Alloc[id]).SequenceEqual(descending ? sizes.Reverse() : sizes),
                    $"complete search includes all mixed 64-bit sizes, descending={descending}");
            }
            t.Remove(32769);
            foreach (int scope in new[] { root, a })
            {
                var live = t.Descendants(scope).Where(n => !t.IsDir(n) && t.Modified[n] >= 20001)
                    .OrderByDescending(n => t.Alloc[n]).ThenBy(n => n).ToArray();
                long totalBytes = live.Sum(n => t.Alloc[n]);
                foreach (int limit in new[] { 1, 100, 257, 2000, int.MaxValue })
                {
                    var files = LargestFilesView.Collect(t, scope, 0, (20001, long.MaxValue), query,
                        default, out long bytes, out int matched, limit);
                    check(files.SequenceEqual(live.Take(limit)) && matched == live.Length && bytes == totalBytes,
                        $"Largest files keeps scan order and full totals for mixed 64-bit sizes under {scope} with limit {limit}");
                }
            }

            // The full list uses unsigned keys, the first few signed ones.
            long[] values = { long.MaxValue, 1L << 56, 4096, 0, -1, long.MinValue };
            for (int id = 3; id < t.Count; id++)
            {
                t.Alloc[id] = values[id % values.Length];
                t.Modified[id] = values[(id / 3) % values.Length];
            }
            foreach (var order in new[] { NameSearch.Order.Size, NameSearch.Order.Changed })
            {
                long Key(int id) => order == NameSearch.Order.Size ? t.Alloc[id] : t.Modified[id];
                var first = NameSearch.Find(t, query, NameSearch.Kind.Files, 500, out int total, order: order, descending: false);
                var all = NameSearch.Find(t, query, NameSearch.Kind.Files, int.MaxValue, out int found, order: order, descending: false);
                var wanted = Enumerable.Range(3, count).Where(id => id != 32769);
                check(found == count - 1 && total == found && first.Count == 500 && all.OrderBy(id => id).SequenceEqual(wanted) &&
                    all.Select(Key).SequenceEqual(wanted.Select(Key).OrderBy(v => v)) && first.Select(Key).SequenceEqual(all.Take(500).Select(Key)),
                    $"the first and remaining results agree for signed 64-bit {order} values");
            }
        }

        static void SearchOrder(Action<bool, string> check)
        {
            const int count = ParallelSort.Min + 117;
            string[] prefixes = { "item", "ITem", "日本item", "Éitem", "ëItem", "😀Item", "x item", "ITEM0", "item00" };
            var b = new TreeBuilder(count + 6, count * 24, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            var dirs = new[] { "Data", "data", "Photos", "Å" }.Select(name => b.AddNode(root, name, NodeFlags.Directory)).ToArray();
            for (int i = 0; i < count; i++)
            {
                int id = b.AddNode(dirs[i % dirs.Length], prefixes[i % prefixes.Length] + (i * 71 % count) + ".txt", NodeFlags.None);
                b.Alloc[id] = i + 1;
                b.Modified[id] = 1 + i * 73 % count;
            }
            var t = FileTree.Build(b, root, @"X:\");
            var ids = Enumerable.Range(1 + dirs.Length, count).ToArray();
            var query = new NameSearch.Query("item");
            if (NativeAcceleration.Expected)
                check(NativeAcceleration.HasExport("SelectNames") && NativeAcceleration.HasExport("SearchPatterns"),
                    "the paired library includes wildcard patterns and first-page selection");
            var byName = Comparer<int>.Create((a, z) => NameSearch.CompareNames(t, a, z));
            int Rank(int id)
            {
                var name = t.GetName(id).ToCharArray();
                return NameSearch.Rank(name, 0, name.Length, query);
            }
            foreach (NameSearch.Order order in Enum.GetValues(typeof(NameSearch.Order)))
            {
                IEnumerable<int> wanted = order switch
                {
                    NameSearch.Order.Name => ids.OrderBy(id => id, byName),
                    NameSearch.Order.Folder => ids.OrderBy(id => t.GetPath(t.Parent[id]), StringComparer.OrdinalIgnoreCase)
                        .ThenBy(id => t.Parent[id]).ThenBy(id => id, byName),   // (the files of "Data" before those of "data")
                    NameSearch.Order.Size => ids.OrderBy(id => t.Alloc[id]),
                    NameSearch.Order.Changed => ids.OrderBy(id => t.Modified[id]),
                    _ => ids.OrderBy(Rank).ThenByDescending(id => t.Alloc[id])
                };
                var reference = wanted.ToArray();
                foreach (bool desc in new[] { false, true })
                {
                    var hits = NameSearch.Find(t, query, NameSearch.Kind.Files, int.MaxValue, out int found,
                        order: order, descending: desc);
                    check(found == count && hits.SequenceEqual(desc && order != NameSearch.Order.Best ? reference.Reverse() : reference),
                        $"every search result is in {order} order including mixed alphabets, numbers and case, descending={desc}");
                }
            }
        }

        static void LimitedFolderOrder(Action<bool, string> check)
        {
            const int count = ParallelSort.Min + 1;
            var builder = new TreeBuilder(count + 3, count * 16, false);
            int root = builder.AddNode(-1, @"X:\", NodeFlags.Directory);
            int first = builder.AddNode(root, "Photos", NodeFlags.Directory);
            int second = builder.AddNode(root, "photos", NodeFlags.Directory);
            for (int i = 0; i < count; i++) builder.AddNode((i & 1) == 0 ? first : second, "image" + i + ".jpg", NodeFlags.None);
            var tree = FileTree.Build(builder, root, @"X:\");
            var query = new NameSearch.Query("image");
            foreach (bool descending in new[] { false, true })
            {
                var all = NameSearch.Find(tree, query, NameSearch.Kind.Files, int.MaxValue, out _, order: NameSearch.Order.Folder, descending: descending);
                var firstPage = NameSearch.Find(tree, query, NameSearch.Kind.Files, 7, out int total, order: NameSearch.Order.Folder, descending: descending);
                // (the files of one after those of the other, each by name)
                var expected = Enumerable.Range(0, count).OrderBy(i => i & 1).ThenBy(i => i).Select(i => i + 3);
                check(total == count && all.SequenceEqual(descending ? expected.Reverse() : expected) && firstPage.SequenceEqual(all.Take(7)),
                    "the first folder-sorted page equals the full sort when two folder paths compare equal, " + (descending ? "descending" : "ascending"));
                // Ascending input crosses several full batches. The descending page must
                // keep replacing the cutoff without losing names at a block boundary.
                var names = NameSearch.Find(tree, query, NameSearch.Kind.Files, 333, out total,
                    order: NameSearch.Order.Name, descending: descending);
                check(total == count && names.SequenceEqual(Enumerable.Range(0, 333).Select(i => 3 + (descending ? count - 1 - i : i))),
                    $"the first 333 names agree across batches, descending={descending}");
            }
        }

        // Lists long enough for all cores: the order made by numbers is the one that comparing two entries gives.
        static void LongLists(Action<bool, string> check)
        {
            const int count = 90000;
            var random = new Random(7);
            string[] parts = { "a", "A", "b", "IMG", "img", "_", " ", "-", "~", ".jpg", "0", "00", "7", "07", "10", "123456789012", "\u00B5", "\u00FF", "\u00E9", "\u0100", "\u0416", "\u3042", new string('x', 90), new string('4', 60) };
            string Name() => string.Concat(Enumerable.Range(0, random.Next(1, 7)).Select(i => parts[random.Next(parts.Length)]));
            var builder = new TreeBuilder(count + 400, count * 40, false);
            var folders = new List<int> { builder.AddNode(-1, @"X:\", NodeFlags.Directory) };
            while (folders.Count < 300) folders.Add(builder.AddNode(folders[random.Next(folders.Count)], Name(), NodeFlags.Directory));
            for (int i = 0; i < count; i++)
            {
                int file = builder.AddNode(folders[random.Next(folders.Count)], i < 70000 ? Name() : "same name.txt", NodeFlags.None);
                builder.Size[file] = builder.Alloc[file] = random.Next(5) << 12;
                builder.Modified[file] = random.Next(1000);
            }
            var tree = FileTree.Build(builder, folders[0], @"X:\");
            var files = Enumerable.Range(0, tree.Count).Where(n => !tree.IsDir(n)).ToArray();
            var sizes = tree.MetricArray;
            // a path by its folders: each is a name of its own
            var paths = Enumerable.Range(0, tree.Count).Where(tree.IsDir).ToDictionary(n => n, n =>
            {
                var up = new List<int>();
                for (int at = n; at >= 0; at = tree.Parent[at]) up.Insert(0, at);
                return up;
            });
            int ByPath(int a, int b)
            {
                List<int> x = paths[tree.Parent[a]], y = paths[tree.Parent[b]];
                for (int i = 0; i < x.Count && i < y.Count; i++)
                    if (x[i] != y[i]) return NameSearch.CompareNames(tree, x[i], y[i]) is int c && c != 0 ? c : x[i].CompareTo(y[i]);
                return x.Count.CompareTo(y.Count);
            }
            foreach (var order in new[] { NameSearch.Order.Name, NameSearch.Order.Folder, NameSearch.Order.Size, NameSearch.Order.Changed })
                foreach (bool descending in new[] { false, true })
                {
                    var expected = (int[])files.Clone();
                    Array.Sort(expected, (a, b) =>
                    {
                        int c = order == NameSearch.Order.Name ? NameSearch.CompareNames(tree, a, b)
                            : order == NameSearch.Order.Folder ? ByPath(a, b) is int p && p != 0 ? p : NameSearch.CompareNames(tree, a, b)
                            : order == NameSearch.Order.Size ? sizes[a].CompareTo(sizes[b]) : tree.Modified[a].CompareTo(tree.Modified[b]);
                        if (descending) c = -c;
                        if (c == 0) c = sizes[b].CompareTo(sizes[a]);
                        return c != 0 ? c : a.CompareTo(b);
                    });
                    var sorted = NameSearch.InOrder(tree, files, sizes, order, descending, default);
                    int wrong = Enumerable.Range(0, files.Length).FirstOrDefault(i => sorted[i] != expected[i]);
                    check(sorted.SequenceEqual(expected), $"{files.Length:N0} files in the order of {order}, {(descending ? "descending" : "ascending")}, are as comparing them two by two puts them"
                        + (sorted.SequenceEqual(expected) ? "" : $" (at {wrong}: \"{tree.GetPath(sorted[wrong])}\", not \"{tree.GetPath(expected[wrong])}\")"));
                }
            var groups = NameSearch.InGroups(tree, files, sizes, n => (ulong)(tree.Modified[n] % 3), default);
            check(groups.SequenceEqual(files.OrderBy(n => tree.Modified[n] % 3).ThenByDescending(n => sizes[n]).ThenBy(n => n)), "files in groups keep the largest first in each");
        }

        static void CombinedPaths(Action<bool, string> check)
        {
            var builder = new TreeBuilder(8, 128, false);
            int root = builder.AddNode(-1, @"X:\", NodeFlags.Directory);
            int office = builder.AddNode(root, "Office", NodeFlags.Directory);
            int photos = builder.AddNode(root, "Photos", NodeFlags.Directory);
            builder.AddNode(office, "notes.txt", NodeFlags.None);
            builder.AddNode(photos, "portrait.jpg", NodeFlags.None);
            var tree = FileTree.Build(builder, root, @"X:\");
            var combined = FileTree.Combine(new[] { (tree, office, @"X:\Office"), (tree, photos, @"X:\Photos") },
                @"X:\Office|X:\Photos", SizeMetric.Logical, 30);
            var found = NameSearch.Find(combined, new NameSearch.Query("path:office"), NameSearch.Kind.Files, 10, out int total);
            check(total == 1 && found.Count == 1 && combined.GetName(found[0]) == "notes.txt",
                "searching a combined scan's paths uses the file's own location");
        }

        static void RegexEdits(Action<bool, string> check)
        {
            bool Has(NameSearch.Query words, string name) => NameSearch.Matches(new NameSearch.Row { Name = name }, words);
            var box = new UI.Controls.SearchBox { RegexEnabled = true };
            foreach (string input in new[] { "(", "[", "*.jpg", @"\q", "[z-a]", "x**", @"a\", "/(/" })
            {
                box.Text = input;
                var filter = box.ReadQuery();
                check(box.InvalidQuery && box.PatternProblem != null && filter.Problem != null && !Has(filter, input),
                    "an invalid regex never falls back to a word or wildcard search for " + input);
            }
            box.Text = "missing|";
            var broad = box.ReadQuery();
            check(Has(broad, "report.txt") && box.PatternProblem == null && box.PatternNotice != null,
                "a valid empty alternative explains why unrelated names can match");
            box.Text = "report";
            var word = box.ReadQuery();
            check(box.PatternNotice == null && box.PatternProblem == null && Has(word, "New REPORT.txt") && !Has(word, "other.txt"),
                "a literal regex matches only names containing the text and clears the warning");
            box.Text = "*.jpg";
            box.RegexEnabled = false;
            check(Has(box.ReadQuery(), "a.jpg") && box.PatternProblem == null && box.PatternNotice == null,
                "a wildcard is valid again when regex mode is off");
            box.Text = "/[/";
            check(box.InvalidQuery && box.ReadQuery().Problem != null, "slash-delimited patterns are checked with the switch off");
            box.Text = "size:>1kb /[/";
            check(box.InvalidQuery, "a size filter cannot mask an invalid regular expression");
            box.Text = "size:>1kb /^a/";
            check(!box.InvalidQuery && box.PatternProblem == null, "a corrected size and expression clear the error");
            var list = new UI.Controls.SearchBox { Input = UI.Controls.SearchBox.PatternInput.List, ShowSearchTools = false, RegexEnabled = true, Text = "a*;[" };
            check(list.PatternProblem != null, "Explore checks each pattern and gives a syntax error priority over a warning");
            var find = new UI.Controls.SearchBox { Input = UI.Controls.SearchBox.PatternInput.Replacement, ShowSearchTools = false, Text = "/(/" };
            check(find.PatternProblem != null, "Rename checks a slashed expression before files are added");
        }

        sealed class Listed : UI.Controls.PickedItems
        {
            public Listed() : base(null) { }
            internal int Names, Sizes, Dates;
            internal override int Count => 3;
            internal override string Name(int i) { Names++; return i == 0 ? "a.txt" : i == 1 ? "readme" : "photos"; }
            internal override long Bytes(int i) { Sizes++; return i == 2 ? -1 : (i + 1) * 1024; }
            internal override long Modified(int i) { Dates++; return new DateTime(2020 + i, 6, 1).ToFileTime(); }
            internal override bool IsFolder(int i) => i == 2;
            internal override string Folder(int i) => i == 0 ? @"C:\One" : @"C:\Two";
        }

        // Every list asks with the words of Search; what differs is what a row of it can answer.
        static void Rows(Action<bool, string> check)
        {
            const NameSearch.RowFacts file = NameSearch.RowFacts.File, text = NameSearch.RowFacts.Text, place = NameSearch.RowFacts.Size | NameSearch.RowFacts.Date | NameSearch.RowFacts.Path;
            bool Has(string words, NameSearch.Row row, NameSearch.RowFacts known, bool regex = false) => NameSearch.Matches(row, new NameSearch.Query(words, regex, null, known));
            long today = DateTime.Now.ToFileTime();
            var listed = new Listed();
            int[] Shown(string words) => UI.Controls.QueueFilters.Apply(listed, new UI.Controls.QueueFilters.Choice
                { ByName = true, Filter = new NameSearch.Query(words, false, null, file) }, new[] { 2, 1, 0 });
            check(Shown("size:>=1kb").SequenceEqual(new[] { 1, 0 }) && listed.Names == 0 && listed.Sizes == 3 && listed.Dates == 0,
                "a size filter keeps the list order without fetching names or dates");
            check(Shown("date:2021").SequenceEqual(new[] { 1 }) && listed.Names == 0 && listed.Sizes == 3 && listed.Dates == 3,
                "a date filter reads only the dates");
            check(Shown("is:noext").SequenceEqual(new[] { 1 }) && Shown("path:Two read*|folder:").SequenceEqual(new[] { 2, 1 }) &&
                Shown("!a* size:>1kb").SequenceEqual(new[] { 1 }), "combined filters read the names, kinds and paths they need");
            // a file tool's row: a name, with what is known of the file beside it
            var photo = new NameSearch.Row { Name = "Beach 2026.JPG", Folder = @"C:\Pictures\Summer", Size = 5 << 20, Modified = today };
            check(Has("is:noext", new NameSearch.Row { Name = "README" }, file) && Has("is:NOEXT", new NameSearch.Row { Name = ".config" }, file) &&
                  !Has("is:noext", photo, file) && !Has("is:noext", new NameSearch.Row { Name = "New", IsFolder = true }, file) &&
                  new NameSearch.Query("is:hidden", false, null, file).Problem?.Contains("is:noext") == true,
                "a file list can find extensionless files without knowing their attributes");
            foreach (string words in new[] { "beach", "2026 beach", "\"beach 2026\"", "*.jpg", "beach*", "ext:jpg", "pic:", "size:>4mb", "date:today", "path:summer", @"pictures\summer\", @"summer\beach", "!winter",
                "winter|beach", "file:", "!folder:", "size:1mb..9mb date:today *.jpg", "/^beach \\d+/", "size:>1mb /jpg$/" })
                check(Has(words, photo, file), "a listed file is found by " + words);
            foreach (string words in new[] { "summer", "beach*.png", "ext:png", "video:", "size:<1mb", "date:<2020", "path:winter", "!beach", "folder:", "size:>9mb /jpg$/", "beach winter" })
                check(!Has(words, photo, file), "and not by " + words);
            // a folder whose size nobody measured is in no range of sizes
            check(!Has("size:empty", new NameSearch.Row { Name = "New", Size = -1, IsFolder = true }, file) && Has("folder:new", new NameSearch.Row { Name = "New", Size = -1, IsFolder = true }, file),
                "a folder of unknown size is no empty file, and is a folder");
            // a row known by its path: words anywhere in it, a pattern for the name at its end
            var copy = new NameSearch.Row { Text = @"D:\Backup\2025\Invoice 7.pdf", Size = 1000 };
            check(Has("backup invoice", copy, file) && Has("*.pdf", copy, file) && Has("invoice*", copy, file) && !Has("backup*", copy, file) && Has(@"D:\Backup\2025\Inv", copy, file) &&
                  Has("path:backup", copy, file) && !Has("path:invoice.*", copy, file) && Has(@"^d:\\backup", copy, file, regex: true) && Has(@"^invoice \d", copy, file, regex: true) &&
                  !Has(@"^2025", copy, file, regex: true), "a path is found by words anywhere in it, its name by a pattern, and either by an expression");
            check(Has(@"D:\", new NameSearch.Row { Text = @"D:\" }, file) && Has("d*", new NameSearch.Row { Text = @"D:\" }, file), "a drive is its own name");
            // a row of several texts: words in any of them, a pattern for one whole
            var app = new NameSearch.Row { Name = "Paint Studio", Text = "Paint Studio\nNorthwind Traders", Folder = @"C:\Program Files\Paint", Size = 3L << 30 };
            check(Has("paint northwind", app, place) && Has("paint*", app, place) && Has("*traders", app, place) && !Has("paint*traders", app, place) && Has("!*traders|paint", app, place) && !Has("!*traders", app, place) &&
                  Has("^northwind", app, place, regex: true) && Has("size:>1gb", app, place) && Has("\"program files\\paint\"", app, place) && Has(@"files\paint", app, place),
                "an app is found by words of its name and its publisher together, and by a pattern for either");
            // a text that is no file: a colon and a \ are letters of it
            var account = new NameSearch.Row { Text = "BUILTIN\\Administrators\nS-1-5-32-544" };
            check(Has(@"BUILTIN\Administrators", account, text) && Has(@"builtin\*", account, text) && Has("s-1-5-*", account, text) && Has("administrators 544", account, text) && !Has("!builtin", account, text) &&
                  Has(@"^builtin\\", account, text, regex: true) && !Has("users", account, text) && Has("temperature:", new NameSearch.Row { Text = "Temperature: 40" }, text) &&
                  !Has("size:>1", account, text) && new NameSearch.Query("size:>1", false, null, text).Problem == null,
                "an account or a reading is found by its letters, a colon and a backslash among them");
            var reading = new NameSearch.Row { Text = "Account\r\nDomain" };
            check(!Has("acc*ain", reading, text) && Has("!acc*ain", reading, text) && !Has("other|acc*ain", reading, text) &&
                  !Has(@"^acc[\s\S]+ain$", reading, text, regex: true) && Has("acc*nt", reading, text) && Has("other|dom*", reading, text) &&
                  Has("^account$", reading, text, regex: true) && Has("^domain$", reading, text, regex: true) && Has("domain account", reading, text),
                "in a row with several lines an expression or wildcard matches one line, while words may match different lines");
            // a filter the rows cannot answer says so, with those they can
            foreach (var (words, missing) in new[] { ("ext:mp4", "ext:"), ("video:", "video:"), ("folder:x", "folder:"), ("is:hidden", "is:"), ("is:nothing", "is:"), ("kind:video", "kind:"), ("type:pdf", "type:"), ("ext:", "ext:"), ("nosuch:7", "nosuch:"), ("a|folder:", "folder:") })
            {
                string problem = new NameSearch.Query(words, false, null, place).Problem;
                check(problem?.Contains("\"" + missing + "\"") == true && problem.EndsWith("size:, date:, path:.") && !Has(words, app, place), "where rows cannot answer it, " + words + " says so and names what they can");
            }
            check(new NameSearch.Query(@"a\b", false, null, NameSearch.RowFacts.Name).Problem != null && new NameSearch.Query("size:>1kb /a/", false, null, NameSearch.RowFacts.Name).Problem != null &&
                  new NameSearch.Query("size:>1kb date:today path:x ext:a file: folder: video:", false, null, file).Problem == null, "so do a backslash and a size before an expression, and nothing else does");
            // many rows, on all cores
            var sizes = Enumerable.Range(0, 100000).ToArray();
            var large = new NameSearch.Query("size:>=99990 file");
            check(NameSearch.Matching(large, sizes.Length, (int i, ref NameSearch.Row row) => (row.Name, row.Size) = ("File " + i, sizes[i]), default).SequenceEqual(Enumerable.Range(99990, 10)),
                "a long list is asked for sizes as well as names, in its order");
            foreach (int step in new[] { 1, 2, 16384, 32769 })
                check(NameSearch.Matching(large, sizes.Length, (i, _) => i % step == 0, default).SequenceEqual(sizes.Where(i => i % step == 0)),
                    "combining blocks preserves the order of every " + step + "th match");
            var slow = new NameSearch.Query("^(a+)+$", true);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var none = NameSearch.Matching(slow, sizes.Length, (int i, ref NameSearch.Row row) => row.Name = i % 7 == 0 ? "a" : new string('a', 60) + "!", default);
            check(none.Length == 0 && slow.Problem == NameSearch.Query.TooSlow && clock.Elapsed.TotalSeconds < 10, "an expression that takes too long ends a long list at once, with nothing listed and the reason said");
            using var stop = new System.Threading.CancellationTokenSource();
            stop.Cancel();
            bool stopped = false;
            try { NameSearch.Matching(large, sizes.Length, (int i, ref NameSearch.Row row) => row.Name = "File", stop.Token); }
            catch (OperationCanceledException) { stopped = true; }
            check(stopped, "the next key stops the look through a long list");
        }

        static void FastRegexSpans(Action<bool, string> check)
        {
            foreach (string pattern in new[] { "[A-[B]]", "[0-[0-9]]", "((((ab){8}){8}){8}){8}", "(((((ab){0}){8}){8}){8}){8}", @"(b*|\S+?a){1,2}\w" })
                check(FastRegex.Create(new NameSearch.Query(pattern, true).Regex) == null,
                    "character subtraction, large nested repeats and repeats of what may be empty use the framework matcher for " + pattern);
            string[] names = { "", "IMG_42_8.jpg", "img_4_12.heic", "Scan_12.EXE", "capture 2026-12", "ababcd", "aaccc",
                               "Aé.mp4", "name.mp4\n", "1234-56-78", "line\nline.mp4", "x abc abbc", "ABC.txt", "'", "\u007f" };
            foreach (string pattern in new[] { @"\.mp4$", @"^img_\d+_\d+\.(jpe?g|heic)$", @"^[a-z]+_\d+\.(dll|exe)$", @"\d{4}-\d{2}",
                @"^(?:ab|a)*?c", @"a{1,3}?c*", @"[^a-z]+", @"\b[a-z]+\b", @"^a?$", @"[A-z]+", @"abc|ab+", @"(?<a>a)(?<b-a>b)" })
            {
                var regex = new NameSearch.Query(pattern, true).Regex;
                var fast = FastRegex.Create(regex);
                bool equivalent = pattern == @"(?<a>a)(?<b-a>b)" ? fast == null : fast != null;
                foreach (string name in names)
                {
                    var input = Encoding.GetEncoding(28591).GetBytes("abc" + name + "abc");
                    if (fast == null || !fast.TryMatch(input, 3, name.Length, out int at, out int length)) continue;
                    var expected = regex.Match("abc" + name + "abc", 3, name.Length);
                    equivalent &= expected.Success ? at == expected.Index && length == expected.Length : at == -1;
                }
                check(equivalent, "the ASCII matcher agrees with .NET on the match span of " + pattern);
            }
            LongAndRandomRegexSpans(check);
        }

        /// <summary>Patterns and names put together at random, half of the names as long as those of Windows' components.</summary>
        static void LongAndRandomRegexSpans(Action<bool, string> check)
        {
            var random = new Random(28122026);
            string[] atoms = { "a", "b", "-", "ab", "a-b", ".", @"\d", @"\w", "[ab]", "[^a]", "[a-c1]", @"\.", @"\S" };
            string[] many = { "", "", "", "*", "+", "?", "{1,3}", "{2,}", "*?", "+?", "??", "{2}" };
            string Piece(int depth)
            {
                if (depth > 0 && random.Next(5) == 0)
                    return "(" + Sequence(depth - 1) + (random.Next(2) == 0 ? "|" + Sequence(depth - 1) : "") + ")" + new[] { "", "", "?", "{1,2}", "??" }[random.Next(5)];
                string atom = atoms[random.Next(atoms.Length)];
                return atom + many[random.Next(many.Length)];
            }
            string Sequence(int depth) => string.Concat(Enumerable.Range(0, 1 + random.Next(4)).Select(_ => Piece(depth)));
            const string letters = "aaabbbcAB-1._ ";
            int tried = 0, matched = 0, wrong = 0;
            string first = null;
            for (int i = 0; i < 400; i++)
            {
                string pattern = (random.Next(5) == 0 ? "^" : random.Next(6) == 0 ? @"\b" : "") + (random.Next(3) == 0 ? ".*" : "") + Sequence(2) + (random.Next(5) == 0 ? "$" : "");
                var regex = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20));
                var fast = FastRegex.Create(regex);
                if (fast == null) continue;
                for (int k = 0; k < 8; k++)
                {
                    var name = new string(Enumerable.Range(0, k % 2 == 0 ? random.Next(14) : 65 + random.Next(80)).Select(_ => letters[random.Next(letters.Length)]).ToArray());
                    if (!fast.TryMatch(Encoding.ASCII.GetBytes("ab" + name + "ab"), 2, name.Length, out int at, out int length)) continue;
                    System.Text.RegularExpressions.Match expected;
                    try { expected = regex.Match("ab" + name + "ab", 2, name.Length); }
                    catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { break; }   // (some are hopeless for .NET)
                    tried++;
                    if (expected.Success) matched++;
                    if (expected.Success ? at == expected.Index && length == expected.Length : at == -1) continue;
                    wrong++;
                    first ??= $" ({pattern} on {name}: {at}+{length}, .NET {expected.Index}+{expected.Length})";
                }
            }
            check(wrong == 0 && matched > tried / 4 && tried - matched > tried / 20,
                $"the ASCII matcher agrees with .NET on {tried:N0} names and patterns put together at random{first}");
            string component = "amd64_microsoft-windows-shell-experience-directx-graphics_31bf3856ad364e35_10.0.26100.4202_none_0123456789abcdef";
            check(new[] { @".*shell.*graphics", @"^amd64_.*shell.*_none_", @"^.+_10\.0\.\d+\.42\d*_", @"microsoft.+?experience", @".*storage.*graphics", @"[a-z0-9_-]+printing" }.All(pattern =>
                {
                    var regex = new NameSearch.Query(pattern, true).Regex;
                    var expected = regex.Match(component);
                    return FastRegex.Create(regex).TryMatch(Encoding.ASCII.GetBytes(component), 0, component.Length, out int at, out int length) &&
                        (expected.Success ? at == expected.Index && length == expected.Length : at == -1);
                }), "names as long as those of Windows' components are matched without the .NET engine");
        }

        static void UnicodeRegexScopes(Action<bool, string> check)
        {
            const int files = 32768;
            var b = new TreeBuilder(3 * files + 2048 + 5, 32 * files, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            int local = b.AddNode(root, "Local", NodeFlags.Directory);
            // letters beyond ASCII of Latin-1, one byte each, which the plan for ASCII names cannot read; and beyond
            // Latin-1, kept apart, after the others in the shared string
            int other = b.AddNode(root, "Other", NodeFlags.Directory);
            int wide = b.AddNode(root, "Wide", NodeFlags.Directory);
            int few = b.AddNode(root, "Few", NodeFlags.Directory);
            for (int i = 0; i < 2048; i++)
            {
                int n = b.AddNode(few, (i % 2 == 0 ? "été " : "日本語 ") + i + "-" + (i % 3 == 0 ? i : i + 1), NodeFlags.None);
                b.Size[n] = b.Alloc[n] = i + 1;
            }
            for (int i = 0; i < files; i++)
            {
                b.AddNode(local, "abc-abc", NodeFlags.None);
                b.AddNode(other, (i & 1) == 0 ? "été abc-abc" : "été café", NodeFlags.None);
                b.AddNode(wide, (i & 1) == 0 ? "日本語 abc-abc" : "日本語 日報", NodeFlags.None);
            }
            var tree = FileTree.Build(b, root, @"X:\");
            var scoped = new NameSearch.Query(@"^(?:été|日本語) ([0-9]+)-\1$", true);
            var hits = NameSearch.FindIn(tree, NameSearch.FolderScope.Below(tree, few), scoped, NameSearch.Kind.Files, 10,
                out int total, out var buffer, default, NameSearch.Order.Size, true);
            var largest = LargestFilesView.Collect(tree, few, 0, (0, long.MaxValue), scoped, default, out long bytes, out int count, 10);
            var selected = tree.Descendants(few).ToArray();
            var expected = selected.Where(n => (tree.Size[n] - 1) % 3 == 0).OrderByDescending(n => tree.Size[n]).ToArray();
            check(buffer?.Text?.Length == selected.Sum(n => tree.NameLen[n]) && total == expected.Length && count == total && bytes == expected.Sum(n => tree.Size[n]) &&
                  hits.SequenceEqual(expected.Take(10)) && largest.SequenceEqual(hits),
                "Search and Largest files match Latin-1 and wide names in a selected folder without copying the whole scan's names");
            Array.Reverse(selected);
            var reversed = NameSearch.FindIn(tree, new NameSearch.FolderScope { Nodes = selected }, scoped, NameSearch.Kind.Files, 10,
                out int reversedTotal, default, NameSearch.Order.Size, true);
            check(reversedTotal == total && reversed.SequenceEqual(hits), "a changed folder order uses the right offsets for the same names");
            var q = new NameSearch.Query(@"(?<word>[a-z]{3,})[- ].*\k<word>", true);
            var localNodes = tree.Descendants(local).ToArray();
            var mask = new bool[tree.Count];
            foreach (int n in tree.Descendants(other)) mask[n] = true;
            var wideMask = new bool[tree.Count];
            foreach (int n in tree.Descendants(wide)) wideMask[n] = true;
            var ascii = NameSearch.InputForRegex(tree, q, localNodes.Length, out var localPlan, localNodes, null);
            var unicode = NameSearch.InputForRegex(tree, q, tree.Count, out var mixedPlan, null, mask);
            var beyond = NameSearch.InputForRegex(tree, q, tree.Count, out var widePlan, null, wideMask);
            NameSearch.Find(tree, q, NameSearch.Kind.Files, 1, out int found, within: mask);
            var firstWide = NameSearch.Find(tree, q, NameSearch.Kind.Files, 1, out int foundWide, within: wideMask);
            // anchors hold to the name, wherever it is in the shared string
            var anchored = NameSearch.Find(tree, new NameSearch.Query(@"^日本語 日報$", true), NameSearch.Kind.Files, 1, out int foundAnchored);
            check(localPlan != null && ascii.Text == null && mixedPlan != null && unicode.Text != null && found == files / 2 &&
                  widePlan != null && beyond.Text != null && foundWide == files / 2 && firstWide.Count == 1 && tree.GetName(firstWide[0]) == "日本語 abc-abc" &&
                  foundAnchored == files / 2 && anchored.Count == 1 && tree.GetName(anchored[0]) == "日本語 日報",
                "ASCII folder node lists use the name array; Latin-1 folder masks and names beyond Latin-1 share the fallback string, with exact counts");
        }

        static void RepeatedCaptureSpans(Action<bool, string> check)
        {
            string[] names = { "", "abc-abc", "abc-ABC", "ab_ab_AB_ab", "abcd-cd-abcd", "abc-abcabc", "aaa-aaaa-aaa",
                               "ab-xyz-xyz", "book-book.book", "12a12x12", "abc-def", "a1a", "xaAB-aaaB__aab", "aAAa", "aaaAaa", "###", "[[{", "111a", "111122" };
            bool same = true;
            foreach (var pattern in new[] { @"(?<word>[a-z]{3,})[._ -].*\k<word>", @"([ab]{2,3})[-_].*?\1",
                                           @"(\d+)[a-z].*\1", @"([a-z]{2})[-].*\1", @"([ab]+?)_.*?\1", @"(.)\1\1", @"(?<c>[a-z])\k<c>{2}", @"(\d)\1{2}\1" })
            {
                var regex = new NameSearch.Query(pattern, true).Regex;
                var plan = RepeatedCapture.Create(regex);
                foreach (var name in names)
                {
                    string text = "abc" + name + "abc";
                    var expected = regex.Match(text, 3, name.Length);
                    same &= plan != null && plan.TryMatch(text.ToCharArray(), 3, name.Length, out int at, out int length) &&
                        expected.Success == (at >= 0) && (!expected.Success || (at == expected.Index && length == expected.Length));
                }
            }
            var simple = RepeatedCapture.Create(new NameSearch.Query(@"([a-z]+)-.*\1", true).Regex);
            bool fallback = simple != null && new[] { "répété-répété", "abc\n-abc", new string('a', 256) }
                .All(s => !simple.TryMatch(s.ToCharArray(), 0, s.Length, out _, out _)) &&
                RepeatedCapture.Create(new NameSearch.Query(@"([ab]+)[bc].*\1", true).Regex) == null;
            check(same && fallback, "repeated captures agree with the regex engine on first position, length and name boundaries, including adjacent and greedy or lazy references");
        }

        static void RefinedRootSearch(Action<bool, string> check)
        {
            const int entries = 40000;
            const string accent = @"/(?<=^ré)sumé(?=-file$)/";
            var firstHour = new NameSearch.Query("date:1hour " + accent);
            long cutoff = firstHour.Extra[0][0].Min;
            var b = new TreeBuilder(entries + 1, entries * 14, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            for (int i = 0; i < entries; i++)
            {
                string name = i == 0 ? "matchneedle" : i < 4500 ? "match" + i
                    : i < 4550 ? "réSUMé-file" : i == 4550 ? "A" : i == 4551 ? "B]" : "unchanged";
                int id = b.AddNode(root, name, NodeFlags.None);
                b.Size[id] = b.Alloc[id] = i + 1;
                if (i == 4500) b.Modified[id] = cutoff;
            }
            var tree = FileTree.Build(b, root, @"X:\");
            List<int> Find(string word, int limit, out int total, bool[] within = null) =>
                NameSearch.Find(tree, new NameSearch.Query(word), NameSearch.Kind.All, limit, out total, within: within);

            Find("match", 1, out int many);
            var rare = Find("MATCHneedle", 1, out int one);
            check(many == 4500 && one == 1 && rare[0] == 1,
                "a refined root search finds matches below an earlier display or worker cutoff");

            var subtraction = Find("/^[A-[B]]$/", 10, out int subtracted);
            check(subtracted == 1 && tree.GetName(subtraction.Single()) == "A",
                "character class subtraction finds A and rejects B] on a large scan");

            Find("résum", 1, out _);
            var accented = Find("RÉSUMÉ-fi", entries, out int fifty);
            var mask = new bool[tree.Count];
            mask[4501] = true;
            var a = Find("résumé", 5, out _, mask);
            mask[4501] = false;
            mask[4502] = true;
            var c = Find("résumé", 5, out _, mask);
            check(fifty == 50 && accented.Count == fifty && a.SequenceEqual(new[] {4501}) && c.SequenceEqual(new[] {4502}),
                "a complete folded-word index preserves every match and respects a changed search mask");

            mask[4501] = false;
            mask[4502] = true;
            var inMask = Find(accent, 1, out int maskedCount, mask);
            var regex = new NameSearch.Query(accent);
            var largest = UI.Views.LargestFilesView.Collect(tree, root, 0, (0, long.MaxValue), regex,
                System.Threading.CancellationToken.None, out long regexBytes, out int regexCount);
            var sorted = NameSearch.Find(tree, regex, NameSearch.Kind.Files, 1, out int allFiles, order: NameSearch.Order.Size, descending: false);
            check(maskedCount == 1 && inMask[0] == 4502 && regexCount == 50 && largest[0] == 4550 &&
                  regexBytes == 50L * (4501 + 4550) / 2 && allFiles == 50 && sorted[0] == 4501,
                "a partially evaluated expression finds every file when the scope widens and respects a changed sort");

            var page = Find(accent, 4, out int pageTotal);
            var top = page.Take(2).ToArray();
            page.Clear(); // Callers own their result list, including when the query is repeated.
            var repeat = Find(accent, 2, out int repeatTotal);
            var largerPage = Find(accent, 8, out int largerTotal);
            var sizeQuery = new NameSearch.Query("size:4502..4506 " + accent);
            var limited = NameSearch.Find(tree, sizeQuery, NameSearch.Kind.All, 8, out int sizeTotal);
            check(pageTotal == 50 && repeatTotal == 50 && largerTotal == 50 && repeat.SequenceEqual(top) &&
                  largerPage.Count == 8 && largerPage.Take(2).SequenceEqual(top) && sizeTotal == 5 && limited.Count == 5,
                "repeating a regex reuses only the requested rows, with the same total and independent size bounds");
            var later = new NameSearch.Query("date:1hour " + accent);
            later.Extra[0][0].Min = cutoff + TimeSpan.TicksPerSecond;
            int InHour(NameSearch.Query hour) => NameSearch.Find(tree, hour, NameSearch.Kind.Files, 8, out _).Count;
            check(InHour(firstHour) == 1 && InHour(later) == 0 && InHour(firstHour) == 1,
                "the same expression with a rolling date filter uses the cutoff of each search");
            check(NameSearch.RegexRank("abc".ToCharArray(), 0, 3, 3, 0) == 3 &&
                  NameSearch.RegexRank("abc!neighbor".ToCharArray(), 0, 3, 3, 0) == 3,
                "a zero-width regex match at the end ranks within its own name, including the final name in the buffer");

            var backreference = new NameSearch.Query(@"^(?:match(4)\1|(?-i:réSUMé)-file)$", true);
            var ranks = new byte[tree.Count];
            var names = NameSearch.TextOf(tree);
            // A single slot forces collisions, including two different names of the same length.
            // The first slot points to an identical name whose rank has yet to be published.
            var last = new[] { 4502 + 1 };
            int[] visit = { 4501, 4502, 42, 45, 46 };
            bool[] expected = { true, true, false, true, false };
            bool same = true;
            for (int i = 0; i < visit.Length; i++)
                same &= NameSearch.Matches(tree, visit[i], backreference, names, backreference.Regex, ranks, last) == expected[i] &&
                        ranks[visit[i]] == (expected[i] ? 2 : 1);
            check(same, "identical names reuse regular expression ranks, and collisions still compare the entire name");

            Find("/^newname$/", 10, out int absentRegex);
            Find("newname", 10, out int absent);
            int node = entries;
            Letters.CopyNarrow("newname", 0, tree.Names, tree.NameStart[node], 7);
            tree.NameLen[node] = 7;
            tree.Version++;
            var changed = Find("NEWname", 10, out int added);
            var renamed = Find("/^newname$/", 10, out int addedRegex);
            tree.Remove(node);
            Find("/^newname$/", 10, out int removedRegex);
            check(absentRegex == 0 && addedRegex == 1 && renamed[0] == node && removedRegex == 0,
                "a rename within the same name buffer and a deletion invalidate earlier regular expression results");
            Find("newname", 10, out int removed);
            check(absent == 0 && added == 1 && changed[0] == node && removed == 0,
                "renaming and removing an indexed entry invalidate both empty and nonempty earlier matches");
        }

        // What was collected of a scan for one panel is there for its next letter, whatever the others look through meanwhile.
        static void KeptScopes(Action<bool, string> check)
        {
            const int files = 33000;
            var b = new TreeBuilder(2 * files + 4, 24 * files, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            int one = b.AddNode(root, "One", NodeFlags.Directory), two = b.AddNode(root, "Two", NodeFlags.Directory), last = -1;
            for (int i = 0; i < 2 * files; i++) last = b.AddNode(i % 2 == 0 ? two : one, i + ".txt", NodeFlags.None);
            var tree = FileTree.Build(b, root, @"X:\");
            var ways = new[] { new[] { one }, new[] { two }, new[] { one, two } };
            NameSearch.FolderScope[] Scopes() => Array.ConvertAll(ways, way => NameSearch.FolderScope.ForFolder(tree, way.ToArray()));
            string Found(NameSearch.FolderScope[] scopes) => string.Join(", ", scopes.Select(scope =>
            {
                NameSearch.FindIn(tree, scope, new NameSearch.Query("*.txt"), NameSearch.Kind.Files, 1, out int total);
                return total;
            }));
            var first = Scopes();
            check(first.SequenceEqual(Scopes()) && first.Distinct().Count() == 3 && Found(first) == "33000, 33000, 66000" && NameSearch.FolderScope.ForFolder(tree, root) == null,
                "one scan keeps what is in a folder, in another and in both, each for its next search: " + Found(first));
            tree.Remove(last);
            var after = Scopes();
            check(after[0] != first[0] && after[2] != first[2] && Found(after) == "32999, 33000, 65999", "and collects it again once the scan has changed: " + Found(after));
        }

        // The drives are asked once for a search of the PC, not for every letter, and again after a while.
        static void DrivesAskedOnce(Action<bool, string> check)
        {
            int asked = 0;
            var before = VolumeInfo.BeforeDevice;
            int keep = UI.Views.FolderContents.DrivesKept;
            try
            {
                VolumeInfo.BeforeDevice = _ => System.Threading.Interlocked.Increment(ref asked);
                UI.Views.FolderContents.DrivesKept = -1;
                var roots = UI.Views.FolderContents.Roots();
                int late = System.Threading.Interlocked.Exchange(ref asked, 0);
                UI.Views.FolderContents.DrivesKept = keep;
                bool same = roots.SequenceEqual(UI.Views.FolderContents.Roots());
                int again = asked;
                bool ready = ScanSet.LocalDrives().Count == VolumeInfo.LocalLetters().Count;
                check(same && (again == 0 || !ready), $"a search of the PC asks its drives once ({roots.Length} drives, {again} asked again, {(ready ? "all" : "not all")} ready)");
                check(late > 0, $"and again after a while, for a card that was taken out: {late} asked");
            }
            finally
            {
                VolumeInfo.BeforeDevice = before;
                UI.Views.FolderContents.DrivesKept = keep;
            }
        }

        // Windows' memory files are System, the drivers with the same extension Programs: File types keeps them apart, whichever was scanned first.
        static void MemoryFilesApart(Action<bool, string> check)
        {
            foreach (bool memoryFirst in new[] { true, false })
            {
                var b = new TreeBuilder(16, 400, false);
                int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
                var memory = new[] { "pagefile.sys", "HIBERFIL.SYS", "swapfile.sys" };
                var drivers = new[] { "disk.sys", "ntfs.sys", "mypagefile.sys" };
                foreach (string name in memoryFirst ? memory.Concat(drivers) : drivers.Concat(memory))
                {
                    int n = b.AddNode(root, name, NodeFlags.None);
                    b.Size[n] = b.Alloc[n] = memory.Contains(name) ? 1000 : 10;
                }
                var t = FileTree.Build(b, root, @"X:\");
                var all = t.Descendants(root).Where(n => !t.IsDir(n)).OrderBy(n => n).ToArray();
                var cats = new long[16];
                var sums = FileTypesView.Aggregate(t, root, cats);
                check(sums.Count == 2 && cats[(int)FileCategory.System] == 3000 && cats[(int)FileCategory.Apps] == 30 &&
                      sums.All(pair => pair.Value.Count == 3 && pair.Value.Bytes == cats[(int)FileTypes.Of(t, pair.Value.Sample)]),
                    $"File types counts Windows' memory files as System and drivers as Programs ({(memoryFirst ? "memory files" : "drivers")} scanned first)");
                check(sums.All(pair =>
                    {
                        var kind = FileTypes.Of(t, pair.Value.Sample);
                        var wanted = all.Where(n => FileTypes.Of(t, n) == kind).ToArray();
                        var sum = new TypeSum { Key = pair.Key, Kind = kind };
                        return wanted.Length == 3 && new IList<int>[] { null, all }.All(matching => FileTypesView.FilesOf(t, root, matching, sum, default).OrderBy(n => n).SequenceEqual(wanted)) &&
                               new[] { ("", false), ("file size:>5b", false), ("/file|disk|ntfs/", false), ("file|disk|ntfs", true) }.All(search =>
                               {
                                   var (words, regex) = LargestFilesView.Counted(search.Item1, search.Item2, kind, "sys");
                                   var query = new NameSearch.Query(words, regex);
                                   var asked = new NameSearch.Query(search.Item1, search.Item2);
                                   bool Finds(NameSearch.Query q, int n) => NameSearch.Matches(t.GetName(n), q, t.MetricOf(n), t.Modified[n], t.GetPath(t.Parent[n]), false);
                                   return query.Problem == null && all.Where(n => Finds(query, n)).SequenceEqual(wanted.Where(n => Finds(asked, n)));
                               });
                    }), "and lights each of the two on the map, and opens it in Largest files, without the other");
            }
        }

        static void ScopedSearchAndLookup(Action<bool, string> check)
        {
            var b = new TreeBuilder(9000, 150000, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            int wide = b.AddNode(root, "Wide", NodeFlags.Directory);
            int small = b.AddNode(wide, "Small", NodeFlags.Directory);
            int empty = b.AddNode(wide, "Empty", NodeFlags.Directory);
            for (int i = 0; i < 8192; i++)
            {
                int n = b.AddNode(i < 64 ? small : wide, "Résumé " + i + ".txt", NodeFlags.None);
                b.Size[n] = b.Alloc[n] = b.Modified[n] = i + 1;
            }
            int a = b.AddNode(wide, "Mixed", NodeFlags.None), c = b.AddNode(wide, "MIXED", NodeFlags.None);
            b.Size[a] = b.Alloc[a] = 2;
            var t = FileTree.Build(b, root, @"X:\");
            for (int i = 0; i < 3; i++) t.FindChild(wide, "absent");
            check(t.FindChild(wide, "mixed") == a && t.FindChild(wide, "RÉSUMÉ 7001.TXT") >= 0,
                "wide-folder lookups preserve Unicode case folding and the first of two equivalent names");
            t.Remove(a);
            check(t.FindChild(wide, "mixed") == c, "removing the first equivalent name invalidates the wide-folder index");
            foreach (int folder in new[] { small, wide, empty })
            {
                var scope = NameSearch.FolderScope.Below(t, folder);
                var expected = t.Descendants(folder).Where(n => !t.IsDir(n) && t.GetName(n).EndsWith(".txt")).ToList();
                bool same = true;
                foreach (string text in new[] { "*.?xt", "*.T*T", "/(?<= )\\d+\\.txt$/", "ext:txt path:wide" })
                {
                    var q = new NameSearch.Query(text);
                    foreach (var order in new[] { NameSearch.Order.Best, NameSearch.Order.Size, NameSearch.Order.Changed })
                    {
                        var found = NameSearch.FindIn(t, scope, q, NameSearch.Kind.Files, 17, out int total, order: order);
                        same &= total == expected.Count && found.SequenceEqual(expected.OrderByDescending(n => t.Size[n]).Take(17));
                    }
                }
                check(same, "folder searches, total counts and limited ordering agree for " + t.GetName(folder));
                var sizes = ToolFileSource.BySize(t, scope, 31, 79, default);
                var inRange = NameSearch.FindIn(t, sizes, new NameSearch.Query("*.txt"), NameSearch.Kind.Files, 100, out int sized);
                var wanted = expected.Where(n => t.MetricOf(n) >= 31 && t.MetricOf(n) <= 79).ToList();
                check(sized == wanted.Count && inRange.OrderBy(n => n).SequenceEqual(wanted.OrderBy(n => n)),
                    "file picker size bounds include both ends across 32-bit selection words in " + t.GetName(folder));
                var cats = new long[16];
                var types = FileTypesView.Aggregate(t, folder, cats);
                var largest = LargestFilesView.Collect(t, folder, 0, (0, long.MaxValue), new NameSearch.Query(""), default,
                    out long bytes, out int files);
                var live = t.Descendants(folder).Where(n => !t.IsDir(n)).ToArray();
                check(files == live.Length && bytes == live.Sum(n => t.MetricOf(n)) && cats.Sum() == bytes &&
                      types.Values.Sum(v => v.Count) == files && types.Values.Sum(v => v.Bytes) == bytes &&
                      largest.SequenceEqual(live.OrderByDescending(n => t.MetricOf(n)).ThenBy(n => n).Take(LargestFilesView.MaxRows)),
                    "Largest files and File types agree with all live files in " + t.GetName(folder));
                foreach (string text in new[] { "7", "*.txt !700", "size:>20b", "/1\\d.*t$/", "nothing", "7 |", "\"7", "video:|other: 7", "size:>20b /7/" })
                {
                    var q = new NameSearch.Query(text);
                    var passing = live.Where(n => NameSearch.Matches(t.GetName(n), q, t.MetricOf(n), t.Modified[n], t.GetPath(t.Parent[n]), false)).ToArray();
                    var counted = LargestFilesView.Collect(t, folder, 0, (0, long.MaxValue), q, default, out _, out _, int.MaxValue, sorted: false, system: true);
                    var sums = FileTypesView.Aggregate(t, folder, new long[16], counted);
                    var kinds = passing.GroupBy(n => t.GetExtension(n) ?? "").ToDictionary(g => g.Key, g => (g.Count(), g.Sum(n => t.MetricOf(n))));
                    check(counted.OrderBy(n => n).SequenceEqual(passing.OrderBy(n => n)) && sums.Count == kinds.Count &&
                          sums.Values.All(sum => kinds[t.GetExtension(sum.Sample) ?? ""] == (sum.Count, sum.Bytes)) &&
                          sums.All(pair => FileTypesView.FilesOf(t, folder, counted, new TypeSum { Key = pair.Key }, default).Count == pair.Value.Count),
                        $"File types counts only the files that {text} finds in {t.GetName(folder)}: {passing.Length:N0} of {live.Length:N0}");
                    var there = new NameSearch.Query(LargestFilesView.WithExtension(text, false, "txt"));
                    check(there.Problem == null && live.Where(n => NameSearch.Matches(t.GetName(n), there, t.MetricOf(n), t.Modified[n], t.GetPath(t.Parent[n]), false))
                            .SequenceEqual(passing.Where(n => t.GetName(n).EndsWith(".txt", StringComparison.OrdinalIgnoreCase))),
                        $"Largest files opens with the .txt files File types counted through {text} in {t.GetName(folder)}");
                    check(passing.Select(n => FileTypes.Of(t, n)).Distinct().All(kind =>   // (those File types has a row for)
                        {
                            var ofKind = new NameSearch.Query(SearchView.WithKind(text, false, kind));
                            return ofKind.Problem == null && live.Where(n => NameSearch.Matches(t.GetName(n), ofKind, t.MetricOf(n), t.Modified[n], t.GetPath(t.Parent[n]), false))
                                .SequenceEqual(passing.Where(n => FileTypes.Of(t, n) == kind));
                        }), $"and with the files of each kind counted through {text}");
                }
            }
        }
    }
}
