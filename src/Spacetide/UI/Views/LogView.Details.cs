using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // What is known of the chosen entry: its facts, and its files, each read from the record as it comes into view.
    public partial class LogView
    {
        GridColumns _itemColumns;
        HeaderSort _itemSort;
        LogEntry _detailed;           // what the pane shows
        LogItems _items;
        int[] _itemOrder;             // null while they are listed as they were recorded
        LazyRows<LogItemRow> _itemRows;
        CancellationTokenSource _opening, _arranging;

        void PrepareDetails()
        {
            IEnumerable<string> Texts(Func<LogItemRow, string> text) => Enumerable.Range(0, Math.Min(100, _itemRows?.Count ?? 0)).Select(i => text(_itemRows[i]));
            _itemColumns = new GridColumns(Items, _source.Key + ".items")
                .Add(ItemName, "name", min: 130, max: 260, texts: () => Texts(r => r.Name), pad: 22 + 24)
                .Add(ItemNewName, "newname", min: 110, max: 240, texts: () => Texts(r => r.NewName))
                .Add(ItemSize, "size", min: 78, max: 120, texts: () => Texts(r => r.SizeText), semiBold: true)
                .Add(ItemBecame, "became", min: 90, max: 180, texts: () => Texts(r => r.Became))
                .Add(ItemFolder, "folder", min: 90).Add(ItemNewFolder, "newfolder", min: 90, max: 200, texts: () => Texts(r => r.NewFolder))
                .Fill(ItemFolder, ItemNewFolder, ItemName).GiveWay(ItemNewFolder, ItemFolder);
            _itemSort = new HeaderSort(Items, (key, descending) => ArrangeItems())
                .Column(ItemName, "name", descendingFirst: false).Column(ItemNewName, "newname", descendingFirst: false)
                .Column(ItemSize, "size", descendingFirst: true).Column(ItemBecame, "became", descendingFirst: false)
                .Column(ItemFolder, "folder", descendingFirst: false).Column(ItemNewFolder, "newfolder", descendingFirst: false);
            _itemColumns.Choose(_itemSort, ItemFolder, Usual);
            PathCopy.Keys(Items, () => FilesAt(Items.PickedPlaces()).Select(item => item.Path));
        }

        /// <summary>The columns that say something of this kind of action.</summary>
        bool Usual(GridViewColumn column)
        {
            var action = (_detailed as ActionSource.Entry)?.Action;
            bool renamed = action?.Run?.Kind == Core.Organize.OrganizeRun.RunKind.Rename, moved = action?.Run != null && !renamed;
            var removal = action?.Removal;
            return column == ItemNewName ? renamed : column == ItemNewFolder ? moved || removal?.Linked > 0 : column == ItemSize ? !renamed
                : column == ItemBecame ? removal != null && (removal.Restored > 0 || removal.Damaged > 0 || removal.Recycled > 0 && removal.Recycled < removal.Items || removal.Deleted > 0 && removal.Deleted < removal.Items)
                : true;
        }

        void CloseDetails_Click(object sender, RoutedEventArgs e) => Panes.SideOpen = false;

        /// <summary>When it was and how long it took, then what is particular to it.</summary>
        static IEnumerable<(string About, string Text, string Ink)> AllFacts(LogEntry entry)
        {
            yield return ("When", entry.When == default ? Words.Get("Date unavailable") : Format.FullDay(entry.When) + ", " + Format.Clock(entry.When, seconds: true), null);
            if (entry.Took is TimeSpan took) yield return ("Took", Format.Duration(took), "Text");
            foreach (var fact in entry.Facts()) yield return fact;
        }

        void ShowDetails()
        {
            if (!Panes.SideShown) { _detailed = null; CloseItems(); return; }
            var entry = Chosen1();
            if (entry == _detailed && entry != null) return;
            CloseItems();
            _detailed = entry;
            if (entry == null) { Facts.Children.Clear(); Facts.RowDefinitions.Clear(); }
            DetailIcon.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
            KindsOfFiles.Visibility = ItemArea.Visibility = Visibility.Collapsed;
            string said = entry?.Said;
            SaidArea.Visibility = string.IsNullOrEmpty(said) ? Visibility.Collapsed : Visibility.Visible;
            Said.Text = said;
            if (entry == null)
            {
                var chosen = ChosenEntries();
                DetailTitle.Text = chosen.Count == 0 ? Words.Get("Details") : _source.Count(chosen.Count) + (_source.Total(chosen) is string total ? ", " + total : "");
                return;
            }
            DetailIcon.Symbol = entry.Icon;
            DetailTitle.Text = (entry.Title + " " + entry.What).Trim() + (entry.Bytes > 0 ? "   " + Format.Bytes(entry.Bytes) : "");
            ShowFacts(entry);
            OpenItems(entry);
        }

        void ShowFacts(LogEntry entry)
        {
            Facts.Children.Clear();
            Facts.RowDefinitions.Clear();
            foreach (var (about, text, ink) in AllFacts(entry)) AddFact(Words.Get(about), text, ink);
        }

        TextBlock AddFact(string about, string text, string ink)
        {
            int row = Facts.RowDefinitions.Count;
            Facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = V.Text(about, brush: V.Res("Text2"));
            name.Margin = V.Space(right: 18, bottom: 5);
            var value = V.Text(text);
            value.SetResourceReference(TextBlock.ForegroundProperty, Visuals.OfWords(ink) ?? "Text");
            value.TextWrapping = TextWrapping.Wrap;
            value.Margin = V.Space(bottom: 5);
            foreach (var (part, column) in new[] { (name, 0), (value, 1) })
            {
                Grid.SetRow(part, row);
                Grid.SetColumn(part, column);
                Facts.Children.Add(part);
            }
            return value;
        }

        void CloseItems()
        {
            _opening?.Cancel();
            _arranging?.Cancel();
            Items.ItemsSource = null;
            _itemRows?.LetGo();
            _itemRows = null;
            _items?.Dispose();
            (_items, _itemOrder) = (null, null);
        }

        async void OpenItems(LogEntry entry)
        {
            var stop = (_opening = new CancellationTokenSource()).Token;
            LogItems items = null;
            try
            {
                items = await Task.Run(() => entry.OpenItems(stop));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                if (!stop.IsCancellationRequested) AddFact(Words.Get("Files"), ex.Message, "Warning");
            }
            if (items == null) return;
            if (stop.IsCancellationRequested) { items.Dispose(); return; }
            _items = items;
            ShowKinds();
            // from the largest on; a rename, which has no sizes, by its names
            _itemColumns.ApplyChoice();
            bool bySize = items.Sized && Usual(ItemSize);
            _itemSort.Set(bySize ? "size" : "name", bySize);
            ItemFolder.Header = Words.Get(entry is ActionSource.Entry { Action: { Removal: { Recovered: > 0 } } } ? "Restored to" : Usual(ItemNewName) ? "Folder" : "Original folder");
            ItemNewFolder.Header = Words.Get(entry is ActionSource.Entry { Action: { Removal: not null } } ? "Kept copy in" : "New folder");
            _itemSort.UpdateHeaders();
            ItemArea.Visibility = Visibility.Visible;
            ArrangeItems();
            if (entry is ActionSource.Entry { Action: { Removal: { Recycled: > 0 } run } } action && run.Restored < run.Recycled) LookInBin(action, stop);
        }

        async void ArrangeItems()
        {
            var items = _items;
            if (items == null) return;
            _arranging?.Cancel();
            var stop = (_arranging = new CancellationTokenSource()).Token;
            string key = _itemSort.Key;
            bool descending = _itemSort.Descending;
            int[] order = null;
            try
            {
                if (key != null)
                    order = await Task.Run(() => items.Order(key switch
                    {
                        "size" => null,
                        "newname" => item => FileTree.NameIn(item.Other),
                        "folder" => item => FileTree.FolderOf(item.Path),
                        "newfolder" => item => FileTree.FolderOf(item.Other),
                        "became" => item => items.IsBack(item) ? "" : item.Action,
                        _ => item => FileTree.NameIn(item.Path),
                    }, descending, stop));
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }   // another entry was chosen meanwhile
            if (stop.IsCancellationRequested || items != _items || key != _itemSort.Key || descending != _itemSort.Descending) return;
            var before = _itemRows;
            _itemOrder = order;
            long largest = Usual(ItemSize) ? items.Largest : long.MaxValue;
            _itemRows = new LazyRows<LogItemRow>(items.Count, place =>
            {
                var item = items[order?[place] ?? place];
                return new LogItemRow(item, items.IsBack(item), largest, place);
            }, row => row.Place);
            Items.ItemsSource = _itemRows;
            before?.LetGo();
            _itemColumns.ContentChanged();
        }

        /// <summary>How much of it was of each kind of file, as one bar.</summary>
        void ShowKinds()
        {
            KindsOfFiles.Children.Clear();
            KindsOfFiles.ColumnDefinitions.Clear();
            bool sized = _items.Sized && Usual(ItemSize);
            double Amount(int kind) => sized ? _items.KindBytes[kind] : _items.KindCount[kind];
            var kinds = Enumerable.Range(0, _items.KindCount.Length).Where(kind => Amount(kind) > 0).OrderByDescending(Amount).ToArray();
            double all = kinds.Sum(Amount);
            KindsOfFiles.Visibility = kinds.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            foreach (int kind in kinds)
            {
                string name = Words.Get(kind == (int)FileCategory.Folder ? "Folders" : FileTypes.ShortName((FileCategory)kind));
                var part = new Border
                {
                    Margin = new Thickness(0, 0, kind == kinds[kinds.Length - 1] ? 0 : 1, 0), Background = Visuals.CategoryBrush((FileCategory)kind),
                    ToolTip = name + ": " + ToolList.Count(_items.KindCount[kind], "item", "items") + (sized ? ", " + Format.Bytes(_items.KindBytes[kind]) : ""),
                };
                AutomationProperties.SetName(part, (string)part.ToolTip);
                Grid.SetColumn(part, KindsOfFiles.ColumnDefinitions.Count);
                KindsOfFiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.004, Amount(kind) / all), GridUnitType.Star) });
                KindsOfFiles.Children.Add(part);
            }
        }

        // ------------------------------------------------------------------ its files

        // A displayed path is only good for a command while the record still says the same thing.
        IEnumerable<LogItems.Item> FilesAt(IEnumerable<int> places)
        {
            int previous = -1;
            foreach (int place in places)
            {
                if (_itemRows == null || (uint)place >= (uint)_itemRows.Count) continue;
                int index = _itemOrder?[place] ?? place;
                var item = _items.ReadAt(index, previous);
                previous = index;
                var row = _itemRows.Made(place);
                if (item.Path.Length != 0 && (row == null || row.Path == item.Path && row.Other == item.Other))
                    yield return item;
            }
        }

        void Items_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(Items, (DependencyObject)e.OriginalSource) is RangeItem { Content: LogItemRow row }
                && _itemRows?.Made(row.Place) == row && FilesAt(new[] { row.Place }).Any())
                Actions.ShowInExplorer(row.Path, row.Other);
        }

