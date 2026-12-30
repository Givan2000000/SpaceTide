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
using Spacetide.Core.Organize;
using Spacetide.Core.Programs;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>What an uninstaller left in the app's folder, each part with its size, to mark what is to be deleted too.</summary>
    internal partial class AppLeftovers : UserControl
    {
        sealed class Line : INotifyPropertyChanged
        {
            internal readonly FileTree Tree;
            internal readonly int Node;
            internal readonly long Most;
            internal bool On;

            internal Line(FileTree tree, int node, long most) => (Tree, Node, Most) = (tree, node, most);

            bool IsFolder => Tree.IsDir(Node);
            internal long Bytes => Tree.Alloc[Node];
            internal long FileCount => IsFolder ? Tree.Files[Node] : 1;
            internal long Modified => Tree.Modified[Node];

            // The standard reader has file IDs on NTFS. Else compare the metadata it could read.
            internal (string, bool, long, long, long) Identity
            {
                get
                {
                    long id = Tree.FileId?[Node] ?? 0;
                    return (Name, IsFolder, id, id == 0 ? Modified : 0, id == 0 ? Bytes : 0);
                }
            }

            public string Name => Tree.GetName(Node);
            public string Path => Tree.GetPath(Node);
            public override string ToString() => Name;
            public string Size => Format.Bytes(Bytes);
            public string Files => FileCount.ToString("N0");
            public string Changed => Modified > 0 ? Settings.Current.LastChange(Modified) : "";
            internal static bool Saves(string name) => name.StartsWith("Save", StringComparison.OrdinalIgnoreCase);
            /// <summary>Not to be deleted without a look: what a game has saved is often in its own folder.</summary>
            public string Note => Saves(Name) ? Words.Alone(Words.Get("may be your saved games")) : null;
            public bool Marked => On;
            public ItemSymbol Icon => ItemSymbol.For(Tree, Node, Name);
            public double BarShare => QueueRow.Share(Bytes, Most);
            public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, IsFolder ? FolderKinds.Of(Tree, Node) : FileTypes.Of(Tree, Node), Tree.Modified[Node]) : null;
            public string Why => null;
            public Brush Ink => null;

            public event PropertyChangedEventHandler PropertyChanged;
            internal void Redraw() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }

        readonly HeaderSort _sort;
        readonly GridColumns _widths;
        CancellationTokenSource _reading;
        Line[] _lines = Array.Empty<Line>();
        IgnoredPaths _ignores;
        bool _listed, _complete;
        long _before;

        internal event Action Closed;
        /// <summary>Other parts are marked, or they are read now.</summary>
        internal event Action Changed;

        /// <summary>The app that was uninstalled; null while nothing is shown.</summary>
        internal InstalledApp App { get; private set; }
        internal string Folder { get; private set; }

        public AppLeftovers()
        {
            InitializeComponent();
            _sort = new HeaderSort(Rows, (key, down) => Order()).Column(NameColumn, "name", false).Column(SizeColumn, "size", true)
                .Column(FilesColumn, "files", true).Column(ChangedColumn, "changed", true).Column(NoteColumn, "note", true);
            _sort.Set("size", true);
            _widths = new GridColumns(Rows, "apps.left").Marks(MarkColumn).Add(NameColumn, "name", min: 120)
                .Add(SizeColumn, "size", min: 76, max: 120, texts: () => _lines.Take(150).Select(line => line.Size), semiBold: true)
                .Add(FilesColumn, "files", min: 56, max: 100, texts: () => _lines.Take(150).Select(line => line.Files))
                .Add(ChangedColumn, "changed", min: 90, max: 170, texts: () => _lines.Take(150).Select(line => line.Changed))
                .Add(NoteColumn, "note", min: 60, max: 200, texts: () => _lines.Take(150).Select(line => line.Note)).Fill(NameColumn, NoteColumn).GiveWay(ChangedColumn, FilesColumn).BarsTo(SizeColumn);
            PathCopy.Attach<Line>(Rows, line => line.Path);
        }

        internal void Show(InstalledApp app, string folder, long before)
        {
            (App, Folder, _before) = (app, folder, before);
            Heading.Text = string.Format(Words.Get("{0} was uninstalled"), app.Name);
            Place.Text = folder;
            Place.ToolTip = folder;
            _lines = Array.Empty<Line>();
            Rows.ItemsSource = null;
            Read();
        }

        internal void Forget()
        {
            _reading?.Cancel();
            _reading = null;
            FolderKinds.Ready -= KindsReady;
            App = null;
            Folder = null;
            _listed = false;
            _lines = Array.Empty<Line>();
            Rows.ItemsSource = null;
        }

        /// <summary>Without the folder nothing is listed any more.</summary>
        /// <param name="read">Also what was deleted in it meanwhile (the page is shown again).</param>
        internal void LookAgain(bool read)
        {
            if (App == null) return;
            if (!Directory.Exists(Folder)) Closed?.Invoke();
            else if (read || _ignores != IgnoredPaths.Current) Read();
        }

        async void Read()
        {
            _reading?.Cancel();
            var stop = _reading = new CancellationTokenSource();
            _ignores = IgnoredPaths.Current;
            _listed = false;
            Rows.Visibility = Visibility.Collapsed;
            Freed.Text = "";
            Says.Text = Words.Get("Its folder still exists:");
            Changed?.Invoke();
            using var loading = Loading.Begin(this, Words.Get("Reading what is left"));
            FileTree tree;
            try
            {
                var options = new ScanOptions { Path = Folder, Method = ScanMethod.Enumerate, KeepRefreshState = false };
                tree = await Task.Run(() => ScanEngine.Scan(options, new ScanProgress(), stop.Token), stop.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ScanException)
            {
                if (stop.IsCancellationRequested) return;
                _lines = Array.Empty<Line>();
                Rows.ItemsSource = null;
                Says.Text = Words.Get("Could not preview this folder.") + " " + ex.Message;
                return;
            }
            if (!stop.IsCancellationRequested) List(tree);
        }

        void List(FileTree tree)
        {
            // Carry marks only to matching entries in the new listing.
            var marked = new HashSet<(string, bool, long, long, long)>(_lines.Where(line => line.On).Select(line => line.Identity));
            int first = tree.ChildStart[tree.Root], count = tree.ChildCount[tree.Root];
            long left = tree.Alloc[tree.Root], most = 0;
            for (int i = 0; i < count; i++) most = Math.Max(most, tree.Alloc[tree.ChildList[first + i]]);
            _lines = new Line[count];
            for (int i = 0; i < count; i++)
            {
                var line = _lines[i] = new Line(tree, tree.ChildList[first + i], most);
                if (marked.Count > 0) line.On = marked.Contains(line.Identity);
            }
            _listed = true;
            string blocked = IgnoredPaths.Current.Block(Folder, true);
            _complete = blocked == null && tree.DeniedCount == 0;
            long freed = _complete ? Math.Max(0, _before - left) : 0;
            Freed.Text = freed > 0 ? Words.Alone(string.Format(Words.Get("about {0} freed"), Format.Bytes(freed))) : "";
            Says.Text = count > 0 ? string.Format(Words.Get("Its folder still exists, {0}:"), Format.Bytes(left)) :
                _complete ? Words.Get("Its folder still exists and is empty:") :
                Words.Get(blocked ?? "The folder could not be read in full. Try a folder inside it that can be opened.");
            Rows.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
            FolderKinds.Ready -= KindsReady;
            FolderKinds.Ready += KindsReady;
            Order();
            _widths.ContentChanged();
            Changed?.Invoke();
        }

        /// <summary>What a folder holds most of is known a moment after the list is there: its color.</summary>
        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            foreach (var line in _lines)
                if (line.Tree == tree) line.Redraw();
        }));

        void Order()
        {
            Rows.ItemsSource = _lines = Sorted(_lines, _sort.Key, _sort.Descending);
        }

        static Line[] Sorted(Line[] lines, string key, bool down)
        {
            if (lines.Length < 2) return lines;
            // Get each name and sort value once. Only the ordered rows stay with the page.
            var names = Array.ConvertAll(lines, line => line.Name);
            var by = Organizer.LogicalComparer.Instance;
            var values = key == "name" ? null : new long[lines.Length];
            if (values != null)
                for (int i = 0; i < lines.Length; i++)
                    values[i] = key switch
                    {
                        "files" => lines[i].FileCount,
                        "changed" => lines[i].Modified,
                        "note" => Line.Saves(names[i]) ? 1 : 0,
                        _ => lines[i].Bytes,
                    };

            var order = ParallelSort.Order(lines.Length, (i, j) =>
            {
                int c = values == null ? 0 : values[i].CompareTo(values[j]);
                if (c != 0) return down ? -c : c;
                int name = by.Compare(names[i], names[j]);
                return name == 0 ? i - j : values == null && down ? -name : name;
            }, least: 2048);
            return order == null ? lines : Array.ConvertAll(order, i => lines[i]);
        }

        // ---- what is to go

        // A folder with hidden or unread parts cannot stand for just the displayed rows.
        bool All => _listed && _complete && _lines.All(line => line.On);

        internal bool CanAct => _listed && (All || _lines.Any(line => line.On));

        internal string[] Marked => !_listed ? Array.Empty<string>() :
            All ? new[] { Folder } : _lines.Where(line => line.On).Select(line => line.Path).ToArray();

        internal string ActionLabel
        {
            get
            {
                int marked = _listed ? _lines.Count(line => line.On) : 0;
                string what = All ? FileTree.NameIn(Folder) : marked == 1 ? _lines.First(line => line.On).Name : marked > 1 ? ToolList.Count(marked, "item", "items") : null;
                return what == null ? Words.Get("Add to Delete…") : string.Format(Words.Get("Add {0} to Delete…"), what);
            }
        }

        void Box_Click(object sender, RoutedEventArgs e) => Toggle((Line)((FrameworkElement)sender).DataContext);

        /// <summary>Marks a row, or takes its mark off; one of several that are selected stands for all of them.</summary>
        void Toggle(Line line)
        {
            bool on = !line.On;
            foreach (var other in Rows.SelectedItems.Contains(line) ? Rows.SelectedItems.Cast<Line>().ToArray() : new[] { line })
            {
                other.On = on;
                other.Redraw();
            }
            Changed?.Invoke();
        }

        void Rows_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.Space && Rows.SelectedItem is Line line) Toggle(line);
            else if (e.Key == Key.Escape) Closed?.Invoke();
            else return;
            e.Handled = true;
        }

        void Close_Click(object sender, RoutedEventArgs e) => Closed?.Invoke();

#if TESTS
        /// <summary>A folder of a made-up scan, with the first of its parts marked.</summary>
        internal void ShowForTest(FileTree tree, InstalledApp app, string folder, long before, bool mark)
        {
            (App, Folder, _before) = (app, folder, before);
            Heading.Text = string.Format(Words.Get("{0} was uninstalled"), app.Name);
            Place.Text = folder;
            List(tree);
            if (mark) Toggle(_lines[0]);
        }
#endif
    }
}
