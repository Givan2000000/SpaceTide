using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The way to a folder as columns, from the drives on: in each the folders and files of one level, with the one the way goes through chosen, and at the end what is inside the folder itself.
    /// A click on another opens it.  Only names are kept, and a column that stays on the way is not read again.
    /// </summary>
    internal partial class FolderColumns : UserControl
    {
        internal sealed class Column : INotifyPropertyChanged
        {
            internal string Folder;      // null: the drives
            internal string[] Paths;     // shortcuts in the first column
            internal WslMount[] Linux;
            internal string[] Names;     // the folders, and after them the files
            internal int Folders;
            internal bool Files;         // they are listed too
            int _at = -1;
            LazyRows<Step> _steps;
            public LazyRows<Step> Steps
            {
                get
                {
                    if (_steps != null) return _steps;
                    _steps = new LazyRows<Step>(Names.Length, at => new Step(this, at), step => step.At);
                    if (Linux is { Length: > 0 }) System.Windows.Data.CollectionViewSource.GetDefaultView(_steps).GroupDescriptions
                        .Add(new System.Windows.Data.PropertyGroupDescription(nameof(Step.Category)));
                    return _steps;
                }
            }
            public string Name => FilePanel.NameOf(Folder);
            public int At
            {
                get => _at;
                set
                {
                    if (_at == value) return;
                    _at = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(At)));
                }
            }
            internal bool Has(string name) => Array.Exists(Names, one => string.Equals(one, name, StringComparison.OrdinalIgnoreCase));
            internal string PathAt(int at) => at < 0 || at >= Names.Length ? null : Paths != null ? Paths[at] : Core.FileTree.Join(Folder, Names[at]);
            internal int Find(string path) => path == null ? -1 : Array.FindIndex(Paths ?? Names, name => string.Equals(name, Paths != null ? path : Core.FileTree.NameIn(path), StringComparison.OrdinalIgnoreCase));
            public event PropertyChangedEventHandler PropertyChanged;
        }

        /// <summary>A row of a column.</summary>
        internal sealed class Step
        {
            readonly Column _in;
            internal readonly int At;
            internal Step(Column column, int at) => (_in, At) = (column, at);
            internal bool IsFolder => At < _in.Folders;
            internal string Path => _in.PathAt(At);
            public string Name => _in.Names[At];
            public string Category => _in.Linux != null && At >= _in.Names.Length - _in.Linux.Length ? Words.Get("Linux (WSL)") : "";
            public string Hint => _in.Paths?[At];
            public ItemSymbol Symbol => ItemSymbol.ForPath(Path, IsFolder);
            public override string ToString() => Name;
        }

        readonly ObservableCollection<Column> _columns = new ObservableCollection<Column>();
        CancellationTokenSource _reading;
        bool _showHidden, _openedOnPress;
        internal WslMount[] Linux = Array.Empty<WslMount>();

        /// <summary>One in them was clicked: its path, and whether it is a folder.</summary>
        internal event Action<string, bool> Chosen;

        /// <summary>A file in them was clicked twice.</summary>
        internal event Action<string> Opened;

        /// <summary>The menu of a row, or without one of the room under the rows of a column.</summary>
        internal Func<Step, Column, ContextMenu> MenuOf;

        string _marked;

        /// <summary>The file that is picked in the list is marked in the column of its folder too.</summary>
        internal void Mark(string file)
        {
            if (_marked == file) return;
            _marked = file;
            if (_columns.Count == 0 || _columns[_columns.Count - 1] is not { } last || last.Folder == null || last.At >= 0 && last.At < last.Folders) return;
            last.At = MarkedIn(last);
            if (V.All<ListBox>(this).LastOrDefault() is { } list && list.DataContext == last) Stand(list, last);
        }

        int MarkedIn(Column last) => _marked != null && last.Folder != null && PlaceFinder.SamePath(Core.FileTree.FolderOf(_marked), last.Folder) ? last.Find(_marked) : -1;

        // (the arrow keys choose another without opening it)
        static void Stand(ListBox list, Column column)
        {
            if (list.SelectedIndex != column.At) list.SetCurrentValue(Selector.SelectedIndexProperty, column.At);
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        }

        internal FolderColumns()
        {
            InitializeComponent();
            Row.ItemsSource = _columns;
            PreviewMouseLeftButtonDown += (s, e) => _openedOnPress = false;   // a release can land outside the columns
            Unloaded += (s, e) => _reading?.Cancel();
            Scroll.SizeChanged += (s, e) => Scroll.ScrollToRightEnd();
        }

        /// <param name="again">What is shown already is read again too.</param>
        /// <param name="renew">What is in the folder itself is read again.</param>
        internal async void Show(string folder, bool hidden, bool foldersOnly, bool again = false, bool renew = false)
        {
            _reading?.Cancel();
            using var stop = _reading = new CancellationTokenSource();
            // the way from the drives down: each column's folder, and what is chosen in it
            var way = new List<(string Folder, string Next)>();
            var linux = Linux;
            string above = null;
            foreach (string at in FolderContents.PanelPath(folder, linux))
            {
                way.Add((above, at));
                above = at;
            }
            way.Add((above, null));   // (and what is inside it, to go on from there)
            var before = _columns.ToList();
            var had = again || _showHidden != hidden ? new List<Column>() : renew ? before.Where(column => !Is(column.Folder, folder)).ToList() : before;
            bool files = !foldersOnly;
            Column[] found;
            try
            {
                var token = stop.Token;
                found = await Task.Factory.StartNew(() => way.Select(level =>
                    had.Find(column => column.Files == files && Is(column.Folder, level.Folder) && (level.Folder != null || column.Linux == linux))
                    ?? Read(level.Folder, hidden, files, linux, token)).ToArray(),
                    token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            catch (OperationCanceledException) { return; }
            finally { if (_reading == stop) _reading = null; }
            if (stop.IsCancellationRequested) return;
            _showHidden = hidden;
            if (folder != null && found[found.Length - 1].Names.Length == 0) Array.Resize(ref found, found.Length - 1);
            // (one that says the same as before stays, and one with other files stays where it was scrolled to)
            var places = new Dictionary<Column, double>();
            for (int i = 0; i < found.Length && i < before.Count; i++)
                if (found[i] != before[i] && Is(found[i].Folder, before[i].Folder))
                    if (found[i].Folders == before[i].Folders && found[i].Files == before[i].Files && found[i].Linux == before[i].Linux &&
                        found[i].Names.SequenceEqual(before[i].Names) && (found[i].Paths == null || found[i].Paths.SequenceEqual(before[i].Paths))) found[i] = before[i];
                    else if (ScrollOf(before[i]) is { VerticalOffset: > 0 } at) places[found[i]] = at.VerticalOffset;
            for (int i = 0; i < found.Length; i++)
            {
                if (i >= _columns.Count) _columns.Add(found[i]);
                else if (_columns[i] != found[i]) _columns[i] = found[i];
                found[i].At = way[i].Next is { } next ? found[i].Find(next) : MarkedIn(found[i]);
            }
            while (_columns.Count > found.Length) _columns.RemoveAt(_columns.Count - 1);
            Scroll.UpdateLayout();
            foreach (var one in places) ScrollOf(one.Key)?.ScrollToVerticalOffset(one.Value);
            foreach (var list in V.All<ListBox>(this))
            {
                if (list.DataContext is Column column) Stand(list, column);
            }
            Scroll.ScrollToRightEnd();
        }

        static bool Is(string folder, string other) => folder == null ? other == null : other != null && PlaceFinder.SamePath(folder, other);

        ScrollViewer ScrollOf(Column column) => V.All<ListBox>(this).FirstOrDefault(list => list.DataContext == column) is { } shown ? GridColumns.ScrollOf(shown) : null;

        static Column Read(string folder, bool hidden, bool files, WslMount[] linux, CancellationToken token)
        {
            FolderContents all = null;
            try { all = folder == null ? FolderContents.Drives(new string[0]) : new FolderContents(folder, token); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // (one above may be closed to us: the way through it is still there)
            token.ThrowIfCancellationRequested();
            var column = new Column { Folder = folder, Names = Array.Empty<string>(), Files = files };
            if (all == null) return column;
            var listed = all.Folders(hidden, token, files);
            column.Names = Array.ConvertAll(listed, all.Name);
            column.Folders = listed.TakeWhile(all.IsFolder).Count();
            if (folder == null)
            {
                column.Paths = Array.ConvertAll(listed, all.Path);
                column.Linux = linux;
                if (linux.Length > 0)
                {
                    column.Paths = column.Paths.Concat(linux.Select(m => m.Path)).ToArray();
                    column.Names = column.Names.Concat(linux.Select(m => m.Name)).ToArray();
                    column.Folders += linux.Length;
                }
            }
            return column;
        }

        void Column_Loaded(object sender, RoutedEventArgs e)
        {
            var list = (ListBox)sender;
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        }

        // (a column that shows its chosen folder scrolls itself alone: what is to be seen of them all is the end of the way)
        void Column_Asks(object sender, RequestBringIntoViewEventArgs e) => e.Handled = !((ListBox)sender).IsKeyboardFocusWithin;

        /// <summary>The folder under this part of a column, and its row.</summary>
        internal string PathAt(DependencyObject part, out ListBoxItem row) => StepAt(part, out row) is { IsFolder: true } step ? step.Path : null;

        Step StepAt(object source, out ListBoxItem row)
        {
            var part = source as DependencyObject;
            while (part != null && part != this && part is not ListBoxItem) part = FileDrag.Above(part);
            return (row = part as ListBoxItem)?.Content as Step;
        }

        void Column_Click(object sender, MouseButtonEventArgs e)
        {
            // The second press already opened the file. Selecting it on release would
            // navigate back to the containing folder just as an archive opens.
            if (_openedOnPress) { _openedOnPress = false; return; }
            if (StepAt(e.OriginalSource, out _) is { } step) Chosen?.Invoke(step.Path, step.IsFolder);
        }

        void Column_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || StepAt(e.OriginalSource, out _) is not { IsFolder: false } step) return;
            _openedOnPress = true;
            Opened?.Invoke(step.Path);
        }

        void Column_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var list = (ListBox)sender;
            if (list.DataContext is Column column && MenuOf?.Invoke(e.CursorTop < 0 ? list.SelectedItem as Step : StepAt(e.OriginalSource, out _), column) is { Items: { Count: > 0 } } menu) list.ContextMenu = menu;
            else e.Handled = true;
        }

        void Column_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || StepAt(e.OriginalSource, out _) is not { } step) return;
            e.Handled = true;
            if (step.IsFolder) Chosen?.Invoke(step.Path, true);
            else Opened?.Invoke(step.Path);
        }
    }
}
