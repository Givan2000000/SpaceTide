#if TESTS
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The page in one of its states, for a picture.
    public partial class AppsView
    {
        public async void PrepareForRender(string action)
        {
            if (!CleanupView.NothingRunningForScreenshots) return;
            AppRow Named(string name) => _all.First(row => row.Name.StartsWith(name, StringComparison.Ordinal));
            if (action is null or "row-menu" or "view-menu" or "confirm" or "no-icons") Choose(Named("Lanternfall"));
            if (action is "no-icons") ShowIcons(false);
            switch (action)
            {
                case "estimate": Choose(Named("NVIDIA")); break;
                case "fixed": Choose(Named("Microsoft Edge")); break;
                case "store": KindStore.IsChecked = true; Choose(Named("Photo Viewer")); break;
                case "long": Choose(Named("Microsoft Visual C++")); break;
                case "games": KindGames.IsChecked = true; break;
                case "filtered": Search.Text = "microsoft"; break;
                case "no-match": Search.Text = "zebra"; break;
                case "location": Locations.SetTarget(@"C:\Program Files"); break;
                case "columns":
                    var look = new ContextMenu();
                    _columns.AddChoices(new PageMenu(look.Items));
                    foreach (var item in look.Items.OfType<MenuItem>().Where(item => Equals(item.Header, Words.Get("Version")) || Equals(item.Header, Words.Get("Location"))).ToArray())
                        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    break;
                case "unmeasured":
                case "nothing":
                case "reading":
                    _inventory = _apps.ForMeasurement(_tree = null);
                    _all = action == "unmeasured" ? AppRow.Measure(_inventory, null, out _) : new System.Collections.Generic.List<AppRow>();
                    long most = _all.Select(row => row.Bytes).DefaultIfEmpty().Max();
                    foreach (var row in _all) row.Most = most;
                    Total(0, 0, action == "unmeasured" ? null : Words.Get(action == "nothing" ? "No installed apps found." : "Reading the list of apps and games…"), known: action != "reading");
                    break;
                case "many":
                    Cli.DemoApps.Show(InstalledApps.ForTest(Enumerable.Range(0, 1000).Select(i => new InstalledApp
                    {
                        Name = "An app with quite a long name, as some have, number " + i, Publisher = "A company with a long name, too", Version = "1." + i, Source = "All users",
                        EstimatedBytes = (1000 - i) << 20, RegistryPath = "sample" + i, UninstallString = "none",
                    }).ToArray()));
                    Rebuild();
                    Choose(_all[0]);
                    break;
                case "left":
                case "left-one":
                case "left-empty":
                case "left-over":   // without the pane at the right
                    var gone = Named("Lanternfall").App;
                    long before = _tree.Alloc[gone.Node];
                    Cli.DemoApps.ShowWithout(gone.Name);
                    Rebuild();
                    Left.ShowForTest(Cli.DemoApps.Left(gone.Name, action == "left-empty"), gone, gone.DiskFolder, before, action == "left-one");
                    if (action == "left-over") Panes.SideOpen = false;
                    ShowChosen();
                    break;
            }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (action == "confirm") Actions.AskToUninstall(_main, _chosen.App, _chosen.Bytes);
            if (action == "row-menu") CleanupView.DrawMenu(RowMenu(_chosen), new Point(260, 190));
            if (action == "page-menu")
            {
                var menu = new ContextMenu();
                FillMenu(new PageMenu(menu.Items));
                CleanupView.DrawMenu(menu, new Point(1280, 68));
            }
        }
    }
}
#endif
