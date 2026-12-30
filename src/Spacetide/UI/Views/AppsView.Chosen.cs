using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The chosen app: what is known of it, its folder, its uninstaller, and what that left behind.
    public partial class AppsView
    {
        Viewbox _cardSign;

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_syncing && ReferenceEquals(e.OriginalSource, List)) Take(List.SelectedItem as AppRow);
        }

        void Take(AppRow row)
        {
            _chosen = row;
            ShowChosen();
        }

        /// <summary>What an uninstall left is shown while no app is chosen: it is back when the details of one are closed.</summary>
        bool ShowsLeft => Left.App != null && _chosen == null;

        void Choose(AppRow row)
        {
            if (row == null || !List.Items.Contains(row)) return;
            List.SelectedItem = row;
            V.ToTop(List, List.SelectedIndex, stay: true);
        }

        /// <summary>From elsewhere: the one app these belong to, told by a shortcut to it too, else the apps in these locations.</summary>
        internal async Task ShowAppsAt(string[] items, string locations)
        {
            if (AppState.I.AppsLoading is { IsCompleted: false } reading) await reading;
            if (_apps != AppState.I.Apps) Rebuild();
            var paths = await Task.Run(() => Array.ConvertAll(items, item => Shortcut.Is(item) ? Shortcut.TargetOf(item) ?? item : item));
            // (of an app inside the folder of another, the inner one)
            AppRow Of(string path) => _all.SelectMany(row => new[] { (row, folder: row.Folder), (row, folder: row.App.DiskFolder) })
                .Where(at => !string.IsNullOrEmpty(at.folder) && ScanSet.Contains(at.folder, path)).OrderByDescending(at => at.folder.Length).FirstOrDefault().row;
            var app = Of(paths[0]);
            if (app != null && paths.Any(path => Of(path) != app)) app = null;
            Search.Text = "";
            KindAll.IsChecked = true;
            Locations.SetTarget(app == null ? locations : null);
            Choose(app);
        }

        /// <summary>The app a file or folder of the map belongs to.</summary>
        AppRow RowAt(int node) => _inventory?.Containing(node) is InstalledApp app ? _all.FirstOrDefault(row => row.App == app) : null;

        void CloseChosen_Click(object sender, RoutedEventArgs e) => List.UnselectAll();

        void PanesChanged() => ShowChosen();

        /// <summary>The details stand under the map, and what an uninstall left in their place; without room at the right that takes
        /// the place of the list.</summary>
        void ShowChosen()
        {
            bool side = Panes.SideShown, left = ShowsLeft;
            if (left == (OverList.Child == null) || side == (OverList.Child != null)) Host(left && !side);
            OverList.Visibility = left && !side ? Visibility.Visible : Visibility.Collapsed;
            Listing.Visibility = left && !side ? Visibility.Hidden : Visibility.Visible;
            Left.Visibility = left ? Visibility.Visible : Visibility.Collapsed;
            Chosen.Visibility = _chosen != null && !left && _details ? Visibility.Visible : Visibility.Collapsed;
            BelowPane.Visibility = Chosen.Visibility == Visibility.Visible || left && side ? Visibility.Visible : Visibility.Collapsed;
            Map.Choose(_chosen?.InScan == true ? _chosen.App.Node : -1);
            if (Chosen.Visibility == Visibility.Visible)
            {
                ChosenSign.Content = _chosen;
                ChosenName.Text = _chosen.Name;
                ChosenName.ToolTip = _chosen.Name;
                ChosenSize.Text = _chosen.SizeText;
                ChosenSize.ToolTip = _chosen.SizeTip;
                ChosenShare.Text = _chosen.SizeNote.Length > 0 ? _chosen.SizeNote : ShareOfDrive(_chosen);
                ChosenShare.ToolTip = _chosen.SizeNote.Length > 0 ? _chosen.SizeTip : null;
                ChosenKind.Text = Words.Alone(_chosen.App.IsGame ? string.Format(Words.Get("game from {0}"), _chosen.App.Store) : _chosen.App.IsStore ? Words.Get("app from the Microsoft Store") : Words.Get(_chosen.App.Source));
                ShowFacts();
            }
            ShowStrip();
        }

        void Host(bool overList)
        {
            if (overList == (OverList.Child == Left)) return;
            if (overList)
            {
                Below.Children.Remove(Left);
                OverList.Child = Left;
            }
            else
            {
                OverList.Child = null;
                Below.Children.Add(Left);
            }
            Left.MaxHeight = overList ? double.PositiveInfinity : 330;
        }

        /// <summary>"9.3% of C:\": of the drive or folder that was scanned.</summary>
        string ShareOfDrive(AppRow row)
        {
            if (!row.Measured || row.Bytes <= 0) return "";
            int top = row.App.Node;
            while (top != _tree.Root && !(_tree.IsSet && _tree.Parent[top] == _tree.Root)) top = _tree.Parent[top];
            return _tree.Alloc[top] <= 0 ? "" : string.Format(Words.Get("{0} of {1}"), Format.Percent(row.Bytes / (double)_tree.Alloc[top]), _tree.GetPath(top));
        }

        // ---- what is known of it: in two columns where they have room

        (string Name, string Value, bool Path)[] _facts = Array.Empty<(string, string, bool)>();

        void ShowFacts()
        {
            var row = _chosen;
            _facts = new[]
            {
                (Words.Get("Publisher"), row.App.Publisher, false), (Words.Get("Version"), row.Version, false), (Words.Get("Installed"), row.Installed, false),
                (Words.Get("Last change"), Format.Date(row.Modified), false), (Words.Get("Location"), row.Folder, true),
            };
            for (int i = 0; i < _facts.Length; i++)
                if (string.IsNullOrEmpty(_facts[i].Value)) _facts[i].Value = Words.Get(i == 4 ? "Windows has no install location for this app." : "unknown");
            Facts.Children.Clear();
            LayFacts();
        }

        void LayFacts()
        {
            if (_facts.Length == 0) return;
            bool wide = Facts.ActualWidth == 0 || Facts.ActualWidth >= 480;
            if (Facts.Children.Count > 0 && wide == (Facts.ColumnDefinitions.Count > 2)) return;
            Facts.Children.Clear();
            Facts.ColumnDefinitions.Clear();
            Facts.RowDefinitions.Clear();
            for (int i = 0; i < (wide ? 2 : 1); i++)
            {
                Facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 92 });
                Facts.ColumnDefinitions.Add(new ColumnDefinition());
            }
            for (int i = 0; i < _facts.Length; i++)
            {
                var (name, value, path) = _facts[i];
                int at = wide && i < 4 ? i / 2 : wide ? 2 : i, column = wide && i < 4 && i % 2 == 1 ? 2 : 0;
                while (Facts.RowDefinitions.Count <= at) Facts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                var label = V.Text(name, brush: V.Res("Text2"));
                label.Margin = V.Space(right: 12);
                var text = V.Text(value);
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.ToolTip = value;
                text.Margin = V.Space(right: 12);
                if (path) text.FlowDirection = FlowDirection.LeftToRight;
                foreach (var part in new[] { label, text })
                {
                    part.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetRow(part, at);
                    Grid.SetColumn(part, part == label ? column : column + 1);
                    Facts.Children.Add(part);
                }
                if (wide && path) Grid.SetColumnSpan(text, 3);
            }
        }

        // ---- the strip

        void ShowStrip()
        {
            bool left = ShowsLeft, any = left || _chosen != null;
            InExplore.Visibility = InFileExplorer.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            if (left) Card.Show(ItemSymbol.Sign("IcBroom", "Text2"), Words.Get("Nothing is deleted until you choose it"), null);
            else if (_chosen == null) ShowMeasured();
            else
            {
                _cardSign ??= new Viewbox { Child = new ContentPresenter { ContentTemplate = (DataTemplate)FindResource("AppSign") } };
                ((ContentPresenter)_cardSign.Child).Content = _chosen;
                Card.ShowOwn(_cardSign, _chosen.Name, HowShortly(_chosen.App), _chosen.SizeText.Length > 0 ? new Fact(_chosen.SizeText, Words.Get("On disk")) : null);
            }
            var words = new TextBlock { Style = V.StyleOf("OwnInk"), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 };
            words.Text = left ? Left.ActionLabel : _chosen == null ? Words.Get("Uninstall…") : string.Format(Words.Get("Uninstall {0}…"), _chosen.Name);
            Act.Content = words;
            Act.IsEnabled = left ? Left.CanAct : _chosen?.CanUninstall == true;
            Act.ToolTip = left ? null : _chosen == null ? Words.Get("Choose an app first") : _chosen.UninstallTip ?? (_chosen.Name.Length > 28 ? words.Text : null);
            InExplore.IsEnabled = left ? NodeOf(Left.Folder) >= 0 : _chosen?.InScan == true;
            InExplore.ToolTip = InExplore.IsEnabled || !any ? null : Words.Get("This folder is not in a scan yet.");
            InFileExplorer.IsEnabled = left || _chosen?.HasFolder == true;
            InFileExplorer.ToolTip = left ? null : _chosen?.FolderTip;
        }

        /// <summary>With no app chosen: how much of the list is measured, where the pane does not say the same.</summary>
        void ShowMeasured()
        {
            int counted = _all.Count(row => row.Measured);
            if (_all.Count == 0 || NoMap.Visibility == Visibility.Visible && Panes.SideShown) Card.Say(null);
            else if (counted == 0) Card.Say(Words.Get("No sizes measured yet"));
            else Card.Say(string.Format(Words.Get("{0} of {1} measured"), counted.ToString("N0"), _all.Count.ToString("N0")), new Fact(Format.Bytes(_measured), Words.Get("On disk")));
            Card.ToolTip = _all.Count == 0 ? null : Words.Get("Each folder is counted once, also one that several apps use. A size with ~ is what the installer reported.");
        }

        static string HowShortly(InstalledApp app) =>
            !app.CanUninstall ? app.NoRemove ? Words.Get("Windows does not allow removing it") : Words.Get("This app has no uninstaller") :
            app.IsStore ? Words.Get("This removes it with the data it keeps") :
            app.UninstallInLauncher ? string.Format(Words.Get("Opens {0}, where you can uninstall it"), app.Launcher) :
            app.UninstalledBy.Length > 0 ? string.Format(Words.Get("This starts {0}'s uninstaller"), app.UninstalledBy) :
            Words.Get("This starts the app's own uninstaller");

        static int NodeOf(string path) => AppState.I.Tree?.FindByPath(path) ?? -1;

        void Act_Click(object sender, RoutedEventArgs e)
        {
            if (ShowsLeft) AddLeftToDelete();
            else Uninstall(_chosen);
        }

        void InExplore_Click(object sender, RoutedEventArgs e)
        {
            if (ShowsLeft) Actions.ShowInExplore(NodeOf(Left.Folder));
            else ShowFolder(_chosen);
        }

        void InFileExplorer_Click(object sender, RoutedEventArgs e) => Actions.OpenFolder(ShowsLeft ? Left.Folder : _chosen.Folder);

        // ---- the mouse, the keys and the menu of a row

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && ListSelection.ItemAt(List, e)?.Content is AppRow row) Open(row);
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is GridViewColumnHeader || !(List.SelectedItem is AppRow row)) return;
            if (e.Key == Key.Enter) Open(row);
            else if (e.Key == Key.Delete) { if (row.CanUninstall && !e.Held()) Uninstall(row); }
            else if (e.Key == Key.Escape) List.UnselectAll();
            else return;
            e.Handled = true;
        }

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (e.Handled) return;   // (over the headers: their columns)
            if (ToolList.PickRowAt(List, e) && List.SelectedItem is AppRow row) List.ContextMenu = RowMenu(row);
            else e.Handled = true;
        }

        ContextMenu RowMenu(AppRow row)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            items.Add(Words.Get("Uninstall…"), () => Uninstall(row), "IcApps", keys: "Del", tip: row.UninstallTip, enabled: row.CanUninstall).FontWeight = FontWeights.SemiBold;
            if (!row.HasFolder) return menu;
            items.Line();
            if (row.InScan) items.Add(Words.Get("Show in Disk usage"), () => ShowFolder(row), "IcTreemap");
            ItemMenu.AddOpening(items, _main, row.Folder, true);
            items.Line();
            PathCopy.Add(menu, this, () => new[] { row.Folder });
            Pins.AddTo(items, _main, row.Folder);
            items.Line();
            items.Add(Words.Get("Properties"), () => Actions.ShowProperties(row.Folder), "IcInfo");
            return menu;
        }

        void Open(AppRow row)
        {
            if (row.InScan) ShowFolder(row);
            else if (row.HasFolder) Actions.OpenFolder(row.Folder);
        }

        /// <summary>The folder in Explore: in the scan on show when that holds it, else in the one read for this page.</summary>
        void ShowFolder(AppRow row)
        {
            int node = _tree == AppState.I.Tree ? row.App.Node : NodeOf(row.Folder);
            if (node < 0)
            {
                AppState.I.SetTree(_tree);
                node = row.App.Node;
            }
            Actions.ShowInExplore(node);
        }

        // ---- uninstalling

        void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is AppRow row) Uninstall(row);
        }

        void Uninstall(AppRow row) => Actions.Uninstall(_main, row.App, row.Bytes);

        /// <summary>An app is gone and its folder is still there: what is in it, to choose what goes.</summary>
        internal void ShowLeft(InstalledApp app, string folder, long before)
        {
            List.UnselectAll();
            Left.Show(app, folder, before);
            ShowChosen();
        }

        async void AddLeftToDelete()
        {
            string[] paths = Left.Marked;
            var list = _main.DeletionForSelection();
            _main.ShowView("delete");
            await list.AddPaths(paths);
        }
    }
}