#if TESTS
        Task _placesAsked = Task.CompletedTask;
#endif

        void Items_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var rows = FilesAt(Items.PickedPlaces().Take(10_000)).ToList();
            var menu = Items.ContextMenu;
            menu.Items.Clear();
            if (rows.Count == 0)
            {
                if (e != null) e.Handled = true;
                return;
            }
            var row = rows[0];
            bool one = rows.Count == 1, other = rows.All(r => r.Other.Length > 0), kept = (_detailed as ActionSource.Entry)?.Action.Removal != null;
            var add = new PageMenu(menu.Items);
            // File Explorer opens on the folder with the file picked, or on the folder alone once the file is gone; where that has
            // gone too the line turns grey, as soon as the drive or share has answered
            async Task Place(string words, string path)
            {
                var item = add.Add(words, () => Actions.ShowInExplorer(path), "IcFolderOpen", enabled: one);
                if (one && !await Task.Run(() => File.Exists(path) || Directory.Exists(FileTree.Above(path) ?? path))) item.IsEnabled = false;
            }
            var asked = Place(Words.Get(other ? "Open original folder" : "Open folder"), row.Path);
            if (other) asked = Task.WhenAll(asked, Place(Words.Get(kept ? "Open kept file folder" : "Open destination folder"), row.Other));
