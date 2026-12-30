using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view clean --action clean-lists-check</c>: the cleaning lists in the real window, with a list, files and
    /// registry entries made for the purpose - turning them on, the question, what goes, what stays and the backup.  Nothing is
    /// downloaded.  Writes <c>x.png.lists.txt</c>, ending CLEANING LISTS PASSED or CLEANING LISTS FAILED.
    /// </summary>
    internal static class CleaningListsCheck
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

        static void Click(ButtonBase button)
        {
            if (button is CheckBox box && button.Name.Length > 0) box.IsChecked = box.IsChecked != true;     // (a click does; those of the list set themselves)
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            var report = new List<string>();
            bool passed = true;
            void Check(bool ok, string what) { passed &= ok; report.Add((ok ? "PASS " : "FAIL ") + what); }
            string root = Path.Combine(Path.GetTempPath(), "spacetide-lists-page-" + Guid.NewGuid().ToString("N")), key = @"Software\SpaceTide Checks\" + Guid.NewGuid().ToString("N");
            string Make(string folder, string name, int size)
            {
                Directory.CreateDirectory(Path.Combine(root, folder));
                string path = Path.Combine(root, folder, name);
                File.WriteAllBytes(path, new byte[size]);
                return path;
            }
            var saved = (Settings.Current.CleanWinapp2, Settings.Current.CleanWinapp3, Settings.Current.CleanRegistry);
            try
            {
                string own = Make("own", "page.bin", 900_000), log = Make(@"app\logs", "today.log", 400_000), keep = Make(@"app\logs", "keep.log", 100), other = Make(@"app\logs", "notes.txt", 100),
                    cached = Make(@"app\cache\deep", "a.bin", 700_000);
                using (var made = Registry.CurrentUser.CreateSubKey(key + @"\App\Recent")) { made.SetValue("1", "one"); made.SetValue("2", "two"); }
                string list = "; Version: 260101\n" +
                    $"[App Logs *]\nLangSecRef=3021\nDetectFile={root}\\app\nFileKey1={root}\\app\\logs|*.log|RECURSE\nExcludeKey1=FILE|{root}\\app\\logs\\|keep.log\n" +
                    $"[App Cache *]\nLangSecRef=3021\nWarning=It is slow the first time.\nDetectFile={root}\\app\nFileKey1={root}\\app\\cache|*.*|REMOVESELF\n" +
                    $"[App Recent Files *]\nLangSecRef=3021\nDetect=HKCU\\{key}\nRegKey1=HKCU\\{key}\\App\\Recent\n" +
                    $"[Not Here *]\nLangSecRef=3021\nDetectFile={root}\\other\nFileKey1={root}\\app|*.*|RECURSE\n";
                WinappStore.Two.UseForTest(list);
                WinappStore.Three.UseForTest(list.Replace("App Logs", "App Logs Again"));
                (Settings.Current.CleanWinapp2, Settings.Current.CleanWinapp3, Settings.Current.CleanRegistry) = (false, false, false);

                main.ShowView("clean");
                var page = main.GetView<CleanupView>("clean");
                // A scan open in the window may have project folders of its own.
                await page.SetProjectSource(root);
                for (int i = 0; i < 250 && !page.DevReady; i++) await Task.Delay(20);
                Check(page.DevReady, "the check's own project folder was read");
                await page.UseForTest(new List<CleanupItem> { new CleanupItem { Id = "own", Group = "Apps", Title = "Own check", Folders = { Path.Combine(root, "own") } } });
                await Idle();
                CleanRow Of(string name) => page.RowsForTest.FirstOrDefault(row => row.Name == name);
                int Rules() => page.RowsForTest.Count(row => row.Rule != null);
                Check(Rules() == 0 && !page.Lists.IsVisible, "without a choice there are no rules of a list");

                Click(page.ListsButton);
                await Idle();
                Check(page.Lists.IsVisible && page.Lists.Two.IsChecked == false && page.Lists.Three.IsChecked == false && page.Lists.Keys.IsChecked == false, "the button opens the lists, and all are off");
                Click(page.Lists.Two);
                await Measured();
                CleanRow logs = Of("App Logs"), cache = Of("App Cache"), section = page.SectionForTest("winapp2.ini");
                Check(!page.Panes.SideShown || page.Items.SelectedItem == section && !section.Folded, "what was turned on is shown: its section is chosen in the list");
                Check(Rules() == 2 && logs?.Files == 1 && logs.Bytes >= 400_000 && cache?.Files == 1 && logs.Marked == false && cache.Marked == false && Settings.Current.CleanWinapp2,
                    "a list that is turned on adds the rules that find something, none of them marked");
                Check(page.Lists.TwoSays.Text.Contains("260101") && page.Lists.TwoSays.Text.Contains("2 find something"), "and says so (" + page.Lists.TwoSays.Text + ")");
                Check(page.Lists.TwoFound.IsVisible && ((TextBlock)page.Lists.TwoFound.Children[1]).Text == "2 items, " + section.Size && !page.Lists.ThreeFound.IsVisible,
                    "with as much as its section in the list has (" + ((TextBlock)page.Lists.TwoFound.Children[1]).Text + ")");
                section.Folded = true;
                page.FilterForTest("own");
                await Idle();
                Click((Button)page.Lists.TwoFound.Children[0]);
                await Idle();
                Check(page.Items.Items.Contains(logs) && page.Items.SelectedItem == section && !section.Folded, "Show what it cleans goes there, also from a filter that hides it and a folded section");
                if (!page.Lists.IsVisible) Click(page.ListsButton);

                page.FilterForTest("winapp");
                await Idle();
                Check(page.Items.Items.Cast<CleanRow>().SequenceEqual(new[] { section }.Concat(page.Items.Items.Cast<CleanRow>().Skip(1))) && page.Items.Items.Count == 3 && page.Items.Items.Contains(logs) && page.Items.Items.Contains(cache),
                    "the name of a section finds all that is in it (" + string.Join(", ", page.Items.Items.Cast<CleanRow>()) + ")");
                page.FilterForTest("");
                await Idle();

                // the box of a section: not what the list warns about
                Click(BoxOf(page.Items, section));
                await Idle();
                Check(logs.Marked == true && cache.Marked == false && section.Marked == null && main.ToastSaid.StartsWith("1 rule was left unmarked"), "the box of a section marks its rules, and says that the one with a warning is left out (" + main.ToastSaid + ")");
                Click(BoxOf(page.Items, cache));
                await Idle();
                Check(section.Marked == true, "it is checked once all of them are");
                Click(BoxOf(page.Items, section));
                await Idle();
                Check(logs.Marked == false && cache.Marked == false && section.Marked == false, "and clears them all");
                Click(BoxOf(page.Items, page.SectionForTest("Apps")));
                await Idle();
                Check(Of("Own check").Marked == true && page.SectionForTest("Apps").Marked == true && logs.Marked == false, "the box of another section marks that one only");
                Click(page.ClearMarks);
                await Idle();
                Check(page.SectionForTest("Apps").Marked == false, "Clear marks clears its box too");

                // what is known stays while it is measured again, and so do the marks
                Click(BoxOf(page.Items, logs));
                await Idle();
                string size = logs.Size;
                Click(page.MeasureAgain);
                Check(!page.CanRefresh && logs.Size == size && logs.Marked == true && !page.Clean.IsEnabled && page.Lists.TwoFound.IsVisible, "sizes and marks stay while they are measured again, and nothing can be cleaned then");
                await Measured();
                Check(logs.Size == size && logs.Marked == true && page.Clean.IsEnabled, "and after it");
                Click(page.ClearMarks);

                Click(page.Lists.Keys);
                await Measured();
                var recent = Of("App Recent Files");
                Check(page.Lists.ShowKeys.IsVisible, "what is found in the registry can be shown too");
                page.FilterForTest("winapp2");
                await Idle();
                Check(page.Items.Items.Contains(recent) && page.Items.Items.Contains(logs), "the name of a list finds its registry entries too");
                page.FilterForTest("");
                await Idle();
                Check(Rules() == 3 && recent?.Files == 3 && recent.HasBox && recent.Marked == false && recent.Size.Length == 0, "the registry entries are a choice of their own, and have no size");

                Click(page.MarkSuggested);
                await Idle();
                Check(Of("Own check").Marked == true && page.RowsForTest.All(row => row.Rule == null || row.Marked == false), "Mark suggested marks no rule of a list");
                Click(page.ClearMarks);

                // winapp3.ini asks first
                string said = await Answer("Cancel", () => Click(page.Lists.Three));
                Check(said.Contains("dangerous") && page.Lists.Three.IsChecked == false && !Settings.Current.CleanWinapp3 && Rules() == 3, "winapp3.ini warns first, and Cancel leaves it off");
                await Answer("Turn on", () => Click(page.Lists.Three));
                await Measured();
                Check(Settings.Current.CleanWinapp3 && Rules() == 6 && Of("App Logs Again") != null, "with a yes its rules are listed too (" + Rules() + ")");
                Check(!page.SectionForTest("winapp3.ini").HasBox && Of("App Logs Again").HasBox, "but not marked as a whole: its section has no box");
                Click(BoxOf(page.Items, page.SectionForTest(WinappStore.Registry)));
                await Idle();
                Check(recent.Marked == true && page.RowsForTest.Count(row => row.Keys && row.Marked == true) == 1 && main.ToastSaid.StartsWith("Rules of winapp3.ini"), "nor are its registry entries, and it says so (" + main.ToastSaid + ")");
                Click(page.ClearMarks);
                long once = Of("Own check").Bytes + logs.Bytes + cache.Bytes;
                Check(page.CleanableForTest == once && page.HeadingForTest("winapp2.ini") == logs.Bytes + cache.Bytes, "files that both lists name count once (" + page.CleanableForTest + " of " + once + ")");
                Click(page.Lists.Three);
                await Idle();
                Check(!Settings.Current.CleanWinapp3 && Rules() == 3 && Of("App Logs") == logs, "turned off, they are gone at once");

                foreach (var row in new[] { logs, cache, recent }) Click(BoxOf(page.Items, row));
                await Idle();
                Check(page.Marked.Text.StartsWith("3 items marked"), "the rules are marked like any other item");
                Make(@"app\cache\deep", "b.bin", 300_000);
                said = await Answer("Cancel", () => Click(page.Clean));
                Check(File.Exists(log) && File.Exists(cached) && Entries() == 2 && logs.Marked == true, "Cancel removes nothing and keeps the marks");
                Check(said.Contains("3 files") && said.Contains("3 registry entries") && said.Contains("backup"), "the question counts what is there now, and says that a backup is saved");
                Check(said.Contains("The list warns: It is slow the first time. (App Cache)"), "and says what a list warns of, and in which rule");
                said = await Answer("Cancel", () => Click(ActOf(page.Items, cache)));
                Check(said.Contains("The list warns: It is slow the first time.") && !said.Contains("(App Cache)"), "the question of one rule says its warning too");
                said = await Answer("Cancel", () => Click(ActOf(page.Items, logs)));
                Check(!said.Contains("The list warns"), "a rule without a warning has none in its question");
                await Answer("Delete permanently", () => Click(page.Clean));
                for (int i = 0; i < 500 && (main.BusyOverlay.IsVisible || !page.Outcome.IsVisible); i++) await Task.Delay(20);
                await Measured();     // (the result is shown first, then the rows are measured again)
                Check(!File.Exists(log) && !Directory.Exists(Path.Combine(root, "app", "cache")) && File.Exists(keep) && File.Exists(other) && File.Exists(own), "what the rules named is gone, and nothing else");
                string backup = Directory.Exists(WinappStore.BackupFolder) ? Directory.GetFiles(WinappStore.BackupFolder, "*.reg").OrderBy(File.GetLastWriteTimeUtc).LastOrDefault() : null;
                Check(Entries() == -1 && backup != null && File.ReadAllText(backup).Contains(@"\App\Recent]"), "the registry entries are gone, and in the backup");
                Check(page.Outcome.IsVisible && page.Outcome.Rows.Items.Count == 3 && page.Outcome.Saved.IsVisible && !page.Lists.IsVisible, "the result lists each rule and shows the backup");
                Check(Rules() == 0, "rules with nothing left are no longer listed (" + string.Join(", ", page.RowsForTest.Where(row => row.Rule != null).Select(row => row.Name + " " + row.Files)) + ")");
                var log2 = FileHistory.Logs().Select(one => FileHistory.ReadRemoval(one.File, default)).FirstOrDefault(run => run?.Entries > 0);
                Check(log2?.Entries == 3 && log2.Backup == backup && log2.Deleted == 5, "the action log has the files, the two emptied folders, the entries and the backup");

                // entries alone
                using (var made = Registry.CurrentUser.CreateSubKey(key + @"\App\Recent")) made.SetValue("1", "one");
                Click(page.MeasureAgain);
                await Measured();
                recent = Of("App Recent Files");
                Check(recent?.Files == 2, "a rule that finds something again comes back");
                if (recent != null)
                {
                    said = await Answer("Save a backup and remove", () => Click(ActOf(page.Items, recent)));
                    for (int i = 0; i < 250 && Entries() != -1; i++) await Task.Delay(20);
                    await Idle();
                    Check(said.Contains("2 registry entries") && Entries() == -1 && Directory.GetFiles(WinappStore.BackupFolder, "*.reg").Length == 2, "registry entries alone have a question of their own, and a backup");
                }
                // two rules for one file
                log = Make(@"app\logs", "today.log", 400_000);
                await Answer("Turn on", () => { Click(page.ListsButton); Click(page.Lists.Three); });
                await Measured();
                logs = Of("App Logs");
                var twin = Of("App Logs Again");
                Check(logs != null && twin != null, "both rules for a file are listed");
                if (logs != null && twin != null)
                {
                    foreach (var row in new[] { logs, twin }) Click(BoxOf(page.Items, row));
                    await Idle();
                    Check(page.MarkedForTest == logs.Bytes, "marked, both free the file once (" + page.MarkedForTest + " of " + logs.Bytes + ")");
                    Click(BoxOf(page.Items, twin));
                    await Answer("Delete permanently", () => Click(page.Clean));
                    for (int i = 0; i < 500 && (main.BusyOverlay.IsVisible || !page.Outcome.IsVisible); i++) await Task.Delay(20);
                    await Idle();
                    Check(!File.Exists(log) && Rules() == 0, "with the file gone, neither of them is listed (" + Rules() + ")");
                }
                if (!page.Lists.IsVisible) Click(page.ListsButton);
                await Idle();
                Click(page.Lists.Three);
                Click(page.Lists.Two);
                await Idle();
                Check(Rules() == 0 && !Settings.Current.CleanWinapp2, "without a list nothing of it is left");
                var issues = TextAlignCheck.Find(page, "Cleaning lists");
                Check(issues.Count == 0, "the texts line up");
                report.AddRange(issues);

                // a long list: a cleaning list that is turned on shows its section far down, and turned off it goes back to the top
                Make(@"app\logs", "today.log", 400_000);
                using (var made = Registry.CurrentUser.CreateSubKey(key + @"\App\Recent")) made.SetValue("1", "one");
                await page.UseForTest(Enumerable.Range(0, 300).Select(i => new CleanupItem { Id = "own" + i, Group = "Apps", Title = "Own check " + i, Folders = { Path.Combine(root, "own") } }).ToList());
                await Idle();
                CheckBox first = BoxOf(page.Items, page.SectionForTest("Apps")), under = BoxOf(page.Items, Of("Own check 0"));
                double step = under.TranslatePoint(new Point(), page.Items).X - first.TranslatePoint(new Point(), page.Items).X;
                Check(Math.Abs(step - 22) < 0.6, "the boxes of the rows stand further in than the box of their section (" + step + ")");
                var scroll = GridColumns.ScrollOf(page.Items);
                foreach (var box in new[] { page.Lists.Two, page.Lists.Keys })
                {
                    if (box == page.Lists.Keys) { Click(page.Lists.Two); await Measured(); }
                    if (box.IsChecked == true) Click(box);
                    await Idle();
                    Click(box);
                    await Measured();
                    double down = scroll.VerticalOffset;
                    Click(box);
                    await Idle();
                    Check(down > 0 && scroll.VerticalOffset == 0, box.Name + " turned off, the list is at the top again (from " + down + " to " + scroll.VerticalOffset + ")");
                }
                Click(page.Lists.Two);
                await Idle();

                async Task Measured()
                {
                    await Task.Delay(100);
                    for (int i = 0; i < 500 && !page.CanRefresh; i++) await Task.Delay(20);
                    await Idle();
                }

                async Task<string> Answer(string answer, Action act)
                {
                    string text = null;
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                    timer.Tick += (s, e) =>
                    {
                        var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(window => window.IsVisible);
                        var button = dialog == null ? null : Children<Button>(dialog).FirstOrDefault(one => Equals(one.Content, answer));
                        if (button == null) return;
                        timer.Stop();
                        text = string.Join("\n", Children<TextBlock>(dialog).Select(one => one.Text));
                        Check(Children<Button>(dialog).Single(one => one.IsDefault).IsCancel, "Enter keeps everything");
                        Click(button);
                    };
                    timer.Start();
                    act();
                    for (int i = 0; i < 500 && timer.IsEnabled; i++) await Task.Delay(20);
                    timer.Stop();
                    await Idle();
                    return text ?? "";
                }
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                (Settings.Current.CleanWinapp2, Settings.Current.CleanWinapp3, Settings.Current.CleanRegistry) = saved;
                Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
                using (var left = Registry.CurrentUser.OpenSubKey(@"Software\SpaceTide Checks"))
                    if (left != null && left.SubKeyCount + left.ValueCount == 0) Registry.CurrentUser.DeleteSubKey(@"Software\SpaceTide Checks", throwOnMissingSubKey: false);
                try { Directory.Delete(root, true); } catch (IOException ex) { report.Add("left behind: " + ex.Message); }
                report.Add(passed ? "CLEANING LISTS PASSED" : "CLEANING LISTS FAILED");
                File.WriteAllLines(output + ".lists.txt", report);
            }
            return passed;

            // (-1: the key is not there)
            int Entries()
            {
                using var there = Registry.CurrentUser.OpenSubKey(key + @"\App\Recent");
                return there?.ValueCount ?? -1;
            }

            Task Idle() => main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle).Task;

            FrameworkElement InRow(ListView list, CleanRow row)
            {
                list.ScrollIntoView(row);
                list.UpdateLayout();
                return (FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(row);
            }
            Button ActOf(ListView list, CleanRow row) => Children<Button>(InRow(list, row)).Single();
            CheckBox BoxOf(ListView list, CleanRow row) => Children<CheckBox>(InRow(list, row)).Single();
        }
    }
}
