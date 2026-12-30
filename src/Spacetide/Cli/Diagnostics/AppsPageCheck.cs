using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.UI;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view apps --action apps-check</c>: Apps &amp; games in the real window, on folders made for the purpose -
    /// measuring, sorting, filtering, choosing in the map, and what an uninstall left.  No uninstaller is started.  Writes
    /// <c>x.png.apps.txt</c>, ending APPS PAGE PASSED or APPS PAGE FAILED.
    /// </summary>
    internal static class AppsPageCheck
    {
        static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found) yield return found;
                foreach (var nested in Children<T>(child)) yield return nested;
            }
        }

        static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS " : "FAIL ") + what);
            string root = Path.Combine(Path.GetTempPath(), "spacetide-apps-page-" + Guid.NewGuid().ToString("N"));
            string Make(string file, int size)
            {
                string path = Path.Combine(root, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, new byte[size]);
                return path;
            }
            InstalledApp App(string name, string publisher, string version, int days, string folder, int mb = 0, string store = "") => new InstalledApp
            {
                Name = name, Publisher = publisher, Version = version, InstallDate = days < 0 ? null : DateTime.Today.AddDays(-days), Store = store, RegistryPath = "check\\" + name, Source = "All users",
                DiskFolder = folder == null ? "" : Path.Combine(root, folder), EstimatedBytes = (long)mb << 20, UninstallString = store.Length > 0 ? "steam://uninstall/1" : "none",
            };
            try
            {
                string save = Make(@"Games\Tidewalker\Saves\one.sav", 300_000), mod = Make(@"Games\Tidewalker\Mods\big.pak", 2_000_000);
                Make(@"Programs\Editor\editor.exe", 900_000);
                string old = Make(@"Programs\Old tool\tool.exe", 600_000);
                File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-400));
                Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(old), DateTime.UtcNow.AddDays(-400));
                InstalledApp game = App("Tidewalker", "Saltline", "9.8", 3, @"Games\Tidewalker", store: "Steam"), editor = App("Editor", "Harbor", "10.2", 90, @"Programs\Editor"),
                    tool = App("Old tool", "Harbor", "1.0", 500, @"Programs\Old tool"), driver = App("Driver", "Chips", "2", -1, null, mb: 1);
                AppState.I.SetTree(null);
                DemoApps.Show(InstalledApps.ForTest(game, editor, tool, driver));
                main.ShowView("apps");
                var page = main.GetView<AppsView>("apps");
                await Idle();
                List<AppRow> Rows() => page.List.Items.Cast<AppRow>().ToList();
                AppRow Of(string name) => Rows().First(row => row.Name == name);
                string Names() => string.Join(", ", Rows().Select(row => row.Name));
                Check(Rows().Count == 4 && page.NoMap.Visibility == Visibility.Visible && page.Map.Visibility == Visibility.Collapsed && Of("Driver").SizeText.StartsWith("~"), "without a scan the apps are listed with what Windows says, and the place of the map says what to do");
                Check(page.Found.Text == "3 apps and 1 game", "the head counts apps and games (" + page.Found.Text + ")");
                string Said(int at) => string.Join(" ", Children<TextBlock>((Figure)page.Figures.Children[at]).Select(text => text.Text));
                Check(Said(0) == "Games " + Format.Unknown + " 1 game" && Said(1).EndsWith("1 of 3 sizes known"), "a total says of how many the size is known (" + Said(0) + "; " + Said(1) + ")");
                Check(page.Panes.SideShown && page.MeasureHere.IsVisible && page.MeasureHere.IsEnabled, "and the empty place of the map has the button that measures");
                Check(!page.Act.IsEnabled && page.InExplore.Visibility == Visibility.Collapsed, "with no app chosen there is nothing to press");

                page.Locations.SetTarget(root);
                Click(page.MeasureHere);
                for (int i = 0; i < 1000 && !page.Locations.IsEnabled; i++) await Task.Delay(20);
                page.Locations.SetTarget(null);
                await Idle();
                Check(page.MeasuredSourceForTest != null && AppState.I.Tree == null, "measuring one place leaves Explore as it was");
                Check(Said(0).EndsWith("1 game") && Said(1).EndsWith("2 of 3 apps measured"), "with all measured the count stands alone (" + Said(0) + "; " + Said(1) + ")");
                Check(Of("Tidewalker").Bytes >= 2_300_000 && Of("Tidewalker").InScan && Of("Editor").Measured && !Of("Driver").Measured, "the folders are measured");
                Check(page.Map.Visibility == Visibility.Visible && page.NoMap.Visibility == Visibility.Collapsed, "the map is there now");
                Check(Names().StartsWith("Tidewalker") && page.Card.Text.StartsWith("3 of 4 measured"), "the largest is first, and the strip says how many were measured (" + page.Card.Text + ")");
                var kinds = page.Figures.Children.OfType<Figure>().Select(figure => string.Join(" ", Children<TextBlock>(figure).Select(text => text.Text))).ToList();
                Check(kinds.Count == 3 && kinds[2].Contains("1 app or game"), "one app has not changed for half a year (" + string.Join("; ", kinds) + ")");

                var headers = Children<GridViewColumnHeader>(page.List).Where(header => header.Focusable && header.Column != null).OrderBy(header => header.TabIndex).Select(header => header.Column);
                Check(headers.SequenceEqual(((GridView)page.List.View).Columns.Where(column => column != page.ActionsColumn)), "the headings that sort take the keyboard, in their order");
                Sort(page.InstalledColumn, Key.Space);
                Check(Names() == "Tidewalker, Editor, Old tool, Driver", "Space sorts by the day of installation, newest first (" + Names() + ")");
                Sort(page.InstalledColumn, Key.Enter);
                Check(Names() == "Old tool, Editor, Tidewalker, Driver", "Enter turns it round, and an unknown day stays last (" + Names() + ")");
                var columns = new ContextMenu();
                page.ColumnsForTest.AddChoices(new PageMenu(columns.Items));
                var version = columns.Items.OfType<MenuItem>().First(item => Equals(item.Header, "Version"));
                version.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Idle();
                Check(((GridView)page.List.View).Columns.Contains(page.VersionColumn), "Columns adds a column");
                Sort(page.VersionColumn, Key.Space);
                Check(Names() == "Editor, Tidewalker, Driver, Old tool", "versions are sorted as numbers (" + Names() + ")");

                page.List.SelectedItem = Of("Editor");
                await Idle();
                Check(page.Chosen.Visibility == Visibility.Visible && page.ChosenName.Text == "Editor" && page.Act.IsEnabled && ((TextBlock)page.Act.Content).Text == "Uninstall Editor…", "the chosen app is shown under the map");
                Check(Children<TextBlock>(page.Facts).Any(text => text.Text == editor.DiskFolder) && Children<TextBlock>(page.Facts).Any(text => text.Text == "10.2"), "with its folder and version");
                page.Search.Text = "harbor";
                await Idle();
                Check(Names() == "Editor, Old tool" && page.List.SelectedItem is AppRow { Name: "Editor" } && page.ActiveFilters.IsVisible, "the box finds publishers, and the choice stays (" + Names() + ")");
                page.KindGames.IsChecked = true;
                await Idle();
                Check(Rows().Count == 0 && page.Empty.Text.Length > 0 && !page.Act.IsEnabled && page.Chosen.Visibility == Visibility.Collapsed, "an app that is filtered out is no longer chosen");
                Click(page.ActiveFilters.ShowAllForTest);
                await Idle();
                Check(Names() == "Tidewalker" && page.KindGames.IsChecked == true && page.Search.Text == "" && !page.ActiveFilters.IsVisible && page.Found.Text == "1 game",
                    "Show all takes every filter off and stays in the open tab, which is none (" + Names() + ", " + page.Found.Text + ")");
                page.KindStore.IsChecked = true;
                await Idle();
                Check(Rows().Count == 0 && page.Empty.Heading == "No installed apps found." && !page.ActiveFilters.IsVisible, "a tab that holds nothing says so, not that filters hide it (" + page.Empty.Heading + ")");
                page.KindAll.IsChecked = true;
                await Idle();
                Check(Rows().Count == 4 && page.Found.Text == "3 apps and 1 game", "All lists everything again");
                page.List.SelectedItem = Of("Tidewalker");
                AppState.I.SetAppsForTest(AppState.I.Apps);
                await Idle();
                Check(page.List.SelectedItem is AppRow { Name: "Tidewalker" }, "the choice holds when the list is read again");

                var place = Children<TextBlock>(main.PageStart).FirstOrDefault(text => text.Text == "This PC");
                AppState.I.SetTree(page.MeasuredSourceForTest);
                main.ShowView("clean");
                await Idle();
                var other = Children<TextBlock>(main.PageStart).FirstOrDefault(text => text.Text == LocationButton.DriveName(Path.GetPathRoot(Environment.SystemDirectory)));
                Check(place != null && other != null && place.FontSize == other.FontSize && place.FontWeight == other.FontWeight, "Cleanup names its place in the same letters");
                main.ShowView("apps");

                // what an uninstaller left
                Directory.Delete(Path.GetDirectoryName(mod), true);
                Make(@"Games\Tidewalker\Logs\run.log", 50_000);
                page.ShowLeft(game, game.DiskFolder, 2_300_000);
                for (int i = 0; i < 500 && page.Left.Rows.Items.Count != 2; i++) await Task.Delay(20);
                await Idle();
                Check(page.Left.Rows.Items.Count == 2 && page.Left.IsVisible && page.Chosen.Visibility == Visibility.Collapsed && !page.Act.IsEnabled, "what is left is listed under the map, with nothing marked");
                Check(page.Left.Freed.Text.StartsWith("About") && Children<TextBlock>(page.Left).Any(text => text.Text == "May be your saved games"), "it says how much went, and what may be saved games (" + page.Left.Freed.Text + ")");
                page.List.SelectedItem = Of("Editor");
                await Idle();
                bool aside = page.Left.Visibility == Visibility.Collapsed && page.Chosen.Visibility == Visibility.Visible;
                page.List.UnselectAll();
                await Idle();
                Check(aside && page.Left.IsVisible, "it makes room for the details of an app, and is back when they are closed");
                CheckBox Box(string name) => Children<CheckBox>(page.Left.Rows).First(box => AutomationProperties.GetName(box) == name);
                var left = page.Left;
                var rows = left.Rows;
                rows.SelectAll();
                var selected = rows.SelectedItems.Cast<object>().ToArray();
                HeaderSort.GetOf(rows).Press("note");
                Check(selected.Length == 2 && rows.SelectedItems.Count == 2 && selected.All(rows.SelectedItems.Contains),
                    "sorting the leftovers keeps every selected row");
                rows.UnselectAll();
                await Idle();

                async Task ReadAgain()
                {
                    var previous = rows.ItemsSource;
                    left.LookAgain(read: true);
                    bool waiting = rows.ItemsSource == previous && left.CanAct;
                    for (int i = 0; i < 250 && rows.ItemsSource == previous; i++) await Task.Delay(20);
                    await Idle();
                    Check(!waiting && rows.ItemsSource != previous, "the next listing replaces the previous one before Delete is available");
                }

                string logs = Path.Combine(game.DiskFolder, "Logs");
                Click(Box("Logs"));
                await ReadAgain();
                Check(left.Marked.SequenceEqual(new[] { logs }), "an unchanged folder stays marked after refreshing the leftovers");
                Directory.Move(logs, Path.Combine(root, "old-logs"));
                if (VolumeInfo.ForPath(root).IsNtfs) Make(@"Games\Tidewalker\Logs\new.log", 123);
                else Make(@"Games\Tidewalker\Logs", 123);
                await ReadAgain();
                Check(!left.CanAct && left.Marked.Length == 0, "a replacement at the same path does not inherit a checkmark");

                var rules = IgnoredPaths.Current;
                try
                {
                    IgnoredPaths.Current = new IgnoredPaths(new[] { Path.GetDirectoryName(save) });
                    await ReadAgain();
                    if (!left.CanAct) Click(Box("Logs"));
                    Check(rows.Items.Count == 1 && left.Marked.SequenceEqual(new[] { logs }) && left.Freed.Text.Length == 0,
                        "a folder containing ignored saves is not offered as a whole, or their size reported as freed");
                    IgnoredPaths.Current = new IgnoredPaths(new[] { Path.GetDirectoryName(save), logs });
                    await ReadAgain();
                    Check(rows.Items.Count == 0 && !left.CanAct && left.Marked.Length == 0 && left.Says.Text == Words.Get(IgnoredPaths.ContainsIgnored),
                        "a folder with only ignored parts is not mistaken for an empty folder");
                    IgnoredPaths.Current = new IgnoredPaths(new[] { game.DiskFolder });
                    await ReadAgain();
                    Check(rows.Items.Count == 0 && !left.CanAct && left.Says.Text.StartsWith("Could not preview"), "a failed read leaves no old action");
                }
                finally { IgnoredPaths.Current = rules; }

                if (File.Exists(logs))
                {
                    File.Delete(logs);
                    Directory.Move(Path.Combine(root, "old-logs"), logs);
                }
                page.ShowLeft(game, game.DiskFolder, 2_300_000);
                for (int i = 0; i < 250 && rows.Items.Count != 2; i++) await Task.Delay(20);
                await Idle();
                Click(Box("Logs"));
                await Idle();
                Check(page.Act.IsEnabled && ((TextBlock)page.Act.Content).Text == "Add Logs to Delete…" && page.Left.Marked.SequenceEqual(new[] { Path.Combine(game.DiskFolder, "Logs") }), "one part can be handed to Delete");
                Click(Box("Saves"));
                Check(page.Left.Marked.SequenceEqual(new[] { game.DiskFolder }), "all of them are the folder itself");
                Click(Box("Saves"));
                Click(page.Act);
                await Idle();
                var delete = main.GetView<DeleteFilesView>("delete");
                Check(main.ViewHost.Content == delete && File.Exists(save) && Directory.Exists(Path.Combine(game.DiskFolder, "Logs")), "Delete opens, and nothing was deleted");
                Directory.Delete(game.DiskFolder, true);
                main.ShowView("apps");
                await Idle();
                Check(page.Left.App == null && page.Left.Visibility == Visibility.Collapsed, "without the folder nothing is left to show");
                var issues = TextAlignCheck.Find(page, "Apps");
                Check(issues.Count == 0, "the page's text lines up");
                report.AddRange(issues);

                void Sort(GridViewColumn column, Key key)
                {
                    var header = Children<GridViewColumnHeader>(page.List).First(h => h.Column == column);
                    header.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(header), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                }
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                AppState.I.SetTree(null);
                try { Directory.Delete(root, true); } catch (IOException ex) { report.Add("left behind: " + ex.Message); }
            }
            return MainWindow.FinishCheck(output + ".apps.txt", report, "APPS PAGE",
                !report.Any(line => line.StartsWith("FAIL ", StringComparison.Ordinal)));

            Task Idle() => main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle).Task;
        }
    }
}
