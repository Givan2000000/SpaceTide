using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Copy;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Recover;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The long lists of --typing-times: made-up files, as many as a large drive puts on each page.
    public partial class MainWindow
    {
        /// <summary>A made-up scan: files of a few sizes and kinds in folders of a thousand, one name in forty with "test" in it.</summary>
        internal static (FileTree Tree, int[] Files) MadeUpFiles(int count, string place)
        {
            string[] words = { "Summer", "invoice", "IMG", "Lisbon harbor", "backup", "report", "notes", "scan", "holiday", "budget" };
            string[] kinds = { ".jpg", ".txt", ".pdf", ".mp4", ".docx", ".dll", ".png", ".zip" };
            var builder = new TreeBuilder(count + count / 1000 + 10, count * 40L > int.MaxValue ? int.MaxValue : count * 40, false);
            int root = builder.AddNode(-1, place, NodeFlags.Directory), folder = root;
            var files = new int[count];
            long now = DateTime.UtcNow.ToFileTimeUtc();
            for (int i = 0; i < count; i++)
            {
                if (i % 1000 == 0) folder = builder.AddNode(root, words[i / 1000 % words.Length] + " " + i / 1000, NodeFlags.Directory);
                int mixed = (int)((uint)(i * 2654435761L) >> 8);
                string name = (mixed % 40 == 0 ? "Test " : "") + words[mixed % words.Length] + "_" + i + kinds[(mixed >> 4) % kinds.Length];
                files[i] = builder.AddNode(folder, name, NodeFlags.None);
                builder.Size[files[i]] = builder.Alloc[files[i]] = 1L << (mixed >> 7) % 26;
                builder.Modified[files[i]] = now - mixed * 1000000L;
            }
            return (FileTree.Build(builder, root, place), files);
        }

        readonly Dictionary<string, (SearchBox Box, Func<string, bool> Shown, System.Windows.Controls.ItemsControl List)?> _longLists = new Dictionary<string, (SearchBox, Func<string, bool>, System.Windows.Controls.ItemsControl)?>();

        /// <summary>The box of a long list and how many rows it has once some words are typed; null for a page without one.</summary>
        async Task<(SearchBox Box, Func<string, bool> Shown, System.Windows.Controls.ItemsControl List)?> LongList(string page)
        {
            if (!_longLists.TryGetValue(page, out var list)) _longLists[page] = list = await MakeLongList(page);
            return list;
        }

        async Task<(SearchBox Box, Func<string, bool> Shown, System.Windows.Controls.ItemsControl List)?> MakeLongList(string page)
        {
            var (tree, files) = MadeUpFiles(page == "rename" ? 2000000 : page == "log" || page == "changes" || page == "commander" ? 200000 : 1000000, page == "delete" ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Made up") : @"X:\Made up");   // (Delete takes only what a drive of this PC could have)
            AppState.I.SetTree(tree);
            Func<string, bool> Rows(Func<int> rows, Func<string, bool> has = null)
            {
                has ??= words => false;
                var names = Array.ConvertAll(files, tree.GetName);
                var counts = new Dictionary<string, int>();
                return words =>
                {
                    if (!counts.TryGetValue(words, out int count))
                        counts[words] = count = words.StartsWith("*") ? names.Count(name => name.EndsWith(words.Substring(1), StringComparison.OrdinalIgnoreCase))
                            : words == "size:>1mb" ? files.Count(file => tree.Size[file] > 1 << 20) : names.Count(name => name.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0);
                    return rows() == count;
                };
            }
            switch (page)
            {
                case "copy":
                    MoveFiles(tree, files);
                    var copy = GetView<CopyView>("copy");
                    return (copy.Picked.Filters.Names, Rows(() => copy.Files.Items.Count), copy.Files);
                case "delete":
                    ShowView("delete");
                    var delete = GetView<DeleteFilesView>("delete");
                    await delete.AddSelection(tree, files);
                    return (delete.Picked.Filters.Names, Rows(() => delete.Picked.Files.Items.Count), delete.Picked.Files);
                case "commander":
                    ShowView("commander");
                    var commander = GetView<CommanderView>("commander");
                    await commander.Settled();
                    var panel = commander.PanelsForTest[0];
                    var folder = panel.LongForTest(Array.ConvertAll(files, tree.GetName), Array.ConvertAll(files, file => tree.Size[file]));
                    return (panel.FilterBox, Rows(() => folder.Items.Count), folder);
                case "rename":
                    ShowView("rename");
                    var rename = GetView<RenameView>("rename");
                    await rename.LongForTest(tree, files);
                    return (rename.NameFilter, Rows(() => rename.PreviewIdle ? rename.List.Items.Count : -1), rename.List);
                case "dupes":
                    ShowView("dupes");
                    var dupes = GetView<DuplicatesView>("dupes");
                    dupes.LongForTest(tree, files);
                    return (dupes.FilterBox, words => dupes.IdleForTest, dupes.Results);
                case "recover":
                    ShowView("recover");
                    var recover = GetView<RecoverView>("recover");
                    recover.LongForTest(files.Length, i => tree.GetName(files[i]), i => tree.Size[files[i]]);
                    return (recover.Search, Rows(() => recover.List.Items.Count), recover.List);
                case "changes":
                    ShowView("changes");
                    var changes = GetView<GrowthView>("changes");
                    await Task.Delay(1500);   // (the page reads its earlier scans)
                    changes.LongForTest(tree, files);
                    return (changes.Search, words => changes.IdleForTest, changes.List);
                case "log":
                    ShowView("log");
                    var log = GetView<LogView>("log");
                    await log.LongForTest(20000, i => tree.GetPath(files[i]));
                    return (log.Search, words => log.IdleForTest, log.List);
                case "apps":
                    ShowView("apps");
                    var apps = GetView<AppsView>("apps");
                    apps.PrepareForRender("many");
                    return (apps.Search, words => true, apps.List);
                case "clean":
                    ShowView("clean");
                    var clean = GetView<CleanupView>("clean");
                    var matches = await clean.LongForTest(tree, files.Take(3000).Select(file => tree.GetPath(file)));
                    return (clean.FilterForTyping, matches, clean.Items);
                case "settings":
                    ShowView("settings");
                    return (GetView<SettingsView>("settings").SearchField, words => true, null);
                case "region":
                    ShowView("settings");
                    GetView<SettingsView>("settings").ShowCategory("general");
                    await Task.Delay(500);   // (its rows are made)
                    var (_, search, lines) = Descendants<Picker>(GetView<SettingsView>("settings").Scroller).Single(picker => picker.IsLong).OpenForTest();
                    return (search, words => true, lines);
                case "health":
                    if (Arg("--fake-drives") != null) PrepareSampleDrives();
                    ShowView("drives");
                    var drives = GetView<DrivesView>("drives");
                    // The filter searches whole drives. The first one need not have SMART attributes.
                    return (drives.Search, words => drives.IsReady, drives.List);
            }
            return null;
        }
    }
}

