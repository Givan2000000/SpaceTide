using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The menu View in the title row: how all of SpaceTide looks, the same on every page.  What one page shows and can do is in the
    // Options over its list (ListTop).
    public partial class MainWindow
    {
        /// <summary>The Options over the list in use; null where there are none.</summary>
        internal Button OwnMenu => InUse is CommanderView panels ? panels.Menu : (InUse as IPageBar)?.Bar.Top?.Options;

        internal ContextMenu BuildViewMenu()
        {
            var built = new ContextMenu();
            var menu = new PageMenu(built.Items);
            var s = Settings.Current;
            menu.Add(Words.Get("Colors and theme…"), () => OpenSettings("theme"), "IcSparkle");
            if (!s.UseClassicLayout) AddSizeBars(menu.Sub(Words.Get("Size bars"), "IcBars"));
            AddUnits(menu.Sub(Words.Get("Units"), "IcSizes"));
            var zoom = menu.Sub(Words.Get("Zoom") + "   " + Math.Round(s.Zoom * 100) + "%", "IcZoomIn");
            zoom.Add(Words.Get("Larger"), () => ChangeZoom(+0.1), keys: "Ctrl++");
            zoom.Add(Words.Get("Smaller"), () => ChangeZoom(-0.1), keys: "Ctrl+-");
            zoom.Add(Words.Get("Normal size"), () => ChangeZoom(0), keys: "Ctrl+0");
            menu.Line();
            menu.Add(Words.Get("Pages at the side"), ToggleSidebar, on: s.PagesAtSide, keys: "Ctrl+B", tip: Words.Get("Show the pages as a list at the side instead of in the title row"));
            menu.Add(Words.Get("Show all tools"), () => SetSimple(!s.Simple), on: !s.Simple,
                tip: Words.Get("Off, only the main tools are listed: Overview, Disk usage and Rename"));
            menu.Line();
            menu.Add(Words.Get("Arrange layout"), () => SetArranging(!Arranging), "IcArrange", on: Arranging ? true : (bool?)null, enabled: CanArrange, tip: ArrangeInstructions);
            menu.Add(Words.Get("Reset layout"), ResetSections, "IcUndo", enabled: CanArrange, tip: Words.Get("Restore this page’s original section order and sizes"));
            menu.Add(Words.Get("Reset all layouts") + "…", AskResetLayouts, "IcUndo", tip: Words.Get("Restore the original section order, sizes and visibility on every page?"));
            menu.Line();
            menu.Add(Words.Get("All keys and commands"), () => KeysDialog.Show(this), "IcInfo", keys: "F1");
            return built;
        }

        void AddUnits(PageMenu menu)
        {
            var s = Settings.Current;
            menu.Choice(Words.Get("Space used on disk"), !s.LogicalSize, () => SetUnits(() => s.LogicalSize = false));
            menu.Choice(Words.Get("Size of the files"), s.LogicalSize, () => SetUnits(() => s.LogicalSize = true));
            menu.Line();
            menu.Choice(Words.Get("1 GB = 1,024 MB, as Windows counts"), !s.DecimalUnits, () => SetUnits(() => s.DecimalUnits = false));
            menu.Choice(Words.Get("1 GB = 1,000 MB, as drives are labeled"), s.DecimalUnits, () => SetUnits(() => s.DecimalUnits = true));
            menu.Line();
            var unit = menu.Sub(Words.Get("Size unit"));
            foreach (var (name, value) in SettingsView.SizeUnits) unit.Choice(name, s.DisplayUnit == value, () => SetUnits(() => s.DisplayUnit = value));
            var places = menu.Sub(Words.Get("Decimal places"));
            for (int i = -1; i <= 3; i++)
            {
                int digits = i;
                places.Choice(i < 0 ? Words.Get("Automatic") : i.ToString(), s.DecimalPlaces == digits, () => SetUnits(() => s.DecimalPlaces = digits));
            }
        }

        /// <summary>The bars that show how much space each row takes, as Settings has them.</summary>
        void AddSizeBars(PageMenu menu)
        {
            var settings = Settings.Current;
            void Set(Action change)
            {
                change();
                settings.Save();
                RedrawRows();
            }
            void Shape(string text, RowBars bars) => menu.Choice(text, settings.RowBars == bars, () => Set(() => settings.RowBars = bars));
            void Color(string text, BarColoring color) => menu.Choice(text, settings.Bars == color, () => Set(() => settings.Bars = color));
            void Share(string text, BarComparison share) => menu.Choice(text, settings.CompareBars == share, () => Set(() => settings.CompareBars = share));
            Shape(Words.Get("Behind the row"), RowBars.Behind);
            Shape(Words.Get("Line below"), RowBars.Line);
            Shape(Words.Get("Striped"), RowBars.Stripes);
            Shape(Words.Get("Own column"), RowBars.Column);
            Shape(Words.Get("None"), RowBars.None);
            menu.Heading(Words.Get("Bar color"));
            Color(Words.Get("By kind"), BarColoring.Kinds);
            Color(Words.Get("By size"), BarColoring.Size);
            Color(Words.Get("By age"), BarColoring.Age);
            Color(Words.Get("By folder level"), BarColoring.Levels);
            Color(settings.WindowsTheme ? Words.Get("Theme colors") : Words.Get("Accent color"), BarColoring.Accent);
            menu.Heading(Words.Get("Compare bars with"));
            Share(Words.Get("Location"), BarComparison.Location);
            Share(Words.Get("Parent folder"), BarComparison.Parent);
            Share(Words.Get("Both"), BarComparison.Both);
        }

        internal void SetUnits(Action change)
        {
            change();
            Settings.Current.Save();
            Settings.Current.Apply();
            AppState.I.SetMetric(Settings.Current.LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk);
            AppState.I.NotifyDataChanged();
            (InUse as IActivatable)?.Activated();   // (a page not on screen takes them when it is opened)
            if (_views.TryGetValue("settings", out var page)) (page as SettingsView)?.Refresh();
        }

        internal void OpenSettings(string category)
        {
            ShowView("settings");
            GetView<SettingsView>("settings").ShowCategory(category);
        }

        /// <summary>The settings of one kind of chart, its colors among them.</summary>
        internal void OpenChartSettings(ChartKind kind)
        {
            ShowView("settings");
            GetView<SettingsView>("settings").EditChart(kind);
        }

        /// <summary>Explore with its folders, where what is chosen is marked, whatever was searched for there.</summary>
        internal void ShowInFolders()
        {
            ShowView("explore");
            var explore = GetView<ExploreView>("explore");
            explore.ShowFolders();
            explore.GoToChosen();
        }
    }
}
