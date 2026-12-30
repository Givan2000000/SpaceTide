using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The way to a folder that is being chosen, and the folders inside it: a click goes into one, and so on until the right one
    /// is open.  They are read from the disk, so that new ones are there; how large they are is known where a scan holds them.
    /// </summary>
    internal partial class FolderSteps : UserControl
    {
        internal sealed class Inner
        {
            internal FileTree Tree;
            internal int Node = -1;
            internal long Whole;
            public string Name { get; internal set; }
            public override string ToString() => Name;
            public string Path { get; internal set; }
            internal long Bytes => Tree == null ? -1 : Tree.Size[Node];
            public ItemSymbol Icon => Tree != null ? ItemSymbol.For(Tree, Node, Path) : ItemSymbol.ForPath(Path, true);
            public string Size => Tree == null ? "" : Format.Bytes(Bytes);
            public double BarShare => QueueRow.Share(Bytes, Whole);
            public double BarWithin => 0;
            public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, Tree != null ? FolderKinds.Of(Tree, Node) : FileCategory.Folder, Tree?.Modified[Node] ?? 0) : null;
        }

        readonly HeaderSort _sort;
        List<Inner> _inside = new List<Inner>();
        string _path = "", _from = "";

        /// <summary>The page that says that a folder is being opened.</summary>
        internal UserControl Page { get; set; }
        /// <summary>The folder shown.</summary>
        internal string Folder => _path;
        /// <summary>Another folder was gone into; empty for the choice of drives.</summary>
        internal event Action<string> Chosen;
        /// <summary>A folder that is not there yet is wanted in this one.</summary>
        internal event Action<string> NewWanted;

        public FolderSteps()
        {
            InitializeComponent();
            new GridColumns(List, "destination").Add(NameColumn, "name", min: 90).Add(SizeColumn, "size", min: 70, longest: GridColumns.LongSize).Fill(NameColumn).BarsTo(SizeColumn);
            _sort = new HeaderSort(List, (key, descending) => Lay()).Column(NameColumn, "name", false).Column(SizeColumn, "size", true);
            _sort.Set("name", false);
            Loaded += (s, e) =>
            {
                AppState.I.FilesChanged -= Renew;
                AppState.I.FilesChanged += Renew;
                Renew(null, default);
            };
            Unloaded += (s, e) => AppState.I.FilesChanged -= Renew;
        }

        int _asked;   // (of two answers the one asked for last counts)

        // The folders and sizes of now, once SpaceTide itself changed something and when the page is opened again.
        async void Renew(IReadOnlyCollection<string> paths, DateTime since)
        {
            if (_path.Length == 0 || !IsVisible) return;
            string path = _path;
            int asked = ++_asked;
            var (inside, there) = await Task.Run(() => (Read(path), Directory.Exists(path)));
            if (asked != _asked || path != _path || inside != null && inside.Select(Shown).SequenceEqual(_inside.Select(Shown))) return;
            Fill(inside, there);
        }

        static (string, long, long) Shown(Inner folder) => (folder.Name, folder.Bytes, folder.Whole);

        /// <summary>Shows a folder and what is inside it.</summary>
        /// <param name="typing">The path is being typed: the disk is asked when that rests.</param>
        internal async void Show(string path, bool typing)
        {
            (_from, _path) = (_path, path);
            ShowWay();
            Fill(new List<Inner>(), "");
            if (typing)
            {
                await Task.Delay(250);
                if (path != _path) return;
            }
            using var working = Loading.Begin(Page, Words.Get("Opening the folder…"), report: false, delayBar: true);
            var (inside, there) = await Task.Run(() => (Read(path), Directory.Exists(path)));
            if (path == _path) Fill(inside, there);
        }

        void Fill(List<Inner> inside, bool there) => Fill(inside ?? new List<Inner>(), inside != null ? inside.Count > 0 ? "" : Words.Get("No folders") :
            Words.Get(there ? "Couldn’t open this folder. Choose a different location." : "This folder is created when you start."));

        static List<Inner> Read(string path)
        {
#if TESTS
            if (Sample?.Invoke(path) is { } made) return made.Select(name => new Inner { Name = name, Path = FileTree.Join(path, name) }).ToList();
#endif
            var found = FolderListing.List(path);
            if (found == null) return null;
            var (tree, node) = PlaceFinder.Held(path);
            var known = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (tree != null)
                foreach (int child in tree.Children(node))
                    if (tree.IsDir(child) && tree.IsAlive(child)) known[tree.GetName(child)] = child;
            return found.Where(entry => entry.IsFolder && !entry.IsHiddenSystem).Select(entry =>
            {
                bool held = known.TryGetValue(entry.Name, out int child);
                return new Inner { Name = entry.Name, Path = FileTree.Join(path, entry.Name), Tree = held ? tree : null, Node = held ? child : -1, Whole = held ? tree.Size[node] : 0 };
            }).ToList();
        }
