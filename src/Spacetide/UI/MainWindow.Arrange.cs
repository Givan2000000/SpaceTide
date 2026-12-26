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

        // Pages are cached. Only the visible page participates, including when its content changes in place.
        internal static void RegisterLayout(FrameworkElement host, Action<bool> show, Action reset)
        {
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
            PageArea.SideUseful = _chartRoom == ChartRoom.Page;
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

        internal void ResetSections()
        {
            foreach (var group in PartsInUse()) group.Reset();
            PageArea.ResetPlace();   // (a guide that is closed now, too)
            Settings.Current.Save();
        }
    }
}
