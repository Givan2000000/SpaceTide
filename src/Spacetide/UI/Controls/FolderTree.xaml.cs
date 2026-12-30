using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The folders of this PC as a tree, from the pinned ones and the drives on, open as far down as the folder on show.  A click on one
    /// shows it.  Only the names in folders that are open are read, and only their rows in sight are made.
    /// </summary>
    internal partial class FolderTree : UserControl
    {
        const double Step = 12, NameRoom = 150;

        internal sealed class Branch : INotifyPropertyChanged
        {
            internal Branch Above;
            internal int Level;
            internal List<Branch> Inside;     // null: not read yet
            internal VolumeInfo Drive;
            internal bool Linux;
            public string Category => Linux ? Words.Get("Linux (WSL)") : "";
            bool _opened;
            public string Path { get; internal set; }
            public string Name { get; internal set; }
            public bool Opened
            {
                get => _opened;
                internal set
                {
                    _opened = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
                }
            }
            public bool CanOpen => Inside == null || Inside.Count > 0;
            public Thickness Indent => new Thickness(Step * Level, 0, 0, 0);
            public object Mark => Labels.Of(Path);
            public ItemSymbol Icon => ItemSymbol.ForPath(Path, true);
            public string Ink => FolderLines.Ink(Level);
            // (a drive shows how full it is, as in every list of them)
            public double BarShare => Drive is { TotalBytes: > 0 } ? (double)Drive.UsedBytes / Drive.TotalBytes : 0;
            public double BarWithin => 0;
            public Brush BarInk => BarShare > 0 && ShareBars.BehindRows ? ShareBars.Row(0, Core.FileCategory.Folder) : null;
            public event PropertyChangedEventHandler PropertyChanged;
            public override string ToString() => Name;
        }

        readonly Branch _pc = new Branch { Level = -1 };     // over the drives
        List<Branch> _rows = new List<Branch>();
        readonly GridColumns _columns;
        int _asked;
        bool _showHidden;
        WslMount[] _linux = Array.Empty<WslMount>();

        /// <summary>A folder in it was clicked; true for one that is to have a tab of its own.</summary>
        internal event Action<string, bool> Chosen;
        internal Func<string, ContextMenu> MenuOf;

        internal FolderTree()
        {
            InitializeComponent();
            _columns = new GridColumns(Tree, "commander-tree").Add(NameColumn, "name", min: 80).Fill(NameColumn);
            new FolderLines(Tree, NameColumn, at => at < _rows.Count ? _rows[at].Level : 0, Step, 10);
        }

        /// <summary>Opens the way down to a folder and marks it there.</summary>
        /// <param name="again">What is open already is read again too.</param>
        internal async void Show(string folder, bool hidden, bool again = false, WslMount[] linux = null)
        {
            linux ??= Array.Empty<WslMount>();
            bool newRoots = _linux != linux;
            _linux = linux;
            again |= _showHidden != hidden;
            _showHidden = hidden;
            int asked = ++_asked;
            bool changed = _pc.Inside == null || _rows.Count == 0;
            // This PC has no path to walk. It still needs the list of drives and pins.
            if (_pc.Inside == null) await Read(_pc);
            else if (again)
            {
                foreach (var open in Down(_pc).Where(one => one.Inside != null).ToArray())
                {
                    if (asked != _asked) return;
                    await Read(open);
                }
                changed = true;
            }
            if (asked != _asked) return;
            if (newRoots && !again)
            {
                SetLinux();
                changed = true;
            }
            var way = FolderContents.PanelPath(folder, _linux);
            var branch = _pc;
            for (int i = 0; i < way.Count && asked == _asked; i++)
            {
                if (branch.Inside == null) await Read(branch);
                // (a pinned folder is a branch of its own at the top, but the way to one goes through its drive)
                if (branch.Inside.FindLast(one => PlaceFinder.SamePath(one.Path, way[i])) is not { } next)
                {
                    if (branch == _pc) continue;   // (on another PC: a pinned folder may lie further down the way)
                    break;
                }
                if (branch != _pc && !branch.Opened) changed = branch.Opened = true;
                branch = next;
            }
            if (asked != _asked) return;
            if (changed) Lay();
            Mark(branch == _pc ? null : branch, true);
        }

        /// <summary>The folders in one that is open may be others now.</summary>
        internal async void Look(string folder)
        {
            if (Down(_pc).FirstOrDefault(one => one.Opened && PlaceFinder.SamePath(one.Path, folder)) is not { } branch) return;
            var had = branch.Inside;
            await Read(branch);
            if (branch.Inside.Count == had.Count && branch.Inside.Zip(had, (now, before) => now == before).All(same => same)) return;
            Lay();
            Mark(Tree.SelectedItem as Branch, false);
        }

        static IEnumerable<Branch> Down(Branch from) => (from.Inside ?? Enumerable.Empty<Branch>()).SelectMany(Down).Prepend(from);

        /// <summary>Reads the folders in one: those that were there stay as they are, with all that is open in them.</summary>
        async Task Read(Branch branch)
        {
            bool hidden = _showHidden;
            string path = branch.Path;
            var pinned = path == null ? Pins.All.ToArray() : null;
            var found = await Task.Factory.StartNew(() =>
            {
                try
                {
                    var all = path == null ? FolderContents.Drives(pinned) : new FolderContents(path, default);
                    return Array.ConvertAll(path == null ? Enumerable.Range(0, all.Count).ToArray() : all.Folders(hidden, default), at => (Name: all.Name(at), Path: all.Path(at), Drive: all.Drive(at)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<(string Name, string Path, VolumeInfo Drive)>(); }
            }, default, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            if (hidden != _showHidden) return;
            // A change in the spelling of a folder needs a new row, even if only the case changed.
            var had = branch.Inside?.Where(one => one.Drive == null).ToDictionary(one => one.Path, StringComparer.Ordinal);
            var drives = branch.Inside?.Where(one => one.Drive != null).ToDictionary(one => one.Path, StringComparer.OrdinalIgnoreCase);
            branch.Inside = found.OrderBy(one => one.Drive != null).Select(one =>
            {
                var old = one.Drive != null ? drives : had;
                if (old == null || !old.TryGetValue(one.Path, out var same)) return new Branch { Above = branch, Level = branch.Level + 1, Name = one.Name, Path = one.Path, Drive = one.Drive, Linux = branch.Linux };
                (same.Drive, same.Name) = (one.Drive, one.Name);
                return same;
            }).ToList();
            if (branch == _pc) SetLinux(had);
        }

        void SetLinux(Dictionary<string, Branch> had = null)
        {
            if (had == null)
            {
                had = _pc.Inside.Where(b => b.Linux).ToDictionary(b => b.Path);
                _pc.Inside.RemoveAll(b => b.Linux);
            }
            foreach (var place in _linux)
                _pc.Inside.Add(had.TryGetValue(place.Path, out var old) ? old :
                    new Branch { Above = _pc, Linux = true, Name = place.Name, Path = place.Path });
        }

        void Lay()
        {
            var rows = new List<Branch>();
            void Add(Branch above)
            {
                foreach (var one in above.Inside)
                {
                    rows.Add(one);
                    if (one.Opened && one.Inside != null) Add(one);
                }
            }
            Add(_pc);
            _rows = rows;
            double down = GridColumns.ScrollOf(Tree)?.VerticalOffset ?? 0;
            // (deep down the names keep some room: the tree scrolls sideways then)
            _columns.Room(NameColumn, Step * rows.Select(one => one.Level).DefaultIfEmpty().Max() + NameRoom);
            if (_linux.Length > 0) System.Windows.Data.CollectionViewSource.GetDefaultView(rows).GroupDescriptions
                .Add(new System.Windows.Data.PropertyGroupDescription(nameof(Branch.Category)));
            Tree.ItemsSource = rows;
            GridColumns.ScrollOf(Tree)?.ScrollToVerticalOffset(down);
        }

        void Mark(Branch branch, bool seek)
        {
            int at = branch == null ? -1 : _rows.IndexOf(branch);
            Tree.SelectedIndex = at;
            if (!seek || at < 0) return;
            if (Tree.IsVisible) Tree.UpdateLayout();
            // (some of what it is in stays in sight over it)
            if (Tree.ItemContainerGenerator.ContainerFromIndex(at) is not FrameworkElement row || !V.InSight(row)) V.ToTop(Tree, Math.Max(_rows.IndexOf(branch.Above), at - 6));
            if (GridColumns.ScrollOf(Tree) is { } scroll) scroll.ScrollToHorizontalOffset(Math.Max(0, Step * branch.Level + NameRoom - scroll.ViewportWidth));
        }

        async Task Turn(Branch branch)
        {
            bool open = !branch.Opened;   // (as it is seen now: a second click can come while it is read)
            if (branch.Inside == null) await Read(branch);
            branch.Opened = open && branch.Inside.Count > 0;
            var marked = Tree.SelectedItem as Branch;
            bool keys = Tree.IsKeyboardFocusWithin;
            // (closed over the marked one: the mark goes to what is still in sight)
            if (!branch.Opened) for (var up = marked?.Above; up != null; up = up.Above) if (up == branch) marked = branch;
            Lay();
            Mark(marked, false);
            if (keys) V.GoTo(Tree, Math.Max(0, Tree.SelectedIndex));
        }

        /// <summary>The folder under this part of the tree, and its row.</summary>
        internal string PathAt(DependencyObject part, out ListViewItem row) =>
            ((row = part == null || !IsAncestorOf(part) ? null : ItemsControl.ContainerFromElement(Tree, part) as ListViewItem)?.Content as Branch)?.Path;

        async void Open_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (((FrameworkElement)sender).DataContext is Branch branch) await Turn(branch);
        }

        void Tree_Click(object sender, MouseButtonEventArgs e)
        {
            if (PathAt(e.OriginalSource as DependencyObject, out _) is { } path) Chosen?.Invoke(path, false);
        }

        void Tree_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle || PathAt(e.OriginalSource as DependencyObject, out _) is not { } path) return;
            e.Handled = true;
            Chosen?.Invoke(path, true);
        }

        void Tree_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            string path = e.CursorTop < 0 ? (Tree.SelectedItem as Branch)?.Path : PathAt(e.OriginalSource as DependencyObject, out _);
            if (path == null) e.Handled = true;
            else Tree.ContextMenu = MenuOf(path);
        }

        async void Tree_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None || Tree.SelectedItem is not Branch branch) return;
            bool on = e.Key == Reading.Along(Key.Right), back = e.Key == Reading.Along(Key.Left);
            if (!on && !back && e.Key != Key.Enter) return;
            e.Handled = true;
            if (e.Key == Key.Enter) Chosen?.Invoke(branch.Path, false);
            else if (on ? !branch.Opened && branch.CanOpen : branch.Opened) await Turn(branch);
            else if (on && branch.Opened) V.GoTo(Tree, Tree.SelectedIndex + 1);
            else if (back && branch.Above != _pc) V.GoTo(Tree, _rows.IndexOf(branch.Above));
        }

#if TESTS
        internal ListView ListForTest => Tree;
        internal Task TurnForTest(string path) => Turn(_rows.Last(one => PlaceFinder.SamePath(one.Path, path)));
        internal string SaidForTest => string.Join("|", _rows.Select(one => new string('>', one.Level) + (one.Opened ? "-" : one.CanOpen ? "+" : "") + one.Name + (one == Tree.SelectedItem ? "*" : "")));
#endif
    }
}
