using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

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
            var own = InUse as IBrowses;
            LocationNav.Visibility = own == null ? Visibility.Visible : Visibility.Collapsed;   // (Commander's panels have these buttons themselves; the keys stay)
            BackBtn.IsEnabled = _sheet != null || own?.CanBack == true || state.CanGoBack;
            BackBtn.ToolTip = (own?.CanBack ?? state.PageBack == _current) ? Words.Get("Back to the previous folder (Alt+Left)") : Words.Get("Back to the previous page (Alt+Left)");
            ForwardBtn.IsEnabled = own?.CanForward == true || state.CanGoForward;
            UpBtn.IsEnabled = own?.CanUp ?? folder && state.ExploreRoot >= 0 && state.ExploreRoot != state.Tree.Root;

            // what the page shows is what Refresh reads again: its own list or readings, else the scan
            bool scan = InUse is Views.HomeView || PageLocation.Content != null;
            string target = RefreshTarget;
            var tool = InUse as IRefreshable;
            RefreshBtn.IsEnabled = tool?.CanRefresh ?? (scan && (target != null || state.IsScanning));
            RefreshBtn.ToolTip = Words.Keyed(tool?.RefreshTip) ?? (!scan ? Words.Get("Nothing on this page needs a refresh.") : state.IsScanning && !(InUse is Views.HomeView && target != null && !BeingScanned(target)) ? Words.Get("Stop or restart the scan (F5).")
                : target == null ? Words.Get("Nothing is scanned yet.")
                : string.Format(Words.Get("Refresh the scan of {0} (F5)."), LocationButton.Label(target)));
            RefreshMore.IsEnabled = tool == null && RefreshBtn.IsEnabled && target != null;
        }

        /// <summary>The place whose scan the page shows.</summary>
        string RefreshTarget => InUse is Views.HomeView overview ? overview.LocalTarget : ShowsFolder ? AppState.I.BrowseTarget : AppState.I.Tree?.Target;

        /// <summary>The folder a full scan reads while the page shows a part of what was scanned: in Explore the one that is open, on other
        /// pages the place they look at.  Null: it reads all of that.</summary>
        string FolderToRescan
        {
            get
            {
                var state = AppState.I;
                if (!ShowsFolder || IsBusy) return null;
                int folder = InUse is Views.ExploreView ? state.Folder : state.ExploreRoot;
                if (folder < 0 || folder == state.Tree.Root) return null;
                string path = state.Tree.GetPath(folder);
                return ScanEngine.CanRescan(state.Tree, path) ? path : null;
            }
        }

        void RefreshMore_Click(object sender, RoutedEventArgs e) => ButtonMenu.Toggle(RefreshMore, BuildRefreshMenu);

        /// <summary>Under the arrow beside Refresh: everything read again, in the folder that is open or in all that was scanned.</summary>
        internal ContextMenu BuildRefreshMenu()
        {
            var built = new ContextMenu();
            string folder = FolderToRescan, all = folder != null ? AppState.I.Tree.Target : RefreshTarget;
            var scans = new List<(string, Action)>();
            if (folder != null) scans.Add((folder, () => RefreshScan(full: true)));
            if (all != null) scans.Add((all, () => RefreshScan(full: true, whole: true)));
            new PageMenu(built.Items).AddFullScans(scans);
            return built;
        }

        void Back_Click(object sender, RoutedEventArgs e) => NavigateBack();

        /// <summary>The mouse's back button does what Back and Alt+Left do, as in File Explorer and web browsers.</summary>
        protected override void OnPreviewMouseDown(System.Windows.Input.MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            EndTips();
            // what floats over the page closes with a click beside it, as menus do; the list of tasks alone stays while there is one in it
            if (_start?.IsMouseOver == false && _startOf?.IsMouseOver != true) CloseStart();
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
            else if (InUse is IBrowses { CanBack: true } own) own.Back();
            else ShowPlace(AppState.I.GoBack());
        }

        void Forward_Click(object sender, RoutedEventArgs e) => NavigateForward();

        /// <summary>Back can be taken back until one goes another way: another folder, or another page.</summary>
        void NavigateForward()
        {
            if (InUse is IBrowses { CanForward: true } own) own.Forward();
            else ShowPlace(AppState.I.GoForward());
        }

        void ShowPlace(string page)
        {
            if (page != null && page != _current) ShowView(page, rememberPane: false);
            else UpdateNavigation();
        }

        void Up_Click(object sender, RoutedEventArgs e) => NavigateUp();

        void NavigateUp()
        {
            if (InUse is IBrowses own) own.Up();
            else if (ShowsFolder) AppState.I.GoUp();
        }

        void Refresh_Click(object sender, RoutedEventArgs e)
        {
            if (InUse is IRefreshable tool) { if (tool.CanRefresh) tool.Refresh(); }
            else RefreshScan(full: false);
        }

        // Overview always describes this PC, even when the open scan covers just one folder.
        /// <param name="full">Everything is read again: in the folder that is open, or with <paramref name="whole"/> in all that was scanned.</param>
        internal async void RefreshScan(bool full, bool whole = false)
        {
            if (InUse is Views.HomeView home)
            {
                string target = home.LocalTarget;
                bool scans = AppState.I.IsScanning || _quietUpdate;   // (then the drives it does not have are scanned beside it)
                if (target == null && !scans && !_refreshing) return;
                if (target != null && (scans ? !BeingScanned(target) : !_refreshing && !string.Equals(AppState.I.Tree?.Target, target, System.StringComparison.OrdinalIgnoreCase)))
                {
                    await StartRequestedScan(target, resultView: "home", full: full);
                    return;
                }
            }
            if (full && !whole && FolderToRescan is string folder) await RescanFolder(folder);
            else await RescanAsync(full, interactive: true, whole: whole && FolderToRescan != null);
        }
    }
}
