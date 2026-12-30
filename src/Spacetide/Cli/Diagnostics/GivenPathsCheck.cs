using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--view explore --action given-paths-check: what every page does with files, folders and drives dropped on it or pasted there, and
        /// with paths copied as text, on files made for it.  The clipboard of this PC is neither read nor written, and nothing is copied or moved.</summary>
        async Task<bool> CheckGivenPaths(string output)
        {
            var report = new List<string>();
            bool ok = true;
            void Check(bool pass, string what) { ok &= pass; report.Add((pass ? "PASS " : "FAIL ") + what); }
            async Task Idle() { for (int i = 0; i < 3; i++) await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
            async Task<bool> Until(Func<bool> done, int within = 8000)
            {
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < within; await Task.Delay(20)) if (done()) return true;
                return false;
            }
            static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            string root = Path.Combine(Path.GetTempPath(), "spacetide-given-" + Guid.NewGuid().ToString("N"));
            string album = Path.Combine(root, "Album; 50%, two"), other = Path.Combine(root, "Other"), sub = Path.Combine(album, "sub");
            string one = Path.Combine(album, "one.txt"), two = Path.Combine(album, "two.txt"), gone = Path.Combine(album, "gone.txt"), drive = Path.GetPathRoot(root);
            var pasted = new List<string>();
            string copiedText = null;
            PasteHere.Started = (order, folder) => pasted.Add((order ?? "pasted") + " into " + FileTree.NameIn(folder));
            Actions.TextCopied = text => copiedText = text;
            FileDrag.Dragged = (files, movable) => { };
            bool side = Settings.Current.PagesAtSide;
            var s = AppState.I;
            try
            {
                Directory.CreateDirectory(sub);
                Directory.CreateDirectory(other);
                foreach (string file in new[] { one, two, Path.Combine(sub, "three.txt"), Path.Combine(other, "four.txt") }) File.WriteAllText(file, file);
                Settings.Current.PagesAtSide = true;   // (every page's name is there to drop on)
                ApplySidebar();
                await OpenExplorerItem(root);
                await Until(() => !IsBusy && s.Tree?.LiveSession == null && s.Tree?.FindByPath(one) >= 0);
                await Idle();

                IntPtr target = AdminDrop.TargetOf(new WindowInteropHelper(this).Handle);
                Check(target != IntPtr.Zero, "the window takes drops");
                async Task<(string Said, DragDropEffects Effect)> Drop(FrameworkElement on, string[] paths, bool letGo = true, double x = .5, double y = .5)
                {
                    var at = on.PointToScreen(new Point(on.ActualWidth * x, on.ActualHeight * y));
                    string said = null;
                    DragEventHandler listen = (o, e) => said = DropPointer.Shown ?? said;
                    AddHandler(DragDrop.DragOverEvent, listen, true);
                    var effect = AdminDrop.Drop(target, paths, (int)at.X, (int)at.Y, 0, letGo);
                    RemoveHandler(DragDrop.DragOverEvent, listen);
                    await Idle();
                    return (said, effect);
                }
                async Task Paste(IDataObject copied)
                {
                    V.Copied = copied;
                    PressForTest(Key.V, ModifierKeys.Control);
                    await Idle();
                }
                static IDataObject Files(params string[] paths) => new DataObject(DataFormats.FileDrop, paths);
                static IDataObject Text(string text) => new DataObject(DataFormats.UnicodeText, text);
                async Task Show(string page)
                {
                    CloseSheet();
                    ShowView(page);
                    await Until(() => _current == page && !IsBusy);
                    await Idle();
                    Keyboard.ClearFocus();
                }
                string Page(string key) => NameOf(key);

                // ---- the pages about a place: a folder dropped, a file dropped, a file copied and pasted, a path pasted as text
                foreach (var (page, at) in new (string, Func<string>)[]
                {
                    ("files", () => GetView<LargestFilesView>("files").Locations.Target),
                    ("types", () => GetView<FileTypesView>("types").Locations.Target),
                    ("changes", () => GetView<GrowthView>("changes").Locations.Target),
                })
                {
                    await Show(page);
                    var said = await Drop(HostInUse, new[] { album });
                    Check(await Until(() => Same(at(), album)) && said.Said == "Show in " + Page(page), $"{page}: a folder dropped is shown there ({said.Said}; {at()})");
                    await Until(() => !IsBusy);
                    await Drop(HostInUse, new[] { Path.Combine(other, "four.txt") });
                    Check(await Until(() => Same(at(), other)), $"{page}: of a file, the folder it is in ({at()})");
                    await Until(() => !IsBusy);
                    Keyboard.ClearFocus();
                    await Paste(Files(sub));
                    Check(await Until(() => Same(at(), sub)), $"{page}: a folder copied in File Explorer and pasted ({at()})");
                    await Until(() => !IsBusy);
                    Keyboard.ClearFocus();
                    await Paste(Text("\"" + album + "\""));
                    Check(await Until(() => Same(at(), album)) && _current == page, $"{page}: a path pasted as text ({at()})");
                    await Until(() => !IsBusy);
                    Keyboard.ClearFocus();
                    ToastSaid = null;
                    await Paste(Text(gone));
                    Check(await Until(() => ToastSaid != null) && ToastSaid.Contains(gone) && Same(at(), album), $"{page}: a path that is not there is said, and nothing changes ({ToastSaid})");
                    await Paste(Text("just some words"));
                    Check(_current == page && Same(at(), album), $"{page}: other text does nothing");
                }

                string link = Path.Combine(other, "to sub.lnk");
                object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                object made = shell.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { link });
                made.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, made, new object[] { sub });
                made.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, made, null);
                await Show("files");
                await Drop(HostInUse, new[] { link });
                Check(await Until(() => Same(GetView<LargestFilesView>("files").Locations.Target, sub)), $"files: a shortcut to a folder shows that folder ({GetView<LargestFilesView>("files").Locations.Target})");
                await Until(() => !IsBusy);

                await Show("drives");
                var health = GetView<DrivesView>("drives");
                var drop = await Drop(HostInUse, new[] { one });
                Check(await Until(() => Same(health.Locations.Target, drive)) && drop.Said == "Show in " + Page("drives"), $"drives: the drive a file is on ({drop.Said}; {health.Locations.Target})");

                // ---- Overview and Disk usage
                await Show("home");
                drop = await Drop(HostInUse, new[] { drive }, letGo: false);
                Check(drop.Said == "Show in " + Page("home"), $"home: a drive is shown on the page itself ({drop.Said})");
                drop = await Drop(HostInUse, new[] { sub });
                Check(await Until(() => _current == "explore" && s.Tree != null && s.Folder >= 0 && Same(s.Tree.GetPath(s.Folder), sub)) && drop.Said == "Show in Disk usage", $"home: a folder opens in Disk usage ({drop.Said})");
                var explore = GetView<ExploreView>("explore");
                string Open() => s.Tree != null && s.Folder >= 0 ? s.Tree.GetPath(s.Folder) : null;
                await Idle();
                Keyboard.ClearFocus();
                await Paste(Text(other));
                Check(await Until(() => Same(Open(), other)) && pasted.Count == 0, $"explore: a path pasted as text goes there ({Open()})");
                await Idle();
                explore.TreeList.Focus();
                await Paste(Text(one));
                Check(await Until(() => s.Tree.FindByPath(one) == s.Selected) && pasted.Count == 0, "explore: with the keyboard in the list too, and a file is selected");
                await Idle();
                Keyboard.ClearFocus();
                await Paste(Files(Path.Combine(other, "four.txt")));
                Check(await Until(() => pasted.Count == 1), "explore: a file copied in File Explorer is still pasted into the folder (" + string.Join(", ", pasted) + ")");
                pasted.Clear();
                await OpenExplorerFolder(other);
                await Idle();
                explore.TreeList.UnselectAll();
                Keyboard.ClearFocus();
                copiedText = null;
                PressForTest(Key.C, ModifierKeys.Control | ModifierKeys.Shift);
                Check(copiedText != null && Same(copiedText.Trim('"'), Open()), $"explore: Ctrl+Shift+C with nothing selected copies the path of the open folder ({copiedText})");

                // ---- Files
                drop = await Drop(NavCommander, new[] { one, two });
                CommanderView panels = GetView<CommanderView>("commander");
                bool Picks(params string[] paths) => _current == "commander" && Same(panels.Current.Folder, FileTree.Above(paths[0])) &&
                    panels.Current.PickedPaths().OrderBy(p => p, StringComparer.OrdinalIgnoreCase).SequenceEqual(paths, StringComparer.OrdinalIgnoreCase);
                Check(await Until(() => Picks(one, two)) && drop.Said == "Show in " + Page("commander"), $"commander: files dropped on its name are shown and selected in their folder ({drop.Said}; {panels.Current.Folder})");
                await Paste(Text(Path.Combine(other, "four.txt")));
                Check(await Until(() => Picks(Path.Combine(other, "four.txt"))) && pasted.Count == 0, $"commander: a path pasted as text goes there ({panels.Current.Folder})");
                await Paste(Text(album));
                Check(await Until(() => Same(panels.Current.Folder, album)) && pasted.Count == 0, $"commander: a folder's path opens the folder ({panels.Current.Folder})");
                await Until(() => panels.Current.HoldsFiles);
                await Paste(Files(Path.Combine(other, "four.txt")));
                Check(await Until(() => pasted.Count == 1) && Same(panels.Current.Folder, album), "commander: a file copied in File Explorer is still pasted into the folder (" + string.Join(", ", pasted) + ")");
                pasted.Clear();

                // ---- the tools that look through a place
                await Show("dupes");
                var finds = GetView<DuplicatesView>("dupes");
                finds.SetLocations(other);
                drop = await Drop(HostInUse, new[] { album });
                Check(await Until(() => Same(finds.ScopeButton.Target, ScanSet.Canonical(new[] { album, other }))) && drop.Said == "Look for duplicates here", $"dupes: a folder dropped is looked through too ({drop.Said}; {finds.ScopeButton.Target})");
                await Paste(Text(sub));
                Check(await Until(() => Same(finds.ScopeButton.Target, sub)), $"dupes: a folder inside these narrows the search to it ({finds.ScopeButton.Target})");

                await Show("recover");
                var restores = GetView<RecoverView>("recover");
                await Until(() => restores.TakesLocations);
                drop = await Drop(HostInUse, new[] { album });
                Check(await Until(() => Same(restores.SelectedLocations, album)) && drop.Said == "Look for deleted files here", $"recover: a folder dropped ({drop.Said}; {restores.SelectedLocations})");
                await Until(() => restores.TakesLocations);
                Keyboard.ClearFocus();
                await Paste(Text(gone));
                Check(await Until(() => restores.Search.Text == "\"gone.txt\"") && Same(restores.SelectedLocations, album), $"recover: the path of a file that is gone looks for it where it was ({restores.Search.Text})");
                restores.Search.Text = "";

                await Show("clean");
                drop = await Drop(HostInUse, new[] { album });
                Check(await Until(() => V.All<LocationButton>(this).Any(button => button.IsVisible && Same(button.Target, album))) && drop.Said == "Look for project build folders here", $"clean: build folders are looked for there ({drop.Said})");
                Check(await Until(() => GetView<CleanupView>("clean").Items.SelectedItem is CleanRow { Group: CleanRow.Builds }), "clean: ... and the list goes to them");

                var app = new InstalledApp { Name = "Tidewalker", Publisher = "Saltline", RegistryPath = "check\\Tidewalker", Source = "All users", DiskFolder = album, UninstallString = "none" };
                Cli.DemoApps.Show(InstalledApps.ForTest(app));
                await Show("apps");
                var installed = GetView<AppsView>("apps");
                await Until(() => installed.List.Items.Count == 1);
                drop = await Drop(HostInUse, new[] { one });
                Check(await Until(() => (installed.List.SelectedItem as AppRow)?.Name == app.Name) && drop.Said == "Show in " + Page("apps"),
                    $"apps: a file of an app selects the app ({drop.Said}; {installed.List.Items.Count} listed, in {string.Join(", ", installed.List.Items.OfType<AppRow>().Select(row => row.Folder))})");
                Keyboard.ClearFocus();
                await Paste(Files(other));
                Check(await Until(() => Same(installed.Locations.Target, other)) && installed.List.SelectedItem == null, $"apps: another folder shows the apps that are in it ({installed.Locations.Target})");

                // ---- the logs, which also know what is gone
                await Show("log");
                drop = await Drop(HostInUse, new[] { one, two });
                Check(await Until(() => GetView<LogView>("log").Search.Text == $"\"{one}\" | \"{two}\"") && drop.Said == "Show in " + Page("log"), $"log: what was done with these files ({drop.Said}; {GetView<LogView>("log").Search.Text})");
                Keyboard.ClearFocus();
                await Paste(Text(gone));
                Check(await Until(() => GetView<LogView>("log").Search.Text == "\"" + gone + "\""), "log: also with one that is gone");
                GetView<LogView>("log").Search.Text = "";
                await Show("scans");
                drop = await Drop(HostInUse, new[] { one });
                Check(await Until(() => GetView<LogView>("scans").Search.Text == "\"" + drive + "\"") && drop.Said == "Show in " + Page("scans"), $"scans: the scans of the drive it is on ({drop.Said}; {GetView<LogView>("scans").Search.Text})");
                GetView<LogView>("scans").Search.Text = "";
                CloseSheet();

                // ---- the three with a list
                await Show("rename");
                var names = GetView<RenameView>("rename");
                drop = await Drop(names.ListArea, new[] { one });
                Check(await Until(() => names.List.Items.Count == 1) && drop.Said == "Add to the list", $"rename: a file dropped is on the list ({drop.Said})");
                Keyboard.ClearFocus();
                await Paste(Text("\"" + two + "\"\r\n\"" + Path.Combine(other, "four.txt") + "\"\r\n"));
                Check(await Until(() => names.List.Items.Count == 3), $"rename: paths pasted as text are added too ({names.List.Items.Count})");

                await Show("delete");
                var deletions = GetView<DeleteFilesView>("delete").Picked;
                drop = await Drop(deletions, new[] { one });
                Check(await Until(() => deletions.Total == 1) && drop.Said == "Add to the list", $"delete: a file dropped is on the list ({drop.Said})");
                Keyboard.ClearFocus();
                await Paste(Text(two + "\r\n" + sub));
                Check(await Until(() => deletions.Total == 3), $"delete: paths pasted as text are added too ({deletions.Total})");
                await Drop(deletions, new[] { drive });
                Check(await Until(() => deletions.Missing.IsVisible) && deletions.Total == 3, "delete: a whole drive is left out, and the page says so");

                await Show("copy");
                var copying = GetView<CopyView>("copy");
                var (copies, to) = (copying.Picked, copying.To);
                drop = await Drop(copies, new[] { one });
                Check(await Until(() => copies.Total == 1) && drop.Said == "Add to the list" && to.Text.Length == 0, $"copy: a file dropped is on the list ({drop.Said})");
                Keyboard.ClearFocus();
                await Paste(Text(two));
                Check(await Until(() => copies.Total == 2), $"copy: a path pasted as text is added too ({copies.Total})");
                drop = await Drop(to, new[] { other });
                Check(await Until(() => Same(to.Text, other)) && drop.Said == "Use as destination" && copies.Total == 2, $"copy: a folder dropped on the box is the destination ({drop.Said}; {to.Text})");
                await Drop(to, new[] { one });
                Check(await Until(() => Same(to.Text, album)), $"copy: of a file, the folder it is in ({to.Text})");
                await Drop(to, new[] { link });
                Check(await Until(() => Same(to.Text, sub)), $"copy: of a shortcut to a folder, that folder ({to.Text})");
                drop = await Drop(to, new[] { drive });
                Check(await Until(() => Same(to.Text, drive)), $"copy: a drive ({to.Text})");
                drop = await Drop(to, new[] { sub, other });
                Check(await Until(() => copies.Total == 4) && drop.Said == "Add to the list" && Same(to.Text, drive), $"copy: several dropped on the box go on the list ({drop.Said}; {copies.Total})");
                to.Focus();
                await Idle();
                Check(to.IsKeyboardFocusWithin, "copy: the box has the keyboard");
                V.Copied = Files(other);
                Check(FolderBox.TakesPaste(Key.V, ModifierKeys.Control) && ApplicationCommands.Paste.CanExecute(null, to), "copy: a folder copied in File Explorer can be pasted in the box");
                ApplicationCommands.Paste.Execute(null, to);
                Check(await Until(() => Same(to.Text, other)) && copies.Total == 4, $"copy: and is the destination then ({to.Text})");
                V.Copied = Files(one, two);
                Check(!FolderBox.TakesPaste(Key.V, ModifierKeys.Control), "copy: several are for the list");
                var text = new DataObjectPastingEventArgs(Text("\"" + album + "\""), false, DataFormats.UnicodeText);
                to.RaiseEvent(text);
                Check(text.DataObject.GetData(DataFormats.UnicodeText) as string == album, "copy: a path with quotes is pasted in the box without them");
                if (copying.Panes.SideShown)
                {
                    drop = await Drop(copying.Panes.Side as FrameworkElement, new[] { sub });
                    Check(await Until(() => Same(to.Text, sub)) && drop.Said == "Use as destination" && copies.Total == 4, $"copy: a folder dropped on the pane of the destination ({drop.Said}; {to.Text})");
                    drop = await Drop(copying.Panes.Side as FrameworkElement, new[] { Path.Combine(other, "four.txt") });
                    Check(await Until(() => copies.Total == 5) && drop.Said == "Add to the list" && Same(to.Text, sub), $"copy: a file there goes on the list ({drop.Said}; {copies.Total})");
                }
                else report.Add("NOTE the pane of the destination is folded, so dropping on it was not tried");

                // ---- where files are for nothing
                foreach (string page in new[] { "settings", "about" })
                {
                    await Show(page);
                    drop = await Drop(HostInUse, new[] { sub });
                    Check(drop.Effect == DragDropEffects.None && _current == page, $"{page}: takes none");
                }
                Check(pasted.Count == 0, "nothing was copied or moved");
            }
            catch (Exception ex) { Check(false, "the check ran to its end: " + ex); }
            finally
            {
                V.Copied = null;
                PasteHere.Started = null;
                Cli.DemoApps.Show();
                Actions.TextCopied = null;
                FileDrag.Dragged = null;
                Settings.Current.PagesAtSide = side;
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
            report.Add(ok ? "GIVEN PATHS PASSED" : "GIVEN PATHS FAILED");
            File.WriteAllLines(output + ".given.txt", report);
            return ok;
        }
    }
}