namespace Spacetide.UI.Views
{
    public partial class RenameView
    {
        internal async Task LongForTest(FileTree tree, int[] files)
        {
            const int each = 1000;
            var added = new FindFilesDialog.AddResult { UsesContents = true, Held = files.Length };
            added.Chosen.Add(new AddedFolder(tree.RootPath, FolderUse.Files | FolderUse.Deep));
            for (int from = 0; from < files.Length; from += each)
            {
                var read = new FolderRead { Path = tree.GetPath(tree.Parent[files[from]]), Entries = new List<FolderEntry>(each) };
                for (int i = from; i < Math.Min(files.Length, from + each); i++) read.Entries.Add(new FolderEntry { Name = tree.GetName(files[i]), Size = tree.Size[files[i]], Modified = tree.Modified[files[i]] });
                added.Known.Add(read);
                added.Parts.Add(new FolderPicks { Read = read, AllFiles = true });
            }
            Take(added);
            await Task.Delay(500);
            while (!PreviewIdle) await Task.Delay(50);
        }
    }

    public partial class DuplicatesView
    {
        internal bool IdleForTest => !_filtering.Working;

        internal void LongForTest(FileTree tree, int[] files)
        {
            SetLocations(tree.RootPath);
            _searched = (_target, SizePickerDefault, true, false);
            _groups = new List<DuplicateGroup>();
            for (int i = 0; i + 2 < files.Length; i += 3)
            {
                var group = new DuplicateGroup { Size = tree.Size[files[i]] };
                for (int k = 0; k < 3; k++) group.Files.Add(new DupFile { Node = files[i + k], Path = tree.GetPath(files[i + k]), Modified = tree.Modified[files[i + k]] });
                _groups.Add(group);
            }
            _searchTree = tree;
            Marks = new CopyMarks(tree, _groups);
            _found = _groups.ToList();
            FoundPlaces(tree, new[] { tree.RootPath }, new[] { tree.Root });
            ShowResults();
        }
    }

