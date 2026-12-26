using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public partial class ExploreView
    {
        ChartDisplay DisplayFor(ChartKind kind, ChartPanel panel = null) =>
            (panel == null ? Settings.Current.ChartDisplays[0] : panel.Displays)?[(int)kind] ?? default;

        void ApplyDisplay(ChartKind kind, IFolderChart chart, ChartDisplay display)
        {
            var settings = Settings.Current;
            display.Labels ??= settings.ChartNames;
            settings.Appearance(kind).ApplyTo(chart, display);
        }

        void SetDisplay(ChartKind kind, ChartPanel panel, ChartDisplay display)
        {
            if (panel != null && !_panels.Contains(panel)) return;
            var settings = Settings.Current;
            var previous = DisplayFor(kind, panel);
            var displays = panel == null ? settings.ChartDisplays[0] ??= new ChartDisplay[Charts.All.Length] : panel.Displays;
            displays[(int)kind] = display;
            settings.Save();
            if ((panel?.Kind ?? _kind) != kind) return;
            ApplyDisplay(kind, panel?.Chart ?? _charts[(int)kind], display);
            bool folderLevelsChanged = kind == ChartKind.FolderMap && previous.Levels != display.Levels;
            if (panel != null) return;
            SyncChartOptions();
            if (previous.Legend != display.Legend) UpdateLegendVisibility();
            if (previous.Coloring != display.Coloring || folderLevelsChanged) BuildLegend();
        }

        void SyncChartOptions()
        {
            _syncingChartOptions = true;
            SyncChartColoring();
            _syncingChartOptions = false;
        }

        bool _syncingChartOptions;

        void SetChartLevels(ChartKind kind, ChartPanel panel, int levels)
        {
            var display = DisplayFor(kind, panel);
            display.Levels = levels;
            SetDisplay(kind, panel, display);
        }

        void AddLevelsMenu(ItemCollection items, ChartKind kind, ChartPanel panel)
        {
            int max = ChartDisplay.MaxLevels(kind);
            if (max == 0) return;
            var menu = new MenuItem { Header = Words.Get("Levels") };
            items.Add(menu);
            int selected = DisplayFor(kind, panel).Levels;
            bool treemap = kind == ChartKind.Treemap;
            int shortcuts = treemap ? 3 : max;
            // what the Settings have for this kind of chart: a chart with that number follows them
            int usual = kind == ChartKind.FolderMap ? Settings.Current.FolderMapLevels : kind == ChartKind.Sunburst ? Settings.Current.Appearance(kind).Rings : 0;
            if (usual == 0) Choice(menu.Items, Words.Get("Automatic"), () => SetChartLevels(kind, panel, 0), selected == 0).ToolTip = Words.Get("Show as many levels as fit.");
            for (int i = 1; i <= shortcuts; i++)
            {
                int levels = i;
                Choice(menu.Items, levels == 1 ? Words.Get("1 level") : string.Format(Words.Get("{0} levels"), levels),
                    () => SetChartLevels(kind, panel, levels == usual ? 0 : levels), (selected == 0 ? usual : selected) == levels);
            }
            if (treemap)
                Choice(menu.Items, selected > shortcuts ? string.Format(Words.Get("Custom ({0} levels)…"), selected) : Words.Get("Custom…"),
                    () => CustomTreemapLevels(panel, selected, max), selected > shortcuts);
        }

        void CustomTreemapLevels(ChartPanel panel, int selected, int max)
        {
            string title = Words.Get("Treemap levels");
            var window = Dialogs.NewWindow(Window.GetWindow(this), title);
            var label = V.Text(string.Format(Words.Get("Maximum levels (1–{0})"), max));
            label.VerticalAlignment = VerticalAlignment.Center;
            int levels = selected == 0 ? max : selected;
            var input = new TextBox { Text = levels.ToString(), Width = 64, TextAlignment = TextAlignment.Center };
            AutomationProperties.SetLabeledBy(input, label);
            DockPanel.SetDock(input, Dock.Right);
            var field = new DockPanel { Children = { input, label } };
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => window.Close());
            cancel.IsCancel = true;
            var apply = V.Button(Words.Get("Apply"), (s, e) => window.DialogResult = true, "Primary");
            apply.IsDefault = true;
            input.TextChanged += (s, e) => apply.IsEnabled = int.TryParse(input.Text, out levels) && levels >= 1 && levels <= max;
            Dialogs.Fill(window, 290, new[] { field }, new[] { cancel, apply });
            window.Loaded += (s, e) => { input.Focus(); input.SelectAll(); };
            if (Dialogs.ShowModal(window) == true)
                SetChartLevels(ChartKind.Treemap, panel, levels);
        }

        /// <summary>The colors of one chart; those the Settings have for its kind are no choice of its own, and it follows them.</summary>
        void SetPaneColoring(ChartKind kind, ChartPanel panel, ChartColoring coloring)
        {
            var display = DisplayFor(kind, panel);
            display.Coloring = coloring == Settings.Current.ChartColoringFor(kind) ? (ChartColoring?)null : coloring;
            SetDisplay(kind, panel, display);
        }

        void AddColorMenu(ItemCollection items, ChartKind kind, ChartPanel panel)
        {
            if (kind == ChartKind.FolderMap) return;
            var menu = new MenuItem { Header = Words.Get("Color by") };
            items.Add(menu);
            var selected = DisplayFor(kind, panel).Coloring ?? Settings.Current.ChartColoringFor(kind);
            foreach (var (label, value) in Settings.ColoringsOf(kind))
                Choice(menu.Items, label, () => SetPaneColoring(kind, panel, value), selected == value);
        }

        void AddSpaceOptions(ItemCollection items, ChartKind kind, ChartPanel panel, string freeSpaceLabel = "Show drive free space")
        {
            bool on = FreeSpaceOn(kind, panel);
            Choice(items, Words.Get(freeSpaceLabel), () => SetFreeSpace(kind, panel, !on), on).IsEnabled = CanShowFreeSpace;
            if (kind != ChartKind.Treemap) return;
            var display = DisplayFor(kind, panel);
            bool other = display.OtherSpace ?? Settings.Current.TreemapOtherSpace;
            Choice(items, Words.Get("Show unaccounted space"), () =>
            {
                var updated = DisplayFor(kind, panel);
                updated.OtherSpace = !other;
                SetDisplay(kind, panel, updated);
            }, other).IsEnabled = CanShowFreeSpace;
        }

        /// <summary>What a chart can be set to.  What stands beside this menu's button is not in it a second time: the colors, full
        /// screen and a further chart are, only while the row has no room for them or is the short one of several charts.</summary>
        ContextMenu ChartSettingsMenu(ChartPanel panel = null)
        {
            var kind = panel?.Kind ?? _kind;
            var menu = new ContextMenu();
            var items = menu.Items;
            bool labels = DisplayFor(kind, panel).Labels ?? Settings.Current.ChartNames;
            Choice(items, kind == ChartKind.Cloud ? Words.Get("Show sizes") : Words.Get("Show labels"),
                () => SetChartLabels(kind, panel, !labels), labels);
            AddLevelsMenu(items, kind, panel);
            if (panel != null || !ColourPicker.IsVisible) AddColorMenu(items, kind, panel);
            if (kind == ChartKind.FolderMap || kind == ChartKind.Treemap)
                AddSpaceOptions(items, kind, panel);
            if (panel == null && kind == ChartKind.Treemap) AddLegendOption(items);
            Choice(items, Words.Get("Colors and theme…"), () => Main.OpenChartSettings(kind)).Icon = V.Icon("IcSparkle", 14, V.Res("Text2"));
            int settings = items.Count;
            if (_room == ChartRoom.Page && !ListCard.IsVisible) FillMenu(new PageMenu(items).Sub(Words.Get("Options")));   // (else they are over the list)
            if (_room == ChartRoom.Page && ListCard.IsVisible) AddPlaceMenu(items);
            if (panel == null && _room == ChartRoom.Page) Choice(items, Words.Get("Hide folder list and navigation"), () => SetRoom(ChartRoom.Window));
            if (_room != ChartRoom.Screen && !FullButton.IsVisible) Choice(items, Words.Get("Full screen"), () => ToggleFullScreen(panel)).InputGestureText = panel == null ? "F11" : "";
            if (_panels.Count < Charts.MostPanels && !AddChartBtn.IsVisible && !PanelAddBtn.IsVisible) Choice(items, Words.Get("Add chart"), () => AddChartPanel());
            if (items.Count > settings) items.Insert(settings, new Separator());
            return menu;
        }

        void AddLegendOption(ItemCollection items)
        {
            bool on = DisplayFor(ChartKind.Treemap).Legend ?? Settings.Current.TreemapLegend;
            Choice(items, Words.Get("Show legend"), () =>
            {
                var display = DisplayFor(ChartKind.Treemap);
                display.Legend = !on;
                SetDisplay(ChartKind.Treemap, null, display);
            }, on);
        }

        void SetChartLabels(ChartKind kind, ChartPanel panel, bool on)
        {
            var display = DisplayFor(kind, panel);
            display.Labels = on;
            SetDisplay(kind, panel, display);
        }
    }
}