#if TESTS
            _placesAsked = asked;
#endif
            add.Line();
            add.Add(Words.Get(other ? "Copy original path" : "Copy path"), () => Actions.CopyPath(string.Join(Environment.NewLine, rows.Select(r => r.Path)), _main), "IcCopy");
            if (other) add.Add(Words.Get(kept ? "Copy kept file path" : "Copy destination path"), () => Actions.CopyPath(string.Join(Environment.NewLine, rows.Select(r => r.Other)), _main), "IcCopy");
            PathCopy.AddIgnore(menu, () => rows.Select(r => r.Path), title: Words.Get(other ? "Add original path to ignore list" : "Add to ignore list"));
            if (other) PathCopy.AddIgnore(menu, () => rows.Select(r => r.Other), title: Words.Get(kept ? "Add kept file to ignore list" : "Add destination to ignore list"));
        }

        async void CopyPaths_Click(object sender, RoutedEventArgs e)
        {
            if (Chosen1() is not LogEntry entry) return;
            try
            {
                string paths = await Task.Run(() =>
                {
                    using var items = entry.OpenItems(CancellationToken.None);
                    return items == null ? null : PathCopy.Format(Enumerable.Range(0, items.Count).Select(i => items.ReadAt(i, i - 1).Path), PathCopy.Form.Full);
                });
                if (!string.IsNullOrEmpty(paths)) Actions.CopyPath(paths, _main);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { _main.Toast(ex.Message, kind: NoteKind.Problem); }
        }
    }
}