    public partial class RecoverView
    {
        internal void LongForTest(int count, Func<int, string> nameOf, Func<int, long> sizeOf)
        {
            PrepareForRender("");
            var source = new RecoverySource(_sources[0].Volume, new[] { _sources[0].Volume.Root });
            _sources = _locations = new[] { source };
            (_runs, _checkTask) = (null, Task.CompletedTask);
            _checkPause = null;
            var files = new DeletedFiles(64) { Root = source.Volume.Root, Folders = new List<string> { source.Volume.Root + "Documents", source.Volume.Root + "Pictures" }, FolderDeleted = new List<bool> { false, false } };
            long now = DateTime.UtcNow.ToFileTimeUtc();
            for (int i = 0; i < count; i++)
            {
                string name = nameOf(i);
                long size = sizeOf(i), when = now - i * 10_000_000L;
                int file = files.Add(i + 100, i & 1, 0, files.StoreName(name), name.Length, size, size, when, when - Hour, i, 0, DeletedFiles.Clusters);
                files.DeletedAt[file] = when;
                files.Written[file] = size;
                files.Class[file] = Verdict.AllFree;
            }
            source.Search = DeletedSearch.From(new NtfsMftScanner.DeletedScan { Files = files, ClusterSize = 4096 });
            source.Search.Points = new RestorePoints();
            source.Candidates = Enumerable.Range(0, files.Count).ToList();
            source.CouldBeWhole = files.Count;
            Rebuild();
        }
    }

    public partial class GrowthView
    {
        internal bool IdleForTest => !_filtering.Working;

        internal void LongForTest(FileTree tree, int[] files)
        {
            _tree = tree;
            _scope = tree.Root;
            _target = tree.RootPath;
            _changes = files.Select(file => new Snapshots.Change { Path = tree.GetPath(file), Node = file, Now = tree.Size[file] + (1 << 20), Then = file % 3 * (2L << 20), Exact = true, Before = file % 3 > 0, After = true }).OrderByDescending(c => Math.Abs(c.Delta)).ToList();
            _compared = ("yesterday", null, 1 << 30, "");
            _ready = true;
            Chart.SetPoints(new List<TideChart.Pt> { new TideChart.Pt { Time = DateTime.Now.AddDays(-7), Value = 1L << 40 }, new TideChart.Pt { Time = DateTime.Now, Value = 1L << 40, IsNow = true } }, 0, 1);
            ShowKind();
            Main.Visibility = System.Windows.Visibility.Visible;
            Refilter();
        }
    }

    public partial class LogView
    {
        internal bool IdleForTest => !_pace.IsEnabled && _filtering == null;

        internal async Task LongForTest(int count, Func<int, string> pathOf)
        {
            await Settled();
            Show(Enumerable.Range(0, count).Select(i => (LogEntry)new ActionSource.Entry(new LoggedAction
            {
                When = DateTime.Now.AddMinutes(-i * 7), Copy = new CopyHistory.Entry { When = DateTime.Now.AddMinutes(-i * 7), Move = i % 5 == 0, Files = i % 90 + 1, Bytes = (long)i << 12, Source = pathOf(i), Target = @"Y:\Backup", Took = TimeSpan.FromSeconds(i % 50) },
            })).ToList(), complete: true);
            await Settled();
        }
    }

    internal partial class CleanupView
    {
        internal SearchBox FilterForTyping => _filter;

        internal async Task<Func<string, bool>> LongForTest(FileTree tree, IEnumerable<string> paths)
        {
            _items ??= new List<CleanupItem>();
            _unwatch?.Invoke();   // a later update of the installed apps would start another search of the scan
            _unwatch = null;
            // The first opening queues a search of the real scan. Let it finish before supplying the timed rows.
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            for (int i = 0; i < 500 && (!DevReady || _measuring); i++) await Task.Delay(20);
            if (!DevReady || _measuring) throw new TimeoutException("Cleanup did not finish opening.");
            _builds.Clear();
            _builds.AddRange(paths.Select((path, i) => new CleanRow(new DevFolder { Path = path, Kind = "Node.js packages", Reclaimable = (long)i << 20, Files = i, LastChange = DateTime.Now.AddDays(-i).ToFileTime() }, tree)));
            Refilter();
            if (_builds.Count == 0 || _shown.Count(row => row.Folder != null) != _builds.Count)
                throw new InvalidOperationException("The build folders are missing from the timed list.");
            var timed = _builds;
            return words =>
            {
                if (_builds != timed) throw new InvalidOperationException("The timed build folders changed.");
                return _filter.Text == words;
            };
        }
    }
}