#if TESTS
        /// <summary>For a picture: the folders of a drive that is not there.</summary>
        internal static Func<string, string[]> Sample;
        internal IReadOnlyList<Inner> InsideForTest => (IReadOnlyList<Inner>)List.ItemsSource;
        internal void OpenForTest(string path) => Chosen?.Invoke(path);
#endif

        void Fill(List<Inner> inside, string nothing)
        {
            // the keyboard stays here while the rows are made anew, and is on one of them then: on the folder just left, or the first
            bool keys = List.IsKeyboardFocusWithin || IsKeyboardFocused;
            if (keys) Focus();
            _inside = inside;
            Nothing.Text = nothing;
            bool sizes = inside.Exists(folder => folder.Tree != null);
            var columns = ((GridView)List.View).Columns;
            if (sizes && !columns.Contains(SizeColumn)) columns.Add(SizeColumn);
            else if (!sizes && columns.Remove(SizeColumn)) _sort.Set("name", false);
            List.Visibility = inside.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            Lay();
            if (!keys || inside.Count == 0) return;
            var rows = (List<Inner>)List.ItemsSource;
            int at = Math.Max(0, rows.FindIndex(folder => PathScope.IsUnder(_from, folder.Path)));
            List.ScrollIntoView(rows[at]);
            List.UpdateLayout();
            (List.ItemContainerGenerator.ContainerFromIndex(at) as UIElement)?.Focus();
        }

        void Lay()
        {
            var order = _sort.Key == "size" ? _inside.OrderBy(folder => folder.Bytes) : _inside.OrderBy(folder => folder.Name, Core.Organize.Organizer.LogicalComparer.Instance);
            List.ItemsSource = _sort.Descending ? order.Reverse().ToList() : order.ToList();
        }

        void ShowWay()
        {
            var way = new List<(string, string, Action)>();
            for (string path = _path; !string.IsNullOrEmpty(path); path = Up(path))
            {
                string to = path;
                way.Add((ScanSet.IsDriveRoot(path) ? path.TrimEnd('\\') : FileTree.NameIn(path.TrimEnd('\\')), path, () => Go(to)));
            }
            way.Add((Words.Get("This PC"), Words.Get("Choose another drive"), () => Go("")));
            Way.Show(way);
        }

        static string Up(string path)
        {
            try { return Path.GetDirectoryName(path.Length > 3 ? path.TrimEnd('\\') : path) ?? ""; }
            catch (Exception ex) when (ex is ArgumentException or PathTooLongException) { return ""; }
        }

        void Go(string path)
        {
            if (path != _path) Chosen?.Invoke(path);
        }

        void Above_Click(object sender, RoutedEventArgs e) => Go(Up(_path));

        void Make_Click(object sender, RoutedEventArgs e) => NewWanted?.Invoke(_path);

        void List_Click(object sender, MouseButtonEventArgs e)
        {
            if ((ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) as ListViewItem)?.Content is Inner folder) Go(folder.Path);
        }

        void Any_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Back) Go(Up(_path));
            else if (e.Key == Key.Enter && Keyboard.FocusedElement is ListViewItem { Content: Inner folder }) Go(folder.Path);
            else return;
            e.Handled = true;
        }
    }
}
