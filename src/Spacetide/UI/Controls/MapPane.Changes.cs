using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    // The map of what changed between two scans: every box is a file or folder that did, as large as its change.
    public sealed partial class MapPane
    {
        ChangeTree _changes;
        RadioButton _byChange;
        TreemapChart.OwnLook _own;

        /// <summary>What the boxes stand for while it is a map of changes; its nodes are places in the tree of these.</summary>
        internal ChangeTree Changes => _changes;

        void OfferChange()
        {
            _byChange = new RadioButton { Content = Words.Get("Change"), Visibility = Visibility.Collapsed };
            _byChange.Checked += (s, e) =>
            {
                KeepColoring(ChartColoring.Change);
                ShowFolder();
                ShowKey();
            };
            _color.Choices.Add(_byChange);
        }

        /// <summary>The files that Windows keeps memory in are on the map too: they change by themselves, and are often the largest of all.</summary>
        internal bool Memory => Settings.Current.SectionLayouts.TryGetValue(MemoryKey, out string kept) && kept == "1";
        string MemoryKey => "map." + Page + ".Memory";
        internal event Action MemoryTurned;

        void AddMemory()
        {
            if (_changes.Memory is not long changed) return;
            _key.AddBox(1, Words.Get("Page file and hibernation") + "  " + (changed == 0 ? Words.Get("Changed") : Format.SignedBytes(changed)), Words.Get("Windows changes these files automatically. They are always in the list."), _changes.MemoryShown, shown =>
            {
                Settings.Current.SectionLayouts[MemoryKey] = shown ? "1" : "0";
                Settings.Current.Save();
                MemoryTurned?.Invoke();
            });
        }

        RadioButton Choice(ColorMode mode) => _color.Choices.OfType<RadioButton>().First(choice => Equals(choice.Tag, mode));

        /// <summary>What changed, instead of a scan.  The folder zoomed into stays so while something in it is listed.</summary>
        internal void Show(ChangeTree changes)
        {
            StopLighting();
            string at = _changes != null && _zoom.On ? _changes.PathOf(_zoom.At) : null;
            bool first = _changes == null;
            (_changes, _lit, _own, _chosen) = (changes, null, null, -1);
            (_tree, _root) = (changes.Tree, changes.Tree.Root);
            _byChange.Visibility = Visibility.Visible;
            Choice(ColorMode.Age).Visibility = Visibility.Collapsed;   // (when it was written says nothing about what is gone)
            if (first) ShowColoring();
            _zoom.Start(_tree, _root);
            if (at != null && _tree.FindByPath(at) is int folder && folder >= 0) _zoom.In(folder);
            ShowFolder();
            ShowKey();
        }

        void LeaveChanges()
        {
            if (_changes == null) return;
            (_changes, _own) = (null, null);
            _byChange.Visibility = Visibility.Collapsed;
            Choice(ColorMode.Age).Visibility = Visibility.Visible;
            ShowColoring();
        }

        TreemapChart.OwnLook LookOfChanges()
        {
            if (_changes == null) return null;
            var groups = _byChange.IsChecked == true ? _changes.Kinds : null;
            if (_own != null && _own.GroupOf == groups) return _own;
            return _own = new TreemapChart.OwnLook { GroupOf = groups, Colors = ColorsOfChanges, Says = _changes.Says, SaysOfSmall = ChangeTree.SaysOfSmall };
        }

        uint[] ColorsOfChanges() => _map.Look.ColoursFor(ChartColoring.Change).Take(PageCharts.Changes.Length).ToArray();

        void ShowKeyOfChanges()
        {
            _title.Text = _usualTitle;
            _chips.Start(_map, (_tree, _map.Mode, _byChange.IsChecked));
            _key.Say(Words.Get("The larger the box, the more it changed"), 9);
            if (_byChange.IsChecked == true)
            {
                var colors = ColorsOfChanges();
                var names = PageCharts.Changes;
                for (int kind = 0; kind < names.Length; kind++)
                    if (_changes.Boxes[kind] > 0)   // (in a small window the one with the least to it goes first)
                        AddChip(colors[kind], Words.Get(names[kind]), _changes.Sums[kind] > 0 ? ChangeTree.SaysOfSmall(kind, _changes.Sums[kind]) : null, null, 2 + _changes.Sums.Count(sum => sum > _changes.Sums[kind]));
            }
            else if (_map.Mode == ColorMode.Type)
                foreach (var kind in KindsOfChanges()) AddKind(_map.Look.TypeColour(kind), kind, null, 2);
            AddMemory();
        }

        /// <summary>The kinds of files with the largest changes.</summary>
        FileCategory[] KindsOfChanges()
        {
            var sums = new long[(int)FileCategory.Folder + 1];
            for (int node = 0; node < _tree.Count; node++)
                if (!_tree.IsDir(node)) sums[(int)TreemapChart.KindOf(_tree, node)] += _tree.MetricOf(node);
            return Enumerable.Range(0, sums.Length).Where(kind => sums[kind] > 0).OrderByDescending(kind => sums[kind]).Take(MostKinds).Select(kind => (FileCategory)kind).ToArray();
        }
    }
}
