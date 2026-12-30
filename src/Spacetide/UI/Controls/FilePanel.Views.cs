using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>How a tab of Commander shows its folder.</summary>
    internal enum PanelView { Details, List, Tiles, Thumbnails, Large, Photos }

    // How the list looks, each tab for itself, and the folder tree beside it, each panel for itself.
    internal partial class FilePanel
    {
        internal static readonly (string Name, string Icon)[] Looks =
        {
            ("Details", "IcRows"), ("List", "IcList"), ("Tiles", "IcTiles"), ("Thumbnails", "IcSquares"), ("Large thumbnails", "IcGrid"), ("Photos", "ItemImages"),
        };

        PanelView _looks;
        FolderTree _tree;
        bool _treeOpen, _columnsOpen;

        ContextMenu ViewMenu()
        {
            Use();
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            AddViewAndSort(m);
            if (View == PanelView.Details) AddColumns(m.Sub(Words.Get("Columns"), "IcColumns"));
            m.Add(Words.Get("Folder tree"), () => TreeOpen = !TreeOpen, on: TreeOpen, tip: Words.Get("Shows the folders of this PC beside the list."));
            m.Add(Words.Get("Folder columns"), () => ColumnsOpen = !ColumnsOpen, on: ColumnsOpen, tip: Words.Get("Shows the folders above this one as columns over the list."));
            if (ColumnsOpen) Switch(Words.Get("Folders only"), Tab.FoldersOnly, on => { Tab.FoldersOnly = on; ShowColumns(again: true); });
            m.Line();
            m.Add(Words.Get("Filter by name"), () => Filter(Top.Box != _names), "IcFilter", on: Top.Box == _names);
            ColorChoices(m.Sub(Words.Get("Filter by color"), "IcFilter"));
            m.Add(Words.Get("Show hidden items"), () => ShowHidden(!ShowsHidden), on: ShowsHidden);
            Switch(Words.Get("Filter while typing"), Tab.Typing, on => Tab.Typing = on, Words.Get("Typing in a list filters it. When off, it jumps to the first name that matches."));
            m.Line();
            Switch(Words.Get("Color by file type"), Tab.Inks, on => { Tab.Inks = on; Relist(); });
            Switch(Words.Get("Size bars"), Tab.Bars, on => { Tab.Bars = on; Relist(); });
            Switch(Words.Get("Count folder sizes"), Tab.Counts, on => { Tab.Counts = on; CountsChanged(); },
                Words.Get("Counts folders that were not scanned, while you look at them."));
            m.Line();
            m.Add(Words.Get("Connect to a server…"), () => ServerDialog.Ask(_main, null, to => Open(to)), "IcCloud");
            m.Add(Words.Get("New window"), () => _main.OpenWindow(Folder), "IcRestore", tip: Words.Get("Opens this folder in one more SpaceTide window."));
            m.Add(Words.Get("Export this list to CSV…"), SaveList, "IcDownload", enabled: HasRows);
            m.Add(Words.Get("Print this list…"), PrintList, "IcFile", enabled: HasRows);
            return menu;

            void Switch(string text, bool on, Action<bool> set, string tip = null) => m.Add(text, () =>
            {
                set(!on);
                Moved?.Invoke(this);
            }, on: on, tip: tip);
        }

        int _colors;    // bits of Labels.Colors, including zero for items without a color. An empty set shows all.
        Dictionary<string, int> _folderColors;
        Button _colorButton;

        Button ColorButton()
        {
            if (_colorButton != null) return _colorButton;
            _colorButton = new Button { Style = V.StyleOf("HeadMenu"), ToolTip = Words.Get("Filter by color"), VerticalAlignment = VerticalAlignment.Center };
            ButtonMenu.Under(_colorButton, () =>
            {
                var menu = new ContextMenu();
                ColorChoices(new PageMenu(menu.Items));
                return menu;
            });
            ShowColors();
            return _colorButton;
        }

        void ColorChoices(PageMenu menu)
        {
            menu.Add(Words.Get("All"), () => FilterColors(0), on: _colors == 0);
            menu.Line();
            for (int i = 0; i < Labels.Colors.Length; i++)
            {
                int bit = 1 << i;
                string name = Words.Get(Labels.Colors[i]);
                var item = menu.Add(name, () => FilterColors(_colors ^ bit), on: (_colors & bit) != 0);
                if (i == 0) continue;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var dot = new System.Windows.Shapes.Ellipse { Width = 11, Height = 11, Margin = V.Space(right: 8) };
                dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Label" + i);
                row.Children.Add(dot);
                row.Children.Add(V.Text(name));
                item.Header = row;
                System.Windows.Automation.AutomationProperties.SetName(item, name);
            }
        }

        void ShowColors()
        {
            if (_colorButton == null) return;
            int count = 0, last = 0;
            for (int i = 0; i < Labels.Colors.Length; i++)
                if ((_colors & (1 << i)) != 0) { count++; last = i; }
            _colorButton.Content = count == 1 ? Words.Get(Labels.Colors[last]) : Words.Get("Color") + (count == 0 ? "" : ", " + count);
            _colorButton.SetResourceReference(TagProperty, "IcFilter");
        }

        void FilterColors(int colors)
        {
            if (_colors == colors) return;
            _colors = colors;
            if (Top.Box != _names) Filter(true);
            ShowColors();
            Refilter();
        }

        void ClearFilters()
        {
            bool colors = _colors != 0;
            _colors = 0;
            _folderColors = null;
            if (colors) ShowColors();
            if (_names.Text.Length > 0) _names.Text = "";
            else if (colors) Refilter();
        }

        /// <summary>Each tab remembers two views, one for folders and one for This PC.</summary>
        internal PanelView View
        {
            get => Folder == null && !Finds ? Tab.Places : Tab.View;
            set
            {
                if (Folder == null && !Finds) Tab.Places = value;
                else Tab.View = value;
                ShowView();
                Moved?.Invoke(this);
            }
        }

        /// <summary>The order of This PC, folders and searches is independent in each tab.</summary>
        (string Key, bool Descending) Sorting
        {
            get => Tab.For is { } sought ? (sought.Key, sought.Descending) : Folder == null ? (Tab.PlacesKey, Tab.PlacesDown) : (Tab.Key, Tab.Descending);
            set
            {
                if (Tab.For is { } sought) (sought.Key, sought.Descending) = value;
                else if (Folder == null) (Tab.PlacesKey, Tab.PlacesDown) = value;
                else (Tab.Key, Tab.Descending) = value;
            }
        }

        void Sort(string key, bool descending)
        {
            Sorting = (key, descending);
            _ = Fill(read: false);
            Moved?.Invoke(this);
        }

        /// <summary>The same choices in Options and on a right-click, even in views without column headings.</summary>
        internal void AddViewAndSort(PageMenu m)
        {
            var views = m.Sub(Words.Get("View"), Looks[(int)View].Icon);
            for (int i = 0; i < Looks.Length; i++)
            {
                var view = (PanelView)i;
                var choice = views.Add(Words.Get(Looks[i].Name), () => View = view, on: View == view);
                choice.Icon = V.Icon(Looks[i].Icon, 14, V.Res("Text2"));
                choice.Tag = "PanelView";
            }

            var orders = m.Sub(Words.Get("Sort by"), "IcBars");
            if (Finds) orders.Choice(Words.Get("Best match"), Sorting.Key == null, () => { _sort.Set(null, false); Sort(null, false); });
            // (of the drives and folders of This PC nothing says when they changed, or their type)
            _sort.AddChoices(orders, Finds ? new[] { NameColumn, SizeColumn, ChangedColumn, TypeColumn, _where } : Folder == null ? new[] { NameColumn, SizeColumn } : new[] { NameColumn, SizeColumn, ChangedColumn, TypeColumn });
        }

        /// <summary>The bars of size behind the rows; tiles have none.</summary>
        void CompareSizes() => _all?.Compare(_looks == PanelView.Details ? _shown : null);

        /// <summary>The list as this tab has it.</summary>
        internal void ShowView()
        {
            var view = View;
            GridColumns.SetNoHeads(Files, view != PanelView.Details);
            if (_looks == view) return;
            _looks = view;
            CompareSizes();
            var room = (Thickness)FindResource("RowPadding");
            var text = V.Text("A");
            text.Style = (Style)FindResource(typeof(TextBlock));
            text.Measure(new Size(100, 100));
            double line = Math.Ceiling(text.DesiredSize.Height), row = Math.Max(16, line) + room.Top + room.Bottom;
            bool keys = Files.IsKeyboardFocusWithin;
            if (keys) Files.Focus();   // (its rows are made anew)
            if (_looks == PanelView.Details) Files.Shape();
            else Files.Shape(_looks switch
            {
                PanelView.List => new Size(220, row), PanelView.Tiles => new Size(250, 2 * line + 18),
                PanelView.Thumbnails => new Size(124, 84 + 2 * line + 12), PanelView.Photos => new Size(130, 130), _ => new Size(232, 164 + 2 * line + 12),
            }, (DataTemplate)Resources[_looks == PanelView.List ? "NameCell" : _looks == PanelView.Tiles ? "FactTile" : _looks == PanelView.Photos ? "PhotoTile" : "PictureTile"], _looks == PanelView.Photos ? "PhotoItem" : "TileItem");
            V.ToTop(Files, Files.SelectedIndex, stay: true);
            if (keys) Files.KeysToRow(true);
        }

        /// <summary>The folder tree stands beside the list.</summary>
        internal bool TreeOpen
        {
            get => _treeOpen;
            set
            {
                if (_treeOpen == value) return;
                _treeOpen = value;
                if (value) ColumnsOpen = false;   // (one or the other)
                FitTree();
                ShowTree();
                Moved?.Invoke(this);
            }
        }

        /// <summary>The way to the folder stands as columns over the list, from the drives on.</summary>
        internal bool ColumnsOpen
        {
            get => _columnsOpen;
            set
            {
                if (_columnsOpen == value) return;
                _columnsOpen = value;
                if (value) TreeOpen = false;
                ShowColumns();
                Moved?.Invoke(this);
            }
        }

        const double LeastTree = 110, LeastBeside = 190;

        // Put in when it is wanted for the first time.  In a panel too narrow for both the list comes first.
        void FitTree()
        {
            bool shown = _treeOpen && (ActualWidth == 0 || ActualWidth >= LeastTree + LeastBeside);
            if (shown && _tree == null)
            {
                _tree = new FolderTree { MenuOf = path => MenuOfFolder(this, path) };
                _tree.Chosen += (path, tab) => Open(path, newTab: tab);
                var line = SectionMoves.Divider("commander", true, "sections", () =>
                {
                    Settings.Current.CommanderTree = Math.Round(Beside.ColumnDefinitions[0].ActualWidth);
                    Settings.Current.Save();
                }, () =>
                {
                    Settings.Current.CommanderTree = Settings.UsualTree;
                    Settings.Current.Save();
                    FitTree();
                });
                Grid.SetColumn(line, 1);
                Beside.Children.Add(_tree);
                Beside.Children.Add(line);
            }
            var columns = Beside.ColumnDefinitions;
            foreach (UIElement part in Beside.Children) if (part == _tree || part is GridSplitter) part.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            columns[0].MinWidth = shown ? LeastTree : 0;
            columns[0].Width = new GridLength(shown ? Math.Max(LeastTree, Math.Min(Settings.Current.CommanderTree, ActualWidth == 0 ? Settings.UsualTree : ActualWidth - LeastBeside)) : 0);
            columns[2].MinWidth = shown ? LeastBeside : 0;
        }

        internal void ShowTree(bool again = false)
        {
            if (_live && _treeOpen && _tree?.Visibility == Visibility.Visible) _tree.Show(Folder, ShowsHidden, again, _linux);
        }

#if TESTS
        internal FolderTree TreeForTest => _tree;
        internal ContextMenu ViewsForTest => ViewMenu();
#endif
    }
}
