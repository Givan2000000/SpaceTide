using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        readonly Dictionary<FrameworkElement, (Action<bool> Show, Action Reset)> _sections =
            new Dictionary<FrameworkElement, (Action<bool>, Action)>();
        internal bool Arranging { get; private set; }

        // Only loaded controls subscribe. Cached pages pick up a reset the next time they are shown.
        static event Action LayoutsReset;
        static int _layoutVersion;

        internal static void OnResetLayouts(FrameworkElement host, Action reset)
        {
            int seen = _layoutVersion;
            void Apply()
            {
                if (seen == _layoutVersion) return;
                seen = _layoutVersion;
                reset();
            }
            void Connect()
            {
                LayoutsReset -= Apply;
                LayoutsReset += Apply;
                Apply();
            }
            host.Loaded += (s, e) => Connect();
            host.Unloaded += (s, e) => LayoutsReset -= Apply;
            if (host.IsLoaded) Connect();
        }

        // Pages are cached. Only the visible page participates, including when its content changes in place.
        internal static void RegisterLayout(FrameworkElement host, Action<bool> show, Action reset, Action resetAll = null)
        {
            OnResetLayouts(host, resetAll ?? reset);
            MainWindow owner = null;
            void Update()
            {
                var window = host.IsVisible && host.IsLoaded ? GetWindow(host) as MainWindow : null;
                if (window == owner) return;
                if (owner != null)
                {
                    owner._sections.Remove(host);
                    if (owner.Arranging) show(false);
                    if (owner._sections.Count == 0) owner.SetArranging(false);
                }
                owner = window;
                if (owner == null) return;
                owner._sections[host] = (show, reset);
                if (owner.Arranging) show(true);
            }
            host.Loaded += (s, e) => Update();
            host.Unloaded += (s, e) => Update();
            host.IsVisibleChanged += (s, e) => Update();
        }

        internal void SetArranging(bool on)
        {
            Arranging = on && CanArrange;
            ArrangeBar.Visibility = Arranging ? Visibility.Visible : Visibility.Collapsed;
            ShowBands();
            ArrangeHint.Text = ArrangeInstructions;
            foreach (var group in PartsInUse()) group.Show(Arranging);
            if (Arranging) FinishArrangement.Focus();
            else if (ArrangeBar.IsKeyboardFocusWithin) ViewMenu.Focus();
        }

        /// <summary>The parts of what is in use, not of the page under an open log.</summary>
        (Action<bool> Show, Action Reset)[] PartsInUse() => _sections.Where(part => part.Key.IsDescendantOf(HostInUse)).Select(part => part.Value).ToArray();

        /// <summary>The row over the page is away while its parts are arranged and while a chart has the whole window.</summary>
        void ShowBands()
        {
            NavigationBand.Visibility = Arranging || _chartRoom != ChartRoom.Page ? Visibility.Collapsed : Visibility.Visible;
            if (Arranging || _chartRoom != ChartRoom.Page) ShowGuide(null);
            // without that row the bar of what loads is at the top of what there is instead
            System.Windows.Controls.Panel bar = NavigationBand.Visibility == Visibility.Visible ? PaneHeader : PageRoom;
            if (WorkBar.Parent != bar)
            {
                ((System.Windows.Controls.Panel)WorkBar.Parent).Children.Remove(WorkBar);
                WorkBar.VerticalAlignment = bar == PaneHeader ? VerticalAlignment.Bottom : VerticalAlignment.Top;
                bar.Children.Add(WorkBar);
            }
            ArrangeBar.UpdateLayout();
            SheetRoom.Margin = new Thickness(0, Arranging ? ArrangeBar.ActualHeight : 0, 0, 0);   // (under the row that ends it)
        }

        internal static string ArrangeInstructions => Words.Get("Drag a section or use the arrow keys. Changes save automatically.");

        internal bool CanArrange => PartsInUse().Length > 0;

        void FinishArrangement_Click(object sender, RoutedEventArgs e) => SetArranging(false);

        void ResetArrangement_Click(object sender, RoutedEventArgs e) => ResetSections();

        void AskResetLayouts()
        {
            if (Dialogs.Confirm(this, Words.Get("Reset all layouts"), Words.Get("Restore the original section order, sizes and visibility on every page?"), Words.Get("Reset")))
                ResetAllLayouts();
        }

        internal void ResetAllLayouts()
        {
            var settings = Settings.Current;
            if (Arranging) SetArranging(false);
            // Chart display options and time ranges share these stores with the pane sizes.
            foreach (string key in settings.SectionLayouts.Keys.Where(k => k.EndsWith(".Order") || k.EndsWith(".Sizes") || k.StartsWith("Charts.")).ToArray())
                settings.SectionLayouts.Remove(key);
            var panes = ColumnFit.Load("panes");
            foreach (string key in panes.Keys.Where(k => k != "changes.shape" && k != "changes.range" && k != "home.tiles").ToArray())
                panes.Remove(key);
            settings.ColumnWidths.Remove("drives.parts");
            settings.ColumnWidths.Remove("recover.parts");
            settings.DividerWidths.Clear();
            DividerSizes.Apply();
            settings.ExploreChartPosition = Settings.DefaultChartPosition;
            settings.ExploreTreeWidth = Settings.DefaultTreeWidth;
            settings.ExploreTreeVisible = settings.ExploreChartVisible = true;
            settings.TreemapHeightPercent = 50;
            settings.CommanderTree = Settings.UsualTree;
            settings.CommanderDetails = true;
            settings.CommanderDetailsOff = false;
            settings.CommanderPins = true;
            settings.CommanderLayout = Controls.PanelRoom.Even(settings.CommanderLayout);
            ColumnFit.Save("panes", panes);
            ++_layoutVersion;
            LayoutsReset?.Invoke();
            settings.Save();
        }

        internal void ResetSections()
        {
            foreach (var group in PartsInUse()) group.Reset();
            Settings.Current.Save();
        }
    }
}
