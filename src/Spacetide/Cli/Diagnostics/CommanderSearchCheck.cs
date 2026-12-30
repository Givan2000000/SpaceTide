using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view commander --action commander-search</c>: the search of a panel in the real window, on a few small files made
    /// for the purpose: what it finds and where, its order, the ways out of it and back, the other places, and what can be done with what it
    /// found.  Writes <c>x.png.search.txt</c>, ending SEARCH PASSED or SEARCH FAILED.
    /// </summary>
    internal static class CommanderSearchCheck
    {
        internal static async Task<bool> Run(MainWindow main, string output)
        {
            bool all = true;
            var time = Stopwatch.StartNew();
            File.Delete(output + ".search.txt");
            void Say(string line) => File.AppendAllText(output + ".search.txt", line + Environment.NewLine);
            void Check(bool ok, string what)
            {
                all &= ok;
                Say($"{(ok ? "PASS" : "FAIL")} {what} ({time.ElapsedMilliseconds:N0} ms)");
                time.Restart();
            }
            async Task Idle() { for (int i = 0; i < 2; i++) await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
            async Task<bool> Until(Func<bool> done, int within = 8000)
            {
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < within; await Task.Delay(20)) if (done()) return true;
                return done();
            }
            var settings = Settings.Current;
            string root = Path.Combine(Path.GetTempPath(), "spacetide-search-" + Guid.NewGuid().ToString("N"));
            string from = Path.Combine(root, "From"), to = Path.Combine(root, "To"), deep = Path.Combine(from, "Deep"), deeper = Path.Combine(deep, "Deeper"), reports = Path.Combine(deep, "Reports"), other = Path.Combine(from, "Other");
            void Make(string folder, string name, int size, int day)
            {
                string path = Path.Combine(folder, name);
                File.WriteAllText(path, new string('x', size));
                File.SetLastWriteTime(path, new DateTime(2026, 3, day, 12, 0, 0));
            }
            var drives = HomeView.FakeDrives;
            var asked = main.ScansForSearchForTest = new List<string>();
            try
            {
                foreach (string folder in new[] { to, deeper, reports, other }) Directory.CreateDirectory(folder);
                Make(from, "report.txt", 100, 1);
                Make(from, "notes.txt", 10, 2);
                Make(from, "hidden report.txt", 20, 3);
                File.SetAttributes(Path.Combine(from, "hidden report.txt"), FileAttributes.Hidden);
                Make(deeper, "report final.txt", 500, 4);
                Make(other, "report final.txt", 900, 5);
                Make(reports, "picture.jpg", 50, 6);
                Make(to, "report elsewhere.txt", 5, 7);
                AppState.I.SetTree(null);
                AppState.I.Trees.Clear();   // (the made-up scan of the drive: what is searched here is on the real one)
                settings.CommanderHidden = settings.CommanderTyping = false;

                main.ShowView("commander");
                var page = main.GetView<CommanderView>("commander");
                page.Lay("h1(1,1)");
                await page.Settled();
                FilePanel left = page.PanelsForTest[0], right = page.PanelsForTest[1];
                right.Open(Path.GetPathRoot(root));
                await page.Settled();
                right.Search(true);
                await Idle();
                Check(right.PlacesForTest.Choices.Count == 3 && right.PlaceForTest == SearchPlace.Drive && right.PlacesForTest.Choices[1].IsChecked == true,
                    "a drive root offers just this folder, this drive and this PC, with the drive selected");
                right.PlaceForTest = SearchPlace.Here;
                Check(right.PlacesForTest.Choices[0].IsChecked == true && right.PlacesForTest.Chosen == "This folder only", "the first option at a drive root searches one level");
                right.Search(false);
                right.Open(to);
                left.Open(from);
                left.ToList();
                await page.Settled();
                var box = left.SearchField;
                string Names() => string.Join("/", (left.NamesForTest ?? new string[0]).OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
                async Task Look(string words)
                {
                    box.Text = words;
                    await Idle();
                    await page.Settled();
                    await Idle();
                }
                string[] Entries(FilePanel panel)
                {
                    IEnumerable<string> Of(ItemCollection items) => items.OfType<MenuItem>().Where(item => item.IsEnabled && item.Visibility == System.Windows.Visibility.Visible)
                        .SelectMany(item => new[] { item.Header as string ?? (item.Header as TextBlock)?.Text ?? "" }.Concat(Of(item.Items)));
                    return Of(page.MenuForTest(panel).Items).ToArray();
                }

                const string Four = "report final.txt/report final.txt/report.txt/Reports";
                Check(left.Searchable && !left.Searches && !left.Finds && left.NamesForTest.Length == 4, "the panel lists its folder, and its search is closed");
                left.Search(true);
                await Idle();
                Check(left.Searches && box.IsKeyboardFocusWithin && !left.Finds && left.PlaceForTest == SearchPlace.Folder && left.PlacesForTest.IsVisible && left.PlacesForTest.Choices.Count == 4,
                    "the search opens with the keyboard in it and offers the folder alone, subfolders too, this drive and this PC");
                left.PlaceForTest = SearchPlace.Here;
                await Look("report");
                Check(Names() == "report.txt" && asked.Count == 0 && left.SaidForTest.Contains("1 hidden"), "this folder only excludes matches below it and requests no scan: " + Names());
                left.PlaceForTest = SearchPlace.Folder;
                await page.Settled();
                await Idle();
                Check(left.Finds && Names() == Four, "finds files and folders in the folder and the folders inside: " + Names());
                Check(left.Folder == from && !left.Opens && left.HoldsFiles && page.CanUp && asked.Count == 0, "the panel is still at its folder, and no drive is scanned for a search of a folder");
                Check(left.SaidForTest.StartsWith("3 files, 1 folder|") && left.ActiveFilters.Title == "Found:" &&
                    left.ActiveFilters.Summary == "4 items" && left.ActiveFilters.IsVisible && left.SearchTime.IsVisible &&
                    left.SearchTime.HorizontalAlignment == System.Windows.HorizontalAlignment.Right && left.SearchTime.Text.EndsWith("ms"),
                    "the search counts visible matches and times the search at the right: " + left.SaidForTest + ", " + left.SearchTime.Text);
                Check(left.SaidForTest.Contains("1 hidden"), "a hidden file is left out and counted, as in a folder: " + left.SaidForTest);
                left.PickForTest("Reports");
                var row = left.One;
                Check(row?.Path == reports && row.IsFolder && row.Where == "Deep", "a folder found says where it is: " + row?.Where);
                left.PickForTest("report.txt");
                Check(left.One?.Where == "This folder" && left.One.Path == Path.Combine(from, "report.txt"), "one straight in the folder says so: " + left.One?.Where);

                left.SortForTest("size");
                await page.Settled();
                Check(string.Join("/", left.NamesForTest.Where(name => name != "Reports")) == "report final.txt/report final.txt/report.txt", "sorted by size: " + string.Join("/", left.NamesForTest));
                left.PickForTest("report final.txt");
                Check(left.PickedPaths().Length == 2 && left.PickedPaths()[0].StartsWith(other, StringComparison.OrdinalIgnoreCase), "two of the same name stay two, the larger first");

                // ---- what can be done with them
                var menu = Entries(left);
                Check(!menu.Contains("Show in its folder") && menu.Contains("Copy") && menu.Contains("Cut") && menu.Contains("Make a ZIP file"), "several found files have the menu of files");
                Check(page.OtherForTest == right && page.CopyBtn.IsEnabled && page.MoveBtn.IsEnabled && !page.NewFolder.IsEnabled && page.DeleteBtn.IsEnabled,
                    "they can go to the other panel and to the Recycle Bin, and there is no new folder in a list of results");
                left.PickForTest("Reports");
                menu = Entries(left);
                Check(menu.First(entry => entry.Length > 0) == "Show in its folder" && menu.Contains("Open") && menu.Contains("Show in Disk usage"), "one found folder can be shown where it is, opened, and shown in Disk usage: " + string.Join(", ", menu.Take(12)));
                left.PickForTest("");
                menu = Entries(left);
                Check(!menu.Any(entry => entry.StartsWith("Paste") || entry.StartsWith("New folder")) && menu.Contains("Select all"), "beside the results there is nothing to paste into: " + string.Join(", ", menu));
                var zip = new ZipMaker(new[] { Path.Combine(deeper, "report final.txt"), Path.Combine(other, "report final.txt") }, default);
                Check(string.Join("/", zip.Found.Select(one => one.Name)) == "report final.txt/report final (2).txt", "two of the same name both get into one ZIP file");
                page.Current.ToList();
                page.PreviousForTest(right);
                right.PickForTest("1");
                await Idle();
                Check(right.PickedPaths().Length == 1 && !page.CopyBtn.IsEnabled && !page.MoveBtn.IsEnabled, "results are no place to copy to: " + page.CopyBtn.ToolTip);
                page.PreviousForTest(left);

                // ---- a filter over the results, and out again
                left.Filter(true);
                left.FilterForTest("final");
                await page.Settled();
                Check(left.Finds && Names() == "report final.txt/report final.txt" && !left.Searches, "a filter works on what was found");
                left.Filter(false);
                await page.Settled();
                Check(left.Finds && left.Searches && Names() == Four, "closed, all that was found and the search are back");

                // ---- ways out and back
                left.Open(reports);
                await page.Settled();
                Check(!left.Finds && !left.Searches && left.Folder == reports && Names() == "picture.jpg", "a found folder opens as any other");
                left.Back();
                await page.Settled();
                Check(left.Finds && left.Folder == from && box.Text == "report" && Names() == Four, "Back shows the results again, with their words");
                left.Back();
                await page.Settled();
                Check(!left.Finds && left.Folder == from && left.NamesForTest.Length == 4 && box.Text == "", "Back once more, the folder the search began in");
                left.Forward();
                await page.Settled();
                Check(left.Finds && box.Text == "report" && Names() == Four, "Forward finds them once more");
                left.Up();
                await page.Settled();
                Check(!left.Finds && !left.Searches && left.Folder == from && left.NamesForTest.Length == 4, "Up leaves the results for their folder");

                // ---- filters in words, patterns, nothing found
                left.Search(true);
                await Look("report size:>200");
                Check(Names() == "report final.txt/report final.txt", "the filters of the Search guide work here: " + Names());
                SearchView.Choose(box, new SearchView.Offer(NameSearch.TermKind.Folders, "folder:", "Folders"));
                Check(box.Text.Contains("folder:"), "a filter can be chosen: " + box.Text);
                box.RegexEnabled = true;
                await Look("^rep.*l\\.txt$");
                Check(Names() == "report final.txt/report final.txt", "a regular expression finds: " + Names());
                await Look("[");
                Check(left.NamesForTest.Length == 0 && left.NoneForTest.IsVisible, "one that is not finished finds nothing and says why: " + left.NoneForTest.Text);
                box.RegexEnabled = false;
                await Look("elsewhere");
                Check(left.NamesForTest.Length == 0 && left.NoneForTest.IsVisible && left.NoneForTest.Heading.Length > 0, "with nothing found in the folder the panel says so: " + left.NoneForTest.Heading);

                // ---- another place: the drive, which no scan here has.  It is stopped at once: only the way there is looked at.
                string drive = Path.GetPathRoot(root);
                HomeView.FakeDrives = null;   // (while drives are made up no real one is read)
                left.PlaceForTest = SearchPlace.Drive;
                await Until(() => left.LooksForTest && left.StopForTest.IsVisible || asked.Count > 0);
                Check(left.Finds && left.PlaceForTest == SearchPlace.Drive && left.LooksForTest, "the whole drive is looked through for the same words: " + left.PlaceForTest + ", " + left.SaidForTest + ", " + string.Join("/", left.NamesForTest.Take(5)));
                Check(await Until(() => asked.Contains(drive, StringComparer.OrdinalIgnoreCase) || !left.LooksForTest) && (asked.Count > 0 || !left.LooksForTest), "a drive no scan has is scanned behind the search: " + string.Join(", ", asked));
                if (left.StopForTest.IsVisible) left.StopForTest.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check(await Until(() => !left.LooksForTest) && !left.StopForTest.IsVisible, "Stop ends it, and the button goes");
                left.PlaceForTest = SearchPlace.Folder;
                HomeView.FakeDrives = drives;

                // ---- the list keeps up with the drive
                await Look("report");
                left.PickForTest("report.txt");
                string named = Path.Combine(from, "report new.txt");
                File.Move(Path.Combine(from, "report.txt"), named);
                left.Renamed(Path.Combine(from, "report.txt"), "report new.txt");
                await page.Settled();
                Check(Names() == "report final.txt/report final.txt/report new.txt/Reports" && left.One?.Path == named, "a found file that was renamed has its new name and stays selected: " + Names());
                File.Delete(named);
                AppState.I.TellChanged(new[] { named }, DateTime.UtcNow);
                Check(await Until(() => Names() == "report final.txt/report final.txt/Reports"), "one that was deleted leaves the results: " + Names());

                // ---- tabs, and the other panel
                left.Add(to);
                await page.Settled();
                Check(!left.Finds && !left.Searches && Names() == "report elsewhere.txt", "a new tab shows its folder");
                left.GoTo(0);
                await page.Settled();
                Check(left.Finds && left.Searches && box.Text == "report" && Names() == "report final.txt/report final.txt/Reports", "the first tab still has its search");
                Check(right.SearchField != box && !right.Searches && right.Opens, "the other panel is as it was");
                left.Search(false);
                await page.Settled();
                Check(!left.Finds && left.Folder == from, "closed, the folder is back");
                left.Close(1);

                // ---- the shortcuts and the guide, as in Disk usage
                main.OpenSearch();
                await Idle();
                Check(left.Searches && box.IsKeyboardFocusWithin, "Ctrl+Shift+F opens the search of the panel in use");
                main.ToggleSearchGuide();
                await Idle();
                Check(box.GuideOpen && !right.SearchField.GuideOpen, "the Search guide opens for it");
                main.ToggleSearchGuide();
                Check(!box.GuideOpen, "and closes");
                left.Search(false);
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                main.ScansForSearchForTest = null;
                HomeView.FakeDrives = drives;
                foreach (var panel in main.GetView<CommanderView>("commander").PanelsForTest) panel.Open(null);
                await Idle();
                for (int i = 0; i < 20 && Directory.Exists(root); i++)
                {
                    try { Directory.Delete(root, true); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
                }
            }
            Say(all ? "SEARCH PASSED" : "SEARCH FAILED");
            return all;
        }
    }
}
