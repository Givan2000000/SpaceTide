using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using Spacetide.Core.Scanning;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        // (Commander looks at them when its page is shown again)
        void AddCommander(Panel page)
        {
            page.Children.Add(Section("Panels",
                Row("Dragging between panels", "Ctrl always copies, Shift always moves.", Choice("panel-drop", S.CommanderDrop, v => S.CommanderDrop = v,
                    (Words.Get("Ask each time"), DropWay.Ask), (Words.Get("Always copy"), DropWay.Copy), (Words.Get("Always move"), DropWay.Move))),
                Row("Preview", "Shows a preview and the details of the selected file.", Toggle(!S.CommanderDetailsOff, v =>
                {
                    S.CommanderDetailsOff = !v;
                    if (v) S.CommanderDetails = true;
                }))));
            page.Children.Add(Section("Files and folders",
                Row("Open folders with", "With a single click, hold Ctrl to select a folder instead.", Choice("open-folders", S.CommanderOneClick, v => S.CommanderOneClick = v,
                    (Words.Get("Double-click"), false), (Words.Get("Single click"), true)))));
            page.Children.Add(Section("New panels",
                Row("New panels open", null, Choice("new-panel", S.CommanderSame, v => S.CommanderSame = v, (Words.Get("This PC"), false), (Words.Get("Same folder"), true))),
                Row("Folders", null, PanelAppearance(false)),
                Row("This PC", null, PanelAppearance(true)),
                Row("Layout", null, Choice("folder-navigation", S.CommanderNavigation, v => S.CommanderNavigation = v,
                    (Words.Get("None"), PanelNavigation.None), (Words.Get("Folder tree"), PanelNavigation.Tree), (Words.Get("Folder columns"), PanelNavigation.Columns))),
                Row("Folder columns", null, Choice("folder-columns", S.CommanderFoldersOnly, v => S.CommanderFoldersOnly = v,
                    (Words.Get("Files and folders"), false), (Words.Get("Folders only"), true))),
                Row("Show hidden items", null, Toggle(S.CommanderHidden, v => S.CommanderHidden = v)),
                Row("Color by file type", null, Toggle(S.CommanderInks, v => S.CommanderInks = v)),
                Row("Size bars", null, Toggle(S.CommanderBars, v => S.CommanderBars = v)),
                Row("Count folder sizes", "Counts folders that were not scanned, while you look at them.", Toggle(S.CommanderCounts, v => S.CommanderCounts = v)),
                Row("Filter while typing", "Typing in a list filters it. When off, it jumps to the first name that matches.", Toggle(S.CommanderTyping, v => S.CommanderTyping = v)),
                Wide("Columns", PanelColumnChoices(), "Column width")));
            page.Children.Add(Section("More settings",
                Row("Keys", "Commander keys put copy on F5 and move on F6.", V.Button(Words.Get("Keyboard"), (s, e) => ShowCategory("keyboard"))),
                Row("Copy / Move", "How copies are checked, and how many files are copied at once.", V.Button(Words.Get("Open"), (s, e) => ShowCategory("transfers")))));
        }

        static readonly (string Key, string Name)[] PanelColumns =
        {
            ("name", "Name"), ("size", "Size"), ("changed", "Last change"), ("type", "Type"), ("folder", "Location")
        };

        // The same choices as Options in the panel. This PC has no dates or file types to sort by.
        FrameworkElement PanelAppearance(bool places)
        {
            string group = places ? "settings-drives-" : "settings-files-";
            var current = places ? S.CommanderPlaces : S.CommanderFolderView;
            Picker view = null;
            view = Picker.Of(Words.Get("View"), group + "view", current, v =>
            {
                if (places) S.CommanderPlaces = v;
                else S.CommanderFolderView = v;
                view.SetResourceReference(TagProperty, FilePanel.Looks[(int)v].Icon);
                Changed();
            }, FilePanel.Looks.Select((look, i) => (Words.Get(look.Name), (PanelView)i)).ToArray());
            view.SetResourceReference(TagProperty, FilePanel.Looks[(int)current].Icon);
            var sort = Picker.Of(Words.Get("Sort by"), group + "order", places ? S.CommanderPlacesKey : S.CommanderSort, v =>
            {
                if (places) S.CommanderPlacesKey = v;
                else S.CommanderSort = v;
                Changed();
            }, PanelColumns.Take(places ? 2 : 4).Select(c => (Words.Get(c.Name), c.Key)).ToArray());

            var order = Choice(group + "direction", places ? S.CommanderPlacesDown : S.CommanderDown, down =>
            {
                if (places) S.CommanderPlacesDown = down;
                else S.CommanderDown = down;
            }, ("▲", false), ("▼", true));
            if (order is Border { Child: Panel panel })
                foreach (var button in panel.Children.OfType<RadioButton>())
                {
                    string label = Words.Get(Equals(button.Content, "▲") ? "Smallest, oldest or A first" : "Largest, newest or Z first");
                    button.ToolTip = label;
                    AutomationProperties.SetName(button, label);
                }
            view.Margin = sort.Margin = V.Space(right: 6);
            return new WrapPanel { Children = { view, sort, order } };
        }

        static string[] DefaultColumns()
        {
            var positions = ColumnFit.Read(S.CommanderColumnOrder);
            return PanelColumns.Select(c => c.Key)
                .Where(key => key == "name" || (positions.Count == 0 ? key != "type" : positions.ContainsKey(key)))
                .OrderBy(key => positions.TryGetValue(key, out double at) ? at : 0).ToArray();
        }

        FrameworkElement PanelColumnChoices()
        {
            var rows = new StackPanel();
            var order = DefaultColumns().ToList();
            var hint = V.Text(Words.Get("Auto"));
            hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double fieldWidth = Math.Max(74, Math.Ceiling(hint.DesiredSize.Width) + 26);
            var widths = ColumnFit.Read(S.CommanderColumnWidths);
            void SaveOrder()
            {
                int i = 100;
                S.ColumnWidths["commander.columns"] = ColumnFit.Write(order.ToDictionary(key => key, key => (double)i++));
                Fill();
                Changed();
            }
            void Fill()
            {
                rows.Children.Clear();
                foreach (string key in order.Concat(PanelColumns.Select(c => c.Key).Except(order)))
                {
                    string label = Words.Get(PanelColumns.First(c => c.Key == key).Name);
                    if (key == "folder") label += " (" + Words.Get("Search results") + ")";
                    int pos = order.IndexOf(key);
                    var show = new CheckBox { Content = label, IsChecked = pos >= 0, IsEnabled = key != "name", VerticalAlignment = VerticalAlignment.Center };
                    show.Click += (s, e) =>
                    {
                        if (show.IsChecked == true) order.Add(key);
                        else order.Remove(key);
                        SaveOrder();
                    };

                    Button Move(int delta)
                    {
                        int next = pos + delta;
                        var move = V.Button(null, (s, e) =>
                        {
                            (order[pos], order[next]) = (order[next], order[pos]);
                            SaveOrder();
                        }, icon: delta < 0 ? "IcArrowUp" : "IcArrowDown");
                        move.ToolTip = Words.Get(delta < 0 ? "Move up" : "Move down");
                        AutomationProperties.SetName(move, label + ", " + move.ToolTip);
                        move.IsEnabled = pos >= 0 && next >= 0 && next < order.Count;
                        move.Margin = V.Space(left: 4);
                        move.Width = 32;
                        move.Padding = new Thickness(0);
                        return move;
                    }

                    string Number() => widths.TryGetValue(key, out double width) ? Math.Round(width).ToString() : "";
                    var box = new TextBox { Text = Number(), Width = fieldWidth, Tag = hint.Text, IsEnabled = pos >= 0,
                        ToolTip = Words.Get("Column width") + " (px)", VerticalContentAlignment = VerticalAlignment.Center };
                    AutomationProperties.SetName(box, label + ", " + box.ToolTip);
                    void Apply()
                    {
                        if (box.Text == Number()) return;
                        if (string.IsNullOrWhiteSpace(box.Text)) widths.Remove(key);
                        else if (int.TryParse(box.Text, out int pixels) && pixels >= ColumnFit.MinimumWidth && pixels <= ColumnFit.MaximumWidth)
                            widths[key] = pixels;
                        box.Text = Number();
                        ColumnFit.Save("commander", widths);
                        RefreshPreview();
                    }
                    box.LostKeyboardFocus += (s, e) => Apply();
                    box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Apply(); e.Handled = true; } };
                    var controls = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, Move(-1), Move(1) } };
                    DockPanel.SetDock(controls, Dock.Right);
                    rows.Children.Add(new DockPanel { Margin = V.Space(bottom: 4), Children = { controls, show } });
                }
                var reset = V.Button(Words.Get("Reset"), (s, e) =>
                {
                    S.ColumnWidths.Remove("commander");
                    S.ColumnWidths.Remove("commander.columns");
                    order = DefaultColumns().ToList();
                    widths.Clear();
                    Fill();
                    Changed();
                });
                reset.HorizontalAlignment = HorizontalAlignment.Right;
                rows.Children.Add(reset);
            }
            Fill();
            return rows;
        }

        // Samples use the panel's own sort, text, file colors, dates and size calculations. No disk reads.
        FrameworkElement CommanderPreview(bool small)
        {
            const long mb = 1L << 20, gb = 1L << 30;
            var tab = new PanelTab();
            long Date(int days) => DateTime.Now.AddDays(-days).ToFileTime();
            var folder = new FolderContents(@"C:\Photos", new[] { "Trips", "Summer.jpg", "Beach.mp4", ".cache" },
                new[] { tab.Counts ? 2340 * mb : -1, 6 * mb, 412 * mb, tab.Counts ? 38 * mb : -1 },
                new uint[] { Native.FILE_ATTRIBUTE_DIRECTORY, 0, 0, Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_HIDDEN },
                new[] { Date(18), Date(1), Date(64), Date(4) });
            var drives = FolderContents.SampleDrives(
                new VolumeInfo { Root = @"C:\", Letter = 'C', Label = "OS", TotalBytes = 512 * gb, FreeBytes = 198 * gb, Kind = DriveKind.Fixed },
                new VolumeInfo { Root = @"D:\", Letter = 'D', Label = "Backup", TotalBytes = 1024 * gb, FreeBytes = 92 * gb, Kind = DriveKind.Fixed });

            FrameworkElement Sample(FolderContents data)
            {
                bool places = data.Places;
                var view = places ? tab.Places : tab.View;
                string key = places ? tab.PlacesKey : tab.Key;
                bool down = places ? tab.PlacesDown : tab.Descending;
                var order = data.Order(key, down, default) ?? Enumerable.Range(0, data.Count).ToArray();
                if (!tab.Hidden) order = order.Where(i => !data.IsHidden(i)).ToArray();
                data.Compare(order);
                var rows = order.Select((i, place) => new PanelRow(data, i, place, tab)).ToArray();
                var body = new DockPanel { Margin = V.Space(10, 6, 10, 6) };
                if (!places && S.CommanderNavigation != PanelNavigation.None)
                {
                    bool tree = S.CommanderNavigation == PanelNavigation.Tree;
                    var nav = new StackPanel { Orientation = tree ? Orientation.Vertical : Orientation.Horizontal,
                        Margin = V.Space(0, 2, 12, 4) };
                    foreach (string name in new[] { "C:", "Photos", "Trips" })
                    {
                        var entry = V.Text(name, "Sub");
                        entry.Margin = V.Space(tree && name != "C:" ? 9 : 0, 2, 12, 2);
                        nav.Children.Add(entry);
                    }
                    if (!tree && !tab.FoldersOnly) nav.Children.Add(V.Text("Beach.mp4", "Sub"));
                    DockPanel.SetDock(nav, tree ? Dock.Left : Dock.Top);
                    body.Children.Add(nav);
                }
                if (view == PanelView.Details) body.Children.Add(PanelTable(rows, key, down, places));
                else
                {
                    // In the short preview there is no second row for drive pictures.
                    bool across = small && places && view != PanelView.List && view != PanelView.Tiles;
                    Panel tiles = across ? new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 } : new WrapPanel();
                    foreach (var row in rows)
                    {
                        bool list = view == PanelView.List, tile = view == PanelView.Tiles;
                        int size = list ? 16 : tile ? 32 : view == PanelView.Large ? 72 : view == PanelView.Photos ? 56 : 40;
                        var cell = new DockPanel { Width = across ? double.NaN : list ? 134 : tile ? 194 : size + 56, Opacity = row.Strength, Margin = V.Space(3, 5, 3, 5) };
                        FrameworkElement icon = !list && row.Drive != null
                            ? new TilePicture { Of = row, Width = size, Height = size, Symbol = row.Icon, HorizontalAlignment = HorizontalAlignment.Center }
                            : SampleIcon(row, size);
                        if (list || tile)
                        {
                            icon.Margin = V.Space(right: 7);
                            cell.Children.Add(icon);
                            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                            labels.Children.Add(SampleName(row));
                            if (tile) labels.Children.Add(V.Text(row.Facts, "Sub"));
                            cell.Children.Add(labels);
                        }
                        else
                        {
                            DockPanel.SetDock(icon, Dock.Top);
                            icon.Margin = V.Space(bottom: 4);
                            cell.Children.Add(icon);
                            var name = SampleName(row);
                            name.TextAlignment = TextAlignment.Center;
                            if (view == PanelView.Photos)
                                cell.Children.Add(new Border { Background = V.Res("Elevated"), Padding = V.Space(4, 2, 4, 2), Child = name });
                            else cell.Children.Add(name);
                        }
                        tiles.Children.Add(cell);
                    }
                    body.Children.Add(tiles);
                }
                return Scene(places ? "This PC" : "Folders", body);
            }

            FrameworkElement details = null;
            if (!S.CommanderDetailsOff && S.CommanderDetails)
            {
                var facts = new StackPanel { Margin = V.Space(12, 11, 14, 10), Children = { V.Text("Summer.jpg", weight: FontWeights.SemiBold), V.Text("4032 × 3024, " + Format.Bytes(6 * mb), "Sub") } };
                var picture = new Border { Width = 58, Height = 42, Margin = V.Space(14, 10, 0, 10), VerticalAlignment = VerticalAlignment.Top, Background = V.Res("Elevated"), Child = new ItemIcon { Symbol = ItemSymbol.File(FileCategory.Images), HorizontalAlignment = HorizontalAlignment.Center } };
                DockPanel.SetDock(picture, Dock.Left);
                details = Scene("Preview", new DockPanel { Children = { picture, facts } });
            }
            var first = Sample(S.CommanderSame ? folder : drives);
            var second = Sample(S.CommanderSame ? drives : folder);
            if (small && tab.View == PanelView.Details)
            {
                // The drive sample has at most two columns. The folder sample can have four.
                int driveWeight = tab.Places == PanelView.Photos || tab.Places == PanelView.Thumbnails ? 2 : 3;
                var pair = new Grid();
                pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(S.CommanderSame ? 5 : driveWeight, GridUnitType.Star) });
                pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(S.CommanderSame ? driveWeight : 5, GridUnitType.Star) });
                first.Margin = V.Space(right: 14);
                Grid.SetColumn(second, 1);
                pair.Children.Add(first);
                pair.Children.Add(second);
                return pair;
            }
            return Scenes(small, first, second, small ? null : details);
        }

        static Viewbox SampleIcon(PanelRow row, int size) => new Viewbox
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
            Child = new ItemIcon { Symbol = row.Icon }
        };

        static TextBlock SampleName(PanelRow row)
        {
            var name = V.Text(row.Name);
            if (row.Ink != null) name.Foreground = V.Res(row.Ink);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            return name;
        }

        static Grid PanelTable(PanelRow[] rows, string sort, bool down, bool places)
        {
            var table = new Grid { ClipToBounds = true };
            var widths = ColumnFit.Read(S.CommanderColumnWidths);
            var columns = DefaultColumns().Where(key => key != "folder" && (!places || key == "name" || key == "size")).ToArray();
            var needed = new double[columns.Length];
            var minimums = new double[columns.Length];
            for (int r = 0; r <= rows.Length; r++) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 25 });
            for (int c = 0; c < columns.Length; c++)
            {
                string key = columns[c];
                // The sample is narrower than a file panel. Scale the saved proportions, leaving room for each value.
                double weight = widths.TryGetValue(key, out double pixels) && pixels > 0 ? pixels
                    : key switch { "name" => 240, "size" => 84, "changed" => 120, _ => 90 };
                double minimum = key switch { "name" => 98, "size" => 68, "changed" => 94, _ => 68 };
                minimums[c] = needed[c] = minimum;
                table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
                void Add(FrameworkElement cell, int r)
                {
                    cell.Margin = V.Space(4, 0, 4, 0);
                    cell.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(cell, c);
                    Grid.SetRow(cell, r);
                    table.Children.Add(cell);
                    cell.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    needed[c] = Math.Max(needed[c], Math.Ceiling(cell.DesiredSize.Width) + 1);
                }
                string title = Words.Get(PanelColumns.First(col => col.Key == key).Name);
                var head = V.Text(title + (key == sort ? down ? " ▼" : " ▲" : ""), "Caption");
                head.TextWrapping = TextWrapping.NoWrap;
                head.TextTrimming = TextTrimming.CharacterEllipsis;
                if (key == "size") head.TextAlignment = TextAlignment.Right;
                Add(head, 0);
                for (int r = 0; r < rows.Length; r++)
                {
                    var row = rows[r];
                    if (key == "name")
                    {
                        var icon = SampleIcon(row, 16);
                        icon.Margin = V.Space(right: 6);
                        Add(new DockPanel { Opacity = row.Strength, Children = { icon, SampleName(row) } }, r + 1);
                    }
                    else
                    {
                        var value = V.Text(key == "size" ? row.Size : key == "changed" ? row.Changed : row.Type, "Sub");
                        value.TextWrapping = TextWrapping.NoWrap;
                        value.TextTrimming = TextTrimming.CharacterEllipsis;
                        if (key == "size") value.TextAlignment = TextAlignment.Right;
                        if (key == "changed" && row.Age != null)
                            Add(new DockPanel { Children = { new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = row.Age, Margin = V.Space(right: 6) }, value } }, r + 1);
                        else Add(value, r + 1);
                    }
                }
            }
            for (int r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                if (row.BarInk == null) continue;
                var bar = new Grid { Opacity = 0.25, Margin = V.Space(0, 1, 0, 1) };
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(row.BarShare, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - row.BarShare, GridUnitType.Star) });
                bar.Children.Add(new Border { Background = row.BarInk });
                Grid.SetColumnSpan(bar, columns.Length);
                Grid.SetRow(bar, r + 1);
                Panel.SetZIndex(bar, -1);
                table.Children.Add(bar);
            }
            // First use spare room for translated values, then respect the saved proportions.
            double compact = minimums.Sum(), natural = needed.Sum();
            table.SizeChanged += (s, e) =>
            {
                if (!e.WidthChanged) return;
                double room = e.NewSize.Width;
                double fit = Math.Min(1, room / compact);
                double spare = Math.Min(1, Math.Max(0, room - compact) / Math.Max(1, natural - compact));
                for (int c = 0; c < columns.Length; c++)
                    table.ColumnDefinitions[c].MinWidth = Math.Floor(minimums[c] * fit + (needed[c] - minimums[c]) * spare);
            };
            return table;
        }
    }
}
