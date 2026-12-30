using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;
using FilePreview = Spacetide.Core.Cleanup.CleanupRunner.FilePreview;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The folders of a place with temporary files, by size, to mark what is to go and keep the rest: a folder opens to show
    /// what is in it, down to its files.  It lists only the files that are old enough to go.  A file goes with its folder.
    /// </summary>
    internal partial class CleanupFolders : UserControl
    {
        sealed class Line : INotifyPropertyChanged
        {
            internal readonly FilePreview.Entry Entry;
            internal readonly Line Parent;
            internal readonly long Most;
            internal Line[] Inside;
            internal bool Open, ReadOnly;
            internal bool? State;

            internal Line(FilePreview.Entry entry, Line parent, long most, bool readOnly) { Entry = entry; Parent = parent; Most = most; ReadOnly = readOnly; }

            public event PropertyChangedEventHandler PropertyChanged;
            internal void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

            public string Name => Entry.Name;
            public string Path => Entry.Path;
            public override string ToString() => Name;
            public string Size => Entry.Size;
            public string Files => Entry.IsFolder ? (Entry.End - Entry.First).ToString("N0") : "";
            public bool IsFolder => Entry.IsFolder;
            public bool HasBox => !ReadOnly;
            public bool? Marked => State;
            public string MarkTip => Entry.IsFolder ? null : Words.Get("A file is deleted or kept together with its folder.");
            public Thickness Indent => new Thickness(Depth * 18, 0, 0, 0);
            public string Ink => FolderLines.Ink(Depth);
            public Geometry Sign => Entry.IsFolder ? Visuals.Icon(Open ? "IcChevronDown" : "IcChevronRight") : null;
            internal int Depth => Parent.Parent == null ? 0 : Parent.Depth + 1;

            public double BarShare => QueueRow.Share(Entry.Bytes, Most);
            public double BarWithin => 0;
            public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, Kind(out _)) : null;
            public ItemSymbol Icon { get { Kind(out var icon); return icon; } }

            FileCategory Kind(out ItemSymbol icon)
            {
                var tree = AppState.I.Tree;
                int node = tree?.FindByPath(Entry.Path) ?? -1;
                icon = node >= 0 ? ItemSymbol.For(tree, node, Name) : ItemSymbol.ForPath(Entry.Path, Entry.IsFolder);
                return node >= 0 && Entry.IsFolder ? FolderKinds.Of(tree, node) : Entry.IsFolder ? FileCategory.Folder : FileTypes.OfName(Name);
            }
        }

        readonly HeaderSort _sort;
        readonly GridColumns _widths;
        CancellationTokenSource _reading;
        CleanRow _row;
        FilePreview _preview;
        FilePreview.FolderSelection _picked;
        Line _root;
        bool _readOnly;

        internal event Action Closed, RightsWanted;
        /// <summary>Other folders are marked now: the row has the choice.</summary>
        internal event Action<CleanRow> Changed;

        internal CleanRow Row => _row;

        public CleanupFolders()
        {
            InitializeComponent();
            ListSelection.OnRowClick(Files, item => Toggle(item as Line));
            new FolderLines(Files, NameColumn, i => ((Line)Files.Items[i]).Depth, 18, 6);
            _sort = new HeaderSort(Files, (key, down) => { _orders.Clear(); ShowLines(); })
                .Column(NameColumn, "name", false).Column(SizeColumn, "size", true).Column(FilesColumn, "files", true);
            _sort.Set("size", true);
            _widths = new GridColumns(Files, "cleanup-preview").Marks(MarkColumn).Add(NameColumn, "name", min: 110)
                .Add(SizeColumn, "size", min: 76, max: 130, texts: () => Seen(line => line.Size), semiBold: true)
                .Add(FilesColumn, "contents", min: 56, max: 110, texts: () => Seen(line => line.Files)).Fill(NameColumn).BarsTo(SizeColumn);
            PathCopy.Attach<Line>(Files, line => line.Path, ignored: () =>
            {
                // (what is left of the place is chosen anew: marking the rest unasked would delete what was kept)
                _row.Mark(false);
                _picked = null;
                Read();
                Changed?.Invoke(_row);
            });
        }

        IEnumerable<string> Seen(Func<Line, string> text) => Files.Items.Cast<Line>().Take(150).Select(text);

        /// <summary>Lists what is in the place of this row; what is marked there already stays marked.</summary>
        /// <param name="alone">The row's name is nowhere else on the page.</param>
        internal void Show(CleanRow row, bool readOnly, bool alone)
        {
            Heading.Text = alone ? row.Name : Words.Get("Choose folders");
            if (_row == row && _readOnly == readOnly && (_preview != null || _reading != null) && _picked == row.Picked) { Tell(); return; }   // (or it is being read)
            (_row, _readOnly, _picked) = (row, readOnly, row.Picked);
            AsAdmin.Visibility = readOnly ? Visibility.Visible : Visibility.Collapsed;
            Read();
        }

        /// <summary>The marks were changed outside: by the box of the row, or all of them at once.</summary>
        internal void MarksChanged()
        {
            if (_preview == null) return;
            foreach (var line in Everything(_root)) ShowMarks(line);
            Tell();
        }

        internal void Stop()
        {
            _reading?.Cancel();
            _reading = null;
            (_row, _preview, _picked, _root) = (null, null, null, null);
            _orders.Clear();
            Files.ItemsSource = null;
        }

        async void Read()
        {
            _reading?.Cancel();
            var reading = _reading = new CancellationTokenSource();
            var row = _row;
            _preview = null;
            _root = null;
            _orders.Clear();
            Files.ItemsSource = null;
            Spent.Show(null);
            Says.Text = "";
            Empty.Text = Words.Get("Listing files");
            using var loading = Loading.Begin(this, Words.Get("Listing files"));
            try
            {
                var clock = Stopwatch.StartNew();
                var (preview, inside) = await Task.Run(() =>
                {
                    var read =
#if TESTS
                        CleanupView.NothingRunningForScreenshots ? new FilePreview(AppState.I.Tree, row.Path) :
#endif
                        new FilePreview(row.Item, reading.Token);
                    return (read, read.Children(read.Root));
                }, reading.Token);
                if (reading != _reading) return;
                Spent.Show(clock.Elapsed);
                _preview = preview;
                bool first = _picked == null;
                _picked = row.Picked = first ? new FilePreview.FolderSelection(preview) : _picked.In(preview);
                if (first) _picked.SetAll(row.Wanted);
                _root = new Line(preview.Root, null, 0, _readOnly) { Open = true };
                Fill(_root, inside);
                Empty.Text = inside.Length == 0 ? Words.Get("No eligible files found here.") : "";
                ShowLines();
                Tell();
                if (first) return;
                row.Wanted = _picked.Files > 0;   // (what is marked can have other sizes by now)
                Changed?.Invoke(row);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (reading != _reading) return;
                _reading = null;
                Empty.Text = Words.Get("Could not preview this folder.") + " " + ex.Message;
            }
        }

        void Fill(Line folder, FilePreview.Entry[] inside)
        {
            long most = Math.Max(folder.Most, inside.Length == 0 ? 0 : inside[0].Bytes);
            folder.Inside = Array.ConvertAll(inside, entry => new Line(entry, folder, most, _readOnly));
            ShowMarks(folder);
        }

        /// <summary>The boxes of what is in a folder, from the choices made.</summary>
        void ShowMarks(Line folder)
        {
            if (folder.Inside == null || _readOnly) return;
            var states = _picked.ChildStates(folder.Entry, out bool inherited);
            foreach (var line in folder.Inside)
            {
                line.State = states.TryGetValue(line.Path, out var own) ? own : inherited;
                line.Changed();
            }
        }

        static IEnumerable<Line> Everything(Line folder)
        {
            yield return folder;
            if (folder.Inside != null)
                foreach (var line in folder.Inside.Where(line => line.Inside != null).SelectMany(Everything)) yield return line;
        }

        void ShowLines()
        {
            if (_root == null) return;
            var chosen = Files.SelectedItems.Cast<Line>().ToArray();
            var lines = Listed();
            Files.ItemsSource = lines;
            if (chosen.Length == 1) Files.SelectedItem = chosen[0];
            else if (chosen.Length > 1)
            {
                var visible = new HashSet<Line>(lines);
                Files.SelectRows(chosen.Where(visible.Contains));
            }
            _widths.ContentChanged();
        }

        // A folder's children do not change in a preview. Opening a neighbour needs no new sort.
        readonly Dictionary<Line[], int[]> _orders = new Dictionary<Line[], int[]>();

        List<Line> Listed()
        {
            var lines = new List<Line>(_root.Inside.Length);
            bool size = _sort.Key == "size", down = _sort.Descending;
            Add(_root);
            return lines;

            void Add(Line folder)
            {
                Line[] inside = folder.Inside;
                int[] order = null;
                if (!size && inside.Length > 1 && !_orders.TryGetValue(inside, out order))
                    _orders.Add(inside, order = Order(inside, _sort.Key, down));
                for (int i = 0; i < inside.Length; i++)
                {
                    int at = order != null ? order[i] : size && !down ? inside.Length - 1 - i : i;
                    var line = inside[at];
                    lines.Add(line);
                    if (line.Open) Add(line);
                }
            }
        }

        static int[] Order(Line[] lines, string key, bool down)
        {
            if (key == "files")
            {
                // Keep the original position on a tie, including in descending order.
                var counts = new int[lines.Length];
                for (int i = 0; i < counts.Length; i++)
                {
                    var entry = lines[i].Entry;
                    counts[i] = down ? entry.First - entry.End : entry.End - entry.First;
                }
                return ParallelSort.Order(counts.Length, (a, b) => counts[a] == counts[b] ? a - b : counts[a] - counts[b]);
            }
            var names = Array.ConvertAll(lines, line => line.Name);
            var by = Core.Organize.Organizer.LogicalComparer.Instance;
            return ParallelSort.Order(lines.Length, (a, b) =>
            {
                int c = down ? by.Compare(names[b], names[a]) : by.Compare(names[a], names[b]);
                return c != 0 ? c : a - b;
            }, least: 2048);
        }

        /// <summary>How much is marked, of how much and in how many folders.</summary>
        void Tell()
        {
            if (_preview == null) return;
            int folders = _root.Inside.Count(line => line.IsFolder);
            string size = Format.Bytes(_preview.Root.Bytes), count = folders > 0 ? ToolList.Count(folders, "folder", "folders") : ToolList.Count(_preview.Root.End, "file", "files");
            Says.Text = _readOnly ? string.Format(Words.Get("{0} in {1}"), size, count) :
                string.Format(Words.Get("{0} of {1} marked, {2}"), Format.Bytes(_picked.Bytes), size, count);
        }

        void Mark(Line line)
        {
            if (_readOnly || !line.IsFolder) return;
            bool on = line.Marked != true;
            // one of several that are selected stands for all of them
            var lines = Files.SelectedItems.Contains(line) ? Files.SelectedItems.Cast<Line>().Where(other => other.IsFolder).ToArray() : new[] { line };
            foreach (var siblings in lines.GroupBy(other => other.Parent))
                _picked.SetSiblings(siblings.Key.Entry, siblings.Select(other => (other.Entry, on)));
            foreach (var folder in Everything(_root)) ShowMarks(folder);
            _row.Wanted = _picked.Files > 0;
            Tell();
            Changed?.Invoke(_row);
        }

        void Toggle(Line line)
        {
            if (line == null || !line.IsFolder) return;
            if (line.Inside == null) Fill(line, _preview.Children(line.Entry));
            line.Open = !line.Open;
            line.Changed();
            ShowLines();
            Files.ScrollIntoView(line);
        }

        void Box_Click(object sender, RoutedEventArgs e) => Mark((Line)((FrameworkElement)sender).DataContext);

        void Files_KeyDown(object sender, KeyEventArgs e)
        {
            if (Files.SelectedItem is not Line line || Keyboard.Modifiers != ModifierKeys.None) return;
            var key = Reading.Along(e.Key);
            if (key == Key.Space) Mark(line);
            else if (key == Key.Enter || key == Key.Right && !line.Open || key == Key.Left && line.Open) Toggle(line);
            else if (key == Key.Left && line.Parent != _root)
            {
                Files.SelectedItem = line.Parent;
                Files.ScrollIntoView(line.Parent);
            }
            else return;
            e.Handled = true;
        }

        void Close_Click(object sender, RoutedEventArgs e) => Closed?.Invoke();

        void AsAdmin_Click(object sender, RoutedEventArgs e) => RightsWanted?.Invoke();

#if TESTS
        /// <summary>For a picture: all but the third and the fifth folder.</summary>
        internal async Task MarkSome()
        {
            while (_preview == null) await Task.Delay(10);
            var folders = _root.Inside.Where(line => line.IsFolder).ToArray();
            _picked.SetAll(true);
            _picked.SetSiblings(_root.Entry, folders.Where((line, i) => i is 2 or 4).Select(line => (line.Entry, false)));
            _row.Wanted = true;
            MarksChanged();
            Changed?.Invoke(_row);
        }
#endif
    }
}
