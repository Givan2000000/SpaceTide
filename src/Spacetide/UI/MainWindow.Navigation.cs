using System.Windows;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>The page shows the open folder: they share one, so the path stays as it is from page to page, and Up, Back and a
        /// folder of the path lead all of them.</summary>
        bool ShowsFolder => AppState.I.Tree != null && AppState.ShowsFolder(_current);

        internal void UpdateNavigation()
        {
            var state = AppState.I;
            bool folder = ShowsFolder;
            BackBtn.IsEnabled = _sheet != null || state.CanGoBack;
            BackBtn.ToolTip = state.PageBack == _current ? Words.Get("Back to the previous folder (Alt+Left)") : Words.Get("Back to the previous page (Alt+Left)");
            ForwardBtn.IsEnabled = state.CanGoForward;
            UpBtn.IsEnabled = folder && state.ExploreRoot >= 0 && state.ExploreRoot != state.Tree.Root;

            // what the page shows is what Refresh reads again: its own list or readings, else the scan
            var overview = InUse as Views.HomeView;
            bool scan = overview != null || PageLocation.Content != null;
            string target = overview != null ? overview.LocalTarget : folder ? state.BrowseTarget : state.Tree?.Target;
            var tool = InUse as IRefreshable;
            RefreshBtn.IsEnabled = tool?.CanRefresh ?? (scan && (target != null || state.IsScanning));
            RefreshBtn.ToolTip = Words.Keyed(tool?.RefreshTip) ?? (!scan ? Words.Get("Nothing on this page needs a refresh.") : state.IsScanning ? Words.Get("Stop or restart the scan (F5).")
                : target == null ? Words.Get("Nothing is scanned yet.")
                : string.Format(Words.Get("Refresh the scan of {0} (F5)."), Controls.LocationButton.Label(target)) + "\n" + Words.Get("Ctrl+F5 scans everything again."));
        }

        void Back_Click(object sender, RoutedEventArgs e) => NavigateBack();

        /// <summary>The mouse's back button does what Back and Alt+Left do, as in File Explorer and web browsers.</summary>
        protected override void OnPreviewMouseDown(System.Windows.Input.MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            EndTips();
            // what floats over the page closes with a click beside it, as menus do; the list of tasks alone stays while there is one in it
            if (_start?.IsMouseOver == false && !SearchField.IsMouseOver) CloseStart();
            if (_tasksOpen && !Settings.Current.KeepTasksOpen && TaskSummary.Length == 0 && !TasksPane.IsMouseOver && !StatusBar.IsMouseOver) CloseTasks();
            if (BusyOverlay.IsVisible) return;
            if (e.ChangedButton == System.Windows.Input.MouseButton.XButton1 && BackBtn.IsEnabled) NavigateBack();
            else if (e.ChangedButton == System.Windows.Input.MouseButton.XButton2 && ForwardBtn.IsEnabled) NavigateForward();
            else return;
            e.Handled = true;
        }

        void NavigateBack()
        {
            if (_sheet != null) CloseSheet();   // (from a log to the page under it)
            else ShowPlace(AppState.I.GoBack());
        }

        void Forward_Click(object sender, RoutedEventArgs e) => NavigateForward();

        /// <summary>Back can be taken back until one goes another way: another folder, or another page.</summary>
        void NavigateForward() => ShowPlace(AppState.I.GoForward());

        void ShowPlace(string page)
        {
            if (page != null && page != _current) ShowView(page, rememberPane: false);
            else UpdateNavigation();
        }

        void Up_Click(object sender, RoutedEventArgs e) => NavigateUp();

        void NavigateUp()
        {
            if (!ShowsFolder) return;
            AppState.I.GoUp();
        }

        void Refresh_Click(object sender, RoutedEventArgs e)
        {
            if (InUse is IRefreshable tool) { if (tool.CanRefresh) tool.Refresh(); }
            else RefreshScan(full: false);
        }

        // Overview always describes this PC, even when the open scan covers just one folder.
        internal async void RefreshScan(bool full)
        {
            if (InUse is Views.HomeView home && !AppState.I.IsScanning && !_refreshing)
            {
                string target = home.LocalTarget;
                if (target == null) return;
                if (!string.Equals(AppState.I.Tree?.Target, target, System.StringComparison.OrdinalIgnoreCase))
                {
                    if (full) await StartScanAsync(target, forceFull: true, resultView: "home");
                    else ScanOverview(target);
                    return;
                }
            }
            Rescan(full);
        }
    }
}
