using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Programs;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>
    /// Self-contained tests of the destructive code paths (cleanup, duplicate detection, hard-link replacement) on a
    /// synthetic folder tree.  Usage: SpaceTide.exe --fixtures &lt;empty scratch dir&gt; --out results.txt
    /// </summary>
    static partial class Fixtures
    {
        static int _fail;

        static void Check(StringBuilder sb, bool ok, string what)
        {
            sb.AppendLine((ok ? "PASS  " : "FAIL  ") + what);
            if (!ok) _fail++;
        }

        static void WideFolders(StringBuilder sb)
        {
            const int Count = 65539;
            const string path = @"T:\";
            var builder = new TreeBuilder(Count + 8, Count * 12, false);
            int root = builder.AddNode(-1, path, NodeFlags.Directory);
            int other = builder.AddNode(root, "other", NodeFlags.Directory);
            int sentinel = builder.AddNode(other, "sentinel", NodeFlags.None);
            int folder = builder.AddNode(root, "wide", NodeFlags.Directory);
            var order = new int[Count];
            for (int i = 0; i < Count; i++) order[i] = builder.AddNode(folder, "f" + i, NodeFlags.None);
            var tree = FileTree.Build(builder, root, path, preferFileBacked: false);
            int start = tree.ChildStart[folder];

            // Ties must retain the input order even when it is unrelated to the node numbers.
            var random = new Random(59);
            for (int i = Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                int temp = order[i];
                order[i] = order[j];
                order[j] = temp;
            }
            void Verify(SizeMetric metric, Func<int, long> value, string what)
            {
                var sizes = metric == SizeMetric.Logical ? tree.Size : tree.Alloc;
                for (int i = 0; i < Count; i++)
                {
                    tree.ChildList[start + i] = order[i];
                    sizes[order[i]] = value(i);
                }
                var expected = order.OrderByDescending(id => sizes[id]).ToArray();
                tree.SortChildren(metric);
                bool first = tree.Children(folder).SequenceEqual(expected);
                tree.SortChildren(metric);
                Check(sb, first && tree.Children(folder).SequenceEqual(expected) &&
                    tree.Children(other).SequenceEqual(new[] { sentinel }), "Explore preserves every ID and tie for " + what);
            }

            Verify(SizeMetric.OnDisk, i => (i % 3) * 4096L, "three cluster sizes");
            Verify(SizeMetric.Logical, i => i == Count - 1 ? long.MaxValue : i % 17 == 0 ? 0 : i % 1093,
                "a final overflow value after small sizes");
            Verify(SizeMetric.OnDisk, i => i % 23 == 0 ? (1L << 42) + i : i % 7 == 0 ? (1L << 32) : 0,
                "empty files mixed with large allocations");
            Verify(SizeMetric.Logical, i => i % 8 == 0 ? long.MinValue : i % 8 == 1 ? long.MaxValue : ((long)(i % 13) - 6) << 55,
                "signed keys including both limits");
            Verify(SizeMetric.Logical, i => (1L << 50) + (i % 4097), "one range with different low bits");
        }

        /// <summary>The tests of the scan history and the Disk changes page alone.</summary>
        internal static bool Changes(StringBuilder sb, string root, int times)
        {
            _fail = 0;
            ChangeFixtures(sb, Path.GetFullPath(root), times);
            return _fail == 0;
        }

        /// <summary>The tests of the search, the Largest files list, dates and the languages alone.</summary>
        internal static bool Search(StringBuilder sb, string root)
        {
            _fail = 0;
            root = Path.GetFullPath(root);
            SearchFixture(sb);
            SearchFilterFixtures.Run(sb, Path.Combine(root, "find"), (ok, what) => Check(sb, ok, what));
            LargestListFixture(sb);
            LargestFixture(sb, Path.Combine(root, "largest"));
            RegionFixtures.Run(Path.Combine(root, "region"), (ok, what) => Check(sb, ok, what));
            LanguageFixture(sb, Path.Combine(root, "language"));
            return _fail == 0;
        }

        static void ChangeFixtures(StringBuilder sb, string root, int times = 4)
        {
            SnapshotFixture(sb, Path.Combine(root, "snap"));
            ChangeHistoryFixtures.Run(Path.Combine(root, "change-history"), (ok, what) => Check(sb, ok, what), times);
            UI.Views.GrowthView.CheckList((ok, what) => Check(sb, ok, what));
            UI.Views.GrowthView.CheckRecent((ok, what) => Check(sb, ok, what));
            UI.Views.GrowthView.CheckEndpoints((ok, what) => Check(sb, ok, what));
        }

        public static bool Run(StringBuilder sb, string root, bool keep)
        {
            _fail = 0;
            root = Path.GetFullPath(root);
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new InvalidOperationException("Fixture directory must be empty or not exist: " + root);
            Directory.CreateDirectory(root);
            using var workspace = new FixtureWorkspace(root, keep);
            root = workspace.Folder;
            sb.AppendLine();
            sb.AppendLine("=== Fixture tests in " + root + " ===");

            XxHashVectors(sb);
            OpeningsList.Check((ok, what) => Check(sb, ok, what));
            WideFolders(sb);
            Check(sb, Benchmarks.ExploreOrder(sb, 8193, 2), "wide folders keep every entry in descending size order for both measures");
            var rows = new UI.TreeRowCollection((node, depth) => new UI.TreeRow { Node = node, Depth = depth });
            rows.Replace(new[] { new UI.TreeRowCollection.Entry(1, 0, true), new UI.TreeRowCollection.Entry(2, 0) }, 2);
            var sibling = rows[1];
            rows.InsertChildren(1, new[] { -2, 3 }, 0, 2, 1);
            var detail = rows[1];
            rows.InsertChildren(2, new[] { 4 }, 0, 1, 2);
            Check(sb, rows[0].IsExpanded && rows.IndexOf(sibling) == 4 && rows.DepthAt(2) == 2,
                "Explore keeps open folders and realized siblings across nested insertions");
            rows.RemoveChildren(1, 0, 2);
            rows.InsertChildren(1, new[] { -2 }, 0, 1, 1);
            Check(sb, rows.Count == 3 && rows[2] == sibling && rows.IndexOf(detail) == -1 && rows[1] != detail &&
                rows.CreatedCount == 3, "a collapsed detail cannot be mistaken for a row reusing its slot");
            CompressionFixture(sb, Path.Combine(root, "compression"));
            FilePermissionsFixtures.Run(sb, Path.Combine(root, "permissions"), (ok, what) => Check(sb, ok, what));
            LiveScanFixtures.Run(Path.Combine(root, "live-scan"), (ok, what) => Check(sb, ok, what));
            LiveScanFixtures.Unanswered(Path.Combine(root, "unanswered-scan"), (ok, what) => Check(sb, ok, what));
            StoppedSetFixtures.Run(Path.Combine(root, "stopped-sets"), (ok, what) => Check(sb, ok, what));
            FolderEditFixtures.Run(Path.Combine(root, "folder-edits"), (ok, what) => Check(sb, ok, what));
            CleanupFixture(sb, Path.Combine(root, "cleanup"));
            BinFixture(sb, Path.Combine(root, "bin-contents"));
            IgnoreFixture(sb, Path.Combine(root, "ignore"));
            DuplicateFixture(sb, Path.Combine(root, "dupes"));
            DuplicateProgressFixture(sb, Path.Combine(root, "dupe-progress"));
            DuplicateLiveFixtures.Run(Path.Combine(root, "dupe-live"), (pass, message) => Check(sb, pass, message));
            DuplicateSamplesFixtures.Run(Path.Combine(root, "dupe-samples"), (pass, message) => Check(sb, pass, message));
            WinappFixtures.Run(Path.Combine(root, "cleaning-lists"), (pass, message) => Check(sb, pass, message));
            CloudFixtures.Run(Path.Combine(root, "cloud-files"), (pass, message) => Check(sb, pass, message));
            CopyMarkFixtures.Run((pass, message) => Check(sb, pass, message));
            SimilarFolderFixtures.Run(Path.Combine(root, "similar-folders"), (pass, message) => Check(sb, pass, message));
            FarFolderFixtures.Run(Path.Combine(root, "far-folders"), (ok, message) => Check(sb, ok, message));
            FileHistoryFixtures.Run(Path.Combine(root, "file-actions"), (ok, message) => Check(sb, ok, message));
            WorkPlacesFixtures.Run(Path.Combine(root, "work-places"), (ok, message) => Check(sb, ok, message));
            DriveReadFixtures.Run(sb, Path.Combine(root, "drive-reads"), (ok, what) => Check(sb, ok, what));
            OrganizeFixtures.Run(sb, Path.Combine(root, "organize"), (ok, what) => Check(sb, ok, what));
            UndoFixtures.Run(Path.Combine(root, "undo"), null, 60, (ok, what) => Check(sb, ok, what));
            RenameFixtures.Run(sb, Path.Combine(root, "rename"), (ok, what) => Check(sb, ok, what));
            RenameScanFixtures.Run(Path.Combine(root, "rename from a scan"), (ok, what) => Check(sb, ok, what));
            DriveLabelFixtures.Run((ok, what) => Check(sb, ok, what));
            FilesOutFixtures.Run(Path.Combine(root, "files out"), (ok, what) => Check(sb, ok, what));
            RenameTagFixtures.Run(sb, Path.Combine(root, "rename-tags"), (ok, what) => Check(sb, ok, what));
            FatFixtures.Run(sb, (ok, what) => Check(sb, ok, what));
            FileErasureFixtures.Run(Path.Combine(root, "erase"), (ok, what) => Check(sb, ok, what));
            CopyFixtures.Run(Path.Combine(root, "copy"), (ok, what) => Check(sb, ok, what));
            OddPathFixtures.Run(Path.Combine(root, "odd paths"), (ok, what) => Check(sb, ok, what));
            DeleteFixture(sb, Path.Combine(root, "delete"));
            TreeFixture(sb, Path.Combine(root, "tree"));
            ChangeFixtures(sb, root);
            DevFolderFixture(sb, Path.Combine(root, "dev"));
            CsvFixture(sb, Path.Combine(root, "csv"));
            LinkGroupingFixture(sb, Path.Combine(root, "link-groups"));
            OpenHistoryFixture(sb, Path.Combine(root, "open-history"));
            HistoryDates((ok, what) => Check(sb, ok, what));
            RefreshFixture(sb, Path.Combine(root, "refresh"));
            RescanFixture(sb, Path.Combine(root, "rescan"));
            ColumnFixture(sb);
            ColumnDragFixtures.Run((ok, what) => Check(sb, ok, what));
            BackgroundChecks.Rules(sb, (ok, what) => Check(sb, ok, what));
            ScheduleRecordFixtures.Run(Path.Combine(root, "schedule record"), (ok, what) => Check(sb, ok, what));
            AppFolderFixture(sb);
            DataFolderFixtures.Run(sb, Path.Combine(root, "data-folder"), (ok, what) => Check(sb, ok, what));
            DamagedRecordFixtures.Run(Path.Combine(root, "damaged"), (ok, what) => Check(sb, ok, what));
            DataSafetyFixtures.Run(sb, Path.Combine(root, "data-safety"), (ok, what) => Check(sb, ok, what));
            LauncherGamesFixture(sb, Path.Combine(root, "launchers"));
            SearchFixture(sb);
            SearchFilterFixtures.Run(sb, Path.Combine(root, "find"), (ok, what) => Check(sb, ok, what));
            LargestListFixture(sb);
            var notHere = CommandLine.DeveloperCommands.Where(n => !CommandLine.Names.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            Check(sb, notHere.Count == 0, "every command the app sends people to the developer copy for is in it" + (notHere.Count == 0 ? "" : ": missing " + string.Join(", ", notHere)));
            // the order of the arguments does not matter: a switch before the command does not open the window instead
            Check(sb, CommandLine.IsHeadless(new[] { "--no-elevate", "--fixtures", @"C:\x" }) &&
                      string.Join(" ", CommandLine.CommandFirst(new[] { "--no-elevate", "--fixtures", @"C:\x", "--out", "f" })) == @"--fixtures C:\x --out f --no-elevate",
                  "a command is found wherever it is written, and its folder stays right after it");
            Check(sb, !CommandLine.IsHeadless(new[] { "--no-elevate", @"D:\Photos" }) && !CommandLine.IsHeadless(new[] { "--tray" }) && !CommandLine.IsHeadless(new string[0]),
                  "without a command, the arguments open the window as before");
            ReportFixture(sb, Path.Combine(root, "report"));
            string picker = Spacetide.UI.FolderPicker.CheckMultiSelect();
            Check(sb, picker == "", "the folder dialog that picks several folders at once can be set up" + (picker == "" ? "" : " (" + picker + ")"));
            LargestFixture(sb, Path.Combine(root, "largest"));
            sb.AppendLine("-- Fast scan and Fast refresh on a made-up index --");
            SyntheticMft.Run(sb, (ok, what) => Check(sb, ok, what));
            RecoverFixtures.Run(sb, Path.Combine(root, "recover"), (ok, what) => Check(sb, ok, what));
            RestoreFixtures.Run(sb, Path.Combine(root, "restore"), (ok, what) => Check(sb, ok, what));
            FileKindFixtures.Run(sb, (ok, what) => Check(sb, ok, what), why => sb.AppendLine("SKIP  " + why));
            SalvageFixtures.Run(sb, (ok, what) => Check(sb, ok, what));
            WslFixtures.Run(sb, (ok, what) => Check(sb, ok, what));
            DriveFixtures.Run(sb, Path.Combine(root, "drives"), (ok, what) => Check(sb, ok, what));
            SimpleViewFixture(sb, Path.Combine(root, "simple"));
            StartupRefreshFixture(sb, Path.Combine(root, "startup"));
            DisplaySettingsFixture(sb, Path.Combine(root, "display"));
            RegionFixtures.Run(Path.Combine(root, "region"), (ok, what) => Check(sb, ok, what));
            LanguageFixture(sb, Path.Combine(root, "language"));
            ReadingFixtures.Run((ok, what) => Check(sb, ok, what));
            TranslationFixtures.Run((ok, what) => Check(sb, ok, what), Path.Combine(root, "translation"));
            ThemeFixtures.Run(sb, Path.Combine(root, "looks"), (ok, what) => Check(sb, ok, what));
            ChartFixtures.Run(sb, Path.Combine(root, "charts"), (ok, what) => Check(sb, ok, what));
            PageChartFixtures.Run(Path.Combine(root, "page-charts"), (ok, what) => Check(sb, ok, what));
            SentenceFixtures.Run((ok, what) => Check(sb, ok, what));
            ExploreOptionFixtures.Run(sb, Path.Combine(root, "explore-options"), (ok, what) => Check(sb, ok, what));
            UpdateFixtures.Run(sb, Path.Combine(root, "updates"), (ok, what) => Check(sb, ok, what));
            UpdateDownloadFixtures.Run(sb, Path.Combine(root, "update-download"), (ok, what) => Check(sb, ok, what));
            MemoryReadoutFixture(sb, Path.Combine(root, "memory"));
            SettingsPageFixture(sb, Path.Combine(root, "settings-page"));

            sb.AppendLine(_fail == 0 ? "ALL FIXTURE TESTS PASSED" : _fail + " FIXTURE TEST(S) FAILED");
            return _fail == 0;
        }

        /// <summary>The title bar's memory figure, read both ways: as Task Manager counts it where Windows can, and as
        /// older Windows gives it.  Each is held against what .NET reads of the same process.  And its switch in
        /// Settings: on unless turned off, kept as chosen.</summary>
        static void MemoryReadoutFixture(StringBuilder sb, string dir)
        {
            const long mb = 1 << 20;
            using var me = Process.GetCurrentProcess();
            var sw = Stopwatch.StartNew();
            long shown = UI.Controls.MemoryReadout.Read(out bool privateWorkingSet);
            for (int i = 0; i < 9999; i++) UI.Controls.MemoryReadout.Read(out _);
            double each = sw.Elapsed.TotalMilliseconds / 10;   // microseconds
            long own = UI.Controls.MemoryReadout.Read(UI.Controls.MemoryReadout.WithPrivateWorkingSet);
            long set = UI.Controls.MemoryReadout.Read(UI.Controls.MemoryReadout.WithoutPrivateWorkingSet);
            me.Refresh();
            long workingSet = me.WorkingSet64, privateBytes = me.PrivateMemorySize64;
            // .NET's own query allocates, and the collection that can bring lets memory go: its figure lies between these two
            long after = UI.Controls.MemoryReadout.Read(UI.Controls.MemoryReadout.WithoutPrivateWorkingSet), slack = Math.Max(16 * mb, privateBytes / 10);
            // read moments apart, so the figures may differ by what was allocated meanwhile
            bool same = privateWorkingSet ? Math.Abs(shown - own) < 16 * mb : own == 0 && Math.Abs(shown - set) < 16 * mb;
            Check(sb, same && shown > mb, $"the title bar's memory figure is {shown / (double)mb:N1} MB, " +
                  (privateWorkingSet ? "the private working set Task Manager shows" : "the private bytes, as this Windows counts no private working set") +
                  $" (a reading takes {each:N2} microseconds)");
            Check(sb, own == 0 || own > mb && own <= workingSet + 16 * mb,
                  $"the private working set ({own / (double)mb:N1} MB) is part of the working set ({workingSet / (double)mb:N1} MB)");
            Check(sb, set > mb && privateBytes > Math.Min(set, after) - slack && privateBytes < Math.Max(set, after) + slack,
                  $"older Windows is asked for the private bytes ({set / (double)mb:N1} MB, then {after / (double)mb:N1} MB; .NET reads {privateBytes / (double)mb:N1} MB)");
            var usage = UI.Controls.MemoryReadout.ReadUsage();
            Check(sb, usage.Own > mb && usage.WorkingSet >= usage.Own - 16 * mb && Math.Abs(usage.SetAside - privateBytes) < Math.Max(16 * mb, privateBytes / 10),
                  $"the hover card's figures come from the same reading: {usage.Own / (double)mb:N1} MB of its own, {usage.WorkingSet / (double)mb:N1} MB " +
                  $"with shared files, {usage.SetAside / (double)mb:N1} MB set aside");

            // the five minutes the card's graph draws: a reading a second, the oldest let go of, a reading moments after
            // another taking its place; and what keeping it costs a reading
            var history = new UI.Controls.MemoryHistory();
            long second = Stopwatch.Frequency, t0 = 1000 * second;
            for (int i = 0; i < 350; i++) history.Add(t0 + i * second, (100 + i % 7) * mb);
            var timed = new UI.Controls.MemoryHistory();
            timed.Add(0, 0);
            sw.Restart();
            for (int i = 1; i <= 100000; i++) timed.Add(i * second, i);
            double add = sw.Elapsed.TotalMilliseconds * 1000 / 100000;
            int kept = history.Count;
            bool oldestFirst = history.At(0) == t0 + 50 * second && history.At(kept - 1) == t0 + 349 * second && history.Bytes(0) == (100 + 50 % 7) * mb;
            history.Add(t0 + 349 * second + second / 5, 500 * mb);
            bool replaced = history.Count == kept && history.Bytes(kept - 1) == 500 * mb;
            long recent = history.Highest(t0 + 345 * second), none = history.Highest(t0 + 400 * second);
            Check(sb, kept == UI.Controls.MemoryHistory.Length && oldestFirst && replaced && recent == 500 * mb && none == 0,
                  $"the card's five minutes: {kept} readings kept of 350, oldest first, one moments after the last takes its place, the highest of the last few found " +
                  $"(keeping a reading takes {add:N3} microseconds)");
            bool binary = !Core.Format.DecimalUnits;
            long r90 = UI.Controls.MemoryGraph.Round(90 * mb), r10 = UI.Controls.MemoryGraph.Round(10 * mb), r1500 = UI.Controls.MemoryGraph.Round(1500 * mb);
            Check(sb, !binary || r90 == 150 * mb && r10 == 15 * mb && r1500 == 2048 * mb && UI.Controls.MemoryGraph.Round(0) == 0,
                  $"the graph's scale ends on a round size above the highest: 90 MB under {Core.Format.Bytes(r90)}, 10 MB under {Core.Format.Bytes(r10)}, " +
                  $"1500 MB under {Core.Format.Bytes(r1500)}");

            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            bool fresh = UI.Settings.Read(file).ShowMemory;
            File.WriteAllText(file, "Chart=Treemap\r\n");
            bool older = UI.Settings.Read(file).ShowMemory;
            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var s = UI.Settings.Current;
            bool was = s.ShowMemory;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            try
            {
                s.ShowMemory = false;
                s.Save();
                bool off = !UI.Settings.Read(file).ShowMemory;
                s.ShowMemory = true;
                s.Save();
                Check(sb, fresh && older && off && UI.Settings.Read(file).ShowMemory,
                      "the memory figure shows for a new profile and for settings from before it, and Settings turns it off and on again");
            }
            finally
            {
                s.ShowMemory = was;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData);
            }
        }

        /// <summary>The settings added with the sections of the Settings page - on for a new profile and for settings from
        /// before them, kept as chosen, and nothing new kept in recent searches while that is off - and how its search
        /// reads words: capitals, accents and British spellings left aside, every word needed, a letter or two off only
        /// when asked for, and the places found marked in the text as it is written.</summary>
        static void SettingsPageFixture(StringBuilder sb, string dir)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            File.WriteAllText(file, "Chart=Treemap\r\n");
            var older = UI.Settings.Read(file);
            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var s = UI.Settings.Current;
            var movement = s.Movement;
            bool remember = s.RememberSearches;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            try
            {
                s.Movement = UI.Movement.Off;
                s.RememberSearches = false;
                s.Save();
                var off = UI.Settings.Read(file);
                int kept = s.RecentSearches.Count;
                UI.RecentSearches.Add("not kept while it is off");
                bool notKept = s.RecentSearches.Count == kept;
                s.Movement = UI.Movement.Normal;
                s.RememberSearches = true;
                s.Save();
                var on = UI.Settings.Read(file);
                File.WriteAllText(file, "Animations=False\r\n");   // as versions up to 1.5 kept it
                bool wasOff = UI.Settings.Read(file).Movement == UI.Movement.Off;
                File.WriteAllText(file, "Animations=True\r\n");
                bool wasOn = UI.Settings.Read(file).Movement == UI.Movement.Windows;
                Check(sb, older.Movement == UI.Movement.Windows && older.RememberSearches && !off.Animations && !off.RememberSearches && notKept &&
                          on.Animations && on.MovementTime == 220 && on.RememberSearches && wasOff && wasOn,
                      "Animations follow Windows and Remember recent searches is on at first and for settings from before them, kept as chosen, and nothing new is kept while searches are not remembered");
            }
            finally
            {
                s.Movement = movement;
                s.RememberSearches = remember;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData);
            }

            string[] Words(string query) => UI.SettingsSearch.Words(query);
            bool Finds(string text, string query, bool near = false)
            {
                string folded = UI.SettingsSearch.Fold(text, null);
                return UI.SettingsSearch.Matches(folded, UI.SettingsSearch.Split(folded), Words(query), near);
            }
            Check(sb, Words("  Colour  GREY colour ").SequenceEqual(new[] { "color", "gray" }) && Words(" ").Length == 0 && Words("Café").SequenceEqual(new[] { "cafe" }),
                  "the words of a settings search are folded, spelt as the app spells them, and each kept once");
            var names = new[] { "Disk usage", "Folder map", "Files", "3D pie", "Colour wheel" };
            Check(sb, UI.SettingsSearch.Words(" levels  Folder MAP levels", names).SequenceEqual(new[] { "folder map", "levels" }) &&
                      UI.SettingsSearch.Words("folder maps", names).SequenceEqual(new[] { "folder", "maps" }) && UI.SettingsSearch.Words("map folder", names).SequenceEqual(new[] { "map", "folder" }) &&
                      UI.SettingsSearch.Words("color wheel disk usage", names).SequenceEqual(new[] { "color wheel", "disk usage" }) && UI.SettingsSearch.Words(" ", names).Length == 0,
                  "the name of a chart or a section counts as one word of a settings search, whole and in its order only");
            const string rocket = "\U0001F680";
            Check(sb, Words(rocket + " CAFÉ").SequenceEqual(new[] { rocket, "cafe" }) &&
                      UI.SettingsSearch.Marks(rocket + " Café", Words(rocket + " cafe"), false).SequenceEqual(new[] { (0, 2), (3, 4) }) &&
                      UI.SettingsSearch.Fold("\uD800x\uDC00\uFFFF", null) == "\uD800x\uDC00\uFFFF",
                  "pasted emoji, accents and unmatched UTF-16 units keep their settings search and highlight positions");
            Check(sb, Finds("Light or dark", "DARK light") && Finds("Résumé size", "resume") && Finds("Chart colors", "colour") && Finds("Theme", "them") &&
                      !Finds("Light or dark", "dark theme") && !Finds("Light or dark", "dark theme", near: true),
                  "a setting is found by every word of the search, capitals and accents aside, the start of a word being enough");
            Check(sb, !Finds("Frequency schedule", "shedule") && Finds("Frequency schedule", "shedule", near: true) && Finds("Animations", "Animatoins", near: true) &&
                      UI.SettingsSearch.Near("shedul", "schedule") && !Finds("Folder map", "mop", near: true) && !Finds("Scan priority", "zzzz", near: true),
                  "a word a letter or two off is found only when asked for, and never in a word of three letters");
            Check(sb, UI.SettingsSearch.Distance("ab", "ba", 2) == 1 && UI.SettingsSearch.Distance("kitten", "sitting", 3) == 3 &&
                      UI.SettingsSearch.Distance("abcdef", "uvwxyz", 1) == 2 && UI.SettingsSearch.Distance("same", "same", 0) == 0,
                  "the letters between two words count a swap of two as one, and stop counting past the most allowed");
            var marks = UI.SettingsSearch.Marks("Windows can use the same theme", Words("windows THEME"), false);
            Check(sb, marks.SequenceEqual(new[] { (0, 7), (25, 5) }) &&
                      UI.SettingsSearch.Marks("Café size", Words("cafe"), false).SequenceEqual(new[] { (0, 4) }) &&
                      UI.SettingsSearch.Marks("Theme", Words("the theme"), false).SequenceEqual(new[] { (0, 5) }) &&
                      UI.SettingsSearch.Marks("Unfolded folders", Words("fold"), false).SequenceEqual(new[] { (9, 4) }) &&
                      UI.SettingsSearch.Marks("Light or dark", Words("t"), false).Count == 0 &&
                      UI.SettingsSearch.Marks("Frequency schedule", Words("shedule"), true).SequenceEqual(new[] { (10, 8) }) &&
                      UI.SettingsSearch.Marks("Frequency schedule", Words("shedule"), false).Count == 0,
                  $"the words found are marked where they begin a word of the text as written, places that overlap joined, a letter alone not ({string.Join(" ", marks)})");
        }

        /// <summary>The simple view: off for a first start and for settings from before it existed, kept as chosen.</summary>
        /// <summary>A command's report (--out) is written without ever ending the program over it: two copies of one
        /// command, given the same file, finished in the same moment on a real PC, and the second ended with
        /// "Something went wrong" instead of its report.</summary>
        static void ReportFixture(StringBuilder sb, string dir)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "report.txt");
            string plain = CommandLine.WriteReport(file, "one");
            Check(sb, plain == file && File.ReadAllText(file) == "one", "a command's report is written where --out says");

            // in use for a moment (another copy is writing its own there): written there all the same, a little later
            string soon;
            using (var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var let = new System.Threading.Timer(_ => held.Dispose(), null, 300, Timeout.Infinite);
                soon = CommandLine.WriteReport(file, "two");
                let.Dispose();
            }
            Check(sb, soon == file && File.ReadAllText(file) == "two", "a report whose file is in use for a moment is written there once it is free");

            // in use and staying so: the report goes beside it under a name of its own, and what was there is left alone
            string beside;
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                beside = CommandLine.WriteReport(file, "three");
            Check(sb, beside != null && beside != file && Path.GetDirectoryName(beside) == dir && Path.GetFileName(beside).StartsWith("report (") && beside.EndsWith(").txt") &&
                      File.ReadAllText(beside) == "three" && File.ReadAllText(file) == "two",
                  "a report whose file stays in use is written beside it under a name of its own, not lost" + (beside == null ? " - not written" : " (" + Path.GetFileName(beside) + ")"));

            // nowhere to write it: said, not thrown
            string nowhere = CommandLine.WriteReport(Path.Combine(dir, "no such folder", "report.txt"), "four");
            string noName = CommandLine.WriteReport(dir + @"\re<port>.txt", "five");      // (no name a file can have)
            Check(sb, nowhere == null && noName == null, "a report that cannot be written anywhere is said not to be written - the command still ends as a command does");
        }

        static void StartupRefreshFixture(StringBuilder sb, string dir)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            var prefs = UI.Settings.Read(file);
            Check(sb, prefs.ReopenLastScan && prefs.UpdateAtStart == UI.StartUpdate.Off, "a new profile reopens saved results with manual refresh");
            Check(sb, !prefs.AlwaysAdmin && !prefs.HideAdminNotice, "a new profile starts without asking for administrator rights, with the Fast scan reminder on");
            Check(sb, prefs.AskToScan, "a new profile suggests a scan for a drive that has none");
            File.WriteAllText(file, "AlwaysAdmin=True");
            Check(sb, !UI.Settings.Read(file).AlwaysAdmin, "AlwaysAdmin=True, the default earlier files were written with, no longer asks at every start");
            File.WriteAllText(file, "StartAsAdmin=True\r\nHideAdminNotice=True\r\nAskToScan=False");
            var chosen = UI.Settings.Read(file);
            Check(sb, chosen.AlwaysAdmin && chosen.HideAdminNotice && !chosen.AskToScan, "The choice to start as administrator, hide the startup reminder and have no scans suggested is kept");
            Check(sb, prefs.SearchSuggestions && !prefs.SearchSuggestionsAsked, "a new profile shows suggestions under an empty search box");
            chosen.SearchSuggestions = false;
            chosen.SearchSuggestionsAsked = true;
            string exported = Path.Combine(dir, "suggestions.ini");
            chosen.ExportPreferences(exported);
            Check(sb, UI.Settings.OnDisk(exported).TryGetValue("SearchSuggestions", out string shown) && shown == "False", "the choice to hide them goes along with exported settings");
            File.WriteAllText(file, "SearchSuggestions=False\r\nSearchSuggestionsAsked=True");
            chosen = UI.Settings.Read(file);
            Check(sb, !chosen.SearchSuggestions && chosen.SearchSuggestionsAsked, "and is kept");
            foreach (string legacy in new[] { "RefreshOnStart=True", "UpdateAtStart=Background\r\nRefreshOnStart=True", "AlwaysAdmin=False", "UpdateAtStart=999" })
            {
                File.WriteAllText(file, legacy);
                Check(sb, UI.Settings.Read(file).UpdateAtStart == UI.StartUpdate.Off, "manual startup refresh for " + legacy.Replace("\r\n", ", "));
            }
            File.WriteAllText(file, "UpdateAtStart=Visible");
            Check(sb, UI.Settings.Read(file).UpdateAtStart == UI.StartUpdate.Visible, "a previous Show progress choice is preserved");

            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            try
            {
                foreach (UI.StartUpdate mode in Enum.GetValues(typeof(UI.StartUpdate)))
                {
                    prefs.UpdateAtStart = mode;
                    prefs.Save();
                    Check(sb, UI.Settings.Read(file).UpdateAtStart == mode, "startup refresh survives a restart when set to " + mode);
                }
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData); }
        }

        static void AlertSettings(StringBuilder sb, string file)
        {
            const string volume = @"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}", stick = @"\\?\Volume{11111111-89ab-cdef-0123-456789abcdef}";
            bool Defaults(UI.Settings s) => s.ShowTrayIcon && s.SpaceAlerts && s.LowSpaceGB == 0 && s.AlertGB == 5 && s.AlertDrives.Count == 0 && s.AlertsTold.Count == 0 && !s.AlertsBegan;
            bool known = Defaults(new UI.Settings()) && !new UI.Settings().Entries().Any(entry => entry.Key.StartsWith("Alert") && entry.Key != "AlertGB" || entry.Key is "ShowTrayIcon" or "SpaceAlerts" or "LowSpaceGB");
            File.WriteAllText(file, "ShowTrayIcon=maybe\nSpaceAlerts=\nLowSpaceGB=33\nAlertDrive.0=>\nAlertDrive.1=x" + volume + ">C\nAlertDrive.2=+\nAlertTold.0=\nAlertTold.1=7" + volume + "\nAlertTold.2=1");
            Check(sb, known && Defaults(UI.Settings.Read(file)), "a new profile has the icon and disk space alerts on, and so has one with damaged lines");
            var chosen = new UI.Settings { ShowTrayIcon = false, SpaceAlerts = false, LowSpaceGB = 50, AlertGB = 100, AlertsBegan = true };
            chosen.WatchSpaceOf(volume, disk: true, on: false, "Data > more (D:)");
            chosen.WatchSpaceOf(stick, disk: false, on: true, "Stick (S:)");
            (chosen.AlertsTold[volume], chosen.AlertsTold["Z:\\"]) = (2, 1);
            File.WriteAllLines(file, chosen.Entries().Select(entry => entry.Key + "=" + entry.Value));
            var back = UI.Settings.Read(file);
            Check(sb, !back.ShowTrayIcon && !back.SpaceAlerts && back.LowSpaceGB == 50 && back.AlertGB == 100 && back.AlertsBegan && back.AlertDrives.Count == 2 &&
                back.AlertDrives[volume.ToUpperInvariant()] == (false, "Data > more (D:)") && back.AlertDrives[stick] == (true, "Stick (S:)") &&
                back.AlertsTold.Count == 2 && back.AlertsTold[volume] == 2 && back.AlertsTold["z:\\"] == 1, "the choices for disk space alerts, the drives picked for them and what was said of each are kept");
        }

        static void DisplaySettingsFixture(StringBuilder sb, string dir)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            bool Defaults(UI.Settings s) => s.CompareBars == new UI.Settings().CompareBars && s.CompareBars == UI.BarComparison.Location && s.BoldFolderPercent == 0 &&
                s.FileDates == UI.FileDateStyle.Relative && s.PathsOnHover == UI.PathsOnHover.Full && s.LowSpacePercent == 10;
            Check(sb, Defaults(UI.Settings.Read(file)), "new profiles compare with the location, ordinary names, relative dates and a 10% free space warning");
            File.WriteAllText(file, "BarComparison=no\nBoldFolderPercent=77\nFileDates=-1\nPathsOnHover=7\nLowSpacePercent=99");
            Check(sb, Defaults(UI.Settings.Read(file)), "invalid display preferences use the original defaults");
            var prefs = new UI.Settings { CompareBars = UI.BarComparison.Parent, BoldFolderPercent = 25,
                FileDates = UI.FileDateStyle.Seconds, PathsOnHover = UI.PathsOnHover.FromFolder, LowSpacePercent = 15 };
            File.WriteAllLines(file, prefs.Entries().Select(kv => kv.Key + "=" + kv.Value));
            var back = UI.Settings.Read(file);
            Check(sb, back.CompareBars == prefs.CompareBars && back.BoldFolderPercent == 25 &&
                back.FileDates == prefs.FileDates && back.PathsOnHover == prefs.PathsOnHover && back.LowSpacePercent == 15, "folder display, file dates, hover paths and low space settings round trip");
            AlertSettings(sb, file);
            Check(sb, back.FolderWeight(0.25) == System.Windows.FontWeights.Bold && back.FolderWeight(0.2499) == System.Windows.FontWeights.Normal,
                "bold folders include the exact threshold");
            var date = new DateTime(2025, 4, 8, 14, 30, 12, DateTimeKind.Local);
            long ft = date.ToFileTimeUtc();
            string Shown(string region) => RegionFixtures.In(region, () => back.LastChange(ft));
            bool dates = Shown("en-US") == "4/8/2025 2:30:12 PM" && Shown("de-DE") == "08.04.2025 14:30:12" && back.LastChange(0) == "" && back.LastChange(long.MaxValue) == "";
            foreach (var style in new[] { UI.FileDateStyle.Relative, UI.FileDateStyle.Time })
            {
                back.FileDates = style;
                dates &= back.LastChange(5) == "";   // (the day Windows counts from: nobody wrote a date)
            }
            back.FileDates = UI.FileDateStyle.Time;
            dates &= back.LastChange(ft) == Format.Date(ft);
            back.FileDates = UI.FileDateStyle.Date;
            dates &= Shown("en-US") == "4/8/2025" && Shown("de-DE") == "08.04.2025";
            back.FileDates = UI.FileDateStyle.Relative;
            Check(sb, dates && back.LastChange(ft) == Format.Age(ft) && back.LastChange(DateTime.UtcNow.ToFileTimeUtc()) == "Just now", "Last change uses local dates in the region's form, optional seconds, or age and leaves missing timestamps blank");

            // a date in the future has no age, and is not when a folder last changed
            DateTime now = DateTime.UtcNow, ahead = now.AddYears(3), before = now.AddDays(-9);
            Check(sb, Format.Age(ahead.ToFileTimeUtc()) == Format.Day(ahead.ToLocalTime()) && Format.Age(now.AddMinutes(2).ToFileTimeUtc()) == "just now" &&
                Format.Age(before.ToFileTimeUtc()) == "9 days ago", "a date in the future is written as a date; a clock a little ahead still says just now");
            var b = new TreeBuilder(16, 256, false);
            int root = b.AddNode(-1, @"X:\", Core.NodeFlags.Directory);
            int Add(int parent, string name, DateTime changed, Core.NodeFlags flags = Core.NodeFlags.None)
            {
                int id = b.AddNode(parent, name, flags);
                b.Modified[id] = changed.ToFileTimeUtc();
                return id;
            }
            int mixed = Add(root, "mixed", now.AddDays(-400), Core.NodeFlags.Directory), odd = Add(root, "odd", now.AddDays(-30), Core.NodeFlags.Directory),
                late = Add(root, "late", ahead, Core.NodeFlags.Directory), bare = Add(root, "bare", ahead, Core.NodeFlags.Directory);
            Add(mixed, "a.txt", ahead);
            Add(mixed, "b.txt", before);
            Add(odd, "c.txt", ahead);
            Add(late, "d.txt", now.AddDays(-20));
            var tree = FileTree.Build(b, root, @"X:\");
            long Day(int days) => now.AddDays(days).ToFileTimeUtc();
            Check(sb, tree.Modified[mixed] == before.ToFileTimeUtc() && tree.Modified[odd] == Day(-30) && tree.Modified[late] == Day(-20) &&
                tree.Modified[bare] == ahead.ToFileTimeUtc() && tree.Modified[tree.Root] == before.ToFileTimeUtc(),
                "a folder last changed with its newest file that is not dated in the future");
        }

        static void SimpleViewFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- the simple view --");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            Check(sb, !Spacetide.UI.Settings.Read(file).Simple, "a first start shows the full chart controls");
            File.WriteAllText(file, "AlwaysAdmin=True\r\nChart=Treemap\r\nRecentDays=14\r\n");
            var before = Spacetide.UI.Settings.Read(file);
            Check(sb, !before.Simple && before.Chart == Spacetide.UI.ChartKind.Treemap && before.RecentDays == 14,
                "settings from before there was a simple view keep every tool, and everything else as it was");
            File.WriteAllText(file, "Simple=nonsense\r\n");
            Check(sb, !Spacetide.UI.Settings.Read(file).Simple, "a value that is neither yes nor no leaves every tool showing");
            // saved and read back, both ways, through the app's own Save (into this folder, not the real settings)
            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var s = Spacetide.UI.Settings.Current;
            bool was = s.Simple;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            try
            {
                s.Simple = true;
                s.Save();
                bool on = Spacetide.UI.Settings.Read(file).Simple;
                s.Simple = false;
                s.Save();
                Check(sb, on && !Spacetide.UI.Settings.Read(file).Simple, "the choice is saved, and read back as it was made");
            }
            finally
            {
                s.Simple = was;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData);
            }
        }

        /// <summary>Cards and tiles fill the available width.</summary>
        static void ColumnFixture(StringBuilder sb)
        {
            sb.AppendLine("-- responsive cards --");
            // rows of cards and tiles (Overview's drives, Drive health's figures): they end at the edge, whatever the width
            var wrong = new List<string>();
            foreach (double width in new[] { 318.0, 500, 778, 1000, 1238, 1280, 2000 })
                foreach (int items in new[] { 1, 2, 3, 5, 9 })
                    foreach (bool share in new[] { false, true })
                    {
                        int columns = Spacetide.UI.Controls.FillPanel.Columns(width, items, 318, double.PositiveInfinity, 16, share, out double each);
                        bool fills = Math.Abs(columns * each + 16 * (columns - 1) - width) < 0.001;
                        bool fits = each >= 318 - 0.001 || columns == 1;
                        bool most = share || columns == Math.Max(1, (int)Math.Floor((width + 16) / (318 + 16)));
                        if (!fills || !fits || !most || columns < 1) wrong.Add($"{width:0} wide, {items} items{(share ? ", shared" : "")}: {columns} of {each:0.#}");
                    }
            var ragged = new List<string>();
            foreach (int items in new[] { 12, 15, 16 })
                for (double width = 564; width < 1120; width += 60)
                {
                    var tiles = new Spacetide.UI.Controls.FillPanel { MinItemWidth = 138, Gap = 4, ShareRow = true, Even = true };
                    for (int i = 0; i < items; i++) tiles.Children.Add(new System.Windows.Controls.Border { Height = 10 });
                    tiles.Measure(new System.Windows.Size(width, double.PositiveInfinity));
                    int rows = (int)Math.Round((tiles.DesiredSize.Height + 4) / 14);
                    if (items % rows != 0) ragged.Add($"{items} in {width:0}: {rows} rows");
                }
            Check(sb, ragged.Count == 0, "many tiles stand in rows that are all full" + (ragged.Count == 0 ? "" : " - not: " + string.Join("; ", ragged)));
            int five = Spacetide.UI.Controls.FillPanel.Columns(740, 5, 150, 280, 10, true, out double tile);
            int capped = Spacetide.UI.Controls.FillPanel.Columns(1242, 2, 150, 280, 10, true, out double cappedTile);
            Check(sb, wrong.Count == 0 && five == 3 && Math.Abs(tile - 240) < 0.001 && capped == 2 && cappedTile == 280,
                "cards in rows: as many columns as fit, each an even share, the row ending at the edge; five tiles that do not fit one row stand as 3 and 2, and a tile stops growing at its limit" +
                (wrong.Count == 0 ? "" : " - " + string.Join("; ", wrong)) + $" (five in 740: {five} of {tile:0.#}; two in 1,242: {capped} of {cappedTile:0.#})");
        }

        /// <summary>--largest: the biggest files of a folder, with and without what is hidden.</summary>
        static void LargestFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- largest files (command line) --");
            Write(Path.Combine(dir, "a.bin"), 5000, 0);
            Write(Path.Combine(dir, "b.bin"), 9000, 0);
            Write(Path.Combine(dir, @"sub\c.bin"), 7000, 0);
            Write(Path.Combine(dir, @"sub\deep\d.bin"), 100, 0);
            Write(Path.Combine(dir, @"secret\big.bin"), 20000, 0);
            Write(Path.Combine(dir, "x.bin"), 15000, 0);
            File.SetAttributes(Path.Combine(dir, "x.bin"), FileAttributes.Hidden);
            new DirectoryInfo(Path.Combine(dir, "secret")).Attributes |= FileAttributes.Hidden;
            var t = ScanDir(dir);
            string Names(List<int> files) => string.Join(",", files.Select(f => t.GetName(f)));

            var all = LargestFiles.Top(t, t.Root, 3, false, false, out long seenAll);
            Check(sb, Names(all) == "big.bin,x.bin,b.bin" && seenAll == 6, $"the three largest of six files, largest first ({Names(all)}; {seenAll} looked at)");
            var visible = LargestFiles.Top(t, t.Root, 3, false, true, out long seenVisible);
            Check(sb, Names(visible) == "b.bin,c.bin,a.bin" && seenVisible == 4, $"without hidden files and hidden folders, like Get-ChildItem ({Names(visible)}; {seenVisible} looked at)");
            int sub = t.FindByPath(Path.Combine(dir, "sub"));
            var below = LargestFiles.Top(t, sub, 10, false, false, out _);
            Check(sb, Names(below) == "c.bin,d.bin", $"only below the folder that was asked for ({Names(below)})");
            Check(sb, LargestFiles.Top(t, t.Root, 100, true, false, out _).Count == 6, "asking for more files than there are returns them all");
            var text = new StringBuilder();
            LargestFiles.Run(text, dir, 2, false, false, ScanMethod.Enumerate);
            string[] lines = text.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Check(sb, lines.Length >= 4 && lines[0] == "Size(GB) FullName" && lines[2].EndsWith(Path.Combine(dir, @"secret\big.bin")) && lines[3].EndsWith(Path.Combine(dir, "x.bin")),
                "the table has the PowerShell command's columns and full paths");
        }

        /// <summary>Installed apps: which folder an app is said to live in.</summary>
        static void AppFolderFixture(StringBuilder sb)
        {
            sb.AppendLine("-- app folders --");
            var A = (Func<string, string, string[], string>)((name, publisher, folders) => Spacetide.Core.Programs.InstalledApps.MatchFolderForTest(name, publisher, folders));
            string[] pf =
            {
                @"|PowerShell|C:\PF\PowerShell", @"PowerShell|7|C:\PF\PowerShell\7", @"|PuTTY|C:\PF\PuTTY", @"|nodejs|C:\PF\nodejs",
                @"|Python|C:\LP\Python", @"Python|Python312|C:\LP\Python\Python312", @"Python|Python313|C:\LP\Python\Python313", @"Python|Launcher|C:\LP\Python\Launcher",
                @"|Epson Software|C:\PF\Epson Software", @"Epson Software|Event Manager|C:\PF\Epson Software\Event Manager",
                @"|Epic Games|C:\PF\Epic Games", @"Epic Games|Epic Online Services|C:\PF\Epic Games\Epic Online Services",
                @"|Common Files|C:\PF\Common Files", @"|Microsoft|C:\PF\Microsoft", @"Microsoft|Edge|C:\PF\Microsoft\Edge",
            };
            Check(sb, A("PowerShell 7.6.10.0-x64", "Microsoft Corporation", pf) == @"C:\PF\PowerShell", "a version after the name is ignored (PowerShell 7.6.10.0-x64)");
            Check(sb, A("PuTTY release 0.80 (64-bit)", "Simon Tatham", pf) == @"C:\PF\PuTTY", "\"release 0.80 (64-bit)\" is ignored");
            Check(sb, A("Python 3.12.2 (64-bit)", "Python Software Foundation", pf) == @"C:\LP\Python\Python312", "the version picks the right folder of several (Python312)");
            Check(sb, A("Python 3.13.1 (64-bit)", "Python Software Foundation", pf) == @"C:\LP\Python\Python313", "...and the other version its own (Python313)");
            Check(sb, A("Epson Event Manager", "Seiko Epson Corporation", pf) == @"C:\PF\Epson Software\Event Manager", "vendor folder plus product folder (Epson Software\\Event Manager)");
            Check(sb, A("Epic Online Services", "Epic Games, Inc.", pf) == @"C:\PF\Epic Games\Epic Online Services", "a long enough folder name one level down is enough");
            Check(sb, A("Microsoft Edge", "Microsoft Corporation", pf) == @"C:\PF\Microsoft\Edge", "publisher folder plus product folder (Microsoft\\Edge)");
            Check(sb, A("Dolby Vision Provisioning Utility", "Dolby", pf) == null, "an app with no matching folder gets none (no guessing)");
            Check(sb, A("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.38.33130", "Microsoft Corporation", pf) == null, "a runtime is not pinned on a vendor folder");

            var F = (Func<string, string>)Spacetide.Core.Programs.InstalledApps.FolderOfForTest;
            Check(sb, F(@"C:\ProgramData\Package Cache\{aa4fd47d}\PowerShell-7.msi.exe") == null, "an installer in \"Package Cache\" says nothing about where the app is");
            Check(sb, F(@"C:\Program Files (x86)\InstallShield Installation Information\{1234}\setup.exe") == null, "nor does one in \"InstallShield Installation Information\"");
            Check(sb, F(@"C:\Program Files (x86)\epson\escndv\setup\setup.exe") == @"C:\Program Files (x86)\epson\escndv", "an uninstaller in a \"setup\" sub folder points one level up");
            Check(sb, F(@"C:\Program Files\qBittorrent\uninst.exe") == @"C:\Program Files\qBittorrent", "an uninstaller in the app's folder points at that folder");
            Check(sb, Spacetide.Core.Programs.InstalledApps.CleanPathForTest("\"C:\\Program Files (x86)\\Lenovo\\VantageService\\\\5.1\\\"") == @"C:\Program Files (x86)\Lenovo\VantageService\5.1", "a doubled separator in a registered path is repaired");

            // Against a scan: every Steam game uninstalls through steam.exe, so Steam's folder is a candidate for all of
            // them - but it is Steam's.  A game gets its own folder when the scan has it, and no folder when it does not.
            var tree = Spacetide.Cli.DemoTree.Make(DateTime.Now);
            const string steam = @"C:\Program Files (x86)\Steam", common = steam + @"\steamapps\common\";
            Spacetide.Core.Programs.InstalledApp Game(string name, bool onDisk)
            {
                var g = new Spacetide.Core.Programs.InstalledApp { Name = name, Publisher = "A Studio", InstallLocation = common + name, UninstallString = "\"" + steam + "\\steam.exe\" steam://uninstall/1" };
                g.CandidateFolders.Add(g.InstallLocation);
                g.CandidateFolders.Add(steam);   // the folder of its uninstaller
                if (onDisk) { g.DiskFolder = g.InstallLocation; g.FoundBy = "install location"; }
                return g;
            }
            var elsewhere = Game("Halls of Torment", true);   // on the drive, in a folder this scan does not have
            var here = Game("Skyreach", true);                  // its folder is in the scan
            var gone = Game("Old Game", false);                 // its folder was deleted
            var steamApp = new Spacetide.Core.Programs.InstalledApp { Name = "Steam", Publisher = "Valve Corporation", InstallLocation = steam, DiskFolder = steam, FoundBy = "install location", UninstallString = steam + @"\uninstall.exe" };
            var apps = Spacetide.Core.Programs.InstalledApps.ForTest(elsewhere, here, gone, steamApp);
            apps.Attach(tree);
            Check(sb, elsewhere.Node < 0, "a Steam game whose folder is not in the scan is not pinned on Steam's folder (it uninstalls through steam.exe)");
            Check(sb, gone.Node < 0, "...nor is one whose folder is gone");
            Check(sb, here.Node >= 0 && here.Node == tree.FindByPath(common + "Skyreach"), "a game whose folder is in the scan gets that folder, where Explore offers to uninstall it");
            Check(sb, apps.ForNode(tree.FindByPath(steam))?.Name == "Steam", "Steam's folder is Steam's");
            Check(sb, elsewhere.CanUninstall && gone.CanUninstall, "games outside the scan keep their Uninstall button in Installed apps");
        }

        /// <summary>Games from launchers that do not tell Windows: Battle.net's product list and Epic's manifests.</summary>
        static void LauncherGamesFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- games from Battle.net and Epic --");
            string Folder(params string[] parts) { string p = Path.Combine(new[] { dir }.Concat(parts).ToArray()); Directory.CreateDirectory(p); return p; }

            // Battle.net: the product list as protocol buffers - id (1), code (2), settings (3) with the folder (1)
            string agent = Folder("ProgramData", "Battle.net", "Agent"), bna = Folder("Battle.net"), wow = Folder("World of Warcraft");
            File.WriteAllText(Path.Combine(wow, ".build.info"), "Branch!STRING:0|Active!DEC:1");
            File.WriteAllText(Path.Combine(wow, "World of Warcraft Launcher.exe"), "");
            File.WriteAllText(Path.Combine(wow, "Battle.net.dll"), "");
            byte[] Bytes(int field, byte[] body)
            {
                var b = new List<byte> { (byte)(field << 3 | 2) };
                for (int n = body.Length; ; n >>= 7) { if (n < 0x80) { b.Add((byte)n); break; } b.Add((byte)(n & 0x7F | 0x80)); }
                b.AddRange(body);
                return b.ToArray();
            }
            byte[] Text(int field, string s) => Bytes(field, Encoding.UTF8.GetBytes(s));
            byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
            byte[] Product(string uid, string code, string folder, string edition = "", bool? installed = null) =>
                Bytes(1, Join(Text(1, uid), Text(2, code), Bytes(3, Join(Text(1, folder.Replace('\\', '/')), Text(2, "us"), new byte[] { 0x18, 0x96, 0x01 }, Text(13, edition))),
                    installed.HasValue ? Bytes(4, Bytes(1, new byte[] { 8, (byte)(installed.Value ? 1 : 0) })) : Array.Empty<byte>(), new byte[] { 0x29, 1, 2, 3, 4, 5, 6, 7, 8 }));
            string retail = Folder("World of Warcraft", "_retail_"), classic = Folder("World of Warcraft", "_classic_");
            File.WriteAllBytes(Path.Combine(retail, "retail.bin"), new byte[8192]);
            File.WriteAllBytes(Path.Combine(classic, "classic.bin"), new byte[16384]);
            File.WriteAllBytes(Path.Combine(Folder("World of Warcraft", "Data"), "archive.bin"), new byte[65536]);
            byte[] db = Join(Product("agent", "agent", agent), Product("battle.net", "bna", bna), Product("wow", "wow", wow, "_retail_", installed: true),
                             Product("wow_classic", "wow_classic", wow, "_classic_"), Product("oops", "oops", wow, ".."),
                             Product("old", "old", wow, "_retail_", installed: false),
                             Product("missing", "missing", wow, "_missing_"), Product("diablo3", "d3", Path.Combine(dir, "Diablo III")));
            string dbFile = Path.Combine(agent, "product.db");
            File.WriteAllBytes(dbFile, db);
            const string uninst = "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --lang=enUS";
            const string client = "\"C:\\Games\\Battle.net\\Battle.net.exe\"";
            var registered = new InstalledApp { Name = "Classic edition", RegistryPath = @"HKLM\Classic", InstallLocation = wow, UninstallString = uninst + " --uid=wow_classic" };
            var clientApp = new InstalledApp { Name = "Battle.net", InstallLocation = bna, UninstallString = uninst + " --uid=battle.net" };
            var bnet = new List<InstalledApp> { registered, clientApp };
            InstalledApps.AddBattleNetGames(bnet, dbFile, client);
            Check(sb, bnet.Count == 3 && bnet.Contains(registered) && registered.EditionFolder == classic && bnet[2].EditionFolder == retail &&
                      bnet[2].DisplayIcon.EndsWith("World of Warcraft Launcher.exe") && registered.Key != bnet[2].Key,
                "Battle.net matches the registered edition by ID and finds the separate manifest-only edition; helpers and missing or escaping folders stay out");
            Check(sb, registered.UninstallString == client + " --game=wow_classic" && bnet[2].UninstallString == client + " --game=wow" &&
                      registered.CanUninstall && registered.UninstallInLauncher && registered.HowUninstalled.Contains("gear menu") && clientApp.UninstallString == uninst + " --uid=battle.net",
                "both editions open their own game in Battle.net; the desktop app retains its own uninstaller");
            var apps = InstalledApps.ForTest(bnet.ToArray());
            var scan = ScanDir(wow);
            apps.Attach(scan);
            var rows = UI.Views.AppRow.Measure(apps, scan, out long total);
            Check(sb, rows[0].Bytes == scan.Alloc[scan.FindByPath(classic)] && rows[2].Bytes == scan.Alloc[scan.FindByPath(retail)] &&
                      rows[0].SizeNote == "Edition only" && total == scan.Alloc[scan.Root] && total > rows[0].Bytes + rows[2].Bytes,
                "edition rows measure their own files; the installation total includes the shared archive exactly once");
            Check(sb, apps.IsInstallFolder(scan.Root) && apps.Containing(scan.FindByPath(Path.Combine(wow, "Data"))) == null &&
                      apps.Containing(scan.FindByPath(classic)) == registered,
                "cleanup protects shared game files and Explore offers the matching uninstaller inside an edition");
            scan = ScanDir(retail);
            apps.Attach(scan);
            rows = UI.Views.AppRow.Measure(apps, scan, out total);
            Check(sb, !rows[0].Measured && rows[2].Measured && total == scan.Alloc[scan.Root], "a scan of one edition counts only that edition");
            var other = new InstalledApp { Name = "Other product", InstallLocation = wow };
            var same = new InstalledApp { Name = "Same folder", InstallLocation = wow };
            apps = InstalledApps.ForTest(other, same, registered);
            scan = ScanDir(wow);
            apps.Attach(scan);
            rows = UI.Views.AppRow.Measure(apps, scan, out total);
            Check(sb, rows[0].SizeText == "Shared" && rows[1].Bytes == 0 && total == scan.Alloc[scan.Root],
                "two apps claiming the same folder and an app beneath it never multiply the measured bytes");
            File.WriteAllBytes(dbFile, db.Take(db.Length - 30).ToArray());
            var partial = new List<InstalledApp>();
            InstalledApps.AddBattleNetGames(partial, dbFile, "");
            Check(sb, partial.Count == 2 && partial.All(a => !a.CanUninstall) && partial[0].Key != partial[1].Key,
                "a cut-off product list retains complete editions with distinct identities; a missing launcher disables the action");
            Check(sb, !InstalledApps.Gone(InstalledApps.ForTest(registered), InstalledApps.ForTest(partial.ToArray())).Any(),
                "the same Battle.net edition moving from a Windows entry to a launcher entry is still installed");
            var registryOnly = new InstalledApp { Name = "Game", UninstallString = uninst + " --uid=testgame" };
            InstalledApps.AddBattleNetGames(new List<InstalledApp> { registryOnly }, Path.Combine(dir, "none.db"), client);
            Check(sb, registryOnly.UninstallString == client + " --game=testgame", "a registry-only game opens its Battle.net page even without a product database");

            // Epic: one JSON manifest per install
            string manifests = Folder("Epic", "Manifests"), alan = Folder("Epic Games", "AlanWake2");
            File.WriteAllText(Path.Combine(alan, "AlanWake2.exe"), "");
            string J(string s) => s.Replace("\\", "\\\\");
            void Manifest(string file, string name, string app, string main, string folder, bool incomplete = false, long size = 90194313216,
                string catalog = "", string item = "") =>
                File.WriteAllText(Path.Combine(manifests, file),
                    "{\n\t\"FormatVersion\": 0,\n\t\"bIsIncompleteInstall\": " + (incomplete ? "true" : "false") + ",\n\t\"LaunchExecutable\": \"AlanWake2.exe\",\n" +
                    "\t\"DisplayName\": \"" + name + "\",\n\t\"InstallLocation\": \"" + J(folder) + "\",\n\t\"InstallSize\": " + size + ",\n" +
                    "\t\"CatalogNamespace\": \"" + catalog + "\",\n\t\"CatalogItemId\": \"" + item + "\",\n" +
                    "\t\"InstallTags\": [],\n\t\"AppName\": \"" + app + "\",\n\t\"MainGameAppName\": \"" + main + "\"\n}");
            Manifest("A1.item", "Alan Wake 2", "Dill", "Dill", alan, catalog: "test/cat", item: "base&game");
            Manifest("A2.item", "Alan Wake 2: Night Springs", "DillDLC1", "Dill", alan, size: 4096, catalog: "test/cat", item: "addon");
            Manifest("Duplicate.item", "Night Springs", "DillDLC1", "Dill", alan, size: 4096);
            Manifest("Unfinished.item", "Unfinished add-on", "DillDLC2", "Dill", alan, incomplete: true);
            Manifest("Other.item", "Another game's add-on", "OtherDLC", "Other", alan);
            Manifest("Elsewhere.item", "An add-on on another drive", "DillDLC3", "Dill", Folder("Elsewhere"));
            Manifest("B.item", "Half Downloaded", "Half", "Half", Folder("Epic Games", "Half"), incomplete: true);
            Manifest("C.item", "Deleted Game", "Gone", "Gone", Path.Combine(dir, "Epic Games", "Gone"));
            const string launcher = "\"C:\\Program Files\\Epic Games\\Launcher\\Portal\\Binaries\\Win64\\EpicGamesLauncher.exe\"";
            var epic = Spacetide.Core.Programs.InstalledApps.EpicGamesForTest(manifests, launcher);
            Check(sb, epic.Count == 1 && epic[0].Name == "Alan Wake 2" && epic[0].InstallLocation.Equals(alan, StringComparison.OrdinalIgnoreCase) && epic[0].EstimatedBytes == 90194313216 + 4096,
                "Epic: one row includes each completed add-on for this game and folder once; missing games and unfinished downloads stay out");
            const string library = "com.epicgames.launcher://store/library";
            const string gameLink = library + "?sort=PurchaseDate&sandboxId=test%2Fcat&catalogItemId=base%26game";
            Check(sb, epic.Count == 1 && epic[0].UninstallInLauncher && epic[0].UninstallString == gameLink &&
                      InstalledApps.UninstallCommand(gameLink).FileName == gameLink && epic[0].HowUninstalled.Contains("... menu beside Alan Wake 2"),
                "...and Uninstall filters the Epic Library to the base game using its escaped catalog IDs");
            Check(sb, Spacetide.Core.Programs.InstalledApps.EpicGamesForTest(manifests, "").Count == 1 && !Spacetide.Core.Programs.InstalledApps.EpicGamesForTest(manifests, "")[0].CanUninstall,
                "...and without the launcher the game is still listed, with no Uninstall button");

            // a game Windows lists already is not listed twice
            var epicRegistered = new InstalledApp { Name = "Alan Wake 2", InstallLocation = alan, UninstallString = launcher };
            var list = new List<InstalledApp> { epicRegistered };
            InstalledApps.AddEpicGamesForTest(list, epic);
            Check(sb, list.Count == 1 && epicRegistered.UninstallString == epic[0].UninstallString && epicRegistered.EstimatedBytes == epic[0].EstimatedBytes,
                "an Epic game listed by Windows keeps one row and the Library handoff");
            var libraryEntry = new InstalledApp { Name = "Alan Wake 2", InstallLocation = alan, UninstallString = library };
            InstalledApps.AddEpicGamesForTest(new List<InstalledApp> { libraryEntry }, epic);
            Check(sb, libraryEntry.UninstallInLauncher && libraryEntry.UninstallString == gameLink, "a generic Epic Library entry opens the game's filtered Library");
            var nativeEntry = new InstalledApp { Name = "Alan Wake 2", InstallLocation = alan, UninstallString = launcher + " --example-game-specific-command" };
            InstalledApps.AddEpicGamesForTest(new List<InstalledApp> { nativeEntry }, epic);
            Check(sb, !nativeEntry.UninstallInLauncher && nativeEntry.UninstallString == launcher + " --example-game-specific-command",
                "an Epic game with a registered launcher command uses its own uninstaller");
            var dedicated = new InstalledApp { Name = "Alan Wake 2", InstallLocation = alan, UninstallString = @"C:\Games\unins000.exe", NoRemove = true };
            InstalledApps.AddEpicGamesForTest(new List<InstalledApp> { dedicated }, epic);
            Check(sb, dedicated.UninstallString == @"C:\Games\unins000.exe" && !dedicated.CanUninstall && InstalledApps.Uninstall(dedicated) == dedicated.WhyNotUninstall,
                "a game with a dedicated uninstaller keeps it, and the Windows removal restriction applies at launch");
            string pending = Folder("Epic", "Manifests", "Pending");
            File.Move(Path.Combine(manifests, "A1.item"), Path.Combine(pending, "A1.item"));
            File.WriteAllBytes(Path.Combine(Folder("Epic Games", "AlanWake2", ".egstore"), "A1.manifest"), new byte[1]);
            var updating = InstalledApps.EpicGamesForTest(manifests, launcher);
            Check(sb, updating.Count == 1 && updating[0].Key == epic[0].Key && updating[0].EstimatedBytes == 0 && updating[0].UninstallString == gameLink && updating[0].CanUninstall,
                "a game patching in Epic keeps its identity and Library action; the pending download size does not replace measured disk usage");
            string legacy = Folder("Epic Games", "Legacy");
            Manifest("Legacy.item", "Older game", "legacy", "legacy", legacy, catalog: "test");
            Check(sb, InstalledApps.EpicGamesForTest(manifests, launcher).Any(g => g.InstallLocation == legacy && g.UninstallString == library && g.CanUninstall),
                "a manifest missing a catalog ID still opens the Epic Library");
            foreach (string protocol in new[] { "steam://uninstall/42", "uplay://uninstall/42" })
            {
                var direct = InstalledApps.UninstallCommand(protocol);
                var quoted = InstalledApps.UninstallCommand("\"C:\\Game Store\\client.exe\" " + protocol);
                var relative = InstalledApps.UninstallCommand("client.exe " + protocol);
                Check(sb, direct.FileName == protocol && direct.Arguments.Length == 0 && quoted.FileName == @"C:\Game Store\client.exe" &&
                          quoted.Arguments == protocol && relative.FileName == "client.exe" && relative.Arguments == protocol,
                    "bare and executable-wrapped uninstall links preserve the target " + protocol);
            }
            // This app runs as administrator, and a bare program name is looked for in the working folder first.
            string system32 = Environment.SystemDirectory;
            var msi = InstalledApps.UninstallCommand("MsiExec.exe /I{11111111-2222-3333-4444-555555555555}");
            Check(sb, msi.FileName == Path.Combine(system32, "MsiExec.exe") && msi.Arguments.StartsWith("/X{") &&
                      ShellOps.OwnProgram("cmd.exe") == Path.Combine(system32, "cmd.exe") && ShellOps.OwnProgram("devmgmt.msc") == Path.Combine(system32, "devmgmt.msc") &&
                      ShellOps.OwnProgram("ms-settings:backup") == "ms-settings:backup" && ShellOps.OwnProgram(@"D:\Games\x.exe") == @"D:\Games\x.exe" &&
                      ShellOps.OwnProgram("no-such-program-of-windows.exe") == "no-such-program-of-windows.exe" && ShellOps.OwnProgram("") == "",
                "Windows' own programs are started by their full path, and anything else as it was given");
            Check(sb, InstalledApps.InQuotes("Tom Clancy\u2019s \"Siege\" 'x'") == "Tom Clancy\u2019\u2019s Siege ''x''",
                "an app's name with a curly apostrophe cannot end the quoted text of the Store uninstall command");
            Check(sb, FileTypes.OfPath(@"Q:\data.jpg\.pdf") == FileCategory.Other && FileTypes.OfPath(@"Q:\data.jpg\file") == FileCategory.Other &&
                      FileTypes.OfPath(@"Q:\日本語\資料.XLSM") == FileCategory.Documents && FileTypes.OfPath(@"Q:\pagefile.sys") == FileCategory.System &&
                      FileTypes.OfPath(@"Q:\files\model.safetensors") == FileCategory.Data && FileTypes.OfPath(@"Q:\") == FileCategory.Other,
                "a path takes its category from the file name, including dotfiles, long extensions and Windows memory files");
            Check(sb, FileTypes.OfName("model.safetensors") == FileCategory.Data && FileTypes.OfName("Setup.MSIXBUNDLE") == FileCategory.Archives &&
                      FileTypes.OfName("x.TMContainer00000000000000000001.regtrans-ms") == FileCategory.System && FileTypes.OfName(".safetensors") == FileCategory.Other &&
                      FileTypes.OfName("a-long-name-without-any-extension") == FileCategory.Other && FileTypes.OfName("film.mp4") == FileCategory.Video,
                "extensions longer than nine characters (safetensors, msixbundle, regtrans-ms) are of their kind by name");
            Check(sb, FileTree.FolderOf(@"C:\a\b<c>.txt") == @"C:\a" && FileTree.FolderOf(@"C:\file") == @"C:\" &&
                      FileTree.FolderOf(@"\\nas\share\x\y") == @"\\nas\share\x" && VolumeInfo.Query(@"C:\Mounted\Volume\").Letter == '\0' && VolumeInfo.Query(@"C:\").Letter == 'C',
                "a file's folder is found for a name Windows' own programs never write, and a volume mounted in a folder is not given its host drive's letter");

            // which entries are games: by the store or launcher behind them, never the launcher itself
            Spacetide.Core.Programs.InstalledApp App(string name, string location, string uninstall, string publisher = "") =>
                new Spacetide.Core.Programs.InstalledApp { Name = name, InstallLocation = location, UninstallString = uninstall, Publisher = publisher };
            bool IsGame(Spacetide.Core.Programs.InstalledApp a) => Spacetide.Core.Programs.InstalledApps.LooksLikeGameForTest(a);
            Check(sb, IsGame(App("Palworld", @"C:\Program Files (x86)\Steam\steamapps\common\Palworld", "\"C:\\Program Files (x86)\\Steam\\steam.exe\" steam://uninstall/1623730"))
                      && IsGame(bnet[0]) && IsGame(epic[0])
                      && IsGame(App("Far Cry 6", @"C:\Program Files (x86)\Ubisoft\Ubisoft Game Launcher\games\Far Cry 6", "\"C:\\Program Files (x86)\\Ubisoft\\Ubisoft Game Launcher\\upc.exe\" uplay://uninstall/5266"))
                      && IsGame(App("Cyberpunk 2077", @"C:\GOG Games\Cyberpunk 2077", @"C:\GOG Games\Cyberpunk 2077\unins000.exe", "GOG.com"))
                      && IsGame(App("Starfield", @"C:\XboxGames\Starfield\Content", ""))
                      && IsGame(App("VALORANT", @"C:\Riot Games\VALORANT\live", "\"C:\\Riot Games\\Riot Client\\RiotClientServices.exe\" --uninstall-product=valorant --uninstall-patchline=live")),
                "games are recognized by their store or launcher: Steam, Battle.net, Epic, Ubisoft Connect, GOG, the Xbox app, Riot");
            Check(sb, !IsGame(App("Steam", @"C:\Program Files (x86)\Steam", @"C:\Program Files (x86)\Steam\uninstall.exe", "Valve Corporation"))
                      && !IsGame(App("Microsoft Edge", @"C:\Program Files (x86)\Microsoft\Edge\Application", "setup.exe --uninstall"))
                      && !IsGame(App("Battle.net", @"C:\Program Files (x86)\Battle.net", "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --uid=battle.net")),
                "...and the launchers themselves, like other programs, are apps");

            // what left the list since it was read before
            var palworld = App("Palworld", @"C:\S\Palworld", "steam://uninstall/1");
            palworld.RegistryPath = @"HKLM\...\Uninstall\Steam App 1623730";
            var putty = App("PuTTY release 0.80", @"C:\PF\PuTTY", "uninst.exe");
            putty.RegistryPath = @"HKLM\...\Uninstall\{OLD}";
            var puttyAgain = App("PuTTY release 0.80", @"C:\PF\PuTTY", "uninst.exe");
            puttyAgain.RegistryPath = @"HKLM\...\Uninstall\{NEW}";
            var gone = Spacetide.Core.Programs.InstalledApps.Gone(Spacetide.Core.Programs.InstalledApps.ForTest(palworld, putty), Spacetide.Core.Programs.InstalledApps.ForTest(puttyAgain));
            Check(sb, gone.Count == 1 && gone[0] == palworld, "an app that left Windows' list counts as gone; one that registered itself anew under the same name (an update) does not");

            // the list is watched: a change in a watched registry key or list file is noticed, once things are quiet
            const string testKey = @"Software\SpaceTide fixture (safe to delete)";
            string files = Folder("watched");
            int noticed = 0;
            var signal = new ManualResetEventSlim();
            var watcher = new Spacetide.Core.Programs.AppListWatcher(
                new[] { (Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64, testKey) },
                new[] { (files, "*.item") }, quietMs: 200);
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testKey)) k.SetValue("seed", 1);
                watcher.Changed += () => { Interlocked.Increment(ref noticed); signal.Set(); };
                watcher.Start();
                Thread.Sleep(300);
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testKey + @"\Steam App 1"))
                    for (int i = 0; i < 20; i++) k.SetValue("v" + i, i);   // one install writes many values
                bool byKey = signal.Wait(5000);
                Thread.Sleep(400);
                int afterKey = noticed;
                signal.Reset();
                File.WriteAllText(Path.Combine(files, "game.item"), "{}");
                bool byFile = signal.Wait(5000);
                Check(sb, byKey && afterKey == 1, $"a new uninstall entry is noticed, once for its many values ({afterKey}x)");
                Check(sb, byFile, "a new launcher list file is noticed");
            }
            finally
            {
                watcher.Dispose();
                try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testKey, false); } catch { }
            }
        }

        /// <summary>Search by name, on the made-up drive.</summary>
        /// <summary>Largest files: the list made on all cores is the one a single walk through the scan makes - the
        /// same sizes in the same order, the same count and bytes - with every filter, for the whole scan and a folder.</summary>
        static void LargestListFixture(StringBuilder sb)
        {
            sb.AppendLine("-- largest files --");
            var t = Spacetide.Cli.DemoTree.Make(DateTime.Now);
            var metric = t.MetricArray;
            List<long> OneByOne(int scope, FileCategory[] kinds, (long From, long Through) dates, NameSearch.Query q, out long bytes, out int count)
            {
                var all = new List<int>();
                bytes = 0;
                count = 0;
                var text = q.IsRegex ? NameSearch.TextOf(t) : null;
                foreach (int n in t.Descendants(scope))
                {
                    var f = t.Flags[n];
                    if ((f & (NodeFlags.Directory | NodeFlags.Metadata | NodeFlags.LinkDuplicate)) != 0) continue;
                    if (t.Modified[n] < dates.From || t.Modified[n] > dates.Through) continue;
                    if (kinds.Length > 0 && !kinds.Contains(FileTypes.Of(t, n))) continue;
                    if (!q.IsEmpty && !NameSearch.Matches(t, n, q, text)) continue;
                    count++;
                    bytes += metric[n];
                    all.Add(n);
                }
                return all.Select(n => metric[n]).OrderByDescending(m => m).Take(Spacetide.UI.Views.LargestFilesView.MaxRows).ToList();
            }
            int folder = t.ChildList[t.ChildStart[t.Root]];
            var now = DateTime.UtcNow;
            long month = now.AddDays(-30).ToFileTimeUtc();
            var any = Array.Empty<FileCategory>();
            var anyDate = (0L, long.MaxValue);
            var casesToCheck = new[]
            {
                (any, anyDate, ""), (new[] { FileCategory.Images }, anyDate, ""), (any, (0L, month), ""),
                (any, anyDate, "e"), (any, anyDate, @"/\d{4}/"),
                (new[] { FileCategory.Video, FileCategory.Images }, (month, now.ToFileTimeUtc()), ""),
                (new[] { FileCategory.Other, FileCategory.Documents }, (1L, month), "e"),
                // the same written as words, alone and beside others
                (any, anyDate, "video:"), (any, anyDate, "date:<30days"), (any, anyDate, "video:|pic: date:30days"), (any, anyDate, "e other:|doc: date:<30days"),
                (any, anyDate, "!video:"), (any, anyDate, "!date:30days"), (any, anyDate, "video:|e"), (any, anyDate, "video:e"), (any, anyDate, "date:today|date:<1year"),
                (any, anyDate, "video:|pic: video:|doc:"), (any, anyDate, "date:1year date:<30days"), (any, anyDate, @"pic: date:<30days /\d{4}/"), (any, anyDate, "video: size:>1mb"),
                (new[] { FileCategory.Video }, (0L, month), "pic:|video: date:1year")
            };
            var wrong = new List<string>();
            int cases = 0;
            foreach (int scope in new[] { t.Root, folder })
                foreach (var (kinds, dates, text) in casesToCheck)
                {
                    var q = new NameSearch.Query(text);
                    int mask = kinds.Sum(Spacetide.UI.Views.LargestFilesView.KindBit);
                    var want = OneByOne(scope, kinds, dates, q, out long wantBytes, out int wantCount);
                    var got = Spacetide.UI.Views.LargestFilesView.Collect(t, scope, mask, dates, q, System.Threading.CancellationToken.None, out long gotBytes, out int gotCount);
                    cases++;
                    if (!got.Select(n => metric[n]).SequenceEqual(want) || gotBytes != wantBytes || gotCount != wantCount || got.Distinct().Count() != got.Count)
                        wrong.Add($"{(scope == t.Root ? "whole scan" : "a folder")}, {string.Join(", ", kinds)}, {dates}, \"{text}\": " +
                                  $"{got.Count:N0} rows, {gotCount:N0} files, {gotBytes:N0} bytes, where one walk gives {want.Count:N0}, {wantCount:N0}, {wantBytes:N0}");
                }
            Check(sb, wrong.Count == 0, $"largest files: worked out on all cores, the list is the one a single walk through the scan makes - the same sizes in the same order, the same count and bytes - " +
                                        $"for the whole scan and a folder, with each filter ({cases} cases, {t.Count:N0} entries)" + (wrong.Count == 0 ? "" : " - " + string.Join("; ", wrong)));
        }

        static void SearchFixture(StringBuilder sb)
        {
            sb.AppendLine("-- search by name --");
            var t = Spacetide.Cli.DemoTree.Make(DateTime.Now);
            List<int> Find(string text, NameSearch.Kind kind, out int total) => NameSearch.Find(t, new NameSearch.Query(text), kind, 1000, out total);
            var mp4 = Find("*.mp4", NameSearch.Kind.All, out int mp4Total);
            int expected = 0;
            for (int n = 0; n < t.Count; n++)
                if (n != t.Root && !t.IsDir(n) && t.IsAlive(n) && t.GetName(n).EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) expected++;
            Check(sb, mp4Total == expected && expected > 0 && mp4.All(n => t.GetName(n).EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)),
                $"*.mp4 finds every MP4 and nothing else ({mp4Total:N0} of {expected:N0})");
            var two = Find("ubuntu DISK", NameSearch.Kind.All, out int twoTotal);
            Check(sb, twoTotal > 0 && two.All(n => t.GetName(n).IndexOf("ubuntu", StringComparison.OrdinalIgnoreCase) >= 0 && t.GetName(n).IndexOf("disk", StringComparison.OrdinalIgnoreCase) >= 0),
                "every word must be in the name, in any case (\"ubuntu DISK\")");
            var steam = Find("steam", NameSearch.Kind.All, out _);
            Check(sb, steam.Count > 0 && t.GetName(steam[0]).Equals("Steam", StringComparison.OrdinalIgnoreCase), "a name equal to the query comes first (\"steam\" finds the Steam folder first)");
            var folders = Find("a", NameSearch.Kind.Folders, out int folderTotal);
            var files = Find("a", NameSearch.Kind.Files, out int fileTotal);
            Find("a", NameSearch.Kind.All, out int allTotal);
            Check(sb, folders.All(t.IsDir) && files.All(n => !t.IsDir(n)) && folderTotal + fileTotal == allTotal && folders.Count <= 1000,
                $"Files and Folders split the matches between them ({fileTotal:N0} + {folderTotal:N0} = {allTotal:N0}), and at most 1,000 come back");
            Find("no-such-name-anywhere", NameSearch.Kind.All, out int none);
            Check(sb, none == 0, "a name nobody has finds nothing");
            // letter by letter, the quick way must find what upper case against upper case finds - also beyond English
            // letters (where .NET's upper case is not always what one expects: a dotless i stays one)
            string[] odd = { "ışık.txt", "IŞIK.TXT", "Straße 1.pdf", "ſetup.exe", "İstanbul.jpg", "kırmızı", "K2 notes", "ÉCOLE.doc", "école.doc", "a.b", "..", "x" };
            string[] words = { "i", "ı", "ışık", "s", "setup", "st", "k", "é", "ÉCOLE", ".", "..", "x", "İ", "ß", "ss", "mızı", "e 1", "2" };
            bool Has(string name, string word) => NameSearch.Matches(name.ToCharArray(), 0, name.Length, new NameSearch.Query(word));
            var differ = (from name in odd from word in words where Has(name, word) != (name.ToUpperInvariant().IndexOf(word.ToUpperInvariant(), StringComparison.Ordinal) >= 0) select word + " in " + name).ToList();
            Check(sb, differ.Count == 0 && Has(odd[8], "ÉCOLE") && Has(odd[7], "école") && Has(odd[1], "ş") && !Has(odd[2], "ss") && Has(odd[0], "*ş?k.t*") && Has(odd[5], "K*z?") && !Has(odd[0], "*.tx"),
                "words and patterns are found in any case beyond English letters too (an accented letter, a Turkish one), as upper case against upper case finds them" +(differ.Count > 0 ? ": differs for " + string.Join(", ", differ.Take(5)) : ""));

            // regular expressions: asked for, or written /between slashes/
            var live = Enumerable.Range(0, t.Count).Where(n => n != t.Root && !t.IsDir(n) && t.IsAlive(n)).ToList();
            int Rx(string pattern, bool asked = true)
            {
                NameSearch.Find(t, new NameSearch.Query(pattern, asked), NameSearch.Kind.Files, 10, out int found);
                return found;
            }
            Check(sb, Rx(@"\.mp4$") == expected && Rx(@"/\.MP4$/", asked: false) == expected && Rx(@"\.mp4$", asked: false) == 0,
                $"a regular expression finds the same {expected:N0} MP4s, in any case - when asked for, or written /between slashes/; otherwise the text is just words");
            int digitFirst = live.Count(n => Regex.IsMatch(t.GetName(n), @"^\d")), gLast = live.Count(n => Regex.IsMatch(t.GetName(n), "g$", RegexOptions.IgnoreCase));
            Check(sb, Rx("^.*$") == live.Count && Rx(@"(?<!.)\d") == digitFirst && Rx("g(?!.)") == gLast && Rx(@"^\d") == digitFirst && Rx("g$") == gLast &&
                      digitFirst > 0 && digitFirst < live.Count && gLast > 0 && gLast < live.Count,
                $"a regular expression sees one name at a time: its start, its end, and nothing of the names beside it ({digitFirst:N0} of {live.Count:N0} start with a digit, {gLast:N0} end in g)");
            var broken = new NameSearch.Query("(", regex: true);
            Check(sb, broken.Problem != null && broken.IsRegex && !broken.IsEmpty && Rx("(") == 0 && new NameSearch.Query("/[/").Problem != null && new NameSearch.Query("//").Problem == null,
                "a regular expression that is not valid says why, and finds nothing rather than failing");
            string Said(string pattern) => new NameSearch.Query(pattern, regex: true).Problem ?? "";
            Check(sb, Said("(abc").Contains("( is never closed") && Said("abc)").Contains(") has no (") && Said("[abc").Contains("[ is never closed") &&
                      Said("*.mp4").Contains("cannot start with *") && Said("*.mp4").Contains(@"\.mp4$") && Said("a**").Contains("Two repeats") &&
                      Said(@"\q").StartsWith(@"\q has no meaning") && Said("[z-a]").Contains("[a-z]") && Said(@"(a)\2").StartsWith(@"\2 refers to") &&
                      new[] { "(", ")", "[", "*", "a**", @"\q", "[z-a]", @"\2", "(?<x" }.All(p => Said(p).Length > 0 && !Said(p).StartsWith("parsing")),
                "a pattern that cannot be used says why in plain words - which bracket is not closed, how to write the character itself (\"" + Said("(abc") + "\")");

            // what the list marks in a name: every place a word is, the letters a * or ? pattern pins down, a regular
            // expression's every match and its groups - a group inside another as itself ([match] <group:text>)
            string Marked(string name, string query, bool regex = false)
            {
                var shown = new StringBuilder();
                int at = 0;
                foreach (var (start, length, mark) in NameSearch.Marks(name, new NameSearch.Query(query, regex)))
                {
                    shown.Append(name, at, start - at).Append(mark == 1 ? "[" : "<" + (mark - 1) + ":").Append(name, start, length).Append(mark == 1 ? "]" : ">");
                    at = start + length;
                }
                return shown.Append(name, at, name.Length - at).ToString();
            }
            Check(sb, Marked("Holiday photos 2024 - photo.jpg", "PHOTO 20") == "Holiday [photo]s [20]24 - [photo].jpg" && Marked("clip.MP4", "*.mp4") == "clip[.MP4]" &&
                      Marked("IMG_2024_x.jpg", "IMG_20??*") == "[IMG_2024]_x.jpg" && Marked("aXbYbZd", "a*b?d") == "[a]XbY[bZd]" && Marked("ÉCOLE.doc", "école") == "[ÉCOLE].doc" &&
                      Marked("photos.jpg", "zzz") == "photos.jpg" && Marked("a.jpg", "") == "a.jpg",
                "Search marks every place each word is, in any case, and the letters a * or ? pattern pins down (*.mp4 marks .MP4; a*b?d the b it settles on) - nothing in a name it does not find");
            Check(sb, Marked("ShotNight1b.txt", "sh*t nig") == "[Sh]o[tNig]ht1b.txt" &&
                      Marked("ShotNight1b.txt", "nig sh*t") == "[Sh]o[tNig]ht1b.txt" &&
                      Marked("ShortText.txt", "sh*r*xt") == "[Sh]o[r]tTe[xt].txt" &&
                      Marked("notes.txt", "*?") == "notes.tx[t]" &&
                      Marked("ShowNine.txt", "sh*t nine") == "[Sh]ow[Nine].tx[t]" &&
                      Marked("ShotNight1b.jpg", "sh*t nig") == "ShotNight1b.jpg" &&
                      Marked("ShotNight1b.txt", "sh*t|nig") == "[Sh]o[tNig]ht1b.txt" &&
                      Marked("ShotNight1b.jpg", "sh*t|nig") == "Shot[Nig]ht1b.jpg" &&
                      Marked("notes.txt.txt", "*.txt") == "notes.txt[.txt]",
                "Search prefers the first matching letters before the extension while requiring a whole-name wildcard match, even in alternatives");
            Check(sb, Marked("IMG_20241106_184212.jpg", @"^IMG_(\d{4})(\d\d)", true) == "[IMG_]<1:2024><2:11>06_184212.jpg" &&
                      Marked("abcd", "(a(bc))d", true) == "<1:a><2:bc>[d]" && Marked("Trip 2024.mp4", @"(?<year>\d{4})", true) == "Trip <1:2024>.mp4" &&
                      Marked("a1b22c", @"\d+", true) == "a[1]b[22]c" && Marked("abc", "^x", true) == "abc" && Marked("abc", "(", true) == "abc",
                "... and a regular expression's every match, each of its groups in a color of its own - a named one too, and one inside another as itself");

            // the best match first: the whole name, then at its start, then at the start of a word, then anywhere
            int R(string name, string query) => NameSearch.Rank(name.ToCharArray(), 0, name.Length, new NameSearch.Query(query));
            int RR(string name, string pattern)
            {
                var m = new NameSearch.Query(pattern, regex: true).Regex.Match(name);
                return NameSearch.RegexRank(name.ToCharArray(), 0, name.Length, m.Index, m.Length);
            }
            Check(sb, R("cat", "CAT") == 0 && R("Cat pictures.jpg", "cat") == 1 && R("My cat.jpg", "cat") == 2 && R("my_cat.jpg", "cat") == 2 && R("holidayCat.jpg", "cat") == 2 &&
                      R("IMG2024.jpg", "2024") == 2 && R("concatenate.txt", "cat") == 3 && R("dog and cat.txt", "cat dog") == 2 && R("hotdog and cat.txt", "cat dog") == 3 &&
                      RR("IMG_1.jpg", @"^IMG_\d+\.jpg$") == 0 && RR("IMG_1.jpg", "img") == 1 && RR("Lisbon IMG_1.jpg", "img") == 2 && RR("ximg.jpg", "img") == 3,
                "the best match comes first: the name itself, then one that starts with it, then one where every word starts a word (My cat, my_cat, holidayCat, IMG2024), then the rest (concatenate) - a regular expression's match alike");
            List<int> Ordered(NameSearch.Query q, out List<int> ranks)
            {
                var found = NameSearch.Find(t, q, NameSearch.Kind.All, int.MaxValue, out _);
                ranks = found.Select(n =>
                {
                    string name = t.GetName(n);
                    if (!q.IsRegex) return R(name, q.Whole);
                    var m = q.Regex.Match(name);
                    return NameSearch.RegexRank(name.ToCharArray(), 0, name.Length, m.Index, m.Length);
                }).ToList();
                return found;
            }
            Ordered(new NameSearch.Query("s"), out var wordRanks);
            Ordered(new NameSearch.Query("s", regex: true), out var regexRanks);
            bool InOrder(List<int> r) => r.Zip(r.Skip(1), (a, b) => a <= b).All(x => x) && r.Distinct().Count() >= 2;
            Check(sb, InOrder(wordRanks) && InOrder(regexRanks),
                $"on a whole scan the best come first, as ranked on all cores while searching (\"s\": {wordRanks.Count(r => r < 3):N0} of {wordRanks.Count:N0} shown at a word's start or better)");

            // all that was found, in the order of a column: the first of all matches, not of some
            var all = NameSearch.Find(t, new NameSearch.Query("a"), NameSearch.Kind.Files, int.MaxValue, out int aTotal);
            List<int> By(NameSearch.Order order, bool descending, int limit = 25) => NameSearch.Find(t, new NameSearch.Query("a"), NameSearch.Kind.Files, limit, out _, default(CancellationToken), order, descending);
            int Names(int a, int b) => NameSearch.CompareNames(t, a, b);
            var sortedNames = all.ToList();
            sortedNames.Sort(Names);
            var firstNames = By(NameSearch.Order.Name, false);
            var lastNames = By(NameSearch.Order.Name, true);
            Check(sb, aTotal > 200 && firstNames.Count == 25 && Enumerable.Range(0, 25).All(i => Names(firstNames[i], sortedNames[i]) == 0) &&
                      Enumerable.Range(0, 25).All(i => Names(lastNames[i], sortedNames[sortedNames.Count - 1 - i]) == 0),
                $"sorted by name, the 25 shown are the first 25 of all {aTotal:N0} found (and the last 25, the other way round): \"{t.GetName(firstNames[0])}\" ... \"{t.GetName(lastNames[0])}\"");
            var largest = By(NameSearch.Order.Size, true);
            var oldest = By(NameSearch.Order.Changed, false);
            // (all of them were sorted; the 25 are picked out of the many without sorting them: the same 25, by what they are sorted by)
            var best = NameSearch.Find(t, new NameSearch.Query("a"), NameSearch.Kind.Files, 25, out _);
            Check(sb, largest.Select(t.MetricOf).SequenceEqual(all.Select(t.MetricOf).OrderByDescending(m => m).Take(25)) &&
                      oldest.Select(n => t.Modified[n]).SequenceEqual(all.Select(n => t.Modified[n]).OrderBy(m => m).Take(25)) &&
                      By(NameSearch.Order.Changed, true).Select(n => t.Modified[n]).SequenceEqual(all.Select(n => t.Modified[n]).OrderByDescending(m => m).Take(25)) &&
                      best.Select(t.MetricOf).SequenceEqual(all.Take(25).Select(t.MetricOf)) && By(NameSearch.Order.Size, true, 0).Count == 0,
                $"sorted by size or by last change, either way round, the same holds - and the best matches shown are the first of all (the largest {Format.Bytes(t.MetricOf(largest[0]))})");
            var byFolder = By(NameSearch.Order.Folder, false, 60);
            string FolderOf(int n) => t.GetPath(t.Parent[n]);
            // (what lies in a folder comes right after it, before "Folder 2")
            int ByFolders(string a, string b) => Cmp(a.Replace('\\', '\u0001'), b.Replace('\\', '\u0001'));
            Check(sb, FolderOf(byFolder[0]) == all.Select(FolderOf).OrderBy(p => p, Comparer<string>.Create(ByFolders)).First() &&
                      Enumerable.Range(1, 59).All(i => ByFolders(FolderOf(byFolder[i - 1]), FolderOf(byFolder[i])) < 0 ||
                                                       FolderOf(byFolder[i - 1]) == FolderOf(byFolder[i]) && Names(byFolder[i - 1], byFolder[i]) <= 0),
                "sorted by folder: folder by folder, and by name within each (" + FolderOf(byFolder[0]) + " first)");
            int Cmp(string x, string y) => Math.Sign(NameSearch.CompareNames(x.ToCharArray(), 0, x.Length, y.ToCharArray(), 0, y.Length));
            Check(sb, Cmp("IMG2.jpg", "IMG10.jpg") < 0 && Cmp("img10", "IMG9") > 0 && Cmp("File", "file") == 0 && Cmp("a007", "a7") < 0 && Cmp("a7", "a8") < 0 && Cmp("abc", "abcd") < 0 && Cmp("x1y2", "x1y10") < 0,
                "names sort as people read them: in any case, and a number by its value (IMG2 before IMG10)");

            // paths typed or pasted into "Choose what to scan"
            var typed = ScanSet.ParsePaths("D:\\Bob; \"C:\\Larry\\Sanders\\\" ;\r\nC:\\Jess\\Come\\ | E:");
            Check(sb, typed.Count == 4 && typed[0] == @"D:\Bob" && typed[1] == @"C:\Larry\Sanders\" && typed[2] == @"C:\Jess\Come\" && typed[3] == @"E:\",
                "typed paths: separated by ; | or new lines, quotes taken off, a drive typed as E: read as E:\\ (" + string.Join(", ", typed) + ")");

            // what the window says about a drive before it is scanned: its file system, and whether a scan of it is a
            // Fast scan or the slow, standard one - with the reason
            VolumeInfo Drive(string fs, DriveKind kind = DriveKind.Fixed, long clusters = 1 << 20) =>
                new VolumeInfo { Root = @"X:\", Letter = 'X', FileSystem = fs, Kind = kind, ClusterSize = 4096, TotalBytes = clusters * 4096, IsReady = true };
            string Why(VolumeInfo v, ScanMethod m = ScanMethod.Auto, bool admin = true) => ScanEngine.WhyNotFast(v, m, admin);
            string refs = Why(Drive("ReFS")), net = Why(Drive("NTFS", DriveKind.Network)), off = Why(Drive("NTFS"), ScanMethod.Enumerate), plain = Why(Drive("NTFS"), ScanMethod.Auto, admin: false);
            Check(sb, Why(Drive("NTFS")) == null && Why(Drive("exFAT", DriveKind.Removable)) == null && Why(Drive("FAT32")) == null && Why(Drive("FAT")) == null &&
                      refs != null && refs.Contains("ReFS") && net != null && net.Contains("network") && off == "Fast scan is switched off" &&
                      (Elevation.IsAdministrator ? plain == null : plain != null && plain.Contains("administrator")),
                "a drive says beforehand how it will be scanned: Fast scan for NTFS, exFAT and FAT as administrator; else the standard scan, with the reason (" +
                refs + " / " + off + " / " + (plain ?? "Fast scan, as these tests run as administrator") + ")");
            Check(sb, ScanEngine.WhyFull(DirectoryScanner.SpaceDriftMessage(0, 8L << 30, 1L << 30)) == ScanEngine.FullForSpace &&
                      ScanEngine.WhyFull("most folders changed") == ScanEngine.FullForMuch && ScanEngine.WhyFull("a full scan is due") == ScanEngine.FullWhenDue &&
                      ScanEngine.WhyFull("the change journal was recreated since the last scan") == ScanEngine.FullForRecord &&
                      ScanEngine.WhyFull("the background record of changes has a gap (1)") == ScanEngine.FullForRecord &&
                      ScanEngine.WhyFull("the earlier scan did not record a change-journal position") == ScanEngine.FullForRecord &&
                      ScanEngine.WhyFull("a changed folder could not be listed") == ScanEngine.FullForOther && ScanEngine.WhyFull(null) == ScanEngine.FullForOther,
                "a refresh that turns into a full scan says why in a whole sentence, without technical words");
            var cloud = Drive("FAT32");
            cloud.FromProgram = true;
            Check(sb, ScanEngine.CanFastScanIfElevated(Drive("FAT32")) && !ScanEngine.CanFastScanIfElevated(cloud) && Why(cloud) == ScanEngine.ProgramReason &&
                      Why(cloud, admin: false) == ScanEngine.ProgramReason && Why(cloud, ScanMethod.Enumerate) == ScanEngine.SwitchedOff,
                "a drive that a program such as Google Drive shows is no FAT disk: a standard scan, and nothing an administrator could change");
            Check(sb, Drive("FAT", clusters: 2880).FileSystemName == "FAT12" && Drive("FAT", clusters: 60000).FileSystemName == "FAT16" &&
                      Drive("FAT32").FileSystemName == "FAT32" && Drive("NTFS").FileSystemName == "NTFS" && new VolumeInfo { FileSystem = "FAT" }.FileSystemName == "FAT",
                "a drive Windows calls FAT is shown as FAT12 or FAT16, by how many clusters it has");
        }

        static void XxHashVectors(StringBuilder sb)
        {
            ulong Hash(string s) { var b = Encoding.ASCII.GetBytes(s); return XxHash64.Hash(b, 0, b.Length); }
            Check(sb, Hash("") == 0xEF46DB3751D8E999UL, "xxHash64(\"\") = EF46DB3751D8E999");
            Check(sb, Hash("abc") == 0x44BC2CF5AD770999UL, "xxHash64(\"abc\") = 44BC2CF5AD770999");
            // streaming in odd-sized pieces must equal one-shot hashing
            var data = new byte[100003];
            new Random(7).NextBytes(data);
            ulong one = XxHash64.Hash(data, 0, data.Length);
            var x = new XxHash64();
            int pos = 0, step = 1;
            while (pos < data.Length)
            {
                int n = Math.Min(step, data.Length - pos);
                x.Update(data, pos, n);
                pos += n;
                step = step * 3 % 9973 + 1;
            }
            Check(sb, x.Digest() == one, "xxHash64 streaming == one-shot");
            var version = new DuplicateHashCache.Entry { Journal = 23, Volume = 8, File = 42, Usn = 5, Algorithm = HashChoice.XXH64 };
            DuplicateHashCache.Remember(version, one);
            bool hit = DuplicateHashCache.TryGet(version, out ulong value) && value == one;
            version.Algorithm = HashChoice.XXH3;
            Check(sb, hit && !DuplicateHashCache.TryGet(version, out _), "a cached whole-file digest belongs to one algorithm");
            version.Algorithm = HashChoice.XXH64;
            version.Changed++;
            Check(sb, !DuplicateHashCache.TryGet(version, out _),
                "a second write with the same USN, length and restored last-write date invalidates a cached digest");
        }

        static void Touch(string path, int ageDays)
        {
            var t = DateTime.UtcNow.AddDays(-ageDays);
            File.SetCreationTimeUtc(path, t);
            File.SetLastWriteTimeUtc(path, t);
        }

        static void Write(string path, int bytes, int ageDays)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[bytes]);
            Touch(path, ageDays);
        }

        static void CleanupFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- cleanup --");
            string target = Path.Combine(dir, "target");
            string victim = Path.Combine(dir, "victim");
            Write(Path.Combine(target, "old1.tmp"), 1000, 10);
            Write(Path.Combine(target, "new1.tmp"), 1000, 0);
            Write(Path.Combine(target, @"sub\old2.tmp"), 2000, 10);
            Write(Path.Combine(target, @"sub\new2.tmp"), 2000, 0);
            Write(Path.Combine(target, "locked.tmp"), 3000, 10);
            Write(Path.Combine(target, "readonly.tmp"), 500, 10);
            File.SetAttributes(Path.Combine(target, "readonly.tmp"), FileAttributes.ReadOnly);
            Directory.CreateDirectory(Path.Combine(target, "emptyold"));
            Directory.SetCreationTimeUtc(Path.Combine(target, "emptyold"), DateTime.UtcNow.AddDays(-10));
            Directory.SetLastWriteTimeUtc(Path.Combine(target, "emptyold"), DateTime.UtcNow.AddDays(-10));
            Directory.SetCreationTimeUtc(Path.Combine(target, "sub"), DateTime.UtcNow.AddDays(-10));
            Directory.SetLastWriteTimeUtc(Path.Combine(target, "sub"), DateTime.UtcNow.AddDays(-10));
            Write(Path.Combine(victim, "keep.txt"), 4000, 30);
            // junction inside the target pointing at the victim folder: must never be followed
            var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + Path.Combine(target, "link") + "\" \"" + victim + "\"")
            { CreateNoWindow = true, UseShellExecute = false });
            p.WaitForExit();
            Check(sb, Directory.Exists(Path.Combine(target, "link")), "junction fixture created");

            var measure = CleanupRunner.Measure(target, null, TimeSpan.FromDays(1));
            Check(sb, measure.Files == 4 && measure.Bytes == 1000 + 2000 + 3000 + 500, $"measure counts only old files outside links ({measure.Files} files, {measure.Bytes} bytes)");

            var temp = new CleanupItem { Folders = { target }, MinAge = TimeSpan.FromDays(1) };
            var preview = new CleanupRunner.FilePreview(temp, CancellationToken.None);
            var entries = preview.Children(preview.Root);
            var inSub = preview.Children(entries.Single(e => e.Name == "sub"));
            Check(sb, preview.Root.Bytes == measure.Bytes && preview.Root.End == measure.Files &&
                entries.Select(e => e.Name).SequenceEqual(new[] { "locked.tmp", "sub", "old1.tmp", "readonly.tmp" }) &&
                inSub.Length == 1 && inSub[0].Path == Path.Combine(target, @"sub\old2.tmp") && inSub[0].Bytes == 2000,
                "Temp preview agrees with cleanup and opens a folder to the exact eligible file, largest entries first");

            var tempRows = CleanupCatalog.Build().Where(i => i.Id == "temp-user" || i.Id == "temp-windows").ToList();
            Check(sb, tempRows.Any(i => i.Id == "temp-user") && tempRows.All(i => i.Risk == Risk.Review && i.PreviewTempFiles),
                "available Temp roots have a file preview and stay out of the suggested selection");
            CleanupFolderSelectionFixture(sb, Path.Combine(dir, "picked-folders"));

            CleanupRunner.Result r;
            var seen = new CleanupRunner.Progress();
            using (new FileStream(Path.Combine(target, "locked.tmp"), FileMode.Open, FileAccess.Read, FileShare.None))
                r = CleanupRunner.Clean(target, null, TimeSpan.FromDays(1), default(CancellationToken), null, seen);
            Check(sb, !File.Exists(Path.Combine(target, "old1.tmp")), "old file deleted");
            Check(sb, File.Exists(Path.Combine(target, "new1.tmp")), "new file kept");
            Check(sb, !File.Exists(Path.Combine(target, @"sub\old2.tmp")), "old file in sub folder deleted");
            Check(sb, File.Exists(Path.Combine(target, @"sub\new2.tmp")), "new file in sub folder kept");
            Check(sb, Directory.Exists(Path.Combine(target, "sub")), "non-empty sub folder kept");
            Check(sb, !Directory.Exists(Path.Combine(target, "emptyold")), "old empty sub folder removed");
            Check(sb, File.Exists(Path.Combine(target, "locked.tmp")) && r.Failed == 1, "file in use skipped (reported as failed)");
            Check(sb, !File.Exists(Path.Combine(target, "readonly.tmp")), "old read-only file deleted");
            Check(sb, Directory.Exists(Path.Combine(target, "link")), "junction itself left alone");
            Check(sb, File.Exists(Path.Combine(victim, "keep.txt")), "junction target untouched");
            Check(sb, Directory.Exists(target), "cleaned folder itself kept");
            Check(sb, r.Bytes == 1000 + 2000 + 500, $"freed bytes reported correctly ({r.Bytes})");
            Check(sb, seen.Bytes == r.Bytes && seen.Files == r.Files && seen.Handled == r.Bytes + 3000 && seen.Current.StartsWith(target, StringComparison.OrdinalIgnoreCase),
                $"the progress shown while cleaning agrees with the result ({seen.Files} files, {seen.Bytes} bytes freed, {seen.Handled} handled, last: {Path.GetFileName(seen.Current)})");

            // a Temp or cache folder moved to another place with a junction: cleaning goes through no link, so it is
            // listed where it really is - unless that is a folder SpaceTide keeps
            string movedTo = Path.Combine(dir, "moved-temp"), movedFrom = Path.Combine(dir, "temp-link");
            Write(Path.Combine(movedTo, @"cache\old.tmp"), 700, 10);
            Write(Path.Combine(movedTo, "new.tmp"), 300, 0);
            Junction(movedFrom, movedTo);
            string place = CleanupCatalog.Real(movedFrom), inside = CleanupCatalog.Real(Path.Combine(movedFrom, "cache"));
            Check(sb, string.Equals(place, movedTo, StringComparison.OrdinalIgnoreCase) && string.Equals(inside, Path.Combine(movedTo, "cache"), StringComparison.OrdinalIgnoreCase) &&
                CleanupCatalog.Real(movedTo) == movedTo, "a cache folder behind a link is listed where it really is, one without is left as it is");
            Safety.Protected.Add(movedTo);
            try { Check(sb, CleanupCatalog.Real(movedFrom) == null, "a link that leads to a protected folder is not offered for cleaning"); }
            finally { Safety.Protected.Remove(movedTo); }
            var found = CleanupRunner.Measure(place, null, TimeSpan.FromDays(1));
            var moved = CleanupRunner.Clean(place, null, TimeSpan.FromDays(1));
            Check(sb, found.Bytes == 700 && moved.Bytes == 700 && moved.Failed == 0 && !File.Exists(Path.Combine(movedTo, @"cache\old.tmp")) && File.Exists(Path.Combine(movedTo, "new.tmp")),
                $"what is measured in a moved cache folder can be cleaned ({found.Bytes} measured, {moved.Bytes} freed)");

            // pattern-limited clean (thumbnail cache style)
            string pat = Path.Combine(dir, "pattern");
            Write(Path.Combine(pat, "thumbcache_96.db"), 100, 5);
            Write(Path.Combine(pat, "iconcache_16.db"), 100, 5);
            CleanupRunner.Clean(pat, "thumbcache_*.db", TimeSpan.Zero);
            Check(sb, !File.Exists(Path.Combine(pat, "thumbcache_96.db")) && File.Exists(Path.Combine(pat, "iconcache_16.db")), "file pattern respected");
        }

        static void CleanupFolderSelectionFixture(StringBuilder sb, string dir)
        {
            string root = Path.Combine(dir, "temp"), work = Path.Combine(root, "work");
            string output = Path.Combine(work, "build"), export = Path.Combine(work, "build-export");
            string other = Path.Combine(root, "second"), victim = Path.Combine(dir, "outside");
            Write(Path.Combine(output, "library.dll"), 100, 10);
            File.SetAttributes(Path.Combine(output, "library.dll"), FileAttributes.ReadOnly);
            Write(Path.Combine(export, "photo.jpg"), 500, 10);
            Write(Path.Combine(export, @"obj\cache.tmp"), 150, 10);
            Write(Path.Combine(other, "locked.tmp"), 50, 10);
            Write(Path.Combine(other, "changed.tmp"), 60, 10);
            Write(Path.Combine(other, @"old\record.tmp"), 40, 10);
            Write(Path.Combine(victim, "record.tmp"), 40, 10);
            var preview = new CleanupRunner.FilePreview(new CleanupItem { Folders = { root }, MinAge = TimeSpan.FromDays(1) }, CancellationToken.None);
            var pick = new CleanupRunner.FilePreview.FolderSelection(preview);
            Check(sb, !pick.Rules.Any() && pick.Files == 0 && pick.Clean(CancellationToken.None, new CleanupRunner.Progress()).Files == 0,
                "opening a folder picker starts with an empty cleanup scope");
            var workEntry = preview.Children(preview.Root).Single(e => e.Path == work);
            var buildEntry = preview.Children(workEntry).Single(e => e.Path == output);
            var exportEntry = preview.Children(workEntry).Single(e => e.Path == export);
            var obj = preview.Children(exportEntry).Single(e => e.IsFolder);
            Check(sb, new[] { preview.Root, workEntry, buildEntry, exportEntry, obj }.All(e => preview.Find(e.Path).Equals(e)) &&
                preview.Find(dir) == null && preview.Find(work + "-old") == null && preview.Find(export + "-") == null &&
                preview.Find(Path.Combine(export, "photo.jpg")) == null, "cleanup finds exactly each folder's files, without neighbouring paths, files or ancestors");
            pick.SetSiblings(workEntry, new[] { (buildEntry, true) });
            Check(sb, pick.ChildStates(preview.Root, out _)[work] == null && !pick.ChildStates(workEntry, out _).ContainsKey(export) && pick.Bytes == 100,
                "picking a build folder leaves a similarly named export unchecked");
            var otherEntry = preview.Children(preview.Root).Single(e => e.Path == other);
            pick.SetSiblings(preview.Root, new[] { (workEntry, true), (otherEntry, true) });
            pick.SetSiblings(workEntry, new[] { (exportEntry, false) });
            pick.SetSiblings(exportEntry, new[] { (preview.Children(exportEntry).Single(e => e.IsFolder), true) });
            var parentStates = pick.ChildStates(preview.Root, out bool rootSelected);
            var childStates = pick.ChildStates(workEntry, out bool workSelected);
            Check(sb, !rootSelected && workSelected && parentStates[work] == null && parentStates[other] == true &&
                childStates[export] == null && !childStates.ContainsKey(output) && pick.Rules.Count() == 4 && pick.Files == 5 && pick.Bytes == 400,
                "range selection preserves inherited and partially selected folders across levels");
            var all = new CleanupRunner.FilePreview.FolderSelection(preview);
            all.SetAll(true);
            bool everything = all.All && all.Files == preview.Root.End && all.Bytes == preview.Root.Bytes;
            all.SetSiblings(preview.Root, new[] { (otherEntry, false) });
            var left = all.ChildStates(preview.Root, out bool allSelected);
            Check(sb, everything && !all.All && allSelected && left[other] == false && !left.ContainsKey(work) && all.Bytes == preview.Root.Bytes - otherEntry.Bytes,
                "the whole location can be marked and one folder of it left out");
            all.SetAll(false);
            Check(sb, all.Files == 0 && !all.Rules.Any(), "clearing the location forgets the folders chosen inside");
            CleanupFoldersListedAgain(sb, Path.Combine(dir, "listed-again"));
            if (VolumeInfo.ForPath(other).IsNtfs)
            {
                string root2 = Path.Combine(dir, "identity-test"), folder2 = Path.Combine(root2, "selected");
                string replace = Path.Combine(folder2, "entry.tmp");
                Write(replace, 25, 10);
                var first = new CleanupRunner.FilePreview(new CleanupItem { Folders = { root2 }, MinAge = TimeSpan.FromDays(1) }, default);
                var choose = new CleanupRunner.FilePreview.FolderSelection(first);
                choose.SetSiblings(first.Root, new[] { (first.Children(first.Root).Single(), true) });
                var created = File.GetCreationTimeUtc(replace);
                var modified = File.GetLastWriteTimeUtc(replace);
                File.Move(replace, replace + ".original");
                Write(replace, 25, 10);
                File.SetCreationTimeUtc(replace, created);
                File.SetLastWriteTimeUtc(replace, modified);
                var refused = choose.Clean(default, new CleanupRunner.Progress());
                Check(sb, refused.Files == 0 && refused.Failed == 1 && File.Exists(replace), "cleanup preserves a replacement with the same size and timestamps");
            }
            Write(Path.Combine(output, "added-after-preview.tmp"), 90, 10);
            Touch(Path.Combine(other, "changed.tmp"), 0);
            Directory.Move(Path.Combine(other, "old"), Path.Combine(dir, "moved"));
            Junction(Path.Combine(other, "old"), victim);
            var redirected = CleanupRunner.Clean(Path.Combine(other, "old"), null, TimeSpan.Zero);
            Check(sb, redirected.Files == 0 && File.Exists(Path.Combine(victim, "record.tmp")), "whole-category cleanup never removes files through a redirected root");
            CleanupRunner.Result result;
            var progress = new CleanupRunner.Progress();
            using (File.Open(Path.Combine(other, "locked.tmp"), FileMode.Open, FileAccess.Read, FileShare.None))
                result = pick.Clean(CancellationToken.None, progress);
            Check(sb, result.Files == 2 && result.Bytes == 250 && result.Failed == 3 && progress.Handled == 400 &&
                !File.Exists(Path.Combine(output, "library.dll")) && !File.Exists(Path.Combine(export, @"obj\cache.tmp")) &&
                Directory.Exists(output) && File.Exists(Path.Combine(export, "photo.jpg")) &&
                File.Exists(Path.Combine(output, "added-after-preview.tmp")) && File.Exists(Path.Combine(other, "changed.tmp")) &&
                File.Exists(Path.Combine(other, "locked.tmp")) && File.Exists(Path.Combine(victim, "record.tmp")),
                $"confirmed picks remove only eligible previewed files and preserve exclusions, locks, newer files and a replaced folder ({result.Files} removed, {result.Failed} skipped)");
        }

        // folders left out stay left out when the place is listed again and its files are others by then
        static void CleanupFoldersListedAgain(StringBuilder sb, string root)
        {
            string File(string folder, int number) => Path.Combine(root, folder, number + ".tmp");
            foreach (string folder in new[] { "a", "b", "c", "gone" })
                for (int i = 0; i < 4; i++) Write(File(folder, i), 10, 10);
            var item = new CleanupItem { Folders = { root }, MinAge = TimeSpan.FromDays(1) };
            CleanupRunner.FilePreview.Entry In(CleanupRunner.FilePreview preview, string folder) =>
                preview.Children(preview.Root).Single(entry => entry.Path == Path.Combine(root, folder));
            var before = new CleanupRunner.FilePreview(item, default);
            var pick = new CleanupRunner.FilePreview.FolderSelection(before);
            pick.SetAll(true);
            pick.SetSiblings(before.Root, new[] { (In(before, "b"), false), (In(before, "gone"), false) });
            System.IO.File.Delete(File("a", 0));
            System.IO.File.Delete(File("c", 3));
            Directory.Delete(Path.Combine(root, "gone"), true);
            Write(File("b", 4), 10, 10);
            var now = new CleanupRunner.FilePreview(item, default);
            pick = pick.In(now);
            bool same = pick.Files == 6 && pick.Bytes == now.Root.Bytes - In(now, "b").Bytes && pick.Rules.Count() == 2;
            pick.SetSiblings(now.Root, new[] { (In(now, "c"), false) });
            var cleaned = pick.Clean(default, new CleanupRunner.Progress());
            Check(sb, same && cleaned.Files == 3 && !Directory.EnumerateFiles(Path.Combine(root, "a")).Any() &&
                Directory.GetFiles(Path.Combine(root, "b")).Length == 5 && Directory.GetFiles(Path.Combine(root, "c")).Length == 3,
                "folders left out of a cleanup stay left out, with every file in them, when the place is listed again");
        }

        internal static void Junction(string link, string target)
        {
            var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"") { CreateNoWindow = true, UseShellExecute = false });
            p.WaitForExit();
        }

        /// <summary>Makes an empty folder that is there already a link, as Windows does when a drive is mounted in it.</summary>
        static unsafe void TurnIntoLink(string folder, string target)
        {
            byte[] real = Encoding.Unicode.GetBytes(@"\??\" + target), shown = Encoding.Unicode.GetBytes(target);
            var data = new MemoryStream();
            var w = new BinaryWriter(data);
            w.Write(0xA0000003u);                                    // a mount point
            w.Write((ushort)(12 + real.Length + shown.Length));
            w.Write((ushort)0);
            w.Write((ushort)0); w.Write((ushort)real.Length);
            w.Write((ushort)(real.Length + 2)); w.Write((ushort)shown.Length);
            w.Write(real); w.Write((ushort)0);
            w.Write(shown); w.Write((ushort)0);
            byte[] bytes = data.ToArray();
            using (var h = Native.CreateFileW(folder, Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE | Native.FILE_SHARE_DELETE, IntPtr.Zero, 3,
                Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero))
            fixed (byte* p = bytes)
                if (h.IsInvalid || !Native.DeviceIoControl(h, 0x000900A4, p, (uint)bytes.Length, null, 0, out _, IntPtr.Zero))
                    throw new System.ComponentModel.Win32Exception();
        }

        static FileTree ScanDir(string dir) =>
            ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);

        /// <summary>Permanent delete (Explore "Delete permanently") must remove a folder tree but never what a junction inside it points to.</summary>
        static void DeleteFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- permanent delete --");
            string target = Path.Combine(dir, "target");
            string victim = Path.Combine(dir, "victim");
            Write(Path.Combine(target, "a.txt"), 100, 0);
            Write(Path.Combine(target, @"sub\b.txt"), 200, 0);
            File.SetAttributes(Path.Combine(target, @"sub\b.txt"), FileAttributes.ReadOnly);
            Write(Path.Combine(victim, "keep.txt"), 300, 0);
            Junction(Path.Combine(target, @"sub\link"), victim);
            // as Explore's "Delete permanently" does it
            var r = FastDelete.Delete(target, FastDelete.DefaultThreads(target), null, CancellationToken.None);
            long freed = r.Bytes;
            Check(sb, !Directory.Exists(target), "folder tree deleted" + (r.ErrorSamples.Count > 0 ? " (" + r.ErrorSamples[0] + ")" : ""));
            Check(sb, File.Exists(Path.Combine(victim, "keep.txt")), "junction target untouched by permanent delete");
            Check(sb, freed == 300, $"freed bytes reported ({freed})");

            // deeper tree with a read-only folder, counted exactly
            string deep = Path.Combine(dir, "deep");
            int expected = 0;
            for (int a = 0; a < 3; a++)
                for (int b = 0; b < 4; b++)
                    for (int c = 0; c < 5; c++)
                    {
                        Write(Path.Combine(deep, "a" + a, "b" + b, "f" + c + ".txt"), 10, 0);
                        expected++;
                    }
            Write(Path.Combine(deep, "top.txt"), 10, 0);
            expected++;
            File.SetAttributes(Path.Combine(deep, "a1"), FileAttributes.Directory | FileAttributes.ReadOnly);
            var res = FastDelete.Delete(deep, 4, new FastDelete.Progress(), CancellationToken.None);
            Check(sb, !Directory.Exists(deep) && res.RootRemoved, "nested tree with a read-only folder deleted" + (res.ErrorSamples.Count > 0 ? " (" + res.ErrorSamples[0] + ")" : ""));
            Check(sb, res.Files == expected && res.Dirs == 1 + 3 + 12, $"exact counts reported ({res.Files} files, {res.Dirs} folders)");

            // cancelling before the start deletes nothing
            Write(Path.Combine(dir, @"cancel\x.txt"), 10, 0);
            var cts = new CancellationTokenSource();
            cts.Cancel();
            var rc = FastDelete.Delete(Path.Combine(dir, "cancel"), 4, new FastDelete.Progress(), cts.Token);
            Check(sb, rc.Cancelled && File.Exists(Path.Combine(dir, @"cancel\x.txt")), "a canceled delete stops without removing anything further");
            string single = Path.Combine(dir, @"cancel\x.txt");
            Check(sb, FastDelete.Delete(single, 1, null, cts.Token).Cancelled && File.Exists(single),
                "a cancelled single-file delete preserves the file");

            string review = Path.Combine(dir, "scan-review");
            string chosen = Path.Combine(review, "chosen"), stale = Path.Combine(chosen, "replaced.txt");
            string pickedFile = Path.Combine(review, "original.txt");
            Write(pickedFile, 10, 0);
            Write(stale, 10, 0);
            Write(Path.Combine(chosen, @"nested\old.txt"), 5, 0);
            File.SetAttributes(Path.Combine(chosen, @"nested\old.txt"), FileAttributes.ReadOnly);
            var scanned = ScanDir(review);
            int selected = scanned.FindByPath(pickedFile), selectedDir = scanned.FindByPath(chosen);
            ScannedDelete.CheckRecycleContents(scanned, selectedDir, chosen);
            string newChild = Path.Combine(chosen, @"nested\arrived.txt");
            Write(newChild, 13, 0);
            bool refusedFolder = false;
            try { ScannedDelete.CheckRecycleContents(scanned, selectedDir, chosen); }
            catch (IOException) { refusedFolder = true; }
            Check(sb, refusedFolder && File.Exists(newChild), "recycling a folder refuses a new file even inside a nested folder");
            File.Delete(newChild);

            string updating = Path.Combine(review, "updating");
            Write(Path.Combine(updating, "original.txt"), 10, 0);
            var updatingScan = ScanDir(review);
            var beforeReview = ScannedDelete.Review(updatingScan, updatingScan.FindByPath(updating), updating);
            Write(Path.Combine(updating, "new.txt"), 20, 0);
            Directory.SetLastWriteTimeUtc(updating, Directory.GetLastWriteTimeUtc(updating).AddMinutes(-2));
            var queued = FileErasure.ReviewFolder(updating, beforeReview);
            FileErasure.CheckFolder(queued, default);
            Check(sb, !beforeReview.Matches(queued.Stamp) && queued.FileCount == 2 && queued.Bytes == 30,
                "adding the same folder retries a changing timestamp and queues its current contents");
            Directory.Move(updating, updating + ".old");
            string replacement = Path.Combine(updating, "keep.txt");
            Write(replacement, 15, 0);
            bool refusedReplacement = false;
            try { FileErasure.ReviewFolder(updating, queued.Stamp); }
            catch (IOException ex) { refusedReplacement = ex.Message.Contains("different folder"); }
            Check(sb, refusedReplacement && File.Exists(replacement), "adding a folder refuses a replacement at the same path");

            var stamp = ScannedDelete.Review(scanned, selected, pickedFile);
            File.Move(pickedFile, pickedFile + ".old");
            Write(Path.Combine(pickedFile, "someone-elses-file"), 15, 0);
            var checkedProgress = new FastDelete.Progress();
            var rejected = ScannedDelete.Remove(scanned, selected, pickedFile, stamp, checkedProgress, default, 4);
            Check(sb, !rejected.RootRemoved && rejected.Errors > 0 && File.Exists(Path.Combine(pickedFile, "someone-elses-file")),
                "a file replaced with a folder between confirmation and delete keeps its contents");
            DateTime writeTime = File.GetLastWriteTimeUtc(stale);
            File.Move(stale, stale + ".old");
            Write(stale, 10, 0);
            File.SetLastWriteTimeUtc(stale, writeTime);
            Write(Path.Combine(chosen, "added.txt"), 7, 0);
            stamp = ScannedDelete.Review(scanned, selectedDir, chosen);
            var partial = ScannedDelete.Remove(scanned, selectedDir, chosen, stamp, checkedProgress, default, 4);
            Check(sb, partial.Files > 0 && partial.Files == checkedProgress.Files && partial.Bytes == checkedProgress.Bytes && partial.Dirs == checkedProgress.Dirs,
                $"a delete says how much it took away ({partial.Files} files, {partial.Bytes} bytes)");
            Check(sb, !partial.RootRemoved && partial.Errors > 0 && !Directory.Exists(Path.Combine(chosen, "nested")) &&
                File.Exists(Path.Combine(chosen, "added.txt")) && File.Exists(stale + ".old") &&
                (scanned.FileId == null || File.Exists(stale)), "deleting a scanned folder preserves new names and same-size NTFS replacements and removes verified read-only children");

            ProjectBelowOneFolder(sb, Path.Combine(dir, "project-below"));

            // as on a FAT stick or a network drive, which know only the plain way to delete: read-only files and folders
            // (every object of a Git repository) go there too, and one that has to stay is read-only as before
            string stick = Path.Combine(dir, "plain-only"), repository = Path.Combine(stick, "repository"), mapped = Path.Combine(stick, "mapped.bin");
            Write(Path.Combine(repository, @"objects\one"), 10, 0);
            Write(mapped, 10, 0);
            File.SetAttributes(Path.Combine(repository, @"objects\one"), FileAttributes.ReadOnly | FileAttributes.Hidden);
            File.SetAttributes(Path.Combine(repository, "objects"), FileAttributes.Directory | FileAttributes.ReadOnly);
            File.SetAttributes(mapped, FileAttributes.ReadOnly | FileAttributes.Hidden);
            var stickScan = ScanDir(stick);
            FastDelete.Progress plainly = null;
            FastDelete.Result Plainly(string path) => ScannedDelete.Remove(stickScan, stickScan.FindByPath(path), path,
                ScannedDelete.Review(stickScan, stickScan.FindByPath(path), path), plainly = new FastDelete.Progress(), default, 1);
            ScannedDelete.PlainOnly = true;
            try
            {
                var gone = Plainly(repository);
                Check(sb, gone.RootRemoved && gone.Errors == 0 && plainly.Files == 1 && plainly.Dirs == 2 && !Directory.Exists(repository),
                    "where Windows knows only the plain way to delete, read-only files and folders go too" + (gone.ErrorSamples.Count > 0 ? " (" + gone.ErrorSamples[0] + ")" : ""));
                using (var open = new FileStream(mapped, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var map = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateFromFile(open, null, 0, System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read,
                    HandleInheritability.None, leaveOpen: true))
                using (map.CreateViewAccessor(0, 0, System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read))
                    gone = Plainly(mapped);
                Check(sb, !gone.RootRemoved && gone.Errors == 1 && File.Exists(mapped) &&
                    (File.GetAttributes(mapped) & (FileAttributes.ReadOnly | FileAttributes.Hidden)) == (FileAttributes.ReadOnly | FileAttributes.Hidden),
                    "a read-only file in use that cannot go is still read-only");
            }
            finally { ScannedDelete.PlainOnly = false; }
            if (VolumeInfo.ForPath(stick).IsNtfs)
            {
                string readElsewhere = Path.Combine(stick, "read-elsewhere");
                Write(Path.Combine(readElsewhere, "open.txt"), 10, 0);
                stickScan = ScanDir(stick);
                using (new FileStream(Path.Combine(readElsewhere, "open.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var gone = Plainly(readElsewhere);
                    Check(sb, gone.RootRemoved && gone.Errors == 0 && !Directory.Exists(readElsewhere),
                        "a folder goes even while another program still reads a file in it (an indexer, a virus scanner)");
                }
            }

            // A Fast scan reads the reparse point of a file Windows stores in its own way (a OneDrive file, one it
            // compressed) from the drive itself, and Windows shows programs none: the scan says "reparse point", the
            // open file does not.  That is the file scanned, and it goes; a junction the scan had where a plain folder
            // stands now is another matter.
            string special = Path.Combine(dir, "scan-special"), cloudFolder = Path.Combine(special, "synced");
            string cloud = Path.Combine(special, "cloud.txt"), wasLink = Path.Combine(special, "was-link");
            Write(cloud, 10, 0);
            Write(Path.Combine(cloudFolder, "inside.txt"), 6, 0);
            Write(Path.Combine(wasLink, "kept.txt"), 5, 0);
            var specialScan = ScanDir(special);
            int cloudNode = specialScan.FindByPath(cloud), cloudFolderNode = specialScan.FindByPath(cloudFolder), wasLinkNode = specialScan.FindByPath(wasLink);
            specialScan.Flags[cloudNode] |= NodeFlags.Reparse;
            specialScan.Flags[cloudFolderNode] |= NodeFlags.Reparse;
            specialScan.Flags[specialScan.FindByPath(Path.Combine(cloudFolder, "inside.txt"))] |= NodeFlags.Reparse;
            specialScan.Flags[wasLinkNode] |= NodeFlags.Reparse | NodeFlags.Junction;
            bool recyclable = true, refusedLink = false;
            try { ScannedDelete.CheckRecycleContents(specialScan, cloudFolderNode, cloudFolder); }
            catch (IOException) { recyclable = false; }
            var hidden = ScannedDelete.Remove(specialScan, cloudNode, cloud, ScannedDelete.Review(specialScan, cloudNode, cloud), new FastDelete.Progress(), default, 1);
            var hiddenFolder = ScannedDelete.Remove(specialScan, cloudFolderNode, cloudFolder, ScannedDelete.Review(specialScan, cloudFolderNode, cloudFolder), new FastDelete.Progress(), default, 2);
            try { ScannedDelete.Review(specialScan, wasLinkNode, wasLink); }
            catch (IOException) { refusedLink = true; }
            Check(sb, recyclable && hidden.RootRemoved && hidden.Errors == 0 && !File.Exists(cloud) && hiddenFolder.RootRemoved && !Directory.Exists(cloudFolder),
                "a file or folder whose reparse point Windows hides from programs (OneDrive, compressed by Windows) is deleted and recycled after a Fast scan");
            Check(sb, refusedLink && File.Exists(Path.Combine(wasLink, "kept.txt")), "a junction in the scan that is a plain folder now is refused as changed");

            string kinds = Path.Combine(dir, "long-extensions");
            string model = Path.Combine(kinds, "model.v2.SafeTensors"), second = Path.Combine(kinds, "other.safetensors"), bare = Path.Combine(kinds, "plain-name-with-no-extension-at-all");
            Write(model, 20, 0);
            Write(second, 20, 0);
            Write(bare, 20, 0);
            string odd = Path.Combine(kinds, "notes.neverheardof");
            Write(odd, 20, 0);
            var kindScan = ScanDir(kinds);
            var modelKind = FileTypes.Of(kindScan, kindScan.FindByPath(model), out ulong modelKey);
            FileTypes.Of(kindScan, kindScan.FindByPath(second), out ulong secondKey);
            var bareKind = FileTypes.Of(kindScan, kindScan.FindByPath(bare), out ulong bareKey);
            FileTypes.Of(kindScan, kindScan.FindByPath(odd), out ulong oddKey);
            Check(sb, modelKind == FileCategory.Data && modelKey == secondKey && modelKey > 1 && bareKind == FileCategory.Other && bareKey == 1 && oddKey == 0 &&
                      kindScan.GetExtension(kindScan.FindByPath(model)) == "safetensors",
                "a scanned file with an extension longer than nine characters has its kind and one row of its own in File types");

            // several at once, as Explore, Search and Largest files do it: files, a folder, a file inside that folder,
            // and the scanned folder itself (which may not go)
            string many = Path.Combine(dir, "many");
            Write(Path.Combine(many, "one.txt"), 100, 0);
            Write(Path.Combine(many, "two.txt"), 50, 0);
            Write(Path.Combine(many, @"box\in.txt"), 25, 0);
            Write(Path.Combine(many, @"box\deep\er.txt"), 10, 0);
            Write(Path.Combine(many, "stays.txt"), 7, 0);
            var tree = ScanEngine.Scan(new ScanOptions { Path = many, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            int N(string name) => tree.FindByPath(Path.Combine(many, name));
            var picked = new List<int> { N(@"box\in.txt"), N("one.txt"), N("box"), N("two.txt"), tree.Root };
            var go = Spacetide.UI.Actions.Removable(tree, picked, out string why, out int blocked);
            Check(sb, go.Count == 3 && go[0] == N("one.txt") && go[1] == N("box") && go[2] == N("two.txt") && blocked == 1 && !string.IsNullOrEmpty(why),
                $"of what is picked, a file inside a folder that goes too is not counted a second time, and what is protected stays ({go.Count} to go, {blocked} protected)");
            var progress = new FastDelete.Progress();
            var all = FastDelete.Delete(go.Select(tree.GetPath).Concat(new[] { Path.Combine(many, "never-was.txt") }).ToList(), progress, CancellationToken.None);
            Check(sb, all.RootRemoved && !all.Cancelled && all.Errors == 0 && all.Files == 4 && all.Bytes == 185 && Interlocked.Read(ref progress.Files) == 4 &&
                      !Directory.Exists(Path.Combine(many, "box")) && !File.Exists(Path.Combine(many, "one.txt")) && !File.Exists(Path.Combine(many, "two.txt")) &&
                      File.Exists(Path.Combine(many, "stays.txt")),
                $"several deleted as one job, single files counted too; something already gone is done, what was not picked stays ({all.Files} files, {all.Bytes} bytes" +
                (all.ErrorSamples.Count > 0 ? ", " + all.ErrorSamples[0] : "") + ")");
            foreach (int n in go) tree.Remove(n);
            Check(sb, tree.Files[tree.Root] == 1 && tree.Size[tree.Root] == 7, $"taken off the scan, its totals are of what is left ({tree.Files[tree.Root]} file, {tree.Size[tree.Root]} bytes)");
            var stopped = FastDelete.Delete(new[] { Path.Combine(many, "stays.txt") }, null, cts.Token);
            Check(sb, stopped.Cancelled && !stopped.RootRemoved && File.Exists(Path.Combine(many, "stays.txt")), "stopped before it began, the job removes nothing");
            HolderFixture(sb, Path.Combine(dir, "holders"));
            ProfileHolderFixture(sb, Path.Combine(dir, "profiles"));
            LinkedFixture(sb, Path.Combine(dir, "linked"));
        }

        /// <summary>Of the items named, how many may be removed and how many are protected (with the first reason) -
        /// as both ways of deleting are told by Actions.Removable.</summary>
        static (int Go, int Kept, string Why) Picked(FileTree t, string dir, params string[] names)
        {
            var go = Spacetide.UI.Actions.Removable(t, names.Select(n => t.FindByPath(Path.Combine(dir, n))).ToList(), out string why, out int kept);
            return (go.Count, kept, why ?? "");
        }

        /// <summary>
        /// A folder that holds a profile folder - Documents moved to another drive, the Desktop of a work OneDrive -
        /// may not go either.  On dummy files, with a made-up Documents among what is protected for as long as this runs.
        /// </summary>
        static void ProfileHolderFixture(StringBuilder sb, string dir)
        {
            Write(Path.Combine(dir, @"sam\Documents\letter.txt"), 40, 0);
            Write(Path.Combine(dir, @"sam\Documents\old\draft.txt"), 30, 0);
            Write(Path.Combine(dir, @"sam\other\x.txt"), 20, 0);
            Write(Path.Combine(dir, @"sam2\y.txt"), 10, 0);
            var t = ScanDir(dir);
            int N(string name) => t.FindByPath(Path.Combine(dir, name));
            int documents = N(@"sam\Documents");
            Check(sb, documents >= 0 && N("sam2") >= 0 && N(@"sam\Documents\old") >= 0, "the dummy profile's files are in the scan");
            if (documents < 0) return;
            string made = t.GetPath(documents).TrimEnd('\\');
            // before it is protected all of this may go: what holds it back below is that folder and nothing else here
            var before = Picked(t, dir, "sam", @"sam\Documents");
            Safety.Protected.Add(made);
            try
            {
                var picked = new List<int> { N("sam"), documents, N(@"sam\other"), N("sam2"), N(@"sam\Documents\letter.txt"), N(@"sam\Documents\old") };
                var go = Spacetide.UI.Actions.Removable(t, picked, out _, out int kept);
                bool alone = !Safety.CanDelete(t, N("sam"), out string said) && said.Contains(made);
                Check(sb, before.Go == 1 && before.Kept == 0 && alone && kept == 2 && go.Count == 4 && go[0] == N(@"sam\other") && go[1] == N("sam2") &&
                          go[2] == N(@"sam\Documents\letter.txt") && go[3] == N(@"sam\Documents\old"),
                    $"a folder with a profile folder in it stays, as the profile folder does; what is beside it, of a longer name, or inside it may go ({kept} of {picked.Count} protected)");
                var gone = FastDelete.Delete(go.Select(t.GetPath).ToList(), null, CancellationToken.None);
                Check(sb, gone.Errors == 0 && gone.Files == 4 && Directory.Exists(Path.Combine(dir, @"sam\Documents")) && !Directory.Exists(Path.Combine(dir, "sam2")) &&
                          !File.Exists(Path.Combine(dir, @"sam\Documents\letter.txt")),
                    $"deleted for good, the rest is gone and the profile folder is still there ({gone.Files} files deleted)");
            }
            finally { Safety.Protected.Remove(made); }
        }

        /// <summary>
        /// One place under two paths.  A distro's folder moved to another drive and linked back: WSL's record names
        /// the link, a scan of the drive finds the disk under the path the drive has it.  And the other way round: a
        /// scan started through a link names everything by that way in.  The disk and the folders it is in stay,
        /// both ways.  On dummy files and a junction made here.
        /// </summary>
        static void LinkedFixture(StringBuilder sb, string dir)
        {
            string real = Path.Combine(dir, "real"), link = Path.Combine(dir, "link");
            string[] disks = { @"wsl\u\ext4.vhdx", @"docker\main\ext4.vhdx", @"docker\disk\docker_data.vhdx" };
            foreach (string disk in disks) Write(Path.Combine(real, disk), 400, 0);
            Write(Path.Combine(real, @"wsl\u\notes.txt"), 30, 0);
            Write(Path.Combine(real, @"plain\file.txt"), 5, 0);
            Junction(link, real);
            string asked = Safety.RealPath(Path.Combine(link, disks[0])), direct = Safety.RealPath(Path.Combine(real, disks[0]));
            Check(sb, asked != null && asked == direct && asked.EndsWith(@"\real\" + disks[0], StringComparison.OrdinalIgnoreCase) && Safety.RealPath(Path.Combine(real, "never-was")) == null &&
                      Safety.RealPath(@"\\wsl.localhost\SpaceTide-Test-Distro\home") == null && Safety.RealPath(@"\\server\share\x") == null && Safety.RealPath("") == null,
                "a file reached through a link is known by the path its drive has it under; what is not there, a distro and a network share are not asked (" + asked + ")");
            List<WslDistro> Recorded(string at)
            {
                var list = new List<WslDistro> { Wsl.FromRecord("Ubuntu", Path.Combine(at, @"wsl\u"), null, 2, 1), Wsl.FromRecord("docker-desktop", Path.Combine(at, @"docker\main"), null, 2, 1) };
                foreach (var d in list) Wsl.Resolve(d);
                return list;
            }
            bool Stays(FileTree t, string at) =>
                new[] { disks[0], @"wsl\u", "wsl", disks[1], @"docker\main", disks[2], @"docker\disk", "docker" }.All(n => Picked(t, at, n).Kept == 1) &&
                Picked(t, at, @"wsl\u\notes.txt", "plain").Go == 2;
            try
            {
                // the record names the link; the scan is of the folder itself
                Wsl.Pretend = Recorded(link);
                var t = ScanDir(real);
                Check(sb, Stays(t, real), "a distro recorded through a link: in a scan of the folder itself its disk, Docker's and every folder they are in stay; a file beside one may go");
                // the record names the folder itself; the scan is started through the link
                Wsl.Pretend = Recorded(real);
                var through = ScanDir(link);
                Check(sb, through.Files[through.Root] == 5 && Stays(through, link), "a scan started through a link: the same stay, though every path in it begins with the link");
                // without a record nothing of this is held back: it is the record that does it
                Wsl.Pretend = new List<WslDistro>();
                Check(sb, Picked(through, link, "wsl", "docker", "plain").Go == 3, "with no distro on record, the same folders may go");
                // deleted for good through the link, the rest goes and every disk is still there
                Wsl.Pretend = Recorded(real);
                var go = Spacetide.UI.Actions.Removable(through, new[] { "wsl", @"wsl\u\notes.txt", "plain", "docker" }.Select(n => through.FindByPath(Path.Combine(link, n))).ToList(), out _, out int kept);
                var gone = FastDelete.Delete(go.Select(through.GetPath).ToList(), null, CancellationToken.None);
                Check(sb, go.Count == 2 && kept == 2 && gone.Files == 2 && gone.Errors == 0 && disks.All(d => File.Exists(Path.Combine(real, d))) && !Directory.Exists(Path.Combine(real, "plain")),
                    $"of a mixed pick in that scan the rest is deleted and every disk is still there ({go.Count} went, {kept} protected)");
            }
            finally
            {
                Wsl.Pretend = null;
                try { Directory.Delete(link); } catch { }   // the junction only: what it points to stays
            }
        }

        /// <summary>
        /// A folder that holds a Linux distro's disk, or Docker's: it may not go - by either way of deleting, both of
        /// which ask Actions.Removable what of a pick may - whether the disk was picked with it or not.  On
        /// dummy files, with made-up distros that say these are theirs; nothing here asks about this PC's.
        /// </summary>
        static void HolderFixture(StringBuilder sb, string dir)
        {
            string[] disks = { @"distro\u\ext4.vhdx", @"docker\wsl\main\ext4.vhdx", @"docker\wsl\disk\docker_data.vhdx", @"old\LocalState\rootfs\etc\passwd" };
            foreach (string disk in disks) Write(Path.Combine(dir, disk), 400, 0);
            Write(Path.Combine(dir, @"distro\u\notes.txt"), 30, 0);
            Write(Path.Combine(dir, @"plain\ext4.vhdx"), 60, 0);            // a disk file that is no distro's
            Write(Path.Combine(dir, @"plain\sub\file.txt"), 5, 0);
            var t = ScanDir(dir);
            int N(string name) => t.FindByPath(Path.Combine(dir, name));
            (int Go, int Kept, string Why) Pick(params string[] names) => Picked(t, dir, names);
            bool found = new[] { @"distro\u", @"docker\wsl\main", @"old\LocalState", "plain" }.Concat(disks).All(n => N(n) >= 0);
            Check(sb, found, "the dummy distros' files are in the scan");
            if (!found) return;
            try
            {
                Wsl.Pretend = new List<WslDistro>
                {
                    Wsl.FromRecord("Ubuntu", t.GetPath(N(@"distro\u")), null, 2, 1),
                    Wsl.FromRecord("docker-desktop", t.GetPath(N(@"docker\wsl\main")), null, 2, 1),
                    Wsl.FromRecord("Legacy", t.GetPath(N(@"old\LocalState")), null, 1, 1),
                };
                var both = Pick(@"distro\u", @"distro\u\ext4.vhdx");
                var alone = Pick(@"distro\u");
                var above = Pick("distro");
                Check(sb, both.Go == 0 && both.Kept == 2 && alone.Go == 0 && alone.Kept == 1 && alone.Why.Contains("Ubuntu") && above.Go == 0 && above.Kept == 1,
                    $"a folder with a distro's disk in it stays, picked with the disk, without it, or as the folder above ({both.Kept} of 2, {alone.Kept} of 1, {above.Kept} of 1 protected)");
                var data = Pick(@"docker\wsl\disk\docker_data.vhdx");
                var dataFolder = Pick(@"docker\wsl\disk");
                var docker = Pick("docker", @"docker\wsl\main");
                Check(sb, data.Go == 0 && data.Why.Contains("Docker") && dataFolder.Go == 0 && dataFolder.Why.Contains("Docker") && docker.Go == 0 && docker.Kept == 2,
                    "the disk Docker keeps its images on stays, and so does every folder it or Docker's distro is in");
                var one = Pick(@"old\LocalState", "old");
                Check(sb, one.Go == 0 && one.Kept == 2, "a folder with a WSL 1 distro's files in it stays");
                Check(sb, !Safety.CanDelete(t, N(@"distro\u"), out string said) && said.Contains("wsl --unregister Ubuntu") && Safety.CanDelete(t, N("plain"), out _) && Safety.CanDelete(t, N(@"distro\u\notes.txt"), out _),
                    "asked about one item, as Explore and the build folders do: the folder with the disk stays, a file beside the disk and a folder with a disk file that is no distro's may go");
                // a mixed pick, deleted for good: what may go goes, and every disk is still there
                var picked = new List<int> { N(@"distro\u"), N(@"distro\u\notes.txt"), N("plain"), N(@"plain\sub\file.txt"), N("docker"), N(@"old\LocalState\rootfs") };
                var go = Spacetide.UI.Actions.Removable(t, picked, out _, out int kept);
                var gone = FastDelete.Delete(go.Select(t.GetPath).ToList(), null, CancellationToken.None);
                Check(sb, go.Count == 2 && go[0] == N(@"distro\u\notes.txt") && go[1] == N("plain") && kept == 3 && gone.Files == 3 && gone.Errors == 0 &&
                          !File.Exists(Path.Combine(dir, @"distro\u\notes.txt")) && !Directory.Exists(Path.Combine(dir, "plain")) && disks.All(d => File.Exists(Path.Combine(dir, d))),
                    $"of a mixed pick the rest is deleted and every disk is still there ({go.Count} went, {kept} protected, {gone.Files} files deleted)");
            }
            finally { Wsl.Pretend = null; }
        }

        /// <summary>All of a project is below a single folder, so several threads share out what is further down: what goes
        /// and what stays must be the same as with one.</summary>
        static void ProjectBelowOneFolder(StringBuilder sb, string dir)
        {
            var left = new List<string>[2];
            var results = new FastDelete.Result[2];
            bool pinned = false, whole = true;
            for (int k = 0; k < 2; k++)
            {
                int threads = k == 0 ? 1 : 4;
                string top = Path.Combine(dir, "threads " + threads, "project"), repository = Path.Combine(top, @"one\repository");
                void Fill()
                {
                    foreach (string part in new[] { "a", "b", "c", "d" })
                        for (int i = 0; i < 90; i++) Write(Path.Combine(repository, part, i < 60 ? "" : "sub" + i % 3, "file " + i + ".txt"), i + 1, 0);
                }
                // nothing changed: all of it goes, and nothing above what is being deleted can be moved meanwhile
                Fill();
                Directory.CreateDirectory(Path.Combine(repository, "empty"));
                var scan = ScanDir(dir);
                int node = scan.FindByPath(top);
                var progress = new FastDelete.Progress();
                int moved = 0;
                progress.Removed = (path, bytes) =>
                {
                    if (bytes < 0 || Interlocked.Exchange(ref moved, 1) != 0) return;
                    try { Directory.Move(repository, repository + " moved"); }
                    catch (IOException) { pinned = true; }
                };
                var all = ScannedDelete.Remove(scan, node, top, ScannedDelete.Review(scan, node, top), progress, default, threads);
                whole &= pinned && all.RootRemoved && !Directory.Exists(top) && all.Errors == 0 && all.Files == 360 && all.Dirs == 20 &&
                    all.Bytes == 4 * 90 * 91 / 2 && progress.Files == all.Files && progress.Dirs == all.Dirs && progress.Bytes == all.Bytes;
                pinned = false;

                // a file changed, one that arrived, one in use and a folder somebody replaced: they stay, with the folders they are in
                Fill();
                scan = ScanDir(dir);
                node = scan.FindByPath(top);
                var stamp = ScannedDelete.Review(scan, node, top);
                File.AppendAllText(Path.Combine(repository, @"a\sub1\file 61.txt"), "more");
                Write(Path.Combine(repository, @"b\arrived.txt"), 5, 0);
                Directory.Delete(Path.Combine(repository, "d"), true);
                Write(Path.Combine(repository, @"d\somebody else's.txt"), 5, 0);
                using (File.Open(Path.Combine(repository, @"c\file 7.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    results[k] = ScannedDelete.Remove(scan, node, top, stamp, new FastDelete.Progress(), default, threads);
                left[k] = Directory.EnumerateFileSystemEntries(top, "*", SearchOption.AllDirectories).Select(path => path.Substring(top.Length)).OrderBy(path => path, StringComparer.Ordinal).ToList();
            }
            Check(sb, whole, "a project below a single folder is deleted whole with exact counts by one thread and by several, and is held in place meanwhile");
            Check(sb, left[1].SequenceEqual(left[0]) && left[1].Count(path => path.EndsWith(".txt")) == 4 && left[1].Count == 11 && results.All(r => !r.RootRemoved && r.Errors > 0) &&
                results[0].Files == results[1].Files && results[0].Dirs == results[1].Dirs && results[0].Bytes == results[1].Bytes,
                $"several threads leave the changed, new and used files of a project where they are, as one does ({string.Join(", ", left[1])})");
        }

        /// <summary>--bench-delete: the previous single-threaded delete vs. the parallel engine on identical trees.</summary>
        public static void BenchDelete(StringBuilder sb, string root, int files)
        {
            root = Path.GetFullPath(root);
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new InvalidOperationException("Benchmark directory must be empty or not exist: " + root);
            string a = Path.Combine(root, "old"), b = Path.Combine(root, "new");
            sb.AppendLine();
            sb.AppendLine($"=== Delete benchmark: {files:N0} files in each of two identical trees ===");
            var swc = Stopwatch.StartNew();
            MakeTree(a, files);
            MakeTree(b, files);
            sb.AppendLine($"Created both trees in {swc.ElapsedMilliseconds:N0} ms");

            var sw = Stopwatch.StartNew();
            OldDelete(a);
            sw.Stop();
            sb.AppendLine($"Previous engine (single thread, 3-4 calls per file): {sw.ElapsedMilliseconds,7:N0} ms = {files / sw.Elapsed.TotalSeconds,8:N0} files/s  (removed: {!Directory.Exists(a)})");
            int threads = FastDelete.DefaultThreads(b);
            var target = FileErasure.ReviewFolder(b);
            int together = ScannedDelete.CheckTogether;
            var looks = new[] { new List<double>(), new List<double>() };
            for (int round = 0; round < 10; round++)
            {
                ScannedDelete.CheckTogether = round % 2 == 0 ? int.MaxValue : together;
                sw.Restart();
                FileErasure.CheckFolder(target, default);
                looks[round % 2].Add(sw.Elapsed.TotalMilliseconds);
            }
            ScannedDelete.CheckTogether = together;
            sb.AppendLine($"The last look before it goes, one folder at a time: {looks[0].OrderBy(ms => ms).ElementAt(2),7:N0} ms (median of 5)");
            sb.AppendLine($"The last look before it goes, up to {threads} at a time:  {looks[1].OrderBy(ms => ms).ElementAt(2),7:N0} ms (median of 5)");
            var deleteTree = ScanDir(root);
            int chosen = deleteTree.FindByPath(b);
            sw.Restart();
            var r = ScannedDelete.Remove(deleteTree, chosen, b, ScannedDelete.Review(deleteTree, chosen, b),
                new FastDelete.Progress(), CancellationToken.None, threads);
            sw.Stop();
            sb.AppendLine($"Reviewed folder ({threads} threads):              {sw.ElapsedMilliseconds,7:N0} ms = {files / sw.Elapsed.TotalSeconds,8:N0} files/s  (removed: {r.RootRemoved}, {r.Errors} errors)");

            // Again as it is, and as a project or an unpacked archive: all of it below a single folder, so nothing to share out at the top.
            foreach (bool below in new[] { false, true })
            {
                var took = new List<double>();
                for (int round = 0; round < 5; round++)
                {
                    string c = Path.Combine(root, "again");
                    MakeTree(below ? Path.Combine(c, "one", "two") : c, files);
                    deleteTree = ScanDir(root);
                    chosen = deleteTree.FindByPath(c);
                    var stamp = ScannedDelete.Review(deleteTree, chosen, c);
                    sw.Restart();
                    r = ScannedDelete.Remove(deleteTree, chosen, c, stamp, new FastDelete.Progress(), CancellationToken.None, threads);
                    if (r.RootRemoved && !Directory.Exists(c)) took.Add(sw.Elapsed.TotalMilliseconds);
                }
                took.Sort();
                sb.AppendLine((below ? "The same below a single folder" : "The same five times more") +
                    (took.Count == 5 ? $":  best {took[0]:N0} ms, median {took[2]:N0} ms" : ":  FAILED"));
            }

            // A list of single files, as Search and Duplicates hand them over: one after the other (as the list was
            // deleted before), and the list as one job.
            sb.AppendLine();
            sb.AppendLine($"=== The same {files:N0} files named one by one, as a list (what Search or Duplicates deletes) ===");
            MakeTree(a, files);
            MakeTree(b, files);
            var listA = Directory.EnumerateFiles(a, "*", SearchOption.AllDirectories).ToList();
            var listB = Directory.EnumerateFiles(b, "*", SearchOption.AllDirectories).ToList();
            deleteTree = ScanDir(root);
            var nodes = listB.Select(deleteTree.FindByPath).ToArray();
            sw.Restart();
            var pa = new FastDelete.Progress();
            foreach (string f in listA) FastDelete.Delete(f, threads, pa, CancellationToken.None);
            sw.Stop();
            bool goneA = !Directory.EnumerateFiles(a, "*", SearchOption.AllDirectories).Any();
            sb.AppendLine($"One file after the other:                  {sw.ElapsedMilliseconds,7:N0} ms = {files / sw.Elapsed.TotalSeconds,8:N0} files/s  (all gone: {goneA})");
            sw.Restart();
            var progress = new FastDelete.Progress();
            var options = new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = threads };
            var stamps = new ScannedDelete.Stamp[nodes.Length];
            System.Threading.Tasks.Parallel.For(0, nodes.Length, options, i => stamps[i] = ScannedDelete.Review(deleteTree, nodes[i], listB[i]));
            int errors = 0;
            System.Threading.Tasks.Parallel.For(0, nodes.Length, options, i => Interlocked.Add(ref errors,
                ScannedDelete.Remove(deleteTree, nodes[i], listB[i], stamps[i], progress, default, 1).Errors));
            sw.Stop();
            bool goneB = !Directory.EnumerateFiles(b, "*", SearchOption.AllDirectories).Any();
            sb.AppendLine($"The reviewed list ({threads} threads):           {sw.ElapsedMilliseconds,7:N0} ms = {files / sw.Elapsed.TotalSeconds,8:N0} files/s  (all gone: {goneB}, {progress.Files:N0} counted, {errors} errors)");
            FastDelete.Delete(a, threads, null, CancellationToken.None);
            FastDelete.Delete(b, threads, null, CancellationToken.None);

            // What happens in the scan afterwards: every file of one folder of 100,000 taken out of it.
            sb.AppendLine();
            const int many = 100_000;
            sb.AppendLine($"=== {many:N0} deleted files taken out of one folder of a scan, in the order they were picked ===");
            var one = RemovalTree(many, out var picked);
            var all = RemovalTree(many, out _);
            sw.Restart();
            foreach (int id in picked) one.Remove(id);
            sw.Stop();
            sb.AppendLine($"One by one (FileTree.Remove):    {sw.ElapsedMilliseconds,7:N0} ms");
            sw.Restart();
            all.RemoveMany(picked);
            sw.Stop();
            bool same = one.Count == all.Count && one.Size[one.Root] == all.Size[all.Root] && one.Alloc[one.Root] == all.Alloc[all.Root] &&
                        one.Files[one.Root] == all.Files[all.Root] && one.Dirs[one.Root] == all.Dirs[all.Root];
            for (int i = 0; i < one.Count && same; i++)
            {
                same = one.ChildCount[i] == all.ChildCount[i] && one.Flags[i] == all.Flags[i] && one.Size[i] == all.Size[i] && one.Files[i] == all.Files[i];
                for (int k = 0; k < one.ChildCount[i] && same; k++) same = one.ChildList[one.ChildStart[i] + k] == all.ChildList[all.ChildStart[i] + k];
            }
            sb.AppendLine($"All at once (FileTree.RemoveMany): {sw.ElapsedMilliseconds,5:N0} ms  - {(same ? "the same scan entry for entry" : "NOT THE SAME")}");
        }

        /// <summary>A scan of a folder "big" with <paramref name="files"/> files, a sibling folder and a file beside them; and
        /// all but one of the big folder's files, picked in a jumbled order.</summary>
        static FileTree RemovalTree(int files, out List<int> picked)
        {
            var b = new TreeBuilder(files + 16, files * 12 + 64, trackFileIds: false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            int big = b.AddNode(root, "big", NodeFlags.Directory);
            int other = b.AddNode(root, "other", NodeFlags.Directory);
            int lone = b.AddNode(other, "lone.txt", NodeFlags.None);
            b.Size[lone] = b.Alloc[lone] = 4096;
            var ids = new List<int>(files);
            for (int i = 0; i < files; i++)
            {
                int id = b.AddNode(big, "file" + i + ".dat", NodeFlags.None);
                b.Size[id] = b.Alloc[id] = 4096L * (1 + i % 97);
                ids.Add(id);
            }
            var t = FileTree.Build(b, root, @"X:\");
            var rnd = new Random(7);
            picked = ids.OrderBy(_ => rnd.Next()).Take(files - 1).ToList();
            return t;
        }

        static void MakeTree(string root, int files)
        {
            var data = new byte[2048];
            int perDir = 20;
            for (int i = 0; i < files; i++)
            {
                int d = i / perDir;
                string dir = Path.Combine(root, "g" + (d / 100), "d" + (d % 100));
                if (i % perDir == 0) Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "file" + i + ".dat"), data);
            }
        }

        /// <summary>The previous implementation, kept only for the benchmark.</summary>
        static void OldDelete(string path)
        {
            var attr = File.GetAttributes(path);
            if ((attr & FileAttributes.Directory) != 0)
            {
                if ((attr & FileAttributes.ReparsePoint) != 0) { Directory.Delete(path, false); return; }
                foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos()) OldDelete(entry.FullName);
                File.SetAttributes(path, FileAttributes.Directory);
                Directory.Delete(path, false);
            }
            else
            {
                long len = new FileInfo(path).Length;
                if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
                File.Delete(path);
                GC.KeepAlive(len);
            }
        }

        /// <summary>In-memory removals and size adjustments must give the same totals as a fresh scan.</summary>
        static void TreeFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- tree updates --");
            Write(Path.Combine(dir, @"keep\k1.bin"), 5000, 0);
            Write(Path.Combine(dir, @"keep\deep\k2.bin"), 7000, 0);
            Write(Path.Combine(dir, @"gone\g1.bin"), 11000, 0);
            Write(Path.Combine(dir, @"gone\sub\g2.bin"), 13000, 0);
            Write(Path.Combine(dir, "loose.bin"), 17000, 0);
            var t = ScanDir(dir);
            int root = t.FindByPath(dir);
            int gone = t.FindByPath(Path.Combine(dir, "gone"));
            int loose = t.FindByPath(Path.Combine(dir, "loose.bin"));
            Check(sb, root >= 0 && gone >= 0 && loose >= 0, "fixture nodes found by path");
            long sizeBefore = t.Size[root];
            Directory.Delete(Path.Combine(dir, "gone"), true);
            File.Delete(Path.Combine(dir, "loose.bin"));
            t.Remove(gone);
            t.Remove(loose);
            var t2 = ScanDir(dir);
            int root2 = t2.FindByPath(dir);
            Check(sb, t.Files[root] == t2.Files[root2] && t.Dirs[root] == t2.Dirs[root2], $"file/folder counts after Remove match a rescan ({t.Files[root]}/{t.Dirs[root]} vs {t2.Files[root2]}/{t2.Dirs[root2]})");
            Check(sb, t.Size[root] == t2.Size[root2] && t.Alloc[root] == t2.Alloc[root2], $"sizes after Remove match a rescan ({t.Size[root]} vs {t2.Size[root2]})");
            Check(sb, sizeBefore - t.Size[root] == 11000 + 13000 + 17000, "removed bytes subtracted from the root");
            Check(sb, t.FindChild(root, "gone") < 0 && !t.IsAlive(gone), "removed folder no longer listed");
            int k2 = t.FindByPath(Path.Combine(dir, @"keep\deep\k2.bin"));
            int keep = t.FindByPath(Path.Combine(dir, "keep"));
            long keepBefore = t.Size[keep];
            t.AdjustFile(k2, 0, 0);
            Check(sb, keepBefore - t.Size[keep] == 7000 && t.Size[root] == t2.Size[root2] - 7000, "AdjustFile propagates to all ancestors");
        }

        /// <summary>Developer-folder detection: markers, outermost only, exclusions and hard links.</summary>
        static void HardLink(string link, string target)
        {
            var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /H \"" + link + "\" \"" + target + "\"") { CreateNoWindow = true, UseShellExecute = false });
            p.WaitForExit();
        }

        static void LinkGroupingFixture(StringBuilder sb, string dir)
        {
            Directory.CreateDirectory(dir);
            using var b = new TreeBuilder(32, 2048, true);
            int root = b.AddNode(-1, "root", NodeFlags.Directory);
            int windows = b.AddNode(root, "Windows", NodeFlags.Directory);
            int sxs = b.AddNode(windows, "WinSxS", NodeFlags.Directory);
            int Add(int folder, string name, long fileId)
            {
                int id = b.AddNode(folder, name, NodeFlags.Hidden);
                b.FileId[id] = fileId;
                b.Size[id] = 123;
                b.Alloc[id] = 4096;
                return id;
            }

            // Reuse of a record number does not imply identity. Neither does
            // a shared low part of a sparse file ID. Include a negative file ID.
            const long idA = (1L << 48) | 17, idB = (2L << 48) | 17, idC = long.MinValue | 17;
            int component = Add(sxs, "a.dat", idA);
            int other = Add(root, "other.dat", idB);
            int later = Add(root, "Ω.dat", idA);
            int first = Add(root, "z.dat", idA);
            int alias = Add(root, "alias.dat", idC);
            int chosen = Add(root, "A.dat", idC);
            int sparse = Add(root, "sparse.dat", idA + (1L << 41));
            int noId = Add(root, "unknown.dat", 0);
            int invalid = Add(root, "invalid.dat", -1);
            int missing = Add(root, "gone.dat", idA);
            b.Flags[missing] = NodeFlags.None;
            b.FileId[windows] = idA;
            const NodeFlags ordinary = NodeFlags.Exists | NodeFlags.Hidden;
            bool Kept(int v, NodeFlags flags) => b.Size[v] == 123 && b.Alloc[v] == 4096 && b.Flags[v] == flags;
            bool Secondary(int v) => b.Size[v] == 0 && b.Alloc[v] == 0 && b.Flags[v] == (ordinary | NodeFlags.LinkDuplicate);
            int groups = DirectoryScanner.DedupeHardLinks(b, root, dir, out long bytes);
            Check(sb, groups == 2 && bytes == 369 && Kept(first, ordinary | NodeFlags.HardLink) &&
                Kept(chosen, ordinary | NodeFlags.HardLink) && Secondary(later) && Secondary(component) && Secondary(alias) &&
                Kept(other, ordinary) && Kept(sparse, ordinary) && Kept(noId, ordinary) && Kept(invalid, ordinary) &&
                Kept(missing, NodeFlags.None) && b.Flags[windows] == (NodeFlags.Exists | NodeFlags.Directory),
                "hard links require a complete file ID and prefer the first path outside WinSxS");

            // Simulate the refresh of a tree in which only a zeroed name survives.
            for (int i = 0; i < b.Count; i++)
                if (i != root && i != alias) b.Flags[i] = NodeFlags.None;
            File.WriteAllBytes(Path.Combine(dir, "alias.dat"), new byte[4242]);
            groups = DirectoryScanner.DedupeHardLinks(b, root, dir, out bytes, restore: true);
            Check(sb, groups == 0 && bytes == 0 && b.Size[alias] == 4242 && b.Flags[alias] == ordinary,
                "refresh restores a former secondary name even when it is the only file left");
        }

        static void HistoryDates(Action<bool, string> check)
        {
            var bad = new DateTime(1500, 5, 6, 1, 2, 3, DateTimeKind.Local);
            var record = new ScanHistory.Entry { Start = bad, Kind = "Drive or folder scan", Target = @"C:\Marker", Status = "Completed",
                Detail = "First line\r\nAdditional information" };
            var scan = new UI.Views.ScanSource.Entry(record);
            var raw = new LoggedAction { When = bad };
            var action = new UI.Views.ActionSource.Entry(raw);
            bool found;
            try { found = new UI.Views.ScanSource().Mentions(scan, new NameSearch.Query("Marker"), CancellationToken.None); }
            catch (ArgumentOutOfRangeException) { found = false; }
            check(found && scan.When == default && action.When == default && raw.When == bad && record.Start == bad,
                "history: a damaged date is unavailable for display and filtering without losing the matching record or changing its identity");
            check(scan.Result == "First line" && scan.Said == "First line\nAdditional information",
                "history: the result is just the first line and details keep every line");
            record.Start = DateTime.Now;
            record.Detail = null;
            scan = new UI.Views.ScanSource.Entry(record);
            check(scan.When == record.Start && scan.Result == "" && scan.Said == "",
                "history: a valid local time and missing details can be read together");
        }

        static void OpenHistoryFixture(StringBuilder sb, string dir)
        {
            var current = new UsnJournal.Position { JournalId = 10, FirstUsn = 20, Usn = 60 };
            var saved = new UsnJournal.Position { JournalId = 10, FirstUsn = 20, Usn = 40 };
            bool CanResume(UsnJournal.Position prior) => UsnJournal.CanContinue("volume", "volume", current, prior);
            var other = saved;
            other.JournalId++;
            var wrapped = saved;
            wrapped.FirstUsn--;
            var future = saved;
            future.Usn = current.Usn + 1;
            var lost = saved;
            lost.Usn = current.FirstUsn - 1;
            Check(sb, CanResume(saved) && CanResume(current) && !CanResume(other) && !CanResume(wrapped) &&
                !CanResume(future) && !CanResume(lost) && !UsnJournal.CanContinue("replacement", "volume", current, saved) &&
                !UsnJournal.CanContinue("", "", current, saved), "only continuous history on the same volume can reuse open file IDs");

            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "appending.log");
            var volume = VolumeInfo.ForPath(dir);
            if (!volume.IsNtfs || volume.Kind != DriveKind.Fixed || !UsnJournal.Query(volume.Root).IsValid)
            {
                sb.AppendLine("SKIP  open file history needs a fixed NTFS volume with an active journal");
                return;
            }
            long id;
            using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.WriteByte(1);
                fs.Flush(true);
                var tree = ScanDir(dir);
                id = tree.FileId[tree.FindByPath(path)];
                Check(sb, tree.OpenFiles.Remove(id), "the first scan identifies a specific open writer");
                var again = ScanDir(dir);
                Check(sb, again.OpenFiles.ContainsKey(id) && !tree.OpenFiles.ContainsKey(id),
                    "a scan cannot change another scan's open file history");
                fs.WriteByte(2);
                fs.Flush(true);
                var updated = ScanEngine.Refresh(again, new ScanOptions { Path = dir }, new ScanProgress(), CancellationToken.None, out _);
                int node = updated?.FindByPath(path) ?? -1;
                Check(sb, node >= 0 && updated.Size[node] == 2, "a writer spanning repeated full scans stays visible to refresh");
            }
            var closed = ScanDir(dir);
            Check(sb, closed.JournalId != 0 && !closed.OpenFiles.ContainsKey(id) && closed.Size[closed.Root] == 2,
                "a close record removes the finished writer on the next scan");
        }


        /// <summary>Change-journal refresh: after every kind of change, the refreshed scan must equal a fresh full scan.</summary>
        static void RefreshFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- refresh from the change journal --");
            string P(string rel) => Path.Combine(dir, rel);
            Write(P(@"keep\a.txt"), 1000, 3);
            Write(P(@"keep\sub\b.txt"), 2000, 3);
            Write(P(@"grow\log.txt"), 1000, 2);
            Write(P(@"del\gone.txt"), 5000, 2);
            Write(P(@"del\stay.txt"), 100, 2);
            Write(P(@"ren\old-name.txt"), 300, 2);
            Write(P(@"rendir\inner\x.txt"), 400, 2);
            Write(P(@"rendir\inner\deep\y.txt"), 500, 2);
            Write(P(@"movedir\src\sub\deep.txt"), 600, 2);
            Directory.CreateDirectory(P(@"movedir\dst"));
            Write(P(@"rmdir\victim\f1.txt"), 700, 2);
            Write(P(@"rmdir\victim\nested\f2.txt"), 800, 2);
            Write(P(@"newest\old.txt"), 100, 30);
            Write(P(@"newest\new.txt"), 100, 0);
            Write(P(@"links\a.bin"), 50_000, 5);
            Directory.CreateDirectory(P("links2"));
            HardLink(P(@"links2\b.bin"), P(@"links\a.bin"));
            Write(P(@"links3\p.bin"), 70_000, 5);
            HardLink(P(@"links3\q.bin"), P(@"links3\p.bin"));
            Write(P(@"tolink\dir\file.txt"), 900, 2);
            Write(P(@"attrs\h.txt"), 100, 2);
            Directory.CreateDirectory(P(@"mount\point"));
            Write(P(@"links4\one.bin"), 3000, 5);
            Directory.CreateDirectory(P("links5"));
            HardLink(P(@"links5\two.bin"), P(@"links4\one.bin"));
            for (int i = 0; i < 40; i++) Write(P($@"untouched\d{i % 5}\f{i}.txt"), 1000 + i, 10);

            var baseline = ScanDir(dir);
            string why = DirectoryScanner.WhyNotRefreshable(baseline, VolumeInfo.ForPath(dir));
            if (why != null)
            {
                // e.g. a FAT or network scratch drive, or a drive without a change journal: nothing to test here
                sb.AppendLine("SKIP  refresh tests: " + why);
                return;
            }
            Check(sb, baseline.JournalId != 0 && baseline.FileId != null, "a full scan records the change-journal position and file ids");

            // --- every kind of change
            File.AppendAllText(P(@"grow\log.txt"), new string('x', 9000));                 // file grows
            File.Delete(P(@"del\gone.txt"));                                                // file deleted
            File.Move(P(@"ren\old-name.txt"), P(@"ren\new-name.txt"));                      // file renamed
            Directory.Move(P(@"rendir\inner"), P(@"rendir\inner2"));                        // folder renamed
            Directory.Move(P(@"movedir\src\sub"), P(@"movedir\dst\sub"));                   // folder moved to another parent
            Directory.Delete(P(@"rmdir\victim"), true);                                     // folder tree deleted
            File.Delete(P(@"newest\new.txt"));                                              // newest file deleted
            File.Delete(P(@"links\a.bin"));                                                 // the name that carried a hard-linked file's size
            HardLink(P(@"links\r.bin"), P(@"links3\p.bin"));                                // one more name for another file
            Directory.Delete(P(@"tolink\dir"), true);
            Junction(P(@"tolink\dir"), P("keep"));                                          // folder replaced by a junction
            File.SetAttributes(P(@"attrs\h.txt"), FileAttributes.Hidden);                   // attribute change
            TurnIntoLink(P(@"mount\point"), P("keep"));                                     // an empty folder that becomes a link (a drive mounted in it)
            File.AppendAllText(P(@"links5\two.bin"), new string('x', 9000));                // a file with two names, written through one of them
            Write(P(@"newdir\n1\n2\f.txt"), 1234, 0);                                       // new nested folders
            Write(P(@"newdir\n1\g.txt"), 4321, 0);
            Write(P("top.txt"), 77, 0);                                                     // new file in the root
            Write(P(@"rendir\inner2\deep\z.txt"), 55, 0);                                   // new file below a renamed folder

            var opts = new ScanOptions { Path = dir };
            var refreshed = ScanEngine.Refresh(baseline, opts, new ScanProgress(), CancellationToken.None, out why);
            Check(sb, refreshed != null && !ReferenceEquals(refreshed, baseline), "refresh applied" + (refreshed == null ? " (declined: " + why + ")" : " (" + refreshed.RefreshNote + ")"));
            if (refreshed == null) return;
            // the same stretch of Windows' record read the way a Fast refresh reads it: the changed entries themselves
            var named = UsnJournal.ReadSince(baseline.VolumeRoot, baseline.JournalId, baseline.JournalUsn, null, out _, null,
                DateTime.UtcNow.AddSeconds(-60).ToFileTimeUtc(), collectFiles: true);
            int newFile = refreshed.FindByPath(P("top.txt")), newFolder = refreshed.FindByPath(P(@"newdir\n1"));
            Check(sb, named?.Files != null && newFile >= 0 && newFolder >= 0 && named.Files.Contains(refreshed.FileId[newFile]) &&
                      named.Files.Contains(refreshed.FileId[newFolder]) && named.Parents.Contains(refreshed.FileId[newFolder]),
                "the record of changes names the changed files and folders themselves, not only the folders they are in");
            var none = UsnJournal.ReadSince(baseline.VolumeRoot, baseline.JournalId, baseline.JournalUsn, null, out _, null, DateTime.UtcNow.AddHours(1).ToFileTimeUtc());
            Check(sb, named != null && none != null && named.RecentUsn >= baseline.JournalUsn && named.RecentUsn < named.End.Usn && none.RecentUsn == none.End.Usn && none.Files == null,
                "...and says where the last minute begins in it");
            var full = ScanDir(dir);
            var cmp = new StringBuilder();
            bool same = RefreshCheck.Compare(cmp, refreshed, full, excuseLaterChanges: false);
            Check(sb, same, "refreshed scan equals a fresh full scan after 16 kinds of change");
            if (!same) sb.Append(cmp);
            long BothNames(FileTree t) => t.Size[t.FindByPath(P("links4"))] + t.Size[t.FindByPath(P("links5"))];
            Check(sb, BothNames(baseline) == 3000 && BothNames(full) == 12000 && BothNames(refreshed) == 12000,
                $"a file with two names has the size it has now, whichever of them it was written through ({BothNames(full):N0} in a full scan, {BothNames(refreshed):N0} refreshed)");
            int mounted = refreshed.FindByPath(P(@"mount\point"));
            Check(sb, mounted >= 0 && refreshed.Has(mounted, NodeFlags.Junction) && refreshed.ChildCount[mounted] == 0,
                "a folder that has become a mount point or a link stays in the list, and is not followed");
            Check(sb, refreshed.FindByPath(P(@"rendir\inner2\deep\y.txt")) >= 0 && refreshed.FindByPath(P(@"rendir\inner")) < 0, "renamed folder keeps its contents under the new name");
            Check(sb, refreshed.FindByPath(P(@"movedir\dst\sub\deep.txt")) >= 0 && refreshed.FindByPath(P(@"movedir\src\sub")) < 0, "moved folder found at its new place only");
            int b2 = refreshed.FindByPath(P(@"links2\b.bin"));
            Check(sb, b2 >= 0 && refreshed.Size[b2] == 50_000 && !refreshed.Has(b2, NodeFlags.LinkDuplicate | NodeFlags.HardLink),
                $"remaining name of a hard-linked file gets its size back ({(b2 >= 0 ? refreshed.Size[b2] : -1):N0})");
            int tl = refreshed.FindByPath(P(@"tolink\dir"));
            Check(sb, tl >= 0 && refreshed.Has(tl, NodeFlags.Junction) && refreshed.ChildCount[tl] == 0, "folder replaced by a junction is not followed");

            // --- nothing changed: the same scan comes back
            var again = ScanEngine.Refresh(refreshed, opts, new ScanProgress(), CancellationToken.None, out why);
            Check(sb, ReferenceEquals(again, refreshed), "a refresh with no changes keeps the scan as it is" + (again == null ? " (declined: " + why + ")" : ""));
            var ignoreBefore = IgnoredPaths.Current;
            try
            {
                IgnoredPaths.Current = new IgnoredPaths(new[] { P("untouched") });
                var view = IgnoredPaths.Current.Apply(refreshed);
                view.ScannedAt = refreshed.ScannedAt = DateTime.Now.AddHours(-5);
                var checkedView = ScanEngine.Refresh(view, opts, new ScanProgress(), CancellationToken.None, out why);
                Check(sb, checkedView != null && checkedView.FindByPath(P(@"untouched\d1")) < 0 && (DateTime.Now - checkedView.ScannedAt).TotalMinutes < 5,
                    $"... and says when it was checked, also with an ignore list ({checkedView?.ScannedAt:HH:mm})");
            }
            finally { IgnoredPaths.Current = ignoreBefore; }

            // --- a file with two names, both in one folder that is looked at each time (a file there stays open): what Windows
            // still says of the name it was not written through is no change
            Write(P(@"both\one.bin"), 3000, 5);
            HardLink(P(@"both\two.bin"), P(@"both\one.bin"));
            File.AppendAllText(P(@"both\two.bin"), new string('x', 9000));
            using (var held = new FileStream(P(@"both\held.log"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                held.Write(new byte[5000], 0, 5000);
                held.Flush(true);
                var once = ScanDir(dir);
                int first = once.FindByPath(P(@"both\one.bin")), second = once.FindByPath(P(@"both\two.bin"));
                var twice = ScanEngine.Refresh(once, opts, new ScanProgress(), CancellationToken.None, out why);
                Check(sb, once.OpenFiles.Count > 0 && once.Size[first] + once.Size[second] == 12000 && once.Modified[first] == once.Modified[second] && ReferenceEquals(twice, once),
                    $"two names of one file in a folder that is looked at each time: one size ({once.Size[first] + once.Size[second]:N0}) and date, and no change found where there is none" + (twice == null ? " (declined: " + why + ")" : ReferenceEquals(twice, once) ? "" : " (" + twice.RefreshNote + ")"));
            }

            // --- a file that is held open while it grows (the journal and a listing are different sources)
            using (var fs = new FileStream(P(@"grow\open.log"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Write(new byte[300_000], 0, 300_000);
                fs.Flush(true);
                var during = ScanEngine.Refresh(refreshed, opts, new ScanProgress(), CancellationToken.None, out why);
                var fullDuring = ScanDir(dir);
                cmp.Clear();
                bool sameDuring = during != null && RefreshCheck.Compare(cmp, during, fullDuring, excuseLaterChanges: false);
                Check(sb, sameDuring, "file held open for writing: refresh equals full scan" + (during == null ? " (declined: " + why + ")" : ""));
                if (!sameDuring) sb.Append(cmp);
                fs.Write(new byte[200_000], 0, 200_000);
                fs.Flush(true);
                refreshed = during ?? refreshed;
            }
            var after = ScanEngine.Refresh(refreshed, opts, new ScanProgress(), CancellationToken.None, out why);
            var fullAfter = ScanDir(dir);
            cmp.Clear();
            bool sameAfter = after != null && RefreshCheck.Compare(cmp, after, fullAfter, excuseLaterChanges: false);
            int ol = after != null ? after.FindByPath(P(@"grow\open.log")) : -1;
            Check(sb, sameAfter && ol >= 0 && after.Size[ol] == 500_000, $"after the file is closed the refresh has its final size ({(ol >= 0 ? after.Size[ol] : -1):N0})");
            if (!sameAfter) sb.Append(cmp);
            if (after == null) return;

            // --- a file some program opened and wrote BEFORE the scan and keeps writing.  Windows records nothing more
            //     about it until it is closed, so the journal alone would leave its size stale (found on a real drive).
            string serviceLog = Path.Combine(dir, "grow", "service.log");
            using (var fs = new FileStream(serviceLog, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Write(new byte[100_000], 0, 100_000);
                fs.Flush(true);
                var basis = ScanDir(dir); // full scan while the file is open
                Check(sb, basis.OpenFiles.Count > 0, $"a full scan notes the files that are being written ({basis.OpenFiles.Count:N0})");
                fs.Write(new byte[400_000], 0, 400_000);
                fs.Flush(true);
                var seen = ScanEngine.Refresh(basis, opts, new ScanProgress(), CancellationToken.None, out why);
                cmp.Clear();
                bool sameSeen = seen != null && RefreshCheck.Compare(cmp, seen, ScanDir(dir), excuseLaterChanges: false);
                int sl = seen != null ? seen.FindByPath(serviceLog) : -1;
                Check(sb, sameSeen && sl >= 0 && seen.Size[sl] == 500_000,
                    $"a file opened before the scan and still growing is picked up ({(sl >= 0 ? seen.Size[sl] : -1):N0} bytes)" + (seen == null ? " (declined: " + why + ")" : ""));
                if (!sameSeen) sb.Append(cmp);
                // the same again without asking Windows to flush: whatever a listing reports, the refresh must report too
                fs.Write(new byte[250_000], 0, 250_000);
                var unflushed = ScanEngine.Refresh(seen ?? basis, opts, new ScanProgress(), CancellationToken.None, out why);
                var fullUnflushed = ScanDir(dir);
                cmp.Clear();
                bool sameUnflushed = unflushed != null && RefreshCheck.Compare(cmp, unflushed, fullUnflushed, excuseLaterChanges: false);
                int fl = fullUnflushed.FindByPath(serviceLog);
                Check(sb, sameUnflushed, $"...and again when the program has not flushed its writes (a listing shows {(fl >= 0 ? fullUnflushed.Size[fl] : -1):N0} bytes)" + (unflushed == null ? " (declined: " + why + ")" : ""));
                if (!sameUnflushed) sb.Append(cmp);
            }
            // --- the folders of the largest files are looked at each time only while a file can be open that the journal
            //     has forgotten; those of system files always
            void Big(string path, bool system = false)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var f = File.Create(path)) f.SetLength(16 << 20);
                if (system) File.SetAttributes(path, FileAttributes.System);
            }
            Big(P(@"big\a\film.bin"));
            Big(P(@"big\b\backup.bin"));
            Big(P(@"big\c\pages.bin"), system: true);
            Directory.CreateDirectory(P(@"big\d"));
            using (var fs = new FileStream(P(@"big\d\disk.img"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.SetLength(20 << 20);
                fs.Flush(true);
                var basis = ScanDir(dir);
                FileTree Checked(FileTree t, int startYear)
                {
                    UsnJournal.StartForTests = new DateTime(startYear, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    try { return ScanEngine.Refresh(t, opts, new ScanProgress(), CancellationToken.None, out why); }
                    finally { UsnJournal.StartForTests = null; }
                }
                int Folders(int startYear)
                {
                    if (!ReferenceEquals(Checked(basis, startYear), basis)) return -1;
                    var said = System.Text.RegularExpressions.Regex.Match(basis.RefreshNote, @"; ([\d,.\s]+) folders with open");
                    return said.Success ? int.Parse(new string(said.Groups[1].Value.Where(char.IsDigit).ToArray())) : -1;
                }
                int forgotten = Folders(1700), known = Folders(2200);
                Check(sb, forgotten == 4 && known == 2, $"the folders of large files are looked at while the journal may have forgotten an open one ({forgotten}), else those of open and system files ({known})" + (why == null ? "" : " (declined: " + why + ")"));
                fs.SetLength(28 << 20);
                fs.Flush(true);
                var grown = Checked(basis, 2200);
                int disk = grown?.FindByPath(P(@"big\d\disk.img")) ?? -1;
                Check(sb, disk >= 0 && grown.Size[disk] == 28 << 20, $"...and a virtual disk that is open and grows is noticed either way ({(disk >= 0 ? grown.Size[disk] : -1):N0} bytes)");
            }
            var journalNow = UsnJournal.Query(baseline.VolumeRoot);
            bool Knows(int startedAgo, int scannedAgo, long floor = 0)
            {
                UsnJournal.StartForTests = DateTime.UtcNow.AddSeconds(-startedAgo);
                UsnJournal.TestFloorUsn = floor;
                try { return UsnJournal.KnowsAllOpenFiles(baseline.VolumeRoot, journalNow, DateTime.Now.AddSeconds(-scannedAgo)); }
                finally { UsnJournal.StartForTests = null; UsnJournal.TestFloorUsn = 0; }
            }
            bool byScan = Knows(100, 200, journalNow.Usn), byJournal = Knows(1, 0), neither = Knows(100, 50, journalNow.Usn), tooOld = Knows(400_000_000, 0);
            Check(sb, byScan && byJournal && !neither && !tooOld, $"open files are all known when the full scan is older than the last start of Windows, or the journal reaches back to it ({byScan}, {byJournal}, {neither}, {tooOld})");

            // the used-space cross-check of whole-drive refreshes
            Check(sb, DirectoryScanner.SpaceDriftMessage(40L << 30, 441L << 30, 400L << 30) != null, "used space that grew 1 GB more than the scan explains is not accepted");
            Check(sb, DirectoryScanner.SpaceDriftMessage(40L << 30, (440L << 30) + (100L << 20), 400L << 30) == null, "100 MB of ordinary drift is accepted");

            // --- a scan whose journal position cannot be trusted must be declined, never guessed at
            var stale = ScanDir(dir);
            stale.JournalId ^= 0x5A5A;
            Check(sb, ScanEngine.Refresh(stale, opts, new ScanProgress(), CancellationToken.None, out why) == null && why != null, "a recreated journal is declined (" + why + ")");
            if (UsnJournal.Query(stale.VolumeRoot).FirstUsn > 8)
            {
                stale = ScanDir(dir);
                stale.JournalUsn = 8;
                Check(sb, ScanEngine.Refresh(stale, opts, new ScanProgress(), CancellationToken.None, out why) == null && why != null, "a journal that no longer reaches back is declined (" + why + ")");
            }

            // --- large changes: the copied scan has no spare room and must grow while it is being refreshed
            var roomy = ScanDir(dir);
            DirectoryScanner.SlackForTests = 0;
            try
            {
                for (int i = 0; i < 3000; i++) File.WriteAllBytes(Path.Combine(dir, "keep", "bulk" + i + ".dat"), new byte[10]); // many new files in an existing folder
                MakeTree(Path.Combine(dir, "bulk-tree"), 3000);                                                             // and a new folder tree
                var grown = ScanEngine.Refresh(roomy, opts, new ScanProgress(), CancellationToken.None, out why);
                cmp.Clear();
                bool sameGrown = grown != null && !ReferenceEquals(grown, roomy) && RefreshCheck.Compare(cmp, grown, ScanDir(dir), excuseLaterChanges: false);
                Check(sb, sameGrown, "6,000 new files and no spare room in the copied scan: refresh equals full scan" + (grown == null ? " (declined: " + why + ")" : " (" + grown.RefreshNote + ")"));
                if (!sameGrown) sb.Append(cmp);
                if (grown != null) after = grown;
            }
            finally { DirectoryScanner.SlackForTests = -1; }

            // --- the saved scan keeps what a refresh needs
            ScanCache.Save(after);
            var info = ScanCache.List().FirstOrDefault(i => string.Equals(i.RootPath, after.RootPath, StringComparison.OrdinalIgnoreCase));
            FileTree loaded = null;
            if (info != null)
            {
                loaded = ScanCache.Load(info.File, 30);
                File.Delete(info.File);
            }
            Check(sb, loaded != null && loaded.FileId != null && loaded.JournalId == after.JournalId && loaded.JournalUsn == after.JournalUsn &&
                      loaded.RefreshCount == after.RefreshCount, "saved scan keeps file ids and the journal position");
            if (loaded == null) return;
            Write(P(@"keep\sub\after-reopen.txt"), 4242, 0);
            var reopened = ScanEngine.Refresh(loaded, opts, new ScanProgress(), CancellationToken.None, out why);
            cmp.Clear();
            bool sameReopened = reopened != null && RefreshCheck.Compare(cmp, reopened, ScanDir(dir), excuseLaterChanges: false);
            Check(sb, sameReopened, "a reopened saved scan refreshes to the same result as a full scan" + (reopened == null ? " (declined: " + why + ")" : ""));
            if (!sameReopened) sb.Append(cmp);

            // --- the background follower: its record must carry a refresh across a stretch the journal has forgotten
            string volume = VolumeInfo.ForPath(dir).Root;
            JournalFollower.DirOverride = Path.Combine(dir, "..", "follow-record");
            try
            {
                var old = ScanDir(dir);                                             // a scan made "long ago"
                var state = JournalFollower.Step(null, volume, out bool restarted); // the follower starts
                Check(sb, state != null && restarted && state.StartUsn <= old.JournalUsn && state.EndUsn >= old.JournalUsn,
                    "the follower's record starts before the saved scan and reaches the present");
                if (state == null) return;
                Write(Path.Combine(dir, "keep", "while-closed-1.txt"), 1111, 0);    // things change while the app is closed
                Directory.CreateDirectory(Path.Combine(dir, "made-while-closed"));
                Write(Path.Combine(dir, "made-while-closed", "x.bin"), 222_222, 0);
                File.Delete(Path.Combine(dir, "del", "stay.txt"));
                state = JournalFollower.Step(state, volume, out restarted);
                Check(sb, state != null && !restarted, "a later step continues the same record");
                JournalFollower.Save(state);
                var reread = JournalFollower.Load(volume);
                Check(sb, reread != null && reread.EndUsn == state.EndUsn && reread.Folders.Count == state.Folders.Count && reread.OpenFiles.Count == state.OpenFiles.Count,
                    $"the record survives being written to disk ({state.Folders.Count:N0} folders)");

                UsnJournal.TestFloorUsn = state.EndUsn;                              // now the journal "forgets" everything before the follower's position
                Write(Path.Combine(dir, "keep", "after-the-gap.txt"), 3333, 0);     // and more changes after that, only in the live journal
                var direct = UsnJournal.ReadSince(volume, old.JournalId, old.JournalUsn, null, out string directWhy);
                Check(sb, direct == null, "without the record this scan could no longer be refreshed (" + directWhy + ")");
                var bridged = ScanEngine.Refresh(old, opts, new ScanProgress(), CancellationToken.None, out why);
                UsnJournal.TestFloorUsn = 0;
                cmp.Clear();
                bool sameBridged = bridged != null && !ReferenceEquals(bridged, old) && RefreshCheck.Compare(cmp, bridged, ScanDir(dir), excuseLaterChanges: false);
                Check(sb, sameBridged, "with the record the refresh works and equals a full scan" + (bridged == null ? " (declined: " + why + ")" : " (" + bridged.RefreshNote + ")"));
                if (!sameBridged) sb.Append(cmp);

                // a record with a hole in it must not be used
                UsnJournal.TestFloorUsn = state.EndUsn + 1;
                JournalFollower.Prune(state, state.EndUsn);                          // pretend it only starts now
                JournalFollower.Save(state);
                var holed = ScanEngine.Refresh(old, opts, new ScanProgress(), CancellationToken.None, out why);
                Check(sb, holed == null && why != null, "a record that does not reach back far enough is declined (" + why + ")");
            }
            finally
            {
                UsnJournal.TestFloorUsn = 0;
                try { Directory.Delete(JournalFollower.DirOverride, true); } catch { }
                JournalFollower.DirOverride = null;
            }
        }

        static void DevFolderFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- developer folders --");
            Write(Path.Combine(dir, @"web\package.json"), 50, 0);
            Write(Path.Combine(dir, @"web\node_modules\a\index.js"), 300_000, 0);
            Write(Path.Combine(dir, @"web\node_modules\b\package.json"), 50, 0);
            Write(Path.Combine(dir, @"web\node_modules\b\node_modules\c\x.js"), 200_000, 0);
            Write(Path.Combine(dir, @"app\app.csproj"), 50, 0);
            Write(Path.Combine(dir, @"app\bin\Debug\app.dll"), 100_000, 0);
            Write(Path.Combine(dir, @"app\obj\project.assets.json"), 100_000, 0);
            Write(Path.Combine(dir, @"py\.venv\pyvenv.cfg"), 50, 0);
            Write(Path.Combine(dir, @"py\.venv\Lib\site.py"), 100_000, 0);
            Write(Path.Combine(dir, @"loose\node_modules\z.js"), 100_000, 0);          // no package.json: not a project
            Write(Path.Combine(dir, @"notbin\bin\tool.exe"), 100_000, 0);               // no project file
            Write(Path.Combine(dir, @"excluded\proj\package.json"), 50, 0);
            Write(Path.Combine(dir, @"excluded\proj\node_modules\q.js"), 100_000, 0);  // inside an excluded root
            Write(Path.Combine(dir, @"linked\package.json"), 50, 0);
            Write(Path.Combine(dir, @"linked\node_modules\own.bin"), 400_000, 0);
            Write(Path.Combine(dir, @"store\shared.bin"), 1_000_000, 0);
            // a tool's bundled packages: nothing inside a node_modules / site-packages that is not a project's own
            Write(Path.Combine(dir, @"tool\node\node_modules\pkg\package.json"), 50, 0);
            Write(Path.Combine(dir, @"tool\node\node_modules\pkg\node_modules\dep\x.js"), 100_000, 0);
            Write(Path.Combine(dir, @"tool\python\Lib\site-packages\mod\__pycache__\m.pyc"), 100_000, 0);
            // an unpacked Electron app is part of an installed program
            Write(Path.Combine(dir, @"portable\resources\app\package.json"), 50, 0);
            Write(Path.Combine(dir, @"portable\resources\app\node_modules\e.js"), 100_000, 0);
            var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /H \"" + Path.Combine(dir, @"linked\node_modules\shared.bin") + "\" \"" + Path.Combine(dir, @"store\shared.bin") + "\"")
            { CreateNoWindow = true, UseShellExecute = false });
            p.WaitForExit();

            var t = ScanDir(dir);
            int root = t.FindByPath(dir);
            var found = DevFolders.Find(t, root, new[] { Path.Combine(dir, "excluded") }, null, 0);
            var rel = found.Select(f => f.Path.Substring(dir.Length + 1)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            string got = string.Join(", ", rel);
            Check(sb, got == @"app\bin, app\obj, linked\node_modules, py\.venv, web\node_modules", "detected exactly the marked, outermost folders, none inside tool installs or Electron apps (" + got + ")");
            long least = found.Max(f => f.Reclaimable);
            Check(sb, DevFolders.Find(t, root, new[] { Path.Combine(dir, "excluded") }, null, least).Select(f => f.Path).SequenceEqual(found.Where(f => f.Reclaimable >= least).Select(f => f.Path)),
                "with a least size, the same folders are found as without one, but for the smaller ones");
            var linked = found.FirstOrDefault(f => f.Path.EndsWith(@"linked\node_modules"));
            int own = t.FindByPath(Path.Combine(dir, @"linked\node_modules\own.bin"));
            Check(sb, linked != null && own >= 0 && linked.Reclaimable == t.Alloc[own],
                $"hard-linked file not counted as reclaimable ({(linked != null ? linked.Reclaimable : -1)} vs {(own >= 0 ? t.Alloc[own] : -1)})");
            var web = found.FirstOrDefault(f => f.Path.EndsWith(@"web\node_modules"));
            Check(sb, web != null && web.Kind == "Node.js packages" && web.Files == 3, "nested node_modules folded into the outer one");
            Check(sb, web != null && web.LastChange == t.Modified[t.FindByPath(Path.Combine(dir, "web"))], "last change is taken from the whole project");

            // End to end, the way the Cleanup page deletes: a workspace junction inside node_modules points back at
            // the project's own source; deleting node_modules must remove the link only.
            Write(Path.Combine(dir, @"ws\package.json"), 50, 0);
            Write(Path.Combine(dir, @"ws\src\keep.txt"), 123, 0);
            Write(Path.Combine(dir, @"ws\node_modules\dep\index.js"), 2_000_000, 0);
            Junction(Path.Combine(dir, @"ws\node_modules\linked"), Path.Combine(dir, @"ws\src"));
            var t2 = ScanDir(dir);
            var ws = DevFolders.Find(t2, t2.FindByPath(dir), new string[0], null, 0).FirstOrDefault(f => f.Path.EndsWith(@"ws\node_modules"));
            Check(sb, ws != null && ws.Files == 1, "junction inside node_modules is not followed when measuring" + (ws != null ? $" ({ws.Files} files)" : " (not found)"));
            if (ws != null)
            {
                var r = FastDelete.Delete(ws.Path, FastDelete.DefaultThreads(ws.Path), new FastDelete.Progress(), CancellationToken.None);
                Check(sb, !Directory.Exists(ws.Path) && r.RootRemoved, "node_modules deleted" + (r.ErrorSamples.Count > 0 ? " (" + r.ErrorSamples[0] + ")" : ""));
                Check(sb, File.Exists(Path.Combine(dir, @"ws\src\keep.txt")) && File.Exists(Path.Combine(dir, @"ws\package.json")), "project source behind the junction untouched");
            }
        }

        /// <summary>CSV export: quoting, formula guard, UTF-8 BOM and one row per folder.</summary>
        static void CsvFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- CSV export --");
            Check(sb, Spacetide.UI.Export.Quote("plain") == "plain", "plain fields unquoted");
            Check(sb, Spacetide.UI.Export.Quote("a,b") == "\"a,b\"", "comma quoted");
            Check(sb, Spacetide.UI.Export.Quote("say \"hi\"") == "\"say \"\"hi\"\"\"", "quotes doubled");
            Check(sb, Spacetide.UI.Export.Quote("=SUM(A1)") == "\"'=SUM(A1)\"", "formula-like text neutralized");
            Write(Path.Combine(dir, @"Ünïcode, folder\f.txt"), 10, 0);
            Write(Path.Combine(dir, @"b\c\g.txt"), 10, 0);
            var t = ScanDir(dir);
            string file = Path.Combine(dir, "out.csv");
            int rows = Spacetide.UI.Export.WriteFolders(t, t.FindByPath(dir), file);
            var bytes = File.ReadAllBytes(file);
            var lines = File.ReadAllLines(file, Encoding.UTF8);
            Check(sb, bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 byte order mark written");
            Check(sb, rows == 4 && lines.Length == 5, $"one row per folder plus header ({rows} rows, {lines.Length} lines)");
            Check(sb, lines.Any(l => l.StartsWith("\"" + Path.Combine(dir, "Ünïcode, folder") + "\",")), "non-English name with a comma survives");
            int branch = t.FindByPath(Path.Combine(dir, "b"));
            int direct = Spacetide.UI.Export.WriteReport(t, branch, file, Spacetide.UI.CsvScope.DirectChildren);
            Check(sb, direct == 1 && File.ReadAllLines(file)[1].StartsWith(Path.Combine(dir, @"b\c") + ","), "direct-contents CSV includes just the selected folder's immediate entries");
            int all = Spacetide.UI.Export.WriteReport(t, branch, file, Spacetide.UI.CsvScope.FilesAndFolders);
            var report = File.ReadAllLines(file);
            Check(sb, all == 3 && report.Length == 4 && report[3].StartsWith(Path.Combine(dir, @"b\c\g.txt") + ","), "recursive CSV includes the folder, subfolder and file in traversal order");
            try
            {
                Spacetide.UI.Views.ExploreView.WriteExport(file, temp => { File.WriteAllText(temp, "partial"); throw new IOException("fixture"); });
            }
            catch (IOException) { }
            Check(sb, File.ReadAllLines(file).SequenceEqual(report), "an interrupted export preserves the existing destination");

            var other = new TreeBuilder(8, 128, false);
            int second = other.AddNode(-1, @"Z:\", NodeFlags.Directory);
            other.AddNode(second, "empty", NodeFlags.Directory);
            other.AddNode(second, "another.txt", NodeFlags.None);
            var drive = FileTree.Build(other, second, @"Z:\");
            var combined = FileTree.Combine(new[] { (t, t.Root, t.RootPath), (drive, second, drive.RootPath) },
                ScanSet.Canonical(new[] { t.RootPath, drive.RootPath }), SizeMetric.OnDisk, 30);
            var hide = new bool[combined.Count];
            hide[combined.FindByPath(Path.Combine(dir, "b"))] = true;
            var filtered = combined.WithHidden(hide);
            int full = Spacetide.UI.Export.WriteScan(filtered, combined.Version, file, CancellationToken.None);
            var entire = File.ReadAllLines(file);
            Check(sb, full == combined.Count && entire.Length == full + 1 && entire.Any(l => l.StartsWith(@"Z:\empty,")) &&
                entire.Any(l => l.StartsWith(@"Z:\another.txt,")) && entire.Any(l => l.StartsWith(Path.Combine(dir, @"b\c\g.txt") + ",")),
                "full CSV spans all scan locations and includes empty folders and files hidden in Explore");
            bool stopped = false, changed = false;
            try { Spacetide.UI.Export.WriteScan(combined, combined.Version, file, new CancellationToken(true)); }
            catch (OperationCanceledException) { stopped = true; }
            try { Spacetide.UI.Export.WriteScan(combined, combined.Version - 1, file, CancellationToken.None); }
            catch (IOException) { changed = true; }
            Check(sb, stopped && changed && File.ReadAllLines(file).SequenceEqual(entire),
                "Stop and a changed scan both preserve a previous full CSV");

            bool incomplete = false, cancelled = false;
            try { Spacetide.UI.Export.WriteMatches(t, t.Version, _ => new List<int> { branch }, 2, file, CancellationToken.None); }
            catch (IOException) { incomplete = true; }
            using (var cancel = new CancellationTokenSource())
            {
                try
                {
                    Spacetide.UI.Export.WriteMatches(t, t.Version, _ =>
                    {
                        cancel.Cancel();
                        return new List<int> { branch };
                    }, 1, file, cancel.Token);
                }
                catch (OperationCanceledException) { cancelled = true; }
            }
            Check(sb, incomplete && cancelled && File.ReadAllLines(file).SequenceEqual(entire),
                "An incomplete result set or Stop during match collection preserves the existing CSV");

            // Cross multiple worker batches. Long, quoted Unicode paths fill a worker's output buffer
            // before its siblings finish. Every byte must remain in the caller's order.
            var builder = new TreeBuilder(16, 4096, false);
            int root = builder.AddNode(-1, "root", NodeFlags.Directory);
            int folder = root;
            for (int i = 0; i < 4; i++)
                folder = builder.AddNode(folder, new string('界', 220), NodeFlags.Directory);
            int shortName = builder.AddNode(root, "short.mp4", NodeFlags.None);
            int longName = builder.AddNode(folder, "a,\"b\".db", NodeFlags.None);
            var sample = FileTree.Build(builder, root, "=sample");
            sample.Size[longName] = long.MinValue;
            sample.Alloc[shortName] = long.MaxValue;
            sample.Modified[longName] = new DateTime(2024, 11, 3, 6, 30, 25, DateTimeKind.Utc).ToFileTimeUtc();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string ReferenceRow(int n)
            {
                var when = Format.FromFileTime(sample.Modified[n]);
                return string.Join(",", Spacetide.UI.Export.Quote(sample.GetPath(n)), sample.Size[n].ToString(inv),
                    sample.Alloc[n].ToString(inv), Spacetide.UI.Export.Quote(FileTypes.Name(FileTypes.Of(sample, n))),
                    when == DateTime.MinValue ? "" : when.ToString("yyyy-MM-dd HH:mm:ss", inv));
            }
            string a = ReferenceRow(shortName), b = ReferenceRow(longName);
            var selected = new int[9001];
            for (int i = 0; i < selected.Length; i++) selected[i] = i % 3 == 0 ? shortName : longName;
            int written = Spacetide.UI.Export.WriteFiles(sample, selected, file);
            using (var reader = File.OpenText(file))
            {
                bool ordered = reader.ReadLine() == "Path,Size (bytes),On disk (bytes),Type,Last change";
                foreach (int n in selected) ordered &= reader.ReadLine() == (n == shortName ? a : b);
                Check(sb, written == selected.Length && ordered && reader.ReadLine() == null,
                    "large CSV output preserves every selected row in order, quoted paths, integer limits and local dates");
            }
            ListCsv(dir, (ok, what) => Check(sb, ok, what));
        }

        sealed class CsvEvent : UI.Views.LogEntry
        {
            internal Action OnResult;
            internal override int Kind => 0;
            internal override string Id => "row";
            internal override long Bytes => 12345;
            internal override TimeSpan? Took => TimeSpan.FromMilliseconds(2345);
            public override string Title => "Moved";
            public override string What => "2 files";
            public override string Note => "Part";
            public override string Result { get { OnResult?.Invoke(); return "a,b"; } }
            public override string Where => "=name";
            internal override IEnumerable<(string About, string Text, string Ink)> Facts() { yield break; }
        }

        static void ListCsv(string dir, Action<bool, string> check)
        {
            string path = Path.Combine(dir, "list.csv");
            var when = new DateTime(2024, 7, 15, 12, 34, 56, DateTimeKind.Local);
            var folder = new UI.Views.FolderContents(@"C:\Items", new[] { "a,b.txt", "bad", "early", "empty" },
                new long[] { 0, -1, long.MaxValue, 5 }, modified: new[] { when.ToFileTimeUtc(), long.MaxValue, 1L, 0L });
            var tab = new UI.Controls.PanelTab();
            bool empty;
            try
            {
                empty = new[] { 1, 2, 3 }.All(i => new UI.Controls.PanelRow(folder, i, i, tab).When == null);
            }
            catch (ArgumentOutOfRangeException) { empty = false; }
            check(empty && Format.FromFileTime(1) == default && Format.FromFileTime(long.MaxValue) == default &&
                new UI.Controls.PanelRow(folder, 0, 0, tab).When == Format.Moment(when, true),
                "Commander leaves unavailable dates blank and shows the local time for a valid date");
            var early = new DateTime(1800, 3, 2, 1, 0, 0, DateTimeKind.Local);
            var past = new UI.Views.FolderContents(@"C:\Items", new[] { "old" }, new long[] { 1 }, modified: new[] { early.ToFileTimeUtc() });
            bool readable;
            try { readable = RegionFixtures.In("ar-SA", () => new UI.Controls.PanelRow(past, 0, 0, tab).When == Format.Moment(early, true)); }
            catch (ArgumentOutOfRangeException) { readable = false; }
            check(readable, "Commander shows a valid file time even outside the regional calendar");
            int written;
            try { written = UI.Export.WritePanel(folder, new[] { 2, 0, 1 }, path, CancellationToken.None); }
            catch (ArgumentOutOfRangeException) { written = -1; }
            var lines = written < 0 ? Array.Empty<string>() : File.ReadAllLines(path);
            check(written == 3 && lines.Length == 4 && lines[1].EndsWith(@",9223372036854775807,,C:\Items\early") &&
                lines[2].StartsWith("\"a,b.txt\",") && lines[2].EndsWith(",0,2024-07-15 12:34:56,\"C:\\Items\\a,b.txt\"") &&
                lines[3].EndsWith(@",,,C:\Items\bad"), "Commander exports just the listed rows in order, including files with no valid timestamp");

            var item = new CsvEvent { When = when };
            var entries = new List<UI.Views.LogEntry> { item };
            UI.Export.WriteHistory(entries, "Action", path, CancellationToken.None);
            check(File.ReadAllLines(path)[1] == "Moved,2 files,2024-07-15 12:34:56,12345,2.345,\"'=name\",\"Part a,b\"",
                "history CSV keeps local time, numeric columns, quoting and the result text");

            // The header and every selected row must stay in order across workers, including escaped paths.
            int[] order = Enumerable.Range(0, 9001).Reverse().ToArray();
            var names = Array.ConvertAll(order, n => (n % 31 == 0 ? "=a,b" : "文") + n);
            var many = new UI.Views.FolderContents(@"C:\More", names, Array.ConvertAll(order, n => (long)n));
            UI.Export.WritePanel(many, order, path, CancellationToken.None);
            lines = File.ReadAllLines(path);
            check(lines.Length == order.Length + 1 && order.All(i =>
            {
                string line = lines[i + 1];
                return line.StartsWith(i % 31 == 0 ? "\"'=a,b" + i + "\"," : "文" + i + ",", StringComparison.Ordinal) &&
                    line.EndsWith("," + i + ",," + (i % 31 == 0 ? "\"C:\\More\\=a,b" + i + "\"" : @"C:\More\文" + i), StringComparison.Ordinal);
            }), "Commander keeps all selected rows, quotes formulas and preserves Unicode across batches");

            UI.Export.WriteHistory(new List<UI.Views.LogEntry> { new CsvEvent() }, "Action", path, CancellationToken.None);
            check(File.ReadAllLines(path)[1].StartsWith("Moved,2 files,,12345,", StringComparison.Ordinal),
                "a missing history date stays empty in the report");

            byte[] previous = Encoding.UTF8.GetBytes("previous");
            File.WriteAllBytes(path, previous);
            bool Stopped(Action<CancellationToken> write)
            {
                using var stop = new CancellationTokenSource();
                var pause = new WorkPause();
                pause.Set(true);
                stop.CancelAfter(100);
                try { WorkPause.Run(pause, () => write(stop.Token)); }
                catch (OperationCanceledException) { return stop.IsCancellationRequested && File.ReadAllBytes(path).SequenceEqual(previous); }
                finally { pause.Set(false); }
                return false;
            }
            check(Stopped(stop => UI.Export.WritePanel(folder, new[] { 0 }, path, stop)), "Commander export waits at Pause until stopped and leaves the previous report alone");
            File.WriteAllBytes(path, previous);
            check(Stopped(stop => UI.Export.WriteHistory(entries, "Action", path, stop)), "history export waits at Pause until stopped and leaves the previous report alone");
            File.WriteAllBytes(path, previous);
            using var last = new CancellationTokenSource();
            item.OnResult = last.Cancel;
            bool cancelled = false;
            try { UI.Export.WriteHistory(entries, "Action", path, last.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            check(cancelled && File.ReadAllBytes(path).SequenceEqual(previous), "Stop in the last row keeps the previous report");
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct BY_HANDLE_FILE_INFORMATION
        {
            public uint Attributes;
            public long Creation, Access, Write;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        static BY_HANDLE_FILE_INFORMATION Info(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                GetFileInformationByHandle(fs.SafeFileHandle, out var info);
                return info;
            }
        }

        static void DuplicateProgressFixture(StringBuilder sb, string dir)
        {
            Directory.CreateDirectory(dir);
            // The largest pair fills a separate batch. Its ends differ, so only the smaller pair needs a full read.
            const int large = 128 << 20, medium = 1 << 20, small = 2 * DuplicateFinder.Probe;
            for (int i = 0; i < 2; i++)
            {
                using (var fs = File.Create(Path.Combine(dir, "large" + i)))
                {
                    fs.WriteByte((byte)i);
                    fs.SetLength(large);
                }
                File.WriteAllBytes(Path.Combine(dir, "medium" + i), new byte[medium]);
                File.WriteAllBytes(Path.Combine(dir, "small" + i), new byte[small]);
            }
            string gone = Path.Combine(dir, "gone");
            File.WriteAllBytes(gone, new byte[medium]);
            var tree = ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            File.Delete(gone);
            var p = new DupProgress();
            var samples = new List<double>();
            var stages = new HashSet<string>();
            var opt = new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1 };
            opt.ReadForTests = (file, whole) =>
            {
                stages.Add(p.Stage);
                samples.Add(p.Fraction);
            };
            var groups = DuplicateFinder.Find(tree, tree.FindByPath(dir), opt, p, CancellationToken.None);
            Check(sb, stages.Count == 2 && samples[0] == 0 && samples.All(f => f >= 0 && f < 1)
                      && samples.SequenceEqual(samples.OrderBy(f => f)) && p.Fraction == 1,
                  "duplicate progress moves forward through smaller batches and full reads, reaching 100% at the end");
            Check(sb, groups.Count == 2 && p.Done == 7 && p.Candidates == 7 && p.BytesHashed == 6L * small + 2L * medium,
                  "duplicate progress finishes all candidates and counts only bytes read for small, mismatching and missing files");
        }

        static void DuplicateFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- duplicates --");
            Directory.CreateDirectory(Path.Combine(dir, "sub"));
            var data = new byte[1_500_000];
            new Random(42).NextBytes(data);
            File.WriteAllBytes(Path.Combine(dir, "a.bin"), data);
            File.WriteAllBytes(Path.Combine(dir, "b.bin"), data);
            File.WriteAllBytes(Path.Combine(dir, @"sub\e.bin"), data);
            var c = (byte[])data.Clone();
            c[c.Length / 2] ^= 0xFF; // differs only in the middle: head and tail probes match
            File.WriteAllBytes(Path.Combine(dir, "c-middle.bin"), c);
            var d = (byte[])data.Clone();
            d[0] ^= 0xFF;
            File.WriteAllBytes(Path.Combine(dir, "d-head.bin"), d);
            var small = new byte[1000];
            File.WriteAllBytes(Path.Combine(dir, "small1.bin"), small);
            File.WriteAllBytes(Path.Combine(dir, "small2.bin"), small);

            var tree = ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            int scope = tree.FindByPath(dir);
            var groups = DuplicateFinder.Find(tree, scope, new DupOptions { MinSize = 100_000, SkipSystemFolders = true }, new DupProgress(), CancellationToken.None);
            Check(sb, groups.Count == 1, $"exactly one duplicate group found ({groups.Count})");
            if (groups.Count == 1)
            {
                var names = groups[0].Files.Select(f => Path.GetFileName(f.Path)).OrderBy(n => n).ToArray();
                Check(sb, string.Join(",", names) == "a.bin,b.bin,e.bin", "group is a.bin, b.bin, sub\\e.bin (" + string.Join(",", names) + ")");
                Check(sb, groups[0].Wasted == 2 * 1_500_000L, "wasted bytes = 2 copies");
            }
            // The order the files are read in: by their numbers in the drive's index where the scan has them, else by
            // path - not the order sizes put them in, which is all over a drive.  With one reader, that is the order
            // they are opened in, for the first look and for the whole file; what is found is the same.
            var firstLook = new List<DupFile>();
            var wholeRead = new List<DupFile>();
            var inTurn = DuplicateFinder.Find(tree, scope, new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1, ReadForTests = (f, whole) => (whole ? wholeRead : firstLook).Add(f) },
                                              new DupProgress(), CancellationToken.None);
            bool Rising(List<DupFile> l) => Enumerable.Range(1, Math.Max(0, l.Count - 1)).All(k => l[k - 1].Record < l[k].Record || (l[k - 1].Record == l[k].Record && string.CompareOrdinal(l[k - 1].Path, l[k].Path) < 0));
            Check(sb, firstLook.Count == 7 && wholeRead.Count == 4 && Rising(firstLook) && Rising(wholeRead) && inTurn.Count == 2 &&
                      (tree.FileId == null ? firstLook.All(f => f.Record == -1) : firstLook.All(f => f.Record == (tree.FileId[f.Node] & 0xFFFFFFFFFFFFL)) && firstLook.Select(f => f.Record).Distinct().Count() == 7),
                  $"the files are read in the order of their numbers in the drive's index (by path where the scan has none): {firstLook.Count} looked at, {wholeRead.Count} read whole, the same sets found");
            var mixed = new List<DupFile>
            {
                new DupFile { Path = @"X:\b\2", Record = 7 }, new DupFile { Path = @"X:\a\9" }, new DupFile { Path = @"X:\b\1", Record = 40 },
                new DupFile { Path = @"X:\a\10" }, new DupFile { Path = @"X:\c\1", Record = 3 }, new DupFile { Path = @"X:\A\1" }, new DupFile { Path = @"X:\a\0", Record = 40 },
            };
            DuplicateFinder.InReadingOrder(mixed);
            // (by path alone it would be A\1 a\0 a\10 a\9 b\1 b\2 c\1)
            Check(sb, string.Join(" ", mixed.Select(f => f.Path)) == @"X:\A\1 X:\a\10 X:\a\9 X:\c\1 X:\b\2 X:\a\0 X:\b\1",
                  "reading order: files without a number by path, then the others by number, and by path where two have the same (" + string.Join(" ", mixed.Select(f => f.Path)) + ")");
            var onDisk = DupOptions.For(new[] { Drive('D', true) }, 1, true);
            var onSsd = DupOptions.For(new[] { Drive('C', false) }, 1, true);
            Check(sb, onDisk.Spinning && !onDisk.LocalSsd && onDisk.Threads == 1 && onDisk.ProbeThreads == 16 &&
                  onSsd.LocalSsd && !onSsd.Spinning && onSsd.Threads is >= 2 and <= 8 && onSsd.ProbeThreads is >= 4 and <= 16,
                  $"a spinning disk gets one reader for whole files and sixteen for the first look at them ({onDisk.Threads} and {onDisk.ProbeThreads}, an SSD {onSsd.Threads} and {onSsd.ProbeThreads})");
            // several drives: every spinning disk (two partitions of one together) and the network have readers of their own
            VolumeInfo Drive(char letter, bool? seeks, DriveKind kind = DriveKind.Fixed) => new VolumeInfo { Root = letter + @":\", SeekPenalty = seeks, Kind = kind, FileSystem = "NTFS" };
            string Shared(params VolumeInfo[] of)
            {
                var o = DupOptions.For(of, 1, true, root => root[0] == 'G' ? "Disk1" : root[0] == 'H' ? "Disk1" : "Disk of " + root[0]);
                string One(int whole, int probe) => whole == onSsd.Threads && probe == onSsd.ProbeThreads ? "SSD" : whole + "/" + probe;
                bool sum = o.Drives == null || (o.Threads == o.Drives.Sum(d => d.Threads) && o.ProbeThreads == o.Drives.Sum(d => d.ProbeThreads));
                return (o.Drives == null ? "all " + One(o.Threads, o.ProbeThreads) : string.Join(" ", o.Drives.Select(d => string.Concat(d.Roots.Select(r => r[0])) + " " + One(d.Threads, d.ProbeThreads)))) + (sum ? "" : " (not their sum)");
            }
            string sharing = string.Join(", ", Shared(Drive('C', false)), Shared(Drive('D', true)), Shared(Drive('C', false), Drive('E', false)), Shared(Drive('G', true), Drive('H', true)),
                Shared(Drive('C', false), Drive('D', true), Drive('E', false)), Shared(Drive('D', true), Drive('G', true), Drive('H', true)), Shared(Drive('N', null, DriveKind.Network), Drive('C', false), Drive('D', true)),
                Shared(Drive('N', null, DriveKind.Network), Drive('O', null, DriveKind.Network)));
            Check(sb, sharing == "all SSD, all 1/16, all SSD, all 1/16, CE SSD D 1/16, D 1/16 GH 1/16, N 4/4 C SSD D 1/16, N 4/4 O 4/4", "several drives: a hard disk has its own readers, and the others do not wait for it (" + sharing + ")");
            var drives = new[] { new DupOptions.DriveReaders { Roots = new[] { dir + "\\" }, Threads = 4, ProbeThreads = 4 },
                                 new DupOptions.DriveReaders { Roots = new[] { Path.Combine(dir, "sub") + "\\" }, Threads = 1, ProbeThreads = 1 } };
            var others = new System.Threading.CountdownEvent(groups[0].Files.Count - 1);
            bool inSub(DupFile f) => f.Path.StartsWith(drives[1].Roots[0]);
            int slowReaders = 0;
            bool waited = false;
            var apart = DuplicateFinder.Find(tree, scope, new DupOptions { MinSize = 100_000, Threads = 5, ProbeThreads = 5, Drives = drives, ReadForTests = (f, whole) =>
            {
                if (!whole) return;
                // the "hard disk" is still busy with its file until the others have been read
                if (inSub(f)) { slowReaders++; waited = others.Wait(10_000); }
                else if (groups[0].Files.Any(g => g.Path == f.Path)) others.Signal();
            } }, new DupProgress(), CancellationToken.None);
            Check(sb, waited && slowReaders == 1 && apart.Count == 1 && apart[0].Files.Select(f => f.Path).SequenceEqual(groups[0].Files.Select(f => f.Path)),
                "several drives: the files of one are read while another is still busy, and the same set is found");
            Check(sb, DuplicateFinder.FilesEqual(Path.Combine(dir, "a.bin"), Path.Combine(dir, "b.bin")), "byte compare: identical files equal");
            Check(sb, !DuplicateFinder.FilesEqual(Path.Combine(dir, "a.bin"), Path.Combine(dir, "c-middle.bin")), "byte compare: middle difference detected");
            // the two files on two drives, which are read at the same time: the same answers, whatever the length
            string one = Path.Combine(dir, "sub", "drive-1.tmp"), two = Path.Combine(dir, "sub", "drive-2.tmp");
            string answers = "";
            DuplicateFinder.CopyVerifier.TwoDrivesForTests = true;
            try
            {
                foreach (int length in new[] { 0, 1, 4095, 4096, 4097, (1 << 20) - 1, 1 << 20, (1 << 20) + 1, (2 << 20) + 5000 })
                {
                    var bytes = new byte[length];
                    new Random(length).NextBytes(bytes);
                    File.WriteAllBytes(one, bytes);
                    File.WriteAllBytes(two, bytes);
                    if (!DuplicateFinder.FilesEqual(one, two)) answers += $" {length}: not equal;";
                    foreach (int at in new[] { 0, length / 2, length - 1 })
                    {
                        if (length == 0) break;
                        bytes[at] ^= 1;
                        File.WriteAllBytes(two, bytes);
                        bytes[at] ^= 1;
                        if (DuplicateFinder.FilesEqual(one, two)) answers += $" {length}: byte {at} not seen;";
                    }
                    File.WriteAllBytes(two, bytes.Concat(new byte[] { 0 }).ToArray());
                    if (DuplicateFinder.FilesEqual(one, two) || DuplicateFinder.FilesEqual(two, one)) answers += $" {length}: a longer file not seen;";
                }
            }
            finally { DuplicateFinder.CopyVerifier.TwoDrivesForTests = false; }
            File.Delete(one);
            File.Delete(two);
            Check(sb, answers == "", "byte compare: two files on two drives, read at the same time, are equal only when every byte is" + answers);

            var groupsSmall = DuplicateFinder.Find(tree, scope, new DupOptions { MinSize = 1 }, new DupProgress(), CancellationToken.None);
            Check(sb, groupsSmall.Count == 2, $"small identical files found when the minimum size allows ({groupsSmall.Count} groups)");

            string keeper = Path.Combine(dir, "a.bin"), different = Path.Combine(dir, "c-middle.bin");
            var verifier = new DuplicateFinder.CopyVerifier();
            var before = File.ReadAllBytes(different);
            Check(sb, !DuplicateFinder.ReplaceWithHardLink(keeper, different, out _) &&
                !verifier.Act(keeper, different, data.Length, DuplicateFinder.CopyAction.Delete, null, out _) &&
                File.ReadAllBytes(different).SequenceEqual(before), "a same-size file with different bytes survives hard-link replacement and permanent deletion");
            if (VolumeInfo.ForPath(dir).IsNtfs)
            {
                string streamed = Path.Combine(dir, "stream-copy.bin");
                File.Copy(keeper, streamed);
                string streamPath = RawFiles.LongPath(streamed) + ":unique";
                using (var h = Native.CreateFileW(streamPath, 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero))
                using (var bytes = new FileStream(h, FileAccess.Write)) bytes.WriteByte(57);
                bool kept = !DuplicateFinder.ReplaceWithHardLink(keeper, streamed, out _) &&
                    !verifier.Act(keeper, streamed, data.Length, DuplicateFinder.CopyAction.Delete, null, out _);
                using (var h = Native.CreateFileW(streamPath, Native.GENERIC_READ, Native.FILE_SHARE_READ, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                using (var bytes = new FileStream(h, FileAccess.Read))
                    Check(sb, kept && bytes.ReadByte() == 57 && bytes.ReadByte() == -1, "a unique named stream survives both duplicate-removal actions");
                File.Delete(streamed);
            }
            bool ok = DuplicateFinder.ReplaceWithHardLink(Path.Combine(dir, "a.bin"), Path.Combine(dir, "b.bin"), out string err);
            Check(sb, ok, "hard-link replacement succeeded" + (err != null ? " (" + err + ")" : ""));
            if (ok)
            {
                var ia = Info(Path.Combine(dir, "a.bin"));
                var ib = Info(Path.Combine(dir, "b.bin"));
                Check(sb, ia.IndexHigh == ib.IndexHigh && ia.IndexLow == ib.IndexLow && ia.Links == 2, $"b.bin is now the same file as a.bin (links {ia.Links})");
                Check(sb, File.ReadAllBytes(Path.Combine(dir, "b.bin")).SequenceEqual(data), "b.bin content unchanged");
                Check(sb, !Directory.EnumerateFiles(dir, "*.sc-link-*").Any(), "no temporary link files left behind");
            }
            // rescanning after linking: the pair must not be reported again
            var tree2 = ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var g2 = DuplicateFinder.Find(tree2, tree2.FindByPath(dir), new DupOptions { MinSize = 100_000 }, new DupProgress(), CancellationToken.None);
            Check(sb, g2.Count == 1 && g2[0].Files.Count == 2, "after linking only a.bin + e.bin remain as duplicates (hard links are not duplicates)");
        }
    }
}
