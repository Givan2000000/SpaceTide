using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Beside the list: the large numbers, each drive's share in them, and the map of where the copies are.
    public partial class DuplicatesView
    {
        readonly Figure _first = new Figure(""), _second = new Figure(""), _third = new Figure("");
        /// <summary>The drives as they were read last, by their root.</summary>
        readonly Dictionary<string, VolumeInfo> _volumes = new Dictionary<string, VolumeInfo>(StringComparer.OrdinalIgnoreCase);
        (string Path, int Node)[] _places = Array.Empty<(string, int)>();   // the locations searched, in the search's own scan
        int _place = -1;                                                    // the one the map is of; -1 until one is chosen
        Button _placeBtn;

        // ------------------------------------------------------------------ drives

        string NameOf(string root) => _volumes.TryGetValue(root, out var volume) && volume.IsReady ? volume.DisplayNameIn(Words.Get) : ScanSet.ShortName(root);

        long? FreeOn(string root) => _volumes.TryGetValue(root, out var volume) && volume.IsReady ? volume.FreeBytes : (long?)null;

        /// <summary>Reads how much room each drive with copies has; a drive that wakes slowly holds nothing up.</summary>
        async Task ReadDrives()
        {
            var marks = Marks;
            var roots = marks.Drives.Select(d => d.Root).Concat(_done?.Going.Select(c => marks.DriveOf(c.Path).Root) ?? Enumerable.Empty<string>()).Distinct().ToArray();
            var read = await Task.Run(() => roots.Select(Volume).ToArray());
            for (int i = 0; i < roots.Length; i++)
                if (read[i] != null) _volumes[roots[i]] = read[i];
            if (marks != Marks) return;
            foreach (var drive in marks.Drives)
                if (_volumes.TryGetValue(drive.Root, out var volume)) drive.Rank = CopyMarks.RankOf(volume);
            ShowFigures();
        }

        static VolumeInfo Volume(string root)
        {
#if TESTS
            if (HomeView.FakeDrives != null) return HomeView.FakeDrives.FirstOrDefault(d => string.Equals(d.Root, root, StringComparison.OrdinalIgnoreCase));
#endif
            try { return VolumeInfo.ForPath(root); }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { return null; }
        }

        // ------------------------------------------------------------------ the large numbers

        void ShowFigures()
        {
            if (_done != null)
            {
                if (_done.Space?.Visibility == Visibility.Visible)
                    _done.Space.Content = DriveLines(_done.Went, _done.Links || _done.Permanent ? "{0} free now" : "{0} free now, {1} when you empty the Recycle Bin");
                return;
            }
            Figures.Visibility = Marks.Sets > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (Marks.Sets == 0) return;
            _second.Visibility = _third.Visibility = Visibility.Visible;
            if (Marks.Marked > 0) ShowFreed();
            else ShowFound();
        }

        void ShowFound()
        {
            _first.Caption = Words.Get("Extra copies");
            _first.Show(Format.Bytes(Marks.Bytes), string.Format(Words.Get(Marks.Copies == 1 ? "1 copy in 1 set" : "{0} copies in {1} sets"), Marks.Copies.ToString("N0"), Marks.Sets.ToString("N0")));
            var kinds = Enumerable.Range(0, Marks.Kinds.Length).Where(k => Marks.Kinds[k] > 0).OrderByDescending(k => Marks.Kinds[k]).ToArray();
            _first.Picture.Parts(kinds.Select(k => (double)Marks.Kinds[k]).ToArray(), kinds.Select(k => Visuals.CategoryBrush((FileCategory)k)).ToArray());

            var largest = Largest(12);
            _second.Caption = Words.Get("Largest set");
            string name = FileTree.NameIn(largest[0].Group.Files[0].Path);
            _second.Show(Format.Bytes(largest[0].Bytes), name, tip: name);
            _second.Picture.Bars(largest.Select(set => (double)set.Bytes).ToArray(), 0, Visuals.CategoryBrush(Marks.KindOf(largest[0].Group)));

            var drives = Marks.Drives.Where(d => d.Copies > 0).OrderByDescending(d => d.Bytes).ToList();
            _third.Caption = Words.Get(drives.Count == 1 ? "All on one drive" : "Drive with the most");
            string note = Format.Bytes(drives[0].Bytes);
            if (drives.Count == 2) note = string.Format(Words.Get("{0}, {1} has {2}"), note, ScanSet.ShortName(drives[1].Root), Format.Bytes(drives[1].Bytes));
            else if (drives.Count > 2) note = string.Format(Words.Get("{0} of {1}"), note, Format.Bytes(Marks.Bytes));
            _third.Show(ScanSet.ShortName(drives[0].Root), note, tip: NameOf(drives[0].Root));
            ShowParts(_third, drives, d => d.Bytes);
        }

        void ShowFreed()
        {
            var drives = Marks.Drives.Where(d => d.Marked > 0).OrderByDescending(d => d.MarkedBytes).ToList();
            _first.Caption = Words.Get("Frees");
            _first.Show(Format.Bytes(Marks.MarkedBytes), string.Format(Words.Get(Marks.Marked == 1 ? "1 marked copy" : "{0} marked copies"), Marks.Marked.ToString("N0")), "Success");
            ShowParts(_first, drives, d => d.MarkedBytes);
            ShowAfter(_second, drives[0]);
            if (drives.Count > 1) ShowAfter(_third, drives[1]);
            _third.Visibility = drives.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        // the drive with the most stands out from the others
        static void ShowParts(Figure figure, List<CopyMarks.Drive> drives, Func<CopyMarks.Drive, long> bytes)
        {
            string[] inks = { "Text2", "Muted", "Track" };
            figure.Picture.Parts(drives.Select(d => (double)bytes(d)).ToArray(), drives.Select((d, i) => (Brush)Theme.Live(inks[Math.Min(i, 2)])).ToArray());
        }

        void ShowAfter(Figure figure, CopyMarks.Drive drive)
        {
            figure.Caption = string.Format(Words.Get("Free on {0} after"), ScanSet.ShortName(drive.Root));
            if (FreeOn(drive.Root) is not long free)
            {
                figure.Show("+" + Format.Bytes(drive.MarkedBytes), NameOf(drive.Root));
                figure.Picture.Clear();
                return;
            }
            var (now, after) = Format.Apart(free, free + drive.MarkedBytes);
            figure.Show(after, string.Format(Words.Get("{0} free now"), now),
                tip: string.Format(Words.Get("{0} gets {1} back. What goes to the Recycle Bin takes its space until the bin is emptied."), NameOf(drive.Root), Format.Bytes(drive.MarkedBytes)));
            long total = Math.Max(1, _volumes[drive.Root].TotalBytes), used = total - free;
            figure.Picture.Parts(new[] { (double)Math.Max(0, used - drive.MarkedBytes), drive.MarkedBytes, free }, new Brush[] { Theme.Live("Text2"), Theme.Live("SuccessFill"), Theme.Track });
        }

        /// <summary>The sets that give back the most, without sorting them all for it.</summary>
        List<(DuplicateGroup Group, long Bytes)> Largest(int count)
        {
            var found = new List<(DuplicateGroup Group, long Bytes)>(count + 1);
            foreach (var group in _groups)
            {
                long bytes = Marks.Frees(group);
                if (found.Count == count && bytes <= found[count - 1].Bytes) continue;
                int at = found.FindIndex(set => set.Bytes < bytes);
                found.Insert(at < 0 ? found.Count : at, (group, bytes));
                if (found.Count > count) found.RemoveAt(count);
            }
            return found;
        }

        // ------------------------------------------------------------------ the map

        void SetUpMap()
        {
            Map.Title = Words.Get("Where the copies are");
            Map.Lights = Words.Get("In color: files with copies");
            _placeBtn = V.Button("", (s, e) => ButtonMenu.Toggle(_placeBtn, PlaceMenu), "HeadMenu");
            _placeBtn.SetResourceReference(TagProperty, "IcFolder");
            _placeBtn.ToolTip = Words.Get("Choose which of the locations searched the map shows");
            Map.Tools.Add(_placeBtn);
            Map.Closed += () => Panes.SideOpen = false;
            Map.Picked += PickOnMap;
            Map.MenuOf = node => Map.ItemCommands(_main, node);
            Panes.SideChanged += () =>
            {
                ShowMap();
                if (_done == null && Marks.Sets > 0) ShowHead(any: true);
            };
        }

        void FoundPlaces(FileTree tree, string[] paths = null, int[] nodes = null)
        {
            _places = tree == null ? Array.Empty<(string, int)>() : paths.Select((path, i) => (path, nodes[i])).ToArray();
            _place = -1;
        }

        /// <summary>The location with most of the copies, until another is chosen.</summary>
        int MostCopies()
        {
            if (_places.Length < 2) return _places.Length - 1;
            var copies = new int[_places.Length];
            foreach (var group in _groups)
                foreach (var file in group.Files)
                    for (int i = 0; i < _places.Length; i++)
                        if (ScanSet.Contains(_places[i].Path, file.Path)) { copies[i]++; break; }
            return Array.IndexOf(copies, copies.Max());
        }

        string PlaceName(string path) => ScanSet.IsDriveRoot(path) ? NameOf(path) : path;

        ContextMenu PlaceMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            for (int i = 0; i < _places.Length; i++)
            {
                int place = i;
                items.Choice(PlaceName(_places[i].Path), _place == i, () => { _place = place; ShowMap(); });
            }
            return menu;
        }

        void ShowMap()
        {
            if (!Panes.SideShown) { Map.StopLighting(); return; }
            if (_searchTree == null || Searching && _groups.Count == 0)
            {
                Map.Visibility = Visibility.Hidden;
                _placeBtn.Visibility = Visibility.Collapsed;
                Map.Clear();
                return;
            }
            Map.Visibility = Visibility.Visible;
            if (_place < 0 || Searching) _place = MostCopies();
            if (_place < 0) return;
            _placeBtn.Visibility = _places.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            _placeBtn.Content = string.Format(Words.Get("In {0}"), PlaceName(_places[_place].Path));
            Map.Show(_searchTree, _places[_place].Node);
            ShowOnMap(light: true);
        }

        /// <summary>The copies of the sets listed in color, of the chosen ones when several are; the copy chosen is marked.</summary>
        void ShowOnMap(bool light)
        {
            if (!Panes.SideShown || _searchTree == null || _place < 0) return;
            Map.Growing = Searching;
            if (light) Map.Light((_chosen.Count > 1 ? _chosen : ShownSets()).SelectMany(g => g.Files).Select(f => f.Node), apart: !Searching);
            int node = -1;
            if (Results.PickedCount == 1)
            {
                var (group, file) = Picked().First();
                node = NodeOnMap(group, file);
            }
            Map.Choose(node);
        }

        /// <summary>A copy on the map; for a whole set the first one there.</summary>
        int NodeOnMap(DuplicateGroup group, DupFile file) => (file ?? group.Files.FirstOrDefault(f => ScanSet.Contains(_places[_place].Path, f.Path)))?.Node ?? -1;

        /// <summary>A click on a copy in the map chooses it in the list.</summary>
        void PickOnMap(int node)
        {
            if (_rows == null) return;
            for (int set = 0; set < _order.Length; set++)
            {
                int copy = _groups[_order[set]].Files.FindIndex(f => f.Node == node);
                if (copy < 0) continue;
                Results.PickOne(_starts[set] + 1 + copy);
                V.ToTop(Results, Results.SelectedIndex, stay: true);
                return;
            }
        }
    }
}
