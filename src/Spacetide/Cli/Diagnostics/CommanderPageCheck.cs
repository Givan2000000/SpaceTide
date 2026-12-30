using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Scanning;
using Spacetide.UI;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view commander --action commander-check</c>: Commander in the real window, on files made for the purpose: ways
    /// through folders, tabs and panels, what changes outside, copies and moves with their questions, drops and names.  Writes
    /// <c>x.png.commander.txt</c>, ending COMMANDER PASSED or COMMANDER FAILED.
    /// </summary>
    internal static class CommanderPageCheck
    {
        static void CheckOrders(string folder, Action<bool, string> check)
        {
            var files = Core.Rename.FolderListing.List(folder);
            var read = new FolderContents(folder, default);
            check(files.Count == read.Count && files.All(file => read.Find(file.Name, exact: true) is var i && i >= 0 &&
                file.Attributes == read.Attributes(i) && file.Modified == read.Modified(i) && (file.IsFolder ? -1 : file.Size) == read.Size(i)),
                "the compact listing has every name, attribute, date and size of the full listing");

            string[] endings = { ".jpg", ".JPG", ".txt", ".7z", "", ".tar.gz", ".mp4" };
            var names = Enumerable.Range(0, 2048).Select(i => $"item {i * 7919 % 2048}{endings[i % endings.Length]}").ToArray();
            FolderContents Make(string[] items) => new FolderContents(folder, items, new long[items.Length],
                Array.ConvertAll(items, name => name.EndsWith(".7z", StringComparison.Ordinal) ? Native.FILE_ATTRIBUTE_DIRECTORY : 0u));
            bool SameOrder(FolderContents before, FolderContents after, string key, bool descending)
            {
                var order = before.Order("name", false, default);
                var full = after.Order(key, descending, default);
                var next = after.Order(key, descending, default, before, order);
                return Enumerable.Range(0, after.Count).All(i => (full?[i] ?? i) == (next?[i] ?? i));
            }
            var rows = Make(names);
            var more = Make(names.Take(400).Concat(new[] { "item 43a.txt" }).Concat(names.Skip(400)).ToArray());
            var equal = Make(new[] { "A.jpg", "a.JPG", "é.txt", "e\u0301.txt" }.Concat(names).ToArray());
            check(new[] { rows, equal }.All(list => SameOrder(list, list, "type", false) && SameOrder(list, list, "type", true)),
                "grouping by type in either direction keeps folders first and resolves Windows name ties just like a full sort");
            check(SameOrder(rows, more, "name", false) && SameOrder(more, rows, "name", false) &&
                SameOrder(rows, Make(names.Reverse().ToArray()), "name", false) && SameOrder(equal, rows, "name", false),
                "a refreshed name order agrees with a full sort after insertion, removal, reordering and several changes");

            var paths = Enumerable.Repeat(folder, 12).ToArray();
            using var stop = new System.Threading.CancellationTokenSource();
            bool stopped = false;
            try { Core.Cleanup.CleanupRunner.CountFolders(paths, stop.Token, _ => stop.Cancel()); }
            catch (OperationCanceledException) { stopped = true; }
            var counted = new int[paths.Length];
            Core.Cleanup.CleanupRunner.CountFolders(paths, default, i => System.Threading.Interlocked.Increment(ref counted[i]));
            check(stopped && counted.All(n => n == 1), "after stopping a folder count each row is visited once on the next count");
        }

        /// <summary>A folder that only administrators may change: what is new for it is made elsewhere and comes with their rights.</summary>
        static async Task CheckNewWithRights(MainWindow main, CommanderView page, FilePanel left, string root, Func<string, Action<Window>, Func<Task>, Task> answers, Func<Func<bool>, Task<bool>> until,
            Action<bool, string> check)
        {
            if (Core.Elevation.IsAdministrator) return;
            string shut = Path.Combine(root, "Only administrators"), packed = Path.Combine(root, "For them"), was = left.Folder;
            Directory.CreateDirectory(shut);
            Directory.CreateDirectory(packed);
            File.WriteAllText(Path.Combine(packed, "inside.txt"), "from the archive");
            string zip = packed + ".zip";
            new ZipMaker(new[] { packed }, default).Write(zip, _ => { }, default);
            string[] Left() => Directory.GetDirectories(Path.GetTempPath(), "SpaceTide-ZIP-" + System.Diagnostics.Process.GetCurrentProcess().Id + "-*").SelectMany(Directory.GetDirectories).ToArray();
            string There() => string.Join("|", Directory.GetFileSystemEntries(shut).Select(Path.GetFileName));
            int before = Left().Length, asked = 0;
            var (gave, copied, started) = (FilesOut.Given, V.Copied, PasteHere.Started);
            CopyPageCheck.Shut(shut, true);
            try
            {
                (FilesOut.Given, PasteHere.Started) = (null, null);
                // Where Windows gives the rights without asking anyone and the program that pastes is there, it is done for real.
                bool real = !Core.Elevation.WindowsAsks && PasteHere.CanAsk(new string[0], shut);
                if (!real) PasteHere.WithRights = (paths, folder, move, earlier) =>
                {
                    asked++;
                    CopyPageCheck.Shut(shut, false);
                    try
                    {
                        var plan = Core.Copy.CopyPlan.Make(paths, folder, Core.Copy.CopyClash.Skip, 2, default, move: move, earlier: earlier);
                        var result = Core.Copy.CopyRun.Run(plan, new Core.Copy.CopyOptions { Move = move }, default);
                        return (result.Failed + result.Skipped == 0, null);
                    }
                    finally { CopyPageCheck.Shut(shut, true); }
                };
                left.Open(shut);
                await page.Settled();
                V.Copied = new DataObject(DataFormats.Bitmap, System.Windows.Media.Imaging.BitmapSource.Create(4, 4, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[64], 16));
                string says = null;
                await answers("Cancel", window => says = window.Title + " " + string.Join(" ", V.All<TextBlock>(window).Select(text => text.Text)), () => PasteHere.Clipboard(main, shut));
                check(says?.StartsWith("Needs administrator rights.") == true && says.Contains(shut) && asked == 0 && There() == "" && Left().Length == before,
                    "a copied picture asks for administrator rights where they are needed, and after Cancel nothing is left: " + says + " " + There());
                main.Toast("Older", Words.Get("Undo"), () => { });
                bool undo = ApplicationCommands.Undo.CanExecute(null, main);
                await answers("Paste", null, () => PasteHere.Clipboard(main, shut));
                check(undo && !ApplicationCommands.Undo.CanExecute(null, main) && main.UndoNote != null,
                    "after a picture is pasted with administrator rights Ctrl+Z cannot undo the earlier action");
                main.EndUndo();
                check(await until(() => left.One is { } picture && picture.Name.EndsWith(".png") && new FileInfo(picture.Path).Length > 0) && (real || asked == 1) && Left().Length == before,
                    "with them" + (real ? ", which Windows gave," : "") + " it is there, and picked: " + left.One?.Name + " " + There());
                foreach (var (ending, name) in new[] { (null, "New for them"), (".txt", "new for them.txt") })
                {
                    Task question = null;
                    await answers("Create", window => V.All<TextBox>(window).First().Text = name, () =>
                    {
                        NewFolderDialog.Ask(main, shut, left.Has, left.GoTo, ending);
                        question = answers("Create", null, () => Task.CompletedTask);
                        return Task.CompletedTask;
                    });
                    await question;
                    check(await until(() => left.One?.Name == name), "a new " + (ending == null ? "folder" : "file") + " comes with them too, and is picked: " + left.One?.Name + " " + There());
                }
                await answers("Copy", null, () => ZipOut.Copy(main, page, new[] { FileTree.Join(zip, "For them") }, shut));
                string unpacked = Path.Combine(shut, "For them", "inside.txt");
                check(File.Exists(unpacked) && File.ReadAllText(unpacked) == "from the archive" && (real || asked == 4) && Left().Length == before, "files out of an archive come with them: " + There() + ", asked " + asked);
            }
            finally
            {
                PasteHere.WithRights = null;
                (FilesOut.Given, V.Copied, PasteHere.Started) = (gave, copied, started);
                CopyPageCheck.Shut(shut, false);
                left.Open(was);
                await page.Settled();
            }
        }

        /// <summary>The sizes of folders follow the scan they are from, in every panel that shows some of it, and all that wait for a scan are told.</summary>
        static async Task CheckNewerScans(MainWindow main, CommanderView page, FilePanel left, FilePanel right, string root, Action<bool, string> check)
        {
            string whole = Path.Combine(root, "Renewed"), inner = Path.Combine(whole, "Inner"), beside = Path.Combine(whole, "Beside"), leftWas = left.Folder, rightWas = right.Folder;
            foreach (string folder in new[] { inner, beside }) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Deep")).FullName, "one.bin"), new byte[5000]);
            var settings = Settings.Current;
            bool journal = settings.JournalRefresh;
            async Task<FileTree> Scan()
            {
                var options = settings.ScanOptionsFor(whole);
                return await Task.Run(() => Core.Scanning.ScanEngine.Scan(options, new Core.Scanning.ScanProgress(), default));
            }
            async Task<bool> Until(Func<bool> done)
            {
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 8000; await Task.Delay(20)) if (!left.Busy && !right.Busy && done()) return true;
                return done();
            }
            string Deep(FilePanel panel) { panel.PickForTest("Deep"); return panel.One?.Size; }
            string Sizes() => Deep(left) + ", " + Deep(right);
            string Known() => PlaceFinder.Held(Path.Combine(inner, "Deep")) is var (tree, node) && tree != null ? Format.Bytes(tree.Size[node]) : null;
            try
            {
                main.RememberToolScan(await Scan(), save: false);
                left.Open(inner);
                right.Open(beside);
                await page.Settled();
                page.PressPanel(left);
                string was = Known();
                check(was != null && Sizes() == was + ", " + was, "both panels have the sizes of their folders from one scan: " + Sizes());

                foreach (string folder in new[] { inner, beside }) File.WriteAllBytes(Path.Combine(folder, "Deep", "two.bin"), new byte[700000]);
                main.RememberToolScan(await Scan(), save: false);
                page.Scanned();
                string now = Known();
                check(now != was && await Until(() => Sizes() == now + ", " + now), "a newer scan brings new sizes to both, without a refresh: " + Sizes() + ", not " + was);

                // (one that cannot take in the changes: the line says from when the sizes are)
                settings.JournalRefresh = false;
                left.ReadAgain();
                check(await Until(() => left.SaidForTest.Contains("Checked again. Using scan from ")) && !left.SaidForTest.Contains("up to date"), "Refresh says from when the sizes are where the scan stays as it was: " + left.SaidForTest);
                settings.JournalRefresh = journal;
                var held = PlaceFinder.Held(whole).Tree;
                if (main.CanUpdate(held))
                {
                    File.WriteAllBytes(Path.Combine(inner, "Deep", "three.bin"), new byte[900000]);
                    left.ReadAgain();
                    check(await Until(() => Known() != now && Deep(left) == Known()) && await Until(() => left.SaidForTest.Contains("The list is up to date.")), "and brings them up to date where Windows recorded what changed: " + Deep(left));
                }

                // ---- a scan that is being renewed for one panel, when another begins a search in it, or the same one has its next letter
                held = PlaceFinder.Held(whole).Tree;
                int renewals = 0, told = 0;
                var gate = new TaskCompletionSource<bool>();
                Task Renew(FileTree tree) { renewals++; return gate.Task; }
                var first = PlaceFinder.Renewed(held, Renew);
                var second = PlaceFinder.Renewed(held, Renew);
                bool opened = await PlaceFinder.OpenSaved(new[] { inner }, () => told++);
                check(renewals == 1 && !second.IsCompleted && !opened && told == 0, "a scan is renewed once for all that ask for it");
                main.RememberToolScan(await Scan(), save: false);
                gate.SetResult(true);
                await Task.WhenAll(first, second);
                check(await Until(() => told == 1) && PlaceFinder.Held(whole).Tree != held, "and whoever looked through it meanwhile is told when the new one is there: " + told);
            }
            finally
            {
                settings.JournalRefresh = journal;
                AppState.I.Trees.Remove(whole);
                left.Open(leftWas);
                right.Open(rightWas);
                await page.Settled();
                Directory.Delete(whole, true);
            }
        }

        /// <summary>The full scan of a panel's folder, on Ctrl+F5 and under the arrow beside Refresh.</summary>
        static async Task CheckFullScans(MainWindow main, CommanderView page, FilePanel left, FilePanel right, string root, Action<bool, string> check)
        {
            var state = AppState.I;
            string whole = Path.Combine(root, "Scan_ned"), inner = Path.Combine(whole, "In_ner"), beside = Path.Combine(whole, "Beside"), leftWas = left.Folder, rightWas = right.Folder;
            var files = Array.ConvertAll(new[] { inner, beside }, folder => Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Deep")).FullName, "one.bin"));
            foreach (string file in files) File.WriteAllBytes(file, new byte[5000]);
            async Task Show(string folder, string other)
            {
                left.Open(folder);
                right.Open(other);
                await page.Settled();
                page.PressPanel(left);
            }
            string Deep(FilePanel panel) { panel.PickForTest("Deep"); return panel.One?.Size; }
            string Sizes() => Deep(left) + ", " + Deep(right);
            async Task<bool> Comes(string sizes)
            {
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 20000; await Task.Delay(20)) if (!main.IsBusy && !left.Busy && !right.Busy && Sizes() == sizes) return true;
                return false;
            }
            string Known(string folder) => PlaceFinder.Held(folder) is var (tree, node) && tree != null ? Format.Bytes(tree.Size[node]) : null;
            void FullScan() => main.PressForTest(Key.F5, ModifierKeys.Control);
            ContextMenu Menu(FilePanel panel) => ButtonMenu.MenuOf(panel.Steps.Children[4])();
            string Offers(FilePanel panel) => string.Join(", ", Menu(panel).Items.OfType<MenuItem>().Where(item => item.IsEnabled).Select(item => item.Header + " " + item.InputGestureText));

            await Show(inner, beside);
            string drive = ", Full scan of " + Pins.NameOf(Path.GetPathRoot(root)) + " ";
            check(left.Steps.Children[4].IsVisible && left.Steps.Children[4].IsEnabled && Offers(left) == "Full scan of In__ner Ctrl+F5" + drive && Offers(right) == "Full scan of Beside Ctrl+F5" + drive,
                "the arrow beside Refresh offers a full scan of the panel's own folder, and of its drive: " + Offers(left) + "; " + Offers(right));
            check(Sizes() == ", ", "no scan has the folders in them: " + Sizes());
            FullScan();
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 20000 && Known(inner) == null; await Task.Delay(20)) { }
            check(await Comes(Known(Path.Combine(inner, "Deep")) + ", ") && PlaceFinder.Held(inner).Tree?.Target == inner && PlaceFinder.Held(beside).Tree == null, "where no scan has the folder, Ctrl+F5 makes one of it: " + Sizes());

            state.Trees.Remove(inner);
            var options = Settings.Current.ScanOptionsFor(whole);
            main.RememberToolScan(await Task.Run(() => Core.Scanning.ScanEngine.Scan(options, new Core.Scanning.ScanProgress(), default)), save: false);
            string known = Known(Path.Combine(inner, "Deep")), wrong = Format.Bytes(1);
            async Task Mistake()
            {
                var tree = PlaceFinder.Held(whole).Tree;
                foreach (string file in files) tree.AdjustFile(tree.FindByPath(file), 1, 1);
                left.Refresh();
                right.Refresh();
                await page.Settled();
            }
            foreach (bool shown in new[] { false, true })
            {
                string where = shown ? "the scan Disk usage shows: " : "a scan held beside it: ";
                if (shown) state.SetTree(PlaceFinder.Held(whole).Tree);
                await Show(inner, beside);
                await Mistake();
                check(Sizes() == wrong + ", " + wrong, where + "both panels have their sizes from it: " + Sizes());
                left.Refresh();
                await page.Settled();
                check(Sizes() == wrong + ", " + wrong, where + "Refresh does not read what is in the folders below: " + Sizes());
                FullScan();
                check(await Comes(known + ", " + wrong), where + "Ctrl+F5 reads the open folder of the panel in use with everything in it, and nothing else: " + Sizes());
                await Mistake();
                Menu(right).Items.OfType<MenuItem>().First(item => item.IsEnabled).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                check(await Comes(wrong + ", " + known), where + "the arrow of the other panel reads that one's folder: " + Sizes());
                await Mistake();
                await Show(whole, beside);
                FullScan();
                bool all = await Comes(", " + known);
                await Show(inner, beside);
                check(all && Sizes() == known + ", " + known, where + "at its top all of it is read: " + Sizes());
                check(main.CurrentPage == "commander" && PlaceFinder.Held(whole).Tree.Target == whole && (shown ? state.Tree?.Target == whole : state.Tree == null) && PlaceFinder.Held(whole).Tree.CheckStructure() == "",
                    where + "Files stays on show, the scan is sound, and Disk usage shows what it did before");
            }
            left.Width = 360;
            await page.Settled();
            left.PickForTest("");
            check(left.LacksScans && left.MenuOf(left).Items.OfType<MenuItem>().FirstOrDefault(item => Equals(item.Header, Words.Get("More ways to refresh")))?.Items.Count == 3,
                "a panel too narrow for the arrow has the same in the menu of its folder");
            left.Width = double.NaN;
            state.SetTree(null);
            foreach (string key in state.Trees.Where(held => held.Value.Target == whole).Select(held => held.Key).ToArray()) state.Trees.Remove(key);
            await Show(leftWas, rightWas);
        }

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            bool all = true;
            var time = Stopwatch.StartNew();
            File.Delete(output + ".commander.txt");
            // (as it goes: a check that hangs shows where)
            void Say(string line) => File.AppendAllText(output + ".commander.txt", line + Environment.NewLine);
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
            // (moves are refused under AppData, where the temporary folder is by default)
            string place = Path.GetTempPath(), appData = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            if (place.StartsWith(appData, StringComparison.OrdinalIgnoreCase)) place = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string root = Path.Combine(place, "spacetide-commander-" + Guid.NewGuid().ToString("N"));
            string from = Path.Combine(root, "From"), to = Path.Combine(root, "To"), album = Path.Combine(from, "Album & 50%, two"), inner = Path.Combine(album, "Inner");
            var settings = Settings.Current;
            var asked = new List<CopyConflict>();
            var answer = ConflictChoice.Skip;
            TransferHere.Answer = item => { asked.Add(item); return answer; };
            (string Order, string Folder)? started = null;
            (string[] Paths, bool Cut)? given = null;
            FilesOut.Given = (paths, cut) => given = (paths, cut);
            try
            {
                Directory.CreateDirectory(inner);
                Directory.CreateDirectory(to);
                foreach (string name in new[] { "b.txt", "a.txt", "file 10.txt", "file 9.txt", "Ünï 日本 עברית.txt" }) File.WriteAllText(Path.Combine(from, name), name);
                File.WriteAllBytes(Path.Combine(from, "large.bin"), new byte[3 << 20]);
                for (int i = 0; i < 30; i++) File.WriteAllText(Path.Combine(i % 3 == 0 ? inner : album, $"p{i}.txt"), new string('x', 100 + i));
                string hidden = Path.Combine(from, "hidden.txt");
                File.WriteAllText(hidden, "h");
                File.SetAttributes(hidden, FileAttributes.Hidden);
                CheckOrders(from, Check);
                string defaultsFile = Path.Combine(root, "new-panels.ini");
                var fresh = Settings.Read(defaultsFile);
                File.WriteAllText(defaultsFile, "CommanderSort=size\r\n");
                var earlier = Settings.Read(defaultsFile);
                File.WriteAllText(defaultsFile, "CommanderPlaces=Photos\r\nCommanderFolderView=List\r\n");
                var chosenViews = Settings.Read(defaultsFile);
                Check(fresh.CommanderPlaces == PanelView.Thumbnails && fresh.CommanderFolderView == PanelView.Details &&
                    earlier.CommanderPlaces == PanelView.Thumbnails && earlier.CommanderFolderView == PanelView.Details &&
                    chosenViews.CommanderPlaces == PanelView.Photos && chosenViews.CommanderFolderView == PanelView.List,
                    "New panels use thumbnails on This PC and details inside folders unless a view was saved");
                AppState.I.SetTree(null);   // (what is written here would have the caller's scan refreshed)
                settings.KeepMoveUndo = true;
                settings.PasteVerify = settings.PasteInWindow = settings.CommanderHidden = settings.CommanderTyping = false;

                main.ShowView("commander");
                var page = main.GetView<CommanderView>("commander");
                page.Lay("h1(1,1)");
                await page.Settled();
                var panels = page.PanelsForTest;
                FilePanel left = panels[0], right = panels[1];
                Check(panels.Length == 2 && left.Folder == null && right.Folder == null && left.NamesForTest.Length > 0, "opens with two panels that list this PC's drives");

                string firstPin = Path.Combine(from, "Invoices"), otherPin = Path.Combine(to, "Invoices");
                string told = null;
                string Says() => string.Join(" / ", main.OwnedWindows.OfType<Window>().Where(window => window.IsVisible).SelectMany(window => V.All<TextBlock>(window)).Select(text => text.Text));
                async Task Answers(string button, Action<Window> look, Func<Task> act)
                {
                    var click = main.Dispatcher.InvokeAsync(async () =>
                    {
                        await Until(() => main.OwnedWindows.OfType<Window>().Any(window => window.IsVisible));
                        if (main.OwnedWindows.OfType<Window>().FirstOrDefault(window => window.IsVisible) is not { } asks) return;
                        told = asks.Title;
                        look?.Invoke(asks);
                        await Idle();
                        var choice = V.All<Button>(asks).FirstOrDefault(b => b.IsVisible && b.IsEnabled && Equals(b.Content as string ?? (b.Content as TextBlock)?.Text, button));
                        if (choice == null) asks.Close();
                        else choice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                    await act();
                    await click;
                }
                settings.Pinned.AddRange(new[] { firstPin, otherPin });
                var pc = new FolderTree();
                pc.Show(null, hidden: false);
                Check(await Until(() => pc.ListForTest.Items.OfType<FolderTree.Branch>().Any(row => row.Drive != null) &&
                    pc.ListForTest.Items.OfType<FolderTree.Branch>().Count(row => row.Name == "Invoices") == 2) &&
                    pc.ListForTest.SelectedIndex == -1, "a new tree on This PC shows the drives and both pins, with no folder selected");
                right.Refresh();
                await page.Settled();
                right.FilterForTest("Invoices");
                right.PickForTest("1");
                right.Relist();
                Check(right.NamesForTest.Length == 2 && right.One?.Path == firstPin,
                    "refreshing two pins with the same name keeps just the folder that was selected");
                Directory.CreateDirectory(firstPin);
                page.PressPanel(right);
                right.ToList();
                string naming = null;
                await Answers("Cancel", window => naming = V.All<TextBox>(window).FirstOrDefault()?.Text, () => { page.Do(ItemMenu.Act.Name); return Task.CompletedTask; });
                Check(naming == "Invoices" && page.RenameBtn.IsEnabled, "F2 on a pinned folder in This PC asks for the folder's name, not for a drive's: " + naming);
                page.PressPanel(left);
                right.Open(firstPin);
                await page.Settled();
                bool shortPath = right.Top.ActualWidth < 380;
                if (shortPath)
                {
                    Check(!right.PinButton.IsVisible && Offered(page.MenuForTest(right).Items, Pins.Offer(firstPin)) is { IsEnabled: true },
                        "a narrow panel offers the pin in its folder menu");
                    page.Lay("v1(1,1)");
                    await page.Settled();
                }
                bool full = Equals(right.PinButton.ToolTip as string, Pins.Offer(firstPin) + Words.Keyed(" (Ctrl+D)")) && Pins.Has(firstPin);
                right.PinButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                bool unpinned = !Pins.Has(firstPin) && Equals(right.PinButton.Tag, false);
                right.PinButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check(full && unpinned && Pins.Has(firstPin) && Equals(right.PinButton.Tag, true) && right.PinButton.IsVisible, "the pin over a panel shows a pinned folder, and a click takes the pin off and puts it back");
                if (shortPath) page.Lay("h1(1,1)");
                right.Open(null);
                await page.Settled();
                Check(!right.PinButton.IsVisible, "This PC has no pin of its own");
                int selectedTab = right.Current;
                string driveRoot = Path.GetPathRoot(firstPin);
                bool pinnedDrive = Pins.Has(driveRoot);
                right.Add(driveRoot, go: false);
                MenuItem TabPin(int at, string path) => Offered(right.Strip.MenuOf(at).Items, Pins.Offer(path));
                bool noPin = TabPin(selectedTab, firstPin) == null && TabPin(selectedTab, driveRoot) == null;
                TabPin(selectedTab + 1, driveRoot).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                bool toggledDrive = Pins.Has(driveRoot) != pinnedDrive;
                TabPin(selectedTab + 1, driveRoot).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                right.Close(selectedTab + 1);
                right.Add(firstPin, go: false);
                TabPin(selectedTab + 1, firstPin).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                bool toggledFolder = !Pins.Has(firstPin);
                TabPin(selectedTab + 1, firstPin).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                right.Close(selectedTab + 1);
                await page.Settled();
                Check(noPin && toggledDrive && toggledFolder && Pins.Has(firstPin) && Pins.Has(driveRoot) == pinnedDrive &&
                    right.Current == selectedTab && right.Folder == null, "the tab menu pins the chosen drive or folder without changing tabs");
                Directory.Delete(firstPin);
                right.FilterForTest("path:To\\Invoices");
                Check(right.NamesForTest.Length == 1 && right.NamesForTest[0] == "Invoices", "pins can be filtered by their parent folders");
                settings.Pinned.Remove(firstPin);
                settings.Pinned.Remove(otherPin);

                // ---- through folders
                async Task Press(Key key, ModifierKeys mods = 0)
                {
                    main.PressForTest(key, mods);
                    await Idle();
                    await page.Settled();
                }
                string Names(FilePanel panel) => string.Join("|", panel.NamesForTest ?? new[] { "nothing" });
                page.PressPanel(left);
                left.Open(from);
                right.Open(to);
                await page.Settled();
                Check(Names(left) == "Album & 50%, two|a.txt|b.txt|file 9.txt|file 10.txt|large.bin|Ünï 日本 עברית.txt", "folders first, then names with their numbers in order: " + Names(left));
                Check(left.SaidForTest.EndsWith("|1 hidden") && Names(right) == "", "hidden items are counted, not listed: " + left.SaidForTest);
                left.HiddenNow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(left.ShowsHidden && left.NamesForTest.Contains("hidden.txt") && !right.ShowsHidden && !settings.CommanderHidden,
                    "the hidden count reveals files in this panel alone");
                left.ShowHidden(false);
                Check(!left.NamesForTest.Contains("hidden.txt") && left.SaidForTest.EndsWith("|1 hidden"), "the tab can hide them again");
                right.Open(inner);
                await page.Settled();
                right.FilterForTest("p3.txt");
                await page.Settled();
                ExploreView.CsvPathForTest = Path.Combine(root, "panels.csv");
                page.SavePanels();
                Check(await Until(() => File.Exists(ExploreView.CsvPathForTest) && !main.Works) &&
                    File.ReadAllLines(ExploreView.CsvPathForTest) is var panelRows && panelRows.Length == left.NamesForTest.Length + 2 &&
                    panelRows[0].StartsWith("Panel,Location,Name,") &&
                    panelRows[2].StartsWith("1," + Export.Quote(from) + ",a.txt,") &&
                    panelRows[2].EndsWith(Export.Quote(Path.Combine(from, "a.txt"))) &&
                    panelRows.Last().StartsWith("2," + Export.Quote(inner) + ",p3.txt,") &&
                    panelRows.Last().EndsWith(Export.Quote(Path.Combine(inner, "p3.txt"))) &&
                    !panelRows.Any(line => line.Contains("hidden.txt")), "Export all keeps each panel's location, order and visible rows");
                ExploreView.CsvPathForTest = null;
                right.FilterForTest("");
                right.Open(to);
                page.PressPanel(left);
                await page.Settled();
                string part = Path.Combine(to, ".~0123456789ab" + Core.Copy.CopyRun.PartEnding);
                File.WriteAllText(part, "p");
                Check(await Until(() => right.SaidForTest.EndsWith("|1 hidden")) && Names(right) == "", "a copy that is not finished is not listed: " + right.SaidForTest);
                File.Delete(part);
                Check(await Until(() => !right.SaidForTest.EndsWith("hidden")), "and is gone with it: " + right.SaidForTest);
                bool details = page.Preview.SideOpen;
                page.Preview.SideOpen = true;
                left.PickForTest(Path.GetFileName(album));
                var previewKind = PageCharts.MapOf("commander");
                Check(await Until(() => page.LookForTest is TreemapChart map && map.Chart == previewKind && previewKind < 0), "folder previews use the File manager chart");
                if (page.LookForTest is TreemapChart folderMap)
                {
                    var oldColoring = folderMap.Look.Coloring;
                    string diskLook = settings.Treemap.LookNow;
                    main.ShowView("settings");
                    settings.SetChartColoring(previewKind, ChartColoring.Activity);
                    main.ShowView("commander");
                    Check(await Until(() => page.LookForTest == folderMap && folderMap.Mode == ColorMode.Age) && settings.Treemap.LookNow == diskLook,
                        "reopening the panel updates the same folder preview without changing Disk usage");
                    main.ShowView("settings");
                    settings.SetChartColoring(previewKind, oldColoring);
                    main.ShowView("commander");
                    await page.Settled();
                    Check(page.LookForTest is TreemapChart restoredMap && restoredMap.Mode == ChartAppearance.ModeFor(oldColoring),
                        "the original color mode comes back on the cached folder");
                }
                left.PickForTest("a.txt");
                bool Shows(string text) => page.LookForTest is TextBox { IsReadOnly: true } box && box.Text == text &&
                    V.All<TextBlock>(page.LookRoom).Count(t => t.Text == Words.Get("Created")) == 1;
                Check(await Until(() => Shows("a.txt")), "the first preview includes both the file text and its creation date");
                File.WriteAllText(Path.Combine(from, "a.txt"), "updated");
                Check(await Until(() => Shows("updated")), "refreshing the preview replaces the details without duplicating them");
                File.WriteAllText(Path.Combine(from, "a.txt"), "%PDF-1.4\n1 0 obj");
                Check(await Until(() => page.LookForTest is not (null or TextBox)), "a document that is only code inside does not show it: " + page.LookForTest?.GetType().Name);
                File.WriteAllText(Path.Combine(from, "a.txt"), "a.txt");
                // From one picture to the next: never an empty preview between them.
                string views = Path.Combine(root, "Two views");
                Directory.CreateDirectory(views);
                foreach (var (name, light) in new[] { ("1.png", (byte)40), ("2.png", (byte)200) })
                {
                    var view = BitmapSource.Create(1200, 800, 96, 96, PixelFormats.Gray8, null, Enumerable.Repeat(light, 1200 * 800).ToArray(), 1200);
                    using var file = File.Create(Path.Combine(views, name));
                    new PngBitmapEncoder { Frames = { BitmapFrame.Create(view) } }.Save(file);
                }
                left.Open(views);
                await page.Settled();
                left.PickForTest("1.png");
                Check(await Until(() => page.LookForTest is Image), "a picture shows in the preview: " + page.LookForTest?.GetType().Name);
                var firstPicture = page.LookForTest;
                bool empty = false;
                left.PickForTest("2.png");
                Check(await Until(() => { empty |= page.LookForTest == null; return page.LookForTest is Image && page.LookForTest != firstPicture; }) && !empty, "the next picture takes the place of the one before, with nothing empty between them");
                left.Open(from);
                page.Preview.SideOpen = details;
                await page.Settled();

                // ---- the panel in use, with Details closed, opened from the edge, and switched off
                var used = page.Current;
                page.PressPanel(right);
                right.ToList();
                Check(await Until(() => page.Current == right) && right.Outline.IsVisible && !left.Outline.IsVisible, "the panel in use has an outline, the other one has none");
                page.Preview.SideOpen = false;
                await page.Settled();
                PaneEdge Tab() => V.All<PaneEdge>(page).FirstOrDefault(edge => edge.IsVisible);
                if (Tab() is { } tab)
                {
                    tab.Focus();
                    Hit(tab);
                    Check(await Until(() => page.Preview.SideShown && right.ListHasKeys) && page.Current == right, "Details opened from the edge are those of the panel in use, which keeps the keyboard: " + page.Current.Folder);
                }
                else Check(page.Preview.ActualWidth < page.Preview.LeastList + page.Preview.LeastSide + 24, $"closed Details leave a tab at the edge where there is room for them: {page.Preview.ActualWidth:F0}");
                var button = ((Panel)page.Bar.Start).Children.OfType<Button>().First(one => Equals(one.Content, Words.Get("Preview")));
                page.Preview.SideOpen = false;
                settings.CommanderDetailsOff = true;
                page.ShowDetails();
                await page.Settled();
                Check(Tab() == null && !page.Preview.SideShown && button.Visibility == Visibility.Collapsed, "switched off in Settings, Details leave neither a tab nor a button");
                var options = new ContextMenu();
                page.FillMenu(new PageMenu(options.Items));
                Hit(Of("Preview", options));
                await page.Settled();
                Check(!settings.CommanderDetailsOff && settings.CommanderDetails && page.Preview.SideOpen && button.Visibility == Visibility.Visible, "and Layout brings the preview back, open");
                page.Preview.SideOpen = details;
                page.PressPanel(used);
                used.ToList();
                await page.Settled();
                left.PickForTest("Album & 50%, two");
                left.ToList();
                await Press(Key.Enter);
                Check(left.Folder == album && left.NamesForTest[0] == "Inner", "Enter opens the folder");
                await Press(Key.Back);
                Check(left.Folder == from && left.One?.Name == "Album & 50%, two", "Backspace goes up, to the folder one came from");
                await Press(Key.Left, ModifierKeys.Alt);
                Check(left.Folder == album, "Alt+Left goes back");
                await Press(Key.Right, ModifierKeys.Alt);
                Check(left.Folder == from && main.CurrentPage == "commander", "Alt+Right goes forward again");
                await Press(Key.Tab);
                Check(page.Current == right && right.ListHasKeys, "Tab goes to the next panel");
                await Press(Key.Tab, ModifierKeys.Shift);
                Check(page.Current == left && left.ListHasKeys, "Shift+Tab goes back");
                page.PressPanel(left);
                left.ToList();

                // ---- the same with the panel's own buttons, which stand in each panel and not over all of them
                Button Step(FilePanel panel, int at) => (Button)panel.Steps.Children[at];
                async Task Click(Button button)
                {
                    button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    await page.Settled();
                }
                Check(main.LocationNav.Visibility == Visibility.Collapsed && left.Steps.Children.Count == 5 && right.Steps.Children.Count == 5, "back, forward, up, refresh and its arrow stand in each panel, and not over the page too");
                string rightAt = right.Folder;
                await Click(Step(left, 0));
                Check(left.Folder == album && right.Folder == rightAt && Step(left, 1).IsEnabled, "its Back button goes back in that panel alone: " + left.Folder);
                await Click(Step(left, 2));
                Check(left.Folder == from && !Step(left, 1).IsEnabled, "Up goes to the folder it is in");
                await Click(Step(left, 0));
                await Click(Step(left, 1));
                Check(left.Folder == from, "and Forward to the one gone back from");
                left.Open(album);
                await page.Settled();
                left.PickForTest("Inner");
                string unknown = left.One?.Size;
                await Click(Step(left, 3));
                Check(await Until(() => left.SaidForTest.Contains("Checked again.")), "Refresh says that it was done, also where nothing changed: " + left.SaidForTest);
                Check(await Until(() => !left.SaidForTest.Contains("Checked again.")), "and the count comes back after it: " + left.SaidForTest);
                left.PickForTest("Inner");
                Check(unknown == "" && left.One?.Size is { Length: > 0 }, "a folder whose size was not known is counted by it: " + left.One?.Size);
                left.Open(from);
                await page.Settled();
                page.PressPanel(left);
                left.ToList();

                // ---- tabs
                await Press(Key.T, ModifierKeys.Control);
                Check(left.Tabs.Count == 2 && left.Current == 1 && left.Folder == from, "Ctrl+T opens a tab with the same folder");
                left.Open(inner);
                await page.Settled();
                await Press(Key.PageDown, ModifierKeys.Control);
                Check(left.Current == 0 && left.Folder == from, "Ctrl+Page Down goes to the next tab, each with its own folder");
                var pressed = left.TabForTest(1);
                page.PressPanel(right);
                page.PressPanel(left);
                await page.Settled();
                Check(left.TabForTest(1) == pressed, "the tabs stay while another panel is used, so that a press on one opens it at once");
                left.Reorder(0, 2);
                Check(left.Current == 1 && left.Tabs[0].Path == inner, "a tab carried to another place stays the one on show");
                await Press(Key.W, ModifierKeys.Control);
                Check(left.Tabs.Count == 1 && left.Folder == inner, "Ctrl+W closes it");
                left.Open(from);
                await page.Settled();

                // ---- panels
                left.ToList();
                await Press(Key.Right, ModifierKeys.Control);
                Check(right.Folder == from, "Ctrl+Right opens this folder in the other panel");
                right.Open(to);
                await Press(Key.U, ModifierKeys.Control);
                Check(page.PanelsForTest[0] == right && page.PanelsForTest[1] == left, "Ctrl+U has the two change places");
                await Press(Key.U, ModifierKeys.Control);
                for (int i = 0; i < 14; i++) await Press(Key.N, ModifierKeys.Control);
                int most = page.PanelsForTest.Length;
                Check(most is > 5 and <= 12 && page.PanelsForTest.All(panel => panel.Folder != null || panel.NamesForTest?.Length > 0), $"Ctrl+N adds panels as long as there is room for them: {most}, each lists the drives");
                page.PressPanel(page.PanelsForTest.First(panel => panel != left && panel != right));
                page.Current.Open(inner);
                await page.Settled();
                await Press(Key.W, ModifierKeys.Control | ModifierKeys.Shift);
                Check(page.PanelsForTest.Length == most - 1, "Ctrl+Shift+W closes one");
                await Press(Key.T, ModifierKeys.Control | ModifierKeys.Shift);
                Check(page.PanelsForTest.Length == most && page.Current.Folder == inner, "Ctrl+Shift+T opens it again, with its folder");
                page.PressPanel(left);
                page.Lay("h1(1,1,1)");
                await page.Settled();
                {
                    var allThree = page.PanelsForTest;
                    var (panel1, panel2, panel3) = (allThree[0], allThree[1], allThree[2]);
                    panel1.Open(from);
                    panel2.Open(to);
                    panel3.Open(album);
                    page.PressPanel(panel2);
                    await page.Settled();
                    bool Can(bool swap, bool same, bool compare) => page.SeveralForTest is var (a, b, c) && a.IsEnabled == swap && b.IsEnabled == same && c.IsEnabled == compare && a.IsVisible && b.IsVisible && c.IsVisible;
                    Check(Can(false, false, false) && (string)page.SeveralForTest.Swap.ToolTip != null, "with three panels Swap, Same folder and Compare wait until it is said which ones are meant");
                    page.MarkForTest(panel1);
                    Check(!Can(true, true, true) && panel1.Marked && !panel2.Marked, "one chosen with Ctrl is not enough");
                    page.MarkForTest(panel3);
                    Check(Can(true, true, true) && panel1.Marked && panel3.Marked && !panel2.Marked, "of two they all can be used");
                    page.Swap();
                    Check(page.PanelsForTest[0] == panel3 && page.PanelsForTest[1] == panel2 && page.PanelsForTest[2] == panel1 && !panel1.Marked && !panel3.Marked, "Swap changes just those two, and they are let go");
                    foreach (var meant in new[] { panel1, panel2, panel3 }) page.MarkForTest(meant);
                    Check(Can(false, true, false), "of three only Same folder can be used");
                    page.SameFolder();
                    await page.Settled();
                    Check(panel1.Folder == to && panel3.Folder == to, "which opens the folder of the one in use in all of them");
                    page.MarkForTest(panel1);
                    page.PressPanel(panel3);
                    Check(!panel1.Marked, "using another panel lets them go");
                    page.PressPanel(left);
                }
                page.PressPanel(left);
                page.Lay("h1(1,1)");
                await page.Settled();
                Check(page.PanelsForTest.Length == 2 && page.PanelsForTest.Contains(left), "a layout with fewer panels keeps the one in use");
                (left, right) = (page.PanelsForTest[0], page.PanelsForTest[1]);
                left.Open(from);
                async Task<bool> Compares(string folder, bool can, string says)
                {
                    right.Open(folder);
                    await page.Settled();
                    page.PressPanel(right);
                    page.PressPanel(left);
                    var compare = page.SeveralForTest.Compare;
                    return compare.IsEnabled == can && Equals(compare.ToolTip, says) && ToolTipService.GetShowOnDisabled(compare);
                }
                Check(await Compares(null, false, "Open a folder in both panels first."), "beside This PC there is nothing to compare, and the button says so");
                Check(await Compares(from, false, "Both panels show the same folder."), "nor beside the same folder");
                Check(await Compares(to, true, "Shows where this folder and the one in the other panel differ."), "beside another folder there is");
                page.PressPanel(left);
                await page.Settled();
                page.KeepForTest();
                var again = new CommanderView(main);
                Check(again.PanelsForTest.Select(panel => panel.Folder).SequenceEqual(new[] { from, to }) && again.Current == again.PanelsForTest[0], "the panels, their folders and the one in use are there again the next time");
                again.Detach();

                // ---- a panel carried through the room: where the panels are shown to come to is where they come to
                var room = page.Room;
                string wrong = null;
                int plans = 0, nothing = 0, joins = 0;
                foreach (string layout in new[] { "h1(3,7)", "h1(1,1,1)", "h1(1,v1(1,1))", "v1(1,h1(2,1))" })
                    for (int moved = 0; moved < PanelRoom.Count(layout); moved++)
                        for (int spot = 0; spot < 72; spot++)
                        {
                            page.Lay(layout);
                            room.UpdateLayout();
                            var panel = page.PanelsForTest[moved];
                            var before = page.PanelsForTest.Select(room.PlaceOf).ToArray();
                            page.CarryForTest(panel);
                            // (over the room, on the heads, and on down to its edge)
                            var spotAt = new Point(room.ActualWidth * (.004 + .992 * (spot % 8) / 7), spot < 8 ? -6 : spot < 16 ? 18 : room.ActualHeight * (.1 + .898 * (spot / 8 - 2) / 4));
                            // (and far out: over and under it, and past its left and its right side)
                            if (spot >= 56) spotAt = spot < 64 ? new Point(room.ActualWidth * (.4 + spot % 4 * .06), spot < 60 ? -300 : room.ActualHeight + 300) :
                                new Point(spot < 68 ? -300 : room.ActualWidth + 300, room.ActualHeight * (.4 + spot % 4 * .06));
                            room.CarryForTest(spotAt);
                            room.UpdateLayout();
                            var ahead = room.AheadForTest;
                            string at = $"{layout}, panel {moved + 1} at {spotAt.X:0},{spotAt.Y:0}: ";
                            if (!page.PanelsForTest.Select(room.PlaceOf).SequenceEqual(before)) wrong ??= at + "the panels themselves moved before it was let go";
                            if (spot >= 56)
                            {
                                // out of the room it comes along that whole side; only what is there already stays
                                Rect walls = new Rect(room.RenderSize), it = ahead.Length == 0 ? before[moved] : ahead[0];
                                bool there = spot < 64 ? it.Width == walls.Width && (spot < 60 ? it.Top == 0 : Math.Abs(it.Bottom - walls.Bottom) < .1)
                                    : it.Height == walls.Height && (spot < 68 ? it.Left == 0 : Math.Abs(it.Right - walls.Right) < .1);
                                if (!there) wrong ??= at + "out of the room it is not shown along that side: " + it;
                            }
                            if (ahead.Length == 0)
                            {
                                if (room.SaysForTest.Length > 0) joins++; else nothing++;
                                room.DropForTest(false);
                                room.UpdateLayout();
                                if (!page.PanelsForTest.Select(room.PlaceOf).SequenceEqual(before)) wrong ??= at + "given up, it moved all the same";
                                continue;
                            }
                            plans++;
                            room.DropForTest(true);
                            room.UpdateLayout();
                            Rect Place(FilePanel one) => new Rect(one.TranslatePoint(new Point(), room), one.RenderSize);
                            static bool Near(Rect a, Rect b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Width - b.Width) + Math.Abs(a.Height - b.Height) < .1;
                            var places = page.PanelsForTest.OrderBy(one => one != panel).Select(Place).ToArray();
                            if (places.Length != ahead.Length || !Near(places[0], ahead[0]) || !places.All(place => ahead.Any(shown => Near(shown, place))))
                                wrong ??= at + "shown " + string.Join(" ", ahead) + ", came to " + string.Join(" ", places);
                            if (places.OrderBy(place => place.X).ThenBy(place => place.Y).SequenceEqual(before.OrderBy(place => place.X).ThenBy(place => place.Y)) && Near(places[0], before[moved]))
                                wrong ??= at + "a move was shown that changes nothing";
                            if (room.AheadForTest.Length > 0) wrong ??= at + "it is still shown after it was let go";
                        }
                Check(wrong == null && plans > 300 && nothing > 0, $"a panel carried anywhere shows every panel where it comes to, in its size: {plans} moves, {joins} into tabs, {nothing} nowhere; {wrong}");
                // Two side by side, by the way the pointer goes: down is under the other one, to the side is its place, up is over it.
                page.Lay("h1(1,1)");
                room.UpdateLayout();
                double roomWide = room.ActualWidth, roomHigh = room.ActualHeight;
                string Meant(int panel, params Point[] through)
                {
                    page.CarryForTest(page.PanelsForTest[panel]);
                    foreach (var to in through) room.CarryForTest(to);
                    room.UpdateLayout();
                    var ahead = room.AheadForTest;
                    string says = room.SaysForTest.Length > 0 ? "tabs" : ahead.Length == 0 ? "stays" : ahead[0].Width < roomWide ? "swap" : ahead[0].Top > 0 ? "bottom" : "top";
                    room.DropForTest(false);
                    return says;
                }
                var odd = new List<string>();
                void Means(string wanted, int panel, params Point[] through)
                {
                    string got = Meant(panel, through);
                    if (got != wanted) odd.Add($"panel {panel + 1} to {string.Join(" to ", through)}: {got}, not {wanted}");
                }
                foreach (int panel in new[] { 0, 1 })
                {
                    double grip = panel * roomWide / 2 + 10, own = (panel + .5) * roomWide / 2, facing = (1.5 - panel) * roomWide / 2;
                    for (int step = 1; step <= 30; step++)
                    {
                        double y = roomHigh * step / 20;   // (to half its height below the room)
                        Means(y > roomHigh * 2 / 3 ? "bottom" : "stays", panel, new Point(grip, y));
                        Means(y > roomHigh * 2 / 3 ? "bottom" : "stays", panel, new Point(own, y));
                        if (y > 60) Means(y > roomHigh * 2 / 3 ? "bottom" : "swap", panel, new Point(facing, y));
                    }
                    for (int step = 0; step <= 20; step++) Means("bottom", panel, new Point(1 + (roomWide - 2) * step / 20, roomHigh * .9));
                    foreach (double x in new[] { own, facing }) Means("top", panel, new Point(x, -60));
                    Means("top", panel, new Point(facing, roomHigh / 2), new Point(facing, roomHigh * .2));   // (down there first, and up again)
                    foreach (double back in new[] { grip, own }) Means("stays", panel, new Point(own, roomHigh * .9), new Point(facing, roomHigh / 2), new Point(back, 18));
                    Means("swap", panel, new Point(facing, roomHigh / 2), new Point(panel == 0 ? roomWide + 500 : -500, roomHigh * .9));
                    Means("stays", panel, new Point(panel == 0 ? -500 : roomWide + 500, roomHigh / 2));
                }
                Check(odd.Count == 0, "of two panels, one goes under, over or to the other side of the other as the pointer goes, out of the room too: " + string.Join("; ", odd.Take(6)));
                page.Lay("h1(3,7)");
                room.UpdateLayout();
                var (first, second) = (page.PanelsForTest[0], page.PanelsForTest[1]);
                double kept = first.ActualWidth;
                page.CarryForTest(first);
                room.CarryForTest(new Point(8, 8));
                Check(room.AheadForTest.Length == 0 && room.SaysForTest == "", "taken hold of at the edge of its own head, nothing moves yet");
                room.CarryForTest(new Point(room.ActualWidth * .8, 18));
                Check(first.TranslatePoint(new Point(), room) == new Point() && room.AheadForTest.Length == 2, "with its head on the other's head the two change places, shown at once");
                room.CarryForTest(second.TabForTest(0).TranslatePoint(new Point(20, 10), room));
                Check(room.AheadForTest.Length == 0 && room.SaysForTest.Contains(second.Tab.Name), "on its tabs it says that it joins them: " + room.SaysForTest);
                room.CarryForTest(new Point(room.ActualWidth * .97, room.ActualHeight / 2));
                room.DropForTest(true);
                room.UpdateLayout();
                Check(page.PanelsForTest[1] == first && Math.Abs(page.PanelsForTest[0].ActualWidth - kept) < 1, "past the other, the two change places and each place keeps its size");
                first.Add(inner);
                await page.Settled();
                page.CarryForTest(first, 1);
                room.CarryForTest(new Point(room.ActualWidth * .97, room.ActualHeight / 2));
                var tabAhead = room.AheadForTest;
                room.DropForTest(true);
                room.UpdateLayout();
                Check(tabAhead.Length == 3 && page.PanelsForTest.Length == 3 && page.Current.Folder == inner && room.PlaceOf(page.Current) == tabAhead[0], "a tab pulled to the edge shows the panel it gets, and gets it there");
                page.CarryForTest(page.Current);
                room.CarryForTest(new Point(5, room.ActualHeight / 2));
                await Press(Key.W, ModifierKeys.Control | ModifierKeys.Shift);
                Check(!room.CarriesForTest && room.AheadForTest.Length == 0 && page.PanelsForTest.Length == 2, "a panel closed while it is carried is let go");
                page.Lay("h1(1,1)");
                (left, right) = (page.PanelsForTest[0], page.PanelsForTest[1]);
                left.Open(from);
                right.Open(to);
                page.PressPanel(left);
                await page.Settled();

                // ---- what is listed
                left.PickForTest("b.txt/file 10.txt");
                left.FilterForTest("file");
                await page.Settled();
                Check(Names(left) == "file 9.txt|file 10.txt", "the filter leaves the names with it: " + Names(left));
                Check(left.PickedCount == 1 && left.One?.Name == "file 10.txt", "and of those picked the ones still listed: " + left.One?.Name);
                left.FilterForTest("");
                await page.Settled();
                Check(left.One?.Name == "file 10.txt", "which stay picked without it");
                left.Open(from, "large.bin");
                await page.Settled();
                Check(left.One?.Name == "large.bin" && left.Tabs[0].Path == from, "an item of the folder on show is gone to there");
                left.SortForTest("size");
                await page.Settled();
                Check(left.NamesForTest[1] == "large.bin", "by size, the largest first: " + Names(left));
                MenuItem Column(string title, FilePanel panel = null)
                {
                    var menu = new ContextMenu();
                    (panel ?? left).AddColumns(new PageMenu(menu.Items));
                    return menu.Items.OfType<MenuItem>().First(item => (item.Header as string ?? (item.Header as TextBlock)?.Text) == title);
                }
                // Narrow lists give up Type first. Check the choice before giving both panels room.
                int columns = left.ColumnsForTest;
                Column(Words.Get("Type")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(Column(Words.Get("Type")).IsChecked && !Column(Words.Get("Type"), right).IsChecked, "only the chosen panel adds Type");
                bool stacked = Math.Min(left.ActualWidth, right.ActualWidth) < 540;
                if (stacked)
                {
                    page.Lay("v1(1,1)");
                    await page.Settled();
                }
                Check(left.ColumnsForTest == columns + 1 && right.ColumnsForTest == columns, $"only one list adds the column Type: {columns}, then {left.ColumnsForTest} and {right.ColumnsForTest}");
                left.SortForTest("type");
                await page.Settled();
                Check(Names(left).StartsWith("Album & 50%, two|a.txt|b.txt|", StringComparison.Ordinal) && Names(left).EndsWith("|large.bin", StringComparison.Ordinal) &&
                    left.TypeForTest("large.bin") == string.Format(Words.Get("{0} file"), "BIN") && left.TypeForTest("Album & 50%, two") == Words.Get("Folder"), "by type from Z on, folders first: " + Names(left));
                page.KeepForTest();
                again = new CommanderView(main);
                Check(again.PanelsForTest[0].Kept == left.Kept && left.Kept.EndsWith("*-type", StringComparison.Ordinal), "the sorting of a tab is there again the next time: " + left.Kept.Substring(left.Kept.Length - 6));
                again.Detach();
                Column(Words.Get("Reset columns")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await page.Settled();
                Check(left.ColumnsForTest == columns && right.ColumnsForTest == columns, "Reset columns restores the chosen panel and leaves the other alone");
                if (stacked)
                {
                    page.Lay("h1(1,1)");
                    await page.Settled();
                }
                left.ColumnsOpen = true;
                left.Height = 600;
                Check(await Until(() => V.All<ScrollViewer>(left.AboveList).FirstOrDefault() is { ScrollableWidth: > 0 } way && way.HorizontalOffset >= way.ScrollableWidth - 1), "the folder columns show the end of the way");
                ListBox[] Lists() => V.All<ListBox>(left.AboveList).ToArray();
                string[] In(ListBox list) => list.Items.Cast<FolderColumns.Step>().Select(stepped => stepped.Name).ToArray();
                string[] On(string folder, bool files) => new DirectoryInfo(folder).GetFileSystemInfos().Where(entry => (entry.Attributes & FileAttributes.Hidden) == 0 && (files || entry is DirectoryInfo)).Select(entry => entry.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                bool Holds(ListBox list, string folder, bool files) => In(list).OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(On(folder, files));
                async Task ClickStep(ListBox list, string name, bool second = false)
                {
                    int at = Array.IndexOf(In(list), name);
                    list.ScrollIntoView(list.Items[at]);
                    list.UpdateLayout();
                    var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(at);
                    row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
                    if (second) list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                        { RoutedEvent = Control.MouseDoubleClickEvent, Source = row });
                    row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
                    await page.Settled();
                }
                left.PickForTest("");
                Check(await Until(() => Lists().Last() is { SelectedIndex: < 0 } end && Holds(end, from, true)), "and what is inside the open folder as the last column, folders and files");
                Check(In(Lists().Last())[0] == Path.GetFileName(album), "the folders before the files");
                int levels = Lists().Length;
                await ClickStep(Lists().Last(), Path.GetFileName(album));
                Check(left.Folder == album && await Until(() => Lists().Length == levels + 1 && Holds(Lists().Last(), album, true)), "one click on a folder opens it, and what is inside comes as a new column on the right");
                await ClickStep(Lists().Last(), "Inner");
                Check(left.Folder == inner && await Until(() => Lists().Length == levels + 2 && Holds(Lists().Last(), inner, true)), "and so on, one column for each level");
                await ClickStep(Lists().Last(), "p3.txt");
                Check(left.Folder == inner && await Until(() => left.One?.Name == "p3.txt" && (Lists().Last().SelectedItem as FolderColumns.Step)?.Name == "p3.txt"), "one click on a file picks it in the list below");
                left.PickForTest("p6.txt");
                Check(await Until(() => (Lists().Last().SelectedItem as FolderColumns.Step)?.Name == "p6.txt"), "and one picked there is marked in its column");
                await ClickStep(Lists()[levels - 1], "a.txt");
                Check(await Until(() => left.Folder == from && left.One?.Name == "a.txt" && Lists().Length == levels && (Lists().Last().SelectedItem as FolderColumns.Step)?.Name == "a.txt"), "a file further left: its folder opens, and it is picked there");
                File.WriteAllText(Path.Combine(from, "just now.txt"), "x");
                Check(await Until(() => In(Lists().Last()).Contains("just now.txt") && (Lists().Last().SelectedItem as FolderColumns.Step)?.Name == "a.txt"), "a new file comes into the column by itself, and the mark stays");
                File.Delete(Path.Combine(from, "just now.txt"));
                Check(await Until(() => !In(Lists().Last()).Contains("just now.txt")), "and goes");
                Hit(Of("Folders only", left.ViewsForTest));
                left.Relist();
                Check(await Until(() => Holds(Lists().Last(), from, false)), "with folders only there are no files in them: " + string.Join("|", In(Lists().Last())));
                Hit(Of("Folders only", left.ViewsForTest));
                left.Relist();
                Check(await Until(() => Holds(Lists().Last(), from, true)), "and with files again there are");
                {
                    var stepped = (FolderColumns.Step)Lists().Last().Items[0];
                    var above = page.StepMenuForTest(left, stepped, (FolderColumns.Column)Lists().Last().DataContext);
                    var emptyMenu = page.StepMenuForTest(left, null, (FolderColumns.Column)Lists()[levels - 1].DataContext);
                    string Head(MenuItem item) => item.Header as string ?? (item.Header as TextBlock)?.Text;
                    Check(ItemMenu.All(above).Count(item => Head(item) == "Open") == 1, "a column entry offers Open exactly once");
                    Check(new[] { above, emptyMenu }.All(entry => entry.Items.OfType<MenuItem>().Any(item => Head(item) == Words.Get("New folder") + "…") && entry.Items.OfType<MenuItem>().Any(item => Head(item) == Words.Get("New file") + "…")), "a right click in a column offers a new folder and a new file there");
                }
                var column = Lists()[levels - 2];
                string way0 = (column.SelectedItem as FolderColumns.Step)?.Name;
                column.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, -1);
                left.Open(inner);
                await page.Settled();
                Check(way0 != null && await Until(() => (column.SelectedItem as FolderColumns.Step)?.Name == way0 && Lists().Length == levels + 2), "and the way there after the keyboard was elsewhere in them: " + column.SelectedItem);
                left.Open(from);
                await page.Settled();
                Check(!right.ColumnsOpen && right.AboveList.Child == null, "each panel has its own folder columns");
                string wayTo = left.Folder;
                left.Open(null);
                Check(await Until(() => V.All<ListBox>(left.AboveList).ToArray() is { Length: 1 } drives && drives[0].Items.Count > 0 && drives[0].SelectedIndex < 0), "This PC shows the drives in them");
                // A shortcut to a live Linux location is navigation, not another Windows drive.
                {
                    var distro = new WslMount("Example-Linux");
                    var disk = WslMount.Attached(distro.Distro, "31 21 8:17 / /mnt/wsl/Backup rw - ext4 /dev/sdb1 rw\n").Single();
                    var livePlaces = new List<WslMount> { distro, disk };
                    Check(FolderContents.PanelPath(@"\\wsl$\Example-Linux\mnt\wsl\Backup\Pictures", livePlaces.ToArray())
                        .SequenceEqual(new[] { disk.Path, @"\\wsl$\Example-Linux\mnt\wsl\Backup\Pictures" }), "A mounted disk is a shortcut under either WSL path");
                    await page.Settled();
                    var windows = left.NamesForTest.ToArray();
                    page.ShowLinux(livePlaces);
                    Check(await Until(() => Lists().FirstOrDefault()?.Items.OfType<FolderColumns.Step>().Count(s => s.Category == Words.Get("Linux (WSL)")) == 2) &&
                        Lists()[0].Items.Groups?.Count == 2 && In(Lists()[0]).Reverse().Take(2).SequenceEqual(new[] { disk.Name, distro.Name }),
                        "The first folder column lists running Linux locations in a separate group below the drives");
                    Check(left.Linux.IsVisible && !right.Linux.IsVisible && left.LinuxPlaces.Children.OfType<Button>()
                        .Select(b => b.Tag as string).SequenceEqual(livePlaces.Select(m => m.Path)) && windows.SequenceEqual(left.NamesForTest),
                        "This PC has read-only Linux shortcuts, outside the Windows drive list, only in the panel at This PC");
                    var roots = Lists()[0];
                    roots.ScrollIntoView(roots.Items[roots.Items.Count - 1]);
                    await Idle();
                    Check(V.All<TextBlock>(left.AboveList).Any(t => t.IsVisible && t.Text == Words.Get("Linux (WSL)")), "The Linux heading appears in Folder columns");
                    V.KeepPicture(page, "panel-linux-columns");
                    left.TreeOpen = true;
                    Check(await Until(() => V.All<FolderTree>(left).FirstOrDefault()?.ListForTest.Items.Groups?.Count == 2) &&
                        V.All<FolderTree>(left).First().ListForTest.Items.OfType<FolderTree.Branch>().Where(b => b.Linux)
                            .Select(b => b.Path).SequenceEqual(livePlaces.Select(m => m.Path)), "The panel tree groups Linux shortcuts separately");
                    await Idle();
                    V.KeepPicture(page, "panel-linux-tree");
                    var menuInLinux = left.MenuOfStep(left, null, new FolderColumns.Column { Folder = disk.Path });
                    Check(menuInLinux.Items.Count == 0, "A WSL column offers no paste, new file or new folder action");
                    page.ShowLinux(new List<WslMount>());
                    Check(!left.Linux.IsVisible && await Until(() => !V.All<FolderTree>(left).First().ListForTest.Items.OfType<FolderTree.Branch>().Any(b => b.Linux)),
                        "The Linux group disappears when the last running location goes away");
                    left.ColumnsOpen = true;
                    Check(await Until(() => Lists().Length == 1 && Lists()[0].Items.Count > 0 && !In(Lists()[0]).Contains(distro.Name)), "The folder column also drops stopped locations");
                }
                left.Open(wayTo);
                await page.Settled();
                string withColumns = left.Kept;
                left.TreeOpen = true;
                Check(!left.ColumnsOpen && left.AboveList.Child == null, "the folder tree takes their place");
                left.Kept = withColumns;
                left.Open(wayTo);
                await page.Settled();
                Check(left.ColumnsOpen && !left.TreeOpen, "a panel remembers its folder columns");
                left.Height = 260;
                Check(await Until(() => left.AboveList.Child is FolderColumns { Visibility: Visibility.Collapsed }) && left.ListForTest.ActualHeight > 60, "and they leave a low panel to its files");
                left.Height = double.NaN;
                left.ColumnsOpen = false;
                left.SortForTest("name");
                await page.Settled();

                // ---- what is pasted is picked, and a copied picture becomes a file
                {
                    string pasted = Path.Combine(root, "Pasted");
                    Directory.CreateDirectory(pasted);
                    File.WriteAllText(Path.Combine(pasted, "was here.txt"), "x");
                    left.Open(pasted);
                    await page.Settled();
                    await TransferHere.Run(main, "commander", new[] { Path.Combine(from, "a.txt"), Path.Combine(from, "b.txt"), inner }, pasted, false, left.Awaits());
                    string[] Picked() => left.PickedPaths().Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                    Check(await Until(() => Picked().SequenceEqual(new[] { "Inner", "a.txt", "b.txt" })), "what was pasted is picked: " + string.Join("|", Picked()));
                    await Until(() => left.Arrivals.Children.Count == 0);
                    // that it has begun is seen where it goes, however short it takes
                    string Seen(FilePanel at) => string.Join("/", at.Arrivals.Children.Cast<FrameworkElement>().Select(strip => (strip.IsVisible ? "" : "behind: ") + string.Join(" ", V.All<TextBlock>(strip).Where(text => text.IsVisible && text.Text.Length > 0).Select(text => text.Text))));
                    foreach (string name in new[] { "a.txt", "b.txt" }) File.Delete(Path.Combine(pasted, name));
                    var begun = System.Diagnostics.Stopwatch.StartNew();
                    var firstCopy = TransferHere.Run(main, "commander", new[] { Path.Combine(from, "a.txt") }, pasted, false);
                    // The strip can be added synchronously, before WPF has given it its first layout.
                    Check(await Until(() => left.Arrivals.Children.Count == 1 && left.Arrivals.ActualHeight > 30, 500) && right.Arrivals.Children.Count == 0 && Seen(left).Contains("Copy to Pasted: a.txt"),
                        $"a copy is seen at the foot of the panel it goes into, at once: {Seen(left)} after {begun.ElapsedMilliseconds} ms");
                    var nextCopy = TransferHere.Run(main, "commander", new[] { Path.Combine(from, "b.txt") }, pasted, false);
                    Check(await Until(() => left.Arrivals.Children.Count == 2) && ((UIElement)left.Arrivals.Children[1]).IsVisible && !((UIElement)left.Arrivals.Children[0]).IsVisible, "of two, the one begun last: " + Seen(left));
                    bool both = await firstCopy && await nextCopy;
                    long done = begun.ElapsedMilliseconds;
                    Check(both && left.Arrivals.Children.Count > 0 && Seen(left).Contains("Done"), $"done after {done} ms, it stays a moment longer and says so: " + Seen(left));
                    Check(await Until(() => left.Arrivals.Children.Count == 0) && begun.ElapsedMilliseconds >= Arrival.Least && begun.ElapsedMilliseconds < 3 * Arrival.Least && await Until(() => left.Arrivals.ActualHeight == 0),
                        $"then it goes by itself, after {begun.ElapsedMilliseconds} ms, and the list has its place back");
                    var deeper = Path.Combine(pasted, "Inner", "deeper");
                    Directory.CreateDirectory(deeper);
                    Check(page.Receiving(deeper) == left && page.Receiving(right.Folder) == right && page.Receiving(@"Q:\elsewhere") == page.Current, "what goes into a folder inside is seen in the panel above it, what goes elsewhere in the one in use");
                    var tooLate = left.Awaits();
                    left.PickForTest("was here.txt");
                    tooLate(new List<string> { "a.txt" });
                    left.ReadAgain();
                    await page.Settled();
                    Check(Picked().SequenceEqual(new[] { "was here.txt" }), "but not once something else was picked meanwhile: " + string.Join("|", Picked()));
                    var gave = FilesOut.Given;
                    var copiedWas = V.Copied;
                    FilesOut.Given = null;
                    V.Copied = new DataObject(DataFormats.Bitmap, System.Windows.Media.Imaging.BitmapSource.Create(4, 4, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[64], 16));
                    try { await PasteHere.Clipboard(main, pasted); }
                    finally { (FilesOut.Given, V.Copied) = (gave, copiedWas); }
                    Check(await Until(() => left.One is { } picture && picture.Name.EndsWith(".png") && new FileInfo(picture.Path).Length > 0), "a copied picture becomes a file with Ctrl+V, and is picked: " + left.One?.Name);
                    var newKinds = NewKinds.All();
                    foreach (var (offer, ending) in newKinds) NewKinds.Write(Path.Combine(pasted, "new" + ending));
                    Check(newKinds.All(offer => File.Exists(Path.Combine(pasted, "new" + offer.Ending))), "a new file of each kind Windows offers: " +
                        string.Join("|", newKinds.Select(offer => offer.Name + " " + offer.Ending + " " + new FileInfo(Path.Combine(pasted, "new" + offer.Ending)).Length)));
                    left.Open(from);
                    await page.Settled();
                }
                string since = Path.Combine(from, "since then.txt");
                left.PickForTest("b.txt");
                File.WriteAllText(since, "x");
                Check(await Until(() => left.NamesForTest.Contains("since then.txt")) && left.One?.Name == "b.txt", "a file made by another program is there by itself, and what was picked still is");
                left.PickForTest("b.txt/since then.txt");
                left.ToList();
                File.Delete(since);
                Check(await Until(() => !left.NamesForTest.Contains("since then.txt")) && left.One?.Name == "b.txt" && left.ListHasKeys, "and goes when it is deleted; the other one stays picked, and the list keeps the keyboard");
                File.WriteAllText(since, "x");
                await Until(() => left.NamesForTest.Contains("since then.txt"));
                left.PickForTest("since then.txt");
                File.Delete(since);
                await Until(() => !left.NamesForTest.Contains("since then.txt"));
                Check(left.PickedCount == 0, "with the only one picked gone, nothing is picked in its place: " + left.One?.Name);
                string brief = Path.Combine(root, "Brief", "deep");
                Directory.CreateDirectory(brief);
                right.Open(brief);
                await page.Settled();
                Directory.Delete(Path.GetDirectoryName(brief), true);
                Check(await Until(() => right.Folder == root), "an open folder is no obstacle to deleting it, and the panel goes to the next one above: " + right.Folder);
                await page.Settled();
                right.PickForTest("From");
                bool selected = right.One?.Name == "From";
                right.Open(brief);
                Check(selected && right.PickedCount == 0 && right.One == null, "changing folders immediately clears the old selection");
                await page.Settled();
                Check(right.NamesForTest == null && ((ListView)right.ListForTest).Items.Count == 0 && right.SaidForTest == "||",
                    "a folder which could not be opened leaves no rows or totals from the last one");
                left.PickForTest("a.txt");
                page.PressPanel(left);
                Check(left.PickedCount == 1 && !page.CopyBtn.IsEnabled && !page.MoveBtn.IsEnabled && Equals(page.CopyBtn.ToolTip, "Open a folder in the other panel first."), "and nothing can be copied or moved into it");
                page.AddPanel(left);
                Check(await Until(() => page.Current != left && page.Current.ListHasKeys), "a panel just added has the keyboard");
                page.Current.Open(inner);
                await page.Settled();
                page.PressPanel(right);
                page.PressPanel(left);
                left.PickForTest("a.txt");
                Check(page.PanelsForTest.Length == 3 && page.OtherForTest == right && !page.CopyBtn.IsEnabled, "with a third panel they do not go there instead");
                page.PanelsForTest.First(panel => panel != left && panel != right).Open(null);
                right.Open(to);
                await page.Settled();
                var toOthers = left.MenuOf(left).Items.OfType<MenuItem>().First(item => Equals(item.Header, Words.Get("Copy to"))).Items.OfType<MenuItem>().ToArray();
                Check(toOthers.Length == 2 && toOthers.Count(item => item.IsEnabled) == 1 && toOthers.Any(item => !item.IsEnabled && Equals(item.Header, Words.Get("This PC"))) && toOthers.Any(item => Equals(item.Header, "To")),
                    "its menu offers the other two, and not the one that shows the drives: " + string.Join("|", toOthers.Select(item => item.Header + (item.IsEnabled ? "" : " (off)"))));
                MenuItem ToTo(string way) => left.MenuOf(left).Items.OfType<MenuItem>().First(item => Equals(item.Header, Words.Get(way))).Items.OfType<MenuItem>().First(item => Equals(item.Header, "To"));
                string KeyOf(MenuItem item) => KeyNames.Shown.Convert(item.InputGestureText, typeof(string), null, null) as string;
                string inWindows = KeyOf(ToTo("Copy to")) + ", " + KeyOf(ToTo("Move to"));
                settings.Keys = KeySet.Commander;
                string inCommander = KeyOf(ToTo("Copy to")) + ", " + KeyOf(ToTo("Move to"));
                settings.Keys = KeySet.Windows;
                Check(inWindows == "Ctrl+Enter, Ctrl+Shift+Enter" && inCommander == "F5, F6", "the menu names the keys that do it, in each set of keys: " + inWindows + "; " + inCommander);
                string passing = Path.Combine(from, "a passing.txt");
                File.WriteAllText(passing, "x");
                await Until(() => Names(left).Contains("a passing.txt"));
                left.PickForTest("a passing.txt");
                var late = ToTo("Copy to");
                File.Delete(passing);
                await Until(() => !Names(left).Contains("a passing.txt"));
                await page.Settled();
                left.PickForTest("");
                late.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(left.PickedCount == 0 && !main.Works && Directory.GetFileSystemEntries(to).Length == 0, "chosen for a file that has gone meanwhile, it does nothing");
                File.WriteAllText(passing, "x");
                await Until(() => Names(left).Contains("a passing.txt"));
                left.PickForTest("a passing.txt");
                string after = Names(left).Split('|').SkipWhile(name => name != "a passing.txt").Skip(1).First();
                ToTo("Move to").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(await Until(() => File.Exists(Path.Combine(to, "a passing.txt")) && left.One?.Name == after && !main.Works), "after a move from the menu the next one is picked, as after the button: " + left.One?.Name);
                File.Delete(Path.Combine(to, "a passing.txt"));
                await Until(() => Names(right) == "");
                await page.Settled();
                // two folders of one name
                string twins = Path.Combine(root, "twins"), one = Path.Combine(twins, "one", "Twin"), two = Path.Combine(twins, "two", "Twin");
                Directory.CreateDirectory(one);
                Directory.CreateDirectory(two);
                var added = page.PanelsForTest.First(panel => panel != left && panel != right);
                right.Open(one);
                added.Open(two);
                await page.Settled();
                page.PressPanel(left);
                string apart = ((TextBlock)page.CopyBtn.Content).Text;
                added.Open(inner);
                await page.Settled();
                Check(apart == @"Copy to one\Twin" && ((TextBlock)page.CopyBtn.Content).Text == "Copy to Twin", "of two folders with one name the button says which: " + apart);
                right.Open(brief);
                await page.Settled();
                Directory.Delete(twins, true);
                settings.Keys = KeySet.Commander;
                await Press(Key.F5);
                Check(main.CurrentPage == "commander" && main.ToastSaid == "Open a folder in the other panel first.", "the key to copy says why it cannot, and does nothing else: " + main.ToastSaid);
                Check(main.KeyTable.Commands.First(command => command.Name == Words.Get("Previous tab")).Shown == "" && main.KeyTable.Commands.First(command => command.Name == Words.Get("Next tab")).Shown == "Ctrl+PgDn",
                    "a command without a key of its own in these keys shows none that means something else: " + main.KeyTable.Commands.First(command => command.Name == Words.Get("Previous tab")).Shown + ", " + main.KeyTable.Commands.First(command => command.Name == Words.Get("Next tab")).Shown);
                settings.Keys = KeySet.Windows;
                page.PressPanel(page.PanelsForTest.First(panel => panel != left && panel != right));
                page.ClosePanel(page.Current);
                page.PressPanel(right);
                page.PressPanel(left);
                right.Open(to);
                await page.Settled();
                Check(Names(right) == "" && right.Folder == to, "another folder opens after the missing one");

                // ---- copies
                async Task<bool> Moves(bool move, Func<bool> done)
                {
                    page.Transfer(move);
                    bool there = await Until(done);
                    await Until(() => !main.Works);
                    await page.Settled();
                    return there;
                }
                static string Text(string path) => File.Exists(path) ? File.ReadAllText(path) : null;
                static string All(string folder) => string.Join("|", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => file.Substring(folder.Length) + new FileInfo(file).Length).OrderBy(name => name, StringComparer.Ordinal));
                left.PickForTest("Album & 50%, two/b.txt/Ünï 日本 עברית.txt");
                string copied = Path.Combine(to, "Album & 50%, two");
                Check(await Moves(false, () => Directory.Exists(copied) && All(copied) == All(album) && Text(Path.Combine(to, "Ünï 日本 עברית.txt")) != null) && asked.Count == 0, "a folder and two files are copied at once, nothing is asked: " + Says() + ", " + main.ToastSaid);
                Check(Names(right) == "Album & 50%, two|b.txt|Ünï 日本 עברית.txt" && left.PickedCount == 3, "they are listed there: " + Names(right));
                Check(left.PickedPaths().All(path => File.Exists(path) || Directory.Exists(path)), "and still where they were");
                File.WriteAllText(Path.Combine(from, "b.txt"), "another");
                await page.Settled();
                foreach (var (choice, ends, what) in new[] { (ConflictChoice.Skip, "b.txt", "left as it is"), (ConflictChoice.KeepBoth, "b.txt", "kept beside the other"), (ConflictChoice.Replace, "another", "replaced") })
                {
                    left.PickForTest("b.txt");
                    answer = choice;
                    int before = asked.Count;
                    await Moves(false, () => asked.Count > before);
                    int files = Directory.GetFiles(to, "b*.txt").Length;
                    Check(asked.Count == before + 1 && Text(Path.Combine(to, "b.txt")) == ends && files == (choice == ConflictChoice.Skip ? 1 : 2), $"a name that is taken is asked about: {what} ({files} files): {Says()}, {main.ToastSaid}");
                }
                settings.PasteVerify = true;
                int put = 0;
                main.Toast("Older", Words.Get("Undo"), () => put++);
                bool before1 = ApplicationCommands.Undo.CanExecute(null, main);
                left.PickForTest("large.bin");
                Check(await Moves(false, () => File.Exists(Path.Combine(to, "large.bin"))) && new FileInfo(Path.Combine(to, "large.bin")).Length == 3 << 20, "with Auto verify a copy is compared with the original");
                Check(CopyHistory.Read().OrderByDescending(run => run.When).FirstOrDefault() is { Verified: true, Origin: "commander" }, "and the log says so");
                Check(before1 && await Until(() => !ApplicationCommands.Undo.CanExecute(null, main)) && main.UndoNote != null, "after a copy Ctrl+Z does not take back what was done before it, whose button stays");
                main.UndoForTest();
                Check(put == 1, "and that button still works");
                settings.PasteVerify = false;
                left.PickForTest("file 9.txt/file 10.txt");
                Check(await Moves(true, () => File.Exists(Path.Combine(to, "file 10.txt")) && !File.Exists(Path.Combine(from, "file 10.txt"))) && !Names(left).Contains("file") && Names(right).Contains("file 9.txt|file 10.txt"), "files are moved, and both lists show it: " + Names(left));
                main.UndoForTest();
                Check(await Until(() => File.Exists(Path.Combine(from, "file 9.txt")) && File.Exists(Path.Combine(from, "file 10.txt"))) && !File.Exists(Path.Combine(to, "file 9.txt")), "Undo in the status line puts them back");
                await Until(() => !main.Works && Names(left).Contains("file 9.txt"));
                string nested = Path.Combine(from, "Outer", "Deeper"), wentTo = Path.Combine(to, "Outer", "Deeper");
                Directory.CreateDirectory(nested);
                await TransferHere.Run(main, "commander", new[] { Path.GetDirectoryName(nested) }, to, true);
                right.Open(wentTo);
                await page.Settled();
                main.UndoForTest();
                Check(await Until(() => Directory.Exists(nested) && !Directory.Exists(Path.GetDirectoryName(wentTo))), "Undo takes back a folder that is open in a panel");
                await Until(() => !main.Works);
                right.Open(to);
                await page.Settled();
                string busy = Path.Combine(nested, "busy.txt"), idle = Path.Combine(nested, "idle.txt");
                File.WriteAllText(busy, "x");
                File.WriteAllText(idle, "x");
                bool wentOver = false;
                using (new FileStream(busy, FileMode.Open, FileAccess.Read, FileShare.Read))
                    await Answers("Undo", _ => wentOver = File.Exists(Path.Combine(to, "idle.txt")) && File.Exists(busy), () => TransferHere.Run(main, "commander", new[] { busy, idle }, to, true));
                Check(await Until(() => File.Exists(idle) && !File.Exists(Path.Combine(to, "idle.txt"))) && wentOver, "Undo in the question about a move that was not done whole puts back what was moved: " + told);
                Check(ErrorLog.All().FirstOrDefault() is { Page: "commander", Count: 1 } logged && logged.Files.Single() is var stayed && stayed.Path == busy && stayed.Reason.Length > 0 && !stayed.Reason.Contains('\n'), "and the file that stayed is in the error log, with the reason");
                await Until(() => !main.Works);
                Directory.Delete(Path.GetDirectoryName(nested), true);
                // (into the folder they are in, as a copy pasted there: they get a number)
                await TransferHere.Run(main, "commander", new[] { Path.Combine(from, "a.txt") }, from, false);
                Check(Directory.GetFiles(from, "a*.txt").Length == 2, "copied into their own folder, files get a number");
                await Answers("OK", null, () => TransferHere.Run(main, "commander", new[] { album }, inner, false));
                Check(told == "This cannot be copied" && Directory.GetFileSystemEntries(inner).Length == 10, "a folder is not copied into itself: " + told);
                // (only planned, as the first thing a move does: a check never asks for a folder of Windows to be moved)
                string fonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts"), refused = null;
                try { CopyPlan.Make(new[] { fonts }, to, CopyClash.Review, 1, default, move: true); }
                catch (IOException ex) { refused = ex.Message; }
                Check(refused != null, "a folder of Windows is not moved: " + refused);

                // ---- the clipboard, and what is dropped
                left.PickForTest("a.txt/b.txt");
                left.ToList();
                await Press(Key.C, ModifierKeys.Control);
                Check(given is { Cut: false } copy && copy.Paths.SequenceEqual(new[] { Path.Combine(from, "a.txt"), Path.Combine(from, "b.txt") }), "Ctrl+C puts the files on the clipboard, for every other program");
                await Press(Key.X, ModifierKeys.Control);
                Check(given is { Cut: true }, "Ctrl+X does it to move them");
                PasteHere.Started = (order, folder) => started = (order, folder);
                started = null;
                await PasteHere.Give(main, new[] { @"\\wsl.localhost\Example\file.txt" }, to, move: true);
                Check(started == null, "a cut file from Linux is refused before asking for rights or handing it to Explorer");
                using (var reading = main.ReadLinux(new[] { @"\\wsl.localhost\Example\file.txt" }))
                    Check(reading != null && main.ReadingLinux(@"\\wsl$\Example") && !main.ReadingLinux(@"\\wsl$\Other"), "a Linux reader protects both names of its distro, leaving others alone");
                Check(!main.ReadingLinux(@"\\wsl$\Example"), "finishing the copy releases the distro");
                await Press(Key.V, ModifierKeys.Control);
                Check(started?.Folder == from, "Ctrl+V pastes into the folder on show");
                right.ListForTest.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent });
                await Press(Key.V, ModifierKeys.Control);
                Check(page.Current == right && right.ListHasKeys && started?.Folder == to, "a press beside the rows of the other panel takes the keyboard there: Ctrl+V pastes into its folder, " + started?.Folder);
                page.PressPanel(left);
                left.ToList();
                IntPtr target = AdminDrop.TargetOf(new WindowInteropHelper(main).Handle);
                string outside = Path.Combine(root, "outside.txt");
                File.WriteAllText(outside, "x");
                async Task<string> Drop(FrameworkElement on, int keys, double across = .5)
                {
                    started = null;
                    var at = on.PointToScreen(new Point(on.ActualWidth * across, on.ActualHeight / 2));
                    AdminDrop.Drop(target, new[] { outside }, (int)at.X, (int)at.Y, keys, true);
                    await Idle();
                    await Until(() => started != null, 800);
                    return started is { } order ? order.Order.Split(' ')[0] + " > " + order.Folder.Substring(root.Length) : "nothing";
                }
                string said;
                Check((said = await Drop(right.ListForTest, 0)) == @"move > \To", "dropped beside the rows: into the folder on show, " + said);
                Check((said = await Drop(right.ListForTest, 8)) == @"copy > \To", "with Ctrl: copied, " + said);
                left.ShowForTest("Album & 50%, two");
                Check((said = await Drop(left.RowForTest("Album & 50%, two"), 0, .2)) == @"move > \From\Album & 50%, two", "dropped on a folder: into it, " + said);
                left.Add(inner);
                await page.Settled();
                Check((said = await Drop(left.TabForTest(0), 8, .3)) == @"copy > \From", "dropped on a tab: into its folder, " + said);
                async Task<string> Asked(int keys, int choice)
                {
                    started = null;
                    var at = right.ListForTest.PointToScreen(new Point(right.ListForTest.ActualWidth / 2, right.ListForTest.ActualHeight / 2));
                    AdminDrop.Drop(target, new[] { outside }, (int)at.X, (int)at.Y, keys, true);
                    if (!await Until(() => DropMark.Asked is { IsOpen: true }) || started != null) return "not asked";
                    var popup = DropMark.Asked;
                    bool closed = false;
                    popup.Closed += (s, e) => closed = true;
                    var item = popup.Items.OfType<MenuItem>().ElementAt(choice);
                    string text = (string)item.Header;
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    popup.IsOpen = false;
                    if (!await Until(() => closed && DropMark.Asked == null)) return "menu did not close";
                    await Until(() => started != null, choice == 2 ? 200 : 800);
                    return text + ": " + (started?.Order.Split(' ')[0] ?? "nothing");
                }
                Check((said = await Asked(2, 0)) == "Copy to To: copy", "dropped with the right button, it is asked: " + said);
                Check((said = await Asked(2, 1)) == "Move to To: move", "and moved where that is chosen: " + said);
                Check((said = await Asked(2, 2)) == "Cancel: nothing", "or left alone: " + said);
                // files under the folder for temporary files are held for the drop, and let go of when they are to be moved or nothing is to be done
                bool Free()
                {
                    try { using (new FileStream(outside, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true; }
                    catch (IOException) { return false; }
                }
                await Until(Free);
                bool freeAfterNothing = Free();
                await Asked(2, 1);
                Check(freeAfterNothing && await Until(Free), $"and the files are not kept open ({freeAfterNothing})");
                Check((said = await Drop(right.ListForTest, 1)) == @"move > \To", "the left button after it asks nothing, " + said);
                left.Close(1);
                await page.Settled();
                // from one panel to the other: copied or moved as is chosen, which is asked
                string pointer = null;
                async Task<string> Across(int keys, string button, Action<Window> look = null)
                {
                    started = null;
                    told = null;
                    left.PickForTest("a.txt");
                    var at = right.ListForTest.PointToScreen(new Point(right.ListForTest.ActualWidth / 2, right.ListForTest.ActualHeight / 2));
                    FileDrag.Dragged = (files, movable) =>
                    {
                        AdminDrop.Drop(target, files.Paths, (int)at.X, (int)at.Y, keys, letGo: false);
                        pointer = DropPointer.Shown;
                        AdminDrop.Drop(target, files.Paths, (int)at.X, (int)at.Y, keys);
                    };
                    async Task Go()
                    {
                        left.DragForTest();
                        await Idle();
                        await Until(() => started != null, 600);
                    }
                    try
                    {
                        if (button == null) await Go();
                        else await Answers(button, look, Go);
                    }
                    finally { FileDrag.Dragged = null; }
                    return (told == null ? "" : "asked, ") + (started is { } order ? order.Order.Split(' ')[0] + " > " + order.Folder.Substring(root.Length) : "nothing");
                }
                CheckBox Keeps(Window window) => V.All<CheckBox>(window).Single();
                bool early = false;
                Check((said = await Across(0, "none", window =>
                {
                    early = started != null;
                    Keeps(window).IsChecked = true;
                    V.All<Button>(window).First(b => Equals(b.ToolTip, Words.Get("Close (Esc)"))).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                })) == "asked, nothing" && !early && told == "Copy or move to To" && pointer == told && settings.CommanderDrop == DropWay.Ask && File.Exists(Path.Combine(from, "a.txt")),
                    $"dragged to the other panel it is asked, and the cross leaves all as it is: {said}, {told}, the pointer says {pointer}");
                Check((said = await Across(0, "Copy")) == @"asked, copy > \To" && settings.CommanderDrop == DropWay.Ask, "Copy copies, and it is asked again the next time: " + said);
                Check((said = await Across(8, null)) == @"copy > \To" && pointer == "Copy to To", "with Ctrl held it is copied at once: " + said);
                Check((said = await Across(4, null)) == @"move > \To" && pointer == "Move to To", "with Shift held it is moved at once: " + said);
                Check((said = await Across(0, "Move", window => Keeps(window).IsChecked = true)) == @"asked, move > \To" && settings.CommanderDrop == DropWay.Move, "Move moves, and is remembered where that is wanted: " + said);
                Check((said = await Across(0, null)) == @"move > \To" && pointer == "Move to To", "then it is moved without a question: " + said);
                settings.CommanderDrop = DropWay.Copy;
                Check((said = await Across(0, null)) == @"copy > \To" && pointer == "Copy to To", "with Always copy it is copied, on the same drive too: " + said);
                Check((said = await Drop(right.ListForTest, 0)) == @"move > \To", "what comes from another program is not meant by it: " + said);
                right.Open(from);
                await page.Settled();
                Check((said = await Across(0, null)) == "nothing", "and nothing is copied over to where it is already: " + said);
                settings.CommanderDrop = DropWay.Ask;
                right.Open(to);
                await page.Settled();
                // with the copy window of File Explorer wanted here too, that is given the files
                PasteHere.Really = true;
                settings.PasteInWindow = true;
                left.PickForTest("a.txt");
                started = null;
                page.Transfer(false);
                await Until(() => started != null, 1500);
                Check(started?.Order == "copy " + Path.Combine(from, "a.txt") && started?.Folder == to, "with File Explorer's copy window chosen in Settings, that is given the files");
                settings.PasteInWindow = PasteHere.Really = false;
                PasteHere.Started = null;

                // ---- names
                string About(uint marks) => ItemNameDialog.WhyNot(Path.Combine(from, "a.txt"), true, new Core.Rename.FolderEntry { Attributes = marks });
                Check(About((uint)FileAttributes.Directory) == null && About((uint)(FileAttributes.Directory | FileAttributes.System)) != null && About((uint)(FileAttributes.Directory | FileAttributes.Offline)) != null, "folders that Windows or the cloud needs under their names keep them");
                await Answers("Create", window => V.All<TextBox>(window).First().Text = "Made here", () => { page.MakeFolder(); return Task.CompletedTask; });
                Check(await Until(() => left.One?.Name == "Made here") && Directory.Exists(Path.Combine(from, "Made here")), "a new folder is made, and picked in the list");
                await Answers("Rename", window => V.All<TextBox>(window).First().Text = "Named", () => { page.Do(ItemMenu.Act.Name); return Task.CompletedTask; });
                Check(await Until(() => left.One?.Name == "Named") && Directory.Exists(Path.Combine(from, "Named")), "F2 gives it another name, and it stays picked");
                Directory.CreateDirectory(Path.Combine(from, "New folder"));
                await Until(() => left.NamesForTest.Contains("New folder"));
                string offered = null;
                await Answers("Cancel", window => offered = V.All<TextBox>(window).First().Text, () => { page.MakeFolder(); return Task.CompletedTask; });
                Check(offered == "New folder (2)", "the name offered for one more is free: " + offered);

                // ---- colors, signs and notes
                Labels.FileForTest = Path.Combine(root, "labels.tsv");
                Labels.ForgetForTest();
                MenuItem Of(string text, ItemsControl menu = null) => (menu ?? page.MenuForTest(left)).Items.OfType<MenuItem>().FirstOrDefault(item => Equals(item.Header, text));
                RadioButton[] Dots() => ((Panel)((MenuItem)page.MenuForTest(left).Items[0]).Header).Children.OfType<RadioButton>().ToArray();
                void Hit(UIElement item) => item.RaiseEvent(new RoutedEventArgs(item is MenuItem ? MenuItem.ClickEvent : System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                LabelMark[] Marked() => V.All<LabelMark>(left).Where(mark => mark.IsVisible && mark.ActualWidth > 0).ToArray();
                left.PickForTest("a.txt");
                string original = Path.Combine(from, "a.txt"), linkName = "A shortcut ✓.lnk", shortcut = Path.Combine(from, linkName);
                var topLevel = page.MenuForTest(left).Items.OfType<MenuItem>().ToArray();
                Check(topLevel.Length <= 15 && Of("Cut")?.Icon != null && Of("Paste")?.Icon != null &&
                    Of("Move to Recycle Bin", Of("Delete"))?.InputGestureText == "Del" &&
                    Of("Delete permanently…", Of("Delete"))?.InputGestureText == "Shift+Del" &&  topLevel[0].Header is Panel && Equals(topLevel[1].Header, "View") &&
                    Equals(topLevel[2].Header, "Sort by") && topLevel[1].Items.OfType<MenuItem>().Count(i => i.IsChecked) == 1 &&
                    topLevel[1].Items.Count == 6 && Of("Create shortcut…", Of("More")) != null && Of("Properties") != null,
                    $"compact file menu: colors, View, Sort by, with secondary commands in More ({topLevel.Length} rows)");
                var beforeLink = File.ReadAllBytes(original);
                await Answers("Create", window =>
                {
                    var name = V.All<TextBox>(window).First();
                    offered = name.Text;
                    name.Text = "A shortcut ✓";
                }, () => { Hit(Of("Create shortcut…", Of("More"))); return Task.CompletedTask; });
                Check(offered == "a.txt.lnk" && await Until(() => left.One?.Name == linkName) && FilePanel.Same(await Task.Run(() => Shortcut.TargetOf(shortcut)), original),
                    "the shortcut is selected and Windows reads the original file as its target");
                var firstLink = File.ReadAllBytes(shortcut);
                bool shortcutRefused = false;
                try { await Task.Run(() => Shortcut.Create(shortcut, Path.Combine(from, "b.txt"))); }
                catch (IOException) { shortcutRefused = true; }
                Check(shortcutRefused && firstLink.SequenceEqual(File.ReadAllBytes(shortcut)) && beforeLink.SequenceEqual(File.ReadAllBytes(original)), "creating a shortcut never replaces another or changes its target");
                File.Delete(shortcut);
                await Until(() => !left.NamesForTest.Contains(linkName));
                left.PickForTest("a.txt/b.txt");
                Check(Of("Create shortcut…") == null && Of("Create shortcut…", Of("More")) == null, "a shortcut has one target");
                var dots = Dots();
                Check(dots.Length == 8 && dots[0].IsChecked == true && Marked().Length == 0 && Of("Folder icon", Of("More")) == null, "the menu begins with eight colors, and none is chosen");
                Hit(dots[1]);
                await page.Settled();
                Check(Labels.Of(Path.Combine(from, "a.txt"))?.Color == 1 && Labels.Of(Path.Combine(from, "b.txt"))?.Color == 1 && Marked().Length == 2 && Equals(Marked()[0].ToolTip, "Red") && Dots()[1].IsChecked == true && left.PickedCount == 2,
                    "a color is given to all that is picked, shown beside the names, and they stay picked");
                left.PickForTest("Named");
                Hit(Dots()[5]);
                Hit(Of("Music", Of("Folder icon", Of("More"))) ?? Of("Audio", Of("Folder icon", Of("More"))));
                var painted = ItemSymbol.ForPath(Path.Combine(from, "Named"), true);
                Check(painted.Ink == "Label5" && painted.Given != null && ItemSymbol.ForPath(album, true).Ink == "FolderIcon", "a folder gets the color itself, and a sign on it");
                void FilterColor(string name)
                {
                    var menu = Of("Filter by color", left.ViewsForTest);
                    Hit(menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, name) || System.Windows.Automation.AutomationProperties.GetName(item) == name));
                }
                FilterColor("Red");
                await page.Settled();
                Check(Names(left) == "a.txt|b.txt" && left.Top.Aside is Button && !right.Top.IsKeyboardFocusWithin, "the filter lists just the two red files: " + Names(left));
                FilterColor("Blue");
                Check(left.NamesForTest.Length == 3 && left.NamesForTest.Contains("Named"), "either color is included, also on folders");
                left.FilterForTest("*.txt");
                Check(await Until(() => Names(left) == "a.txt|b.txt"), "the name filter applies within the colors");
                Labels.Set(new[] { original }, mark => mark.Color = 4);
                Check(await Until(() => Names(left) == "b.txt"), "changing a color updates the filtered list");
                Labels.Set(new[] { original }, mark => mark.Color = 1);
                FilterColor("All");
                FilterColor("None");
                Check(!left.NamesForTest.Contains("a.txt") && !left.NamesForTest.Contains("b.txt"), "no color excludes the marked files");
                left.Filter(false);
                Check(await Until(() => left.NamesForTest.Contains("Named") && left.NamesForTest.Contains("a.txt") && left.Top.Aside == null), "closing the filter clears both conditions");
                left.PickForTest("a.txt");
                bool aside = page.Preview.SideOpen;
                page.Preview.SideOpen = true;
                await Answers("Save", window => V.All<TextBox>(window).First().Text = "Ask first\r\nthen\tsend", () => { Hit(Of("Note…", Of("More"))); return Task.CompletedTask; });
                await page.Settled();
                Check(told == "Note on a.txt" && Marked().Any(mark => (mark.ToolTip as string)?.StartsWith("Ask first") == true) && await Until(() => V.All<TextBlock>(page).Any(text => text.IsVisible && text.Text.StartsWith("Ask first"))),
                    $"a note is written, told beside the name and in the details: {told}, {string.Join("|", Marked().Select(mark => mark.ToolTip))}, {page.Preview.SideShown}, {left.One?.Name}");
                page.Preview.SideOpen = aside;
                Labels.ForgetForTest();
                Check(Labels.Of(Path.Combine(from, "a.txt")) is { Color: 1 } read && read.Note.Replace("\r", "") == "Ask first\nthen send" && Labels.Of(Path.Combine(from, "Named")) is { Color: 5, Sign: 2 } && File.ReadAllLines(Labels.FileForTest).Length == 3,
                    "they are kept in a file, a line for each");
                string gone = Path.Combine(from, "a.txt"), other = Path.Combine(album, "other name.txt");
                File.Move(gone, other);
                Check(await Until(() => Labels.Of(other)?.Color == 1 && Labels.Of(gone) == null), "a file that got another name and folder elsewhere keeps them");
                File.Move(other, gone);
                left.Open(album);
                await page.Settled();
                Check(await Until(() => Labels.Of(gone)?.Color == 1 && Labels.Of(other) == null), "and when it comes back");
                left.Open(from);
                await page.Settled();
                string away = Path.Combine(to, "b.txt");
                File.Delete(away);
                Labels.Moving(new[] { Path.Combine(from, "b.txt") }, to);
                File.Copy(Path.Combine(from, "b.txt"), away);
                File.Delete(Path.Combine(from, "b.txt"));
                Check(await Until(() => Labels.Of(away)?.Color == 1), "one that was moved to another drive, where it is a new file, too");
                File.Move(away, Path.Combine(from, "b.txt"));
                await Until(() => left.NamesForTest.Contains("b.txt"));
                Labels.Set(new[] { gone, away, Path.Combine(from, "b.txt"), Path.Combine(from, "Named") }, mark => (mark.Color, mark.Sign, mark.Note) = (0, 0, ""));
                await page.Settled();
                Labels.WaitForSave();
                Check(Marked().Length == 0 && !Labels.Any && File.ReadAllText(Labels.FileForTest) == "", "taken away, nothing of them is left");

                // The names can both still be in the list while their labels have to trade places.
                string labelFolder = Directory.CreateDirectory(Path.Combine(root, "labels")).FullName;
                string oneLabel = Path.Combine(labelFolder, "one"), twoLabel = Path.Combine(labelFolder, "two"), asidePath = Path.Combine(labelFolder, "aside");
                File.WriteAllText(oneLabel, "one");
                File.WriteAllText(twoLabel, "two");
                Labels.Set(new[] { oneLabel }, mark => mark.Color = 2);
                Labels.Set(new[] { twoLabel }, mark => mark.Color = 3);
                Check(await Until(() => Labels.Of(oneLabel).Id != default && Labels.Of(twoLabel).Id != default), "labels have their file identities");
                void FollowLabels() => Labels.Follow(new FolderContents(labelFolder, default(System.Threading.CancellationToken)));
                FollowLabels();
                File.Move(oneLabel, asidePath);
                File.Move(twoLabel, oneLabel);
                File.Move(asidePath, twoLabel);
                FollowLabels();
                Check(await Until(() => Labels.Of(oneLabel)?.Color == 3 && Labels.Of(twoLabel)?.Color == 2), "two files trading names while refreshing keep their colors");
                File.Move(twoLabel, asidePath);
                File.WriteAllText(twoLabel, "new");
                FollowLabels();
                Check(await Until(() => Labels.Of(twoLabel) == null && Labels.Of(asidePath)?.Color == 2), "a replacement at the old name does not take the label");
                Labels.ForgetForTest();
                Check(Labels.Of(oneLabel)?.Color == 3 && Labels.Of(asidePath)?.Color == 2, "both colors are saved at the new names");

                string labelChild = Directory.CreateDirectory(Path.Combine(labelFolder, "inside")).FullName, nestedFile = Path.Combine(labelChild, "nested");
                string renamed = Path.Combine(labelFolder, "renamed");
                File.Move(oneLabel, nestedFile);
                FollowLabels();
                Check(await Until(() => Labels.Of(nestedFile)?.Color == 3), "the label follows a file into a folder");
                File.Move(nestedFile, oneLabel);
                File.Move(asidePath, nestedFile);
                File.Move(oneLabel, asidePath);
                FollowLabels();
                Check(await Until(() => Labels.Of(nestedFile)?.Color == 2 && Labels.Of(asidePath)?.Color == 3), "two files trading places across folders keep both labels");
                Directory.Move(labelChild, renamed);
                FollowLabels();
                string child = Path.Combine(renamed, "nested");
                Check(await Until(() => Labels.Of(child)?.Color == 2 && Labels.Of(nestedFile) == null), "a renamed folder takes the labels on its contents along");
                Labels.Set(new[] { child, asidePath }, mark => mark.Color = 0);

                // Another window is another program with the same file: here the check writes what it would.
                string here = Path.Combine(labelFolder, "here"), theirs = Path.Combine(labelFolder, "theirs");
                void OtherWindow(int color) => File.WriteAllText(Labels.FileForTest, string.Concat(File.ReadAllLines(Labels.FileForTest).Where(line => !line.Contains("\t" + theirs + "\t")).Select(line => line + "\n")) +
                    color + "\t0\t0\t0\t0\t" + theirs + "\tfrom the other window\n");
                string Written(string path) => File.ReadAllLines(Labels.FileForTest).Where(line => line.Contains("\t" + path + "\t")).Select(line => line.Substring(0, 1)).FirstOrDefault();
                Labels.WaitForSave();
                OtherWindow(4);
                Labels.Set(new[] { here }, mark => mark.Color = 2);
                Labels.WaitForSave();
                Check(Written(here) == "2" && Written(theirs) == "4" && Labels.Of(theirs)?.Color == 4, "a label from another window stays when one is given here: " + Written(here) + ", " + Written(theirs));
                OtherWindow(5);
                Labels.Set(new[] { theirs }, mark => mark.Sign = 2);
                Labels.WaitForSave();
                Check(Labels.Of(theirs) is { Color: 5, Sign: 2, Note: "from the other window" } && Written(theirs) == "5", "and what is given here is added to what the other window gave the same file");
                Labels.Set(new[] { theirs }, mark => (mark.Color, mark.Sign, mark.Note) = (0, 0, ""));
                Labels.WaitForSave();
                Check(Written(theirs) == null && Written(here) == "2", "one that is taken away here is gone from the file, and no other");
                Labels.ForgetForTest();
                using (new FileStream(Labels.FileForTest, FileMode.Open, FileAccess.Read, FileShare.None)) Labels.Of(here);
                Labels.Set(new[] { theirs }, mark => mark.Color = 6);
                Labels.WaitForSave();
                Check(Written(here) == "2" && Written(theirs) == "6", "a file that could not be read once is not written anew without what it holds: " + Written(here) + ", " + Written(theirs));
                Labels.Set(new[] { here, theirs }, mark => mark.Color = 0);

                // The kinds of a large folder are added up beside the page. That of the folder before can come last.
                FileTree kinds;
                using (var made = new TreeBuilder(60_010, 60_010 * 12, false))
                {
                    int top = made.AddNode(-1, "K:", NodeFlags.Directory), lots = made.AddNode(top, "Many", NodeFlags.Directory), few = made.AddNode(top, "Few", NodeFlags.Directory);
                    for (int i = 0; i <= 60_000; i++)
                    {
                        int node = made.AddNode(i == 0 ? few : lots, i == 0 ? "film.mp4" : i + ".jpg", NodeFlags.None);
                        made.Size[node] = made.Alloc[node] = 4096;
                    }
                    kinds = FileTree.Build(made, top, @"K:\", preferFileBacked: false);
                }
                var mix = new KindMix();
                mix.Show(kinds, new[] { kinds.FindByPath(@"K:\Many") });
                mix.Clear();
                bool cleared = !mix.Any;
                mix.Show(kinds, new[] { kinds.FindByPath(@"K:\Few") });
                string film = mix.Whole;
                await Task.Delay(500);
                Check(cleared && mix.Any && film.Length > 0 && mix.Whole == film, "the kinds of files are those of the folder that is picked: " + film + "; " + mix.Whole);

                // ---- ZIP files
                string zips = Path.Combine(root, "Zips"), packed = Path.Combine(zips, "Bundle", "deep");
                Directory.CreateDirectory(packed);
                Directory.CreateDirectory(Path.Combine(zips, "Out"));
                File.WriteAllText(Path.Combine(packed, "inner.txt"), string.Concat(Enumerable.Repeat("inside ", 500)));
                File.WriteAllText(Path.Combine(zips, "Bundle", "top.txt"), "top");
                new ZipMaker(Array.Empty<string>(), default).Write(Path.Combine(zips, "Empty.zip"), _ => { }, default);
                left.Open(zips);
                right.Open(Path.Combine(zips, "Out"));
                await page.Settled();
                left.PickForTest("Empty.zip");
                Offered(page.MenuForTest(left).Items, "Extract all to a new folder").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(await Until(() => main.ToastSaid == Words.Get("No files found.")) && !Directory.Exists(Path.Combine(zips, "Empty")) && !main.Works,
                    "extracting an empty archive explains why no new folder was made: " + main.ToastSaid);
                left.PickForTest("Bundle");
                MenuItem Offered(ItemCollection items, string text) => items.OfType<MenuItem>().FirstOrDefault(one => (one.Header as string)?.Replace("__", "_") == text);
                Offered(Offered(page.MenuForTest(left).Items, "More").Items, "Make a ZIP file").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(await Until(() => left.One?.Name == "Bundle.zip"), "a folder becomes a ZIP file beside it, which is picked then: " + string.Join(", ", left.NamesForTest));
                string bundle = Path.Combine(zips, "Bundle.zip");
                left.ColumnsOpen = true;
                Check(await Until(() => Lists().LastOrDefault() is { } last && In(last).Contains("Bundle.zip")), "The ZIP appears in the folder column");
                await ClickStep(Lists().Last(), "Bundle.zip");
                Check(left.Folder == zips && left.One?.Name == "Bundle.zip", "The first click selects the ZIP in its parent folder");
                await ClickStep(Lists().Last(), "Bundle.zip", second: true);
                Check(left.InZip && left.Folder == bundle && left.NamesForTest.SequenceEqual(new[] { "Bundle" }),
                    "The second mouse release in the folder column leaves the ZIP open");
                if (left.InZip) left.Up();
                await page.Settled();
                left.ColumnsOpen = false;
                left.OpenPicked();
                await page.Settled();
                Check(left.InZip && left.Folder == bundle && left.NamesForTest.SequenceEqual(new[] { "Bundle" }), "it opens like a folder: " + left.Folder);
                left.PickForTest("Bundle");
                Check(left.One.Size == Format.Bytes(3503) && page.CopyBtn.IsEnabled && !page.MoveBtn.IsEnabled && !page.NewFolder.IsEnabled && !page.RenameBtn.IsEnabled && !page.DeleteBtn.IsEnabled,
                    "it says what its folders hold, and offers only what can be done with it: " + left.One.Size);
                // (the other way round: nothing is put into an archive, and none is named as the place files would go to)
                right.Open(zips);
                await page.Settled();
                right.PickForTest("Bundle");
                page.PressPanel(right);
                bool Offers(Button button, string text, bool on) => ((TextBlock)button.Content).Text == text && button.IsEnabled == on;
                string whole = File.ReadAllBytes(bundle).Length + " " + string.Join("|", right.NamesForTest);
                page.Transfer(false);
                page.Transfer(true);
                await page.Settled();
                var intoZip = page.MenuForTest(right).Items;
                Check(Offers(page.CopyBtn, "Copy to…", false) && Offers(page.MoveBtn, "Move to…", false) && page.CopyBtn.ToolTip as string == "Open a folder in the other panel first." && page.DeleteBtn.IsEnabled &&
                    Offered(intoZip, "Copy to…")?.IsEnabled == false && Offered(intoZip, "Move to…")?.IsEnabled == false && !main.Works && whole == File.ReadAllBytes(bundle).Length + " " + string.Join("|", right.NamesForTest),
                    "beside an open ZIP file nothing offers to copy into it: " + ((TextBlock)page.CopyBtn.Content).Text + ", " + page.CopyBtn.ToolTip);
                right.Open(Path.Combine(zips, "Out"));
                await page.Settled();
                page.PressPanel(left);
                Check(Offers(page.CopyBtn, "Copy to Out", true), "and with a folder there again, its files are offered to it");
                await Press(Key.Enter, ModifierKeys.Control | ModifierKeys.Shift);
                Check(main.ToastSaid == "Copy the files to a drive to change them." && !main.Works, "the key to move says why it cannot: " + main.ToastSaid);
                left.OpenPicked();
                await page.Settled();
                left.PickForTest("deep/top.txt");
                page.Transfer(false);
                Check(await Until(() => right.NamesForTest.SequenceEqual(new[] { "deep", "top.txt" })) && File.ReadAllText(Path.Combine(right.Folder, "deep", "inner.txt")).Length == 3500, "files are copied out of it with the folders they are in");
                page.Transfer(false);
                Check(await Until(() => right.NamesForTest.Contains("top (2).txt") && right.NamesForTest.Contains("deep (2)")), "what is there already stays, and the new one has a number: " + string.Join(", ", right.NamesForTest));
                page.Do(ItemMenu.Act.Recycle);
                page.MakeFolder();
                Check(File.Exists(bundle) && left.NamesForTest.Length == 2, "nothing in it is deleted or added");
                FilesData dragged = null;
                string[] dropped = null;
                FileDrag.Dragged = (files, movable) =>
                {
                    dropped = files.Paths;
                    bool early = dropped.Any(path => File.Exists(path) || Directory.Exists(path));
                    files.Unpack();
                    dragged = early || movable ? null : files;
                };
                left.DragForTest();
                FileDrag.Dragged = null;
                Check(dragged != null && dropped.Length == 2 && dropped.All(path => File.Exists(path) || Directory.Exists(path)), "dragged to another program, they are unpacked when they are dropped, not before");
                // (Windows gives what is in a ZIP file the way mail programs give attachments: names, and what is in each)
                right.Open(Directory.CreateDirectory(Path.Combine(zips, "Given")).FullName);
                await page.Settled();
                var dropAt = right.PointToScreen(new Point(right.ActualWidth / 2, right.ActualHeight / 2));
                var windowTarget = AdminDrop.TargetOf(new WindowInteropHelper(main).Handle);
                var dropEffect = AdminDrop.Drop(windowTarget, InZipByWindows(Path.Combine(bundle, "Bundle")), (int)dropAt.X, (int)dropAt.Y, 0);
                Check(await Until(() => right.NamesForTest.Contains("Bundle")) && File.ReadAllText(Path.Combine(right.Folder, "Bundle", "deep", "inner.txt")).Length == 3500 && File.ReadAllText(Path.Combine(right.Folder, "Bundle", "top.txt")) == "top",
                    "files another program gives without a drive, such as attachments, are dropped into a folder: " + dropEffect + " " + string.Join(", ", right.NamesForTest));
                left.PickForTest("top.txt");
                page.Preview.SideOpen = true;
                Check(await Until(() => V.All<TextBox>(page).Any(box => box.Text == "top")), "a text in it is shown in the details");
                left.Up();
                await page.Settled();
                left.Up();
                await page.Settled();
                Check(left.Folder == zips && left.One?.Name == "Bundle.zip", "Up leads out of it, to the ZIP file: " + left.Folder + ", " + left.One?.Name);
                Offered(page.MenuForTest(left).Items, "Extract all to a new folder").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(await Until(() => File.Exists(Path.Combine(zips, "Bundle (2)", "Bundle", "deep", "inner.txt"))), "all of it goes into a new folder beside it");
                // (marked as a cloud service marks what is not on this PC; it is a file like any other here, so that opening it by hand works)
                int openTabs = left.Tabs.Count;
                File.SetAttributes(bundle, FileAttributes.Offline);
                left.Join(new[] { new PanelTab { Path = bundle, Kept = true } }, left.Tabs.Count, 0);
                await page.Settled();
                Check(await Until(() => left.Folder == zips && left.One?.Name == "Bundle.zip") && left.Tabs.Count == openTabs + 1, "a tab that comes back does not open an archive that is only in the cloud, but the folder it is in: " + left.Folder);
                left.Open(bundle);
                await page.Settled();
                Check(left.InZip, "and it opens when a person asks for it");
                File.SetAttributes(bundle, FileAttributes.Normal);
                left.Close(left.Current);
                await page.Settled();
                File.WriteAllText(bundle, "no ZIP file");
                left.Open(bundle);
                await page.Settled();
                Check(!left.InZip && left.Folder == bundle, "one that is damaged says so in the panel: " + left.SaidForTest);
                Check(!Directory.GetFileSystemEntries(zips, ".~*", SearchOption.AllDirectories).Any(), "nothing half done is left behind");

                // ---- a command typed as the path, and folders that other pages send
                left.Open(zips);
                await page.Settled();
                string ran = null;
                var starting = ShellOps.Starting;
                ShellOps.Starting = (program, args, at) => ran = Path.GetFileName(program).ToLowerInvariant() + "|" + args + "|" + at;
                File.WriteAllText(Path.Combine(zips, "planted.cmd"), "");
                async Task Type(string text)
                {
                    ran = null;
                    left.EditPath();
                    left.PathBox.Text = text;
                    await Press(Key.Enter);
                }
                await Type("cmd /k dir");
                Check(await Until(() => ran != null) && ran == "cmd.exe|/k dir|" + zips && left.Folder == zips, "a command typed as the path starts in the folder: " + ran);
                left.Open(Path.Combine(zips, "Bundle.zip"));
                await page.Settled();
                await Type("cmd");
                Check(await Until(() => ran != null) && ran == "cmd.exe||" + zips, "and from within an archive, in the folder that has it: " + ran);
                left.Open(zips);
                await page.Settled();
                await Type("planted");
                await Type("out");
                Check(await Until(() => left.Folder == Path.Combine(zips, "Out")) && ran == null, "a program that is in the folder itself is not started, and a folder's name still opens it: " + left.Folder + " " + ran);
                ShellOps.Starting = starting;
                File.Delete(Path.Combine(zips, "planted.cmd"));
                int open = left.Tabs.Count;
                main.ShowView("home");
                main.ShowInCommander(zips, "Bundle.zip");
                await page.Settled();
                Check(main.InUse == page && page.Current.Folder == zips && await Until(() => page.Current.One?.Name == "Bundle.zip") && left.Tabs.Count == open + 1, "another page shows a folder here in a new tab, with the file picked: " + page.Current.Folder + ", " + page.Current.One?.Name);
                left.Close(left.Current);
                await page.Settled();

                // ---- the other archives, where this Windows reads them
                if (PackedFolder.Is("a.7z"))
                {
                    string seven = Path.Combine(zips, "Small.7z");
                    File.WriteAllBytes(seven, Convert.FromBase64String(FarFolderFixtures.Seven));
                    left.Open(zips);
                    await page.Settled();
                    left.PickForTest("Small.7z");
                    left.OpenPicked();
                    await page.Settled();
                    Check(left.InZip && left.NamesForTest.SequenceEqual(new[] { "deep", "one.txt" }), "a 7z file opens like a folder: " + string.Join(", ", left.NamesForTest));
                    right.Open(Directory.CreateDirectory(Path.Combine(zips, "From 7z")).FullName);
                    await page.Settled();
                    left.PickForTest("deep");
                    page.Transfer(false);
                    Check(await Until(() => right.NamesForTest.SequenceEqual(new[] { "deep" })) && File.ReadAllText(Path.Combine(right.Folder, "deep", "two.txt")) == "two, deeper", "a folder is copied out of it");
                    left.Up();
                    await page.Settled();
                    left.PickForTest("Small.7z");
                    Offered(page.MenuForTest(left).Items, "Extract all to a new folder").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Check(await Until(() => File.Exists(Path.Combine(zips, "Small", "one.txt")) && File.Exists(Path.Combine(zips, "Small", "deep", "two.txt"))), "all of it goes into a new folder of its name");
                }

                // ---- a server
                string served = Path.Combine(root, "Served"), mine = Path.Combine(root, "Mine");
                Directory.CreateDirectory(Path.Combine(served, "Site"));
                Directory.CreateDirectory(mine);
                File.WriteAllText(Path.Combine(served, "Site", "index.txt"), "hello from there");
                File.WriteAllText(Path.Combine(mine, "news.txt"), "news");
                using (var ftp = new SmallFtpServer(served))
                {
                    right.Open(mine);
                    left.Open(ftp.Root);
                    await page.Settled();
                    var signIn = V.All<Button>(left).FirstOrDefault(button => button.IsVisible && button.Content as string == "Connect");
                    Check(signIn != null && ftp.Asked.IsEmpty, "a server one is not signed in to asks for that, and is not spoken to before: " + left.SaidForTest);
                    ServerFolder.Login(ftp.Root, new SignIn { Password = SmallFtpServer.Password });
                    left.Refresh();
                    await page.Settled();
                    Check(left.OnServer && left.NamesForTest.SequenceEqual(new[] { "Site" }) && !signIn.IsVisible, "signed in, it is listed like a folder: " + string.Join(", ", left.NamesForTest ?? new string[0]));
                    left.PickForTest("Site");
                    Check(page.CopyBtn.IsEnabled && !page.MoveBtn.IsEnabled && page.NewFolder.IsEnabled && !page.RenameBtn.IsEnabled && !page.DeleteBtn.IsEnabled, "it offers only what can be done there");
                    page.Transfer(false);
                    Check(await Until(() => right.NamesForTest.Contains("Site")) && File.ReadAllText(Path.Combine(mine, "Site", "index.txt")) == "hello from there", "folders are copied from it: " + string.Join(", ", right.NamesForTest));
                    right.PickForTest("news.txt/Site");
                    page.PressPanel(right);
                    await Press(Key.Enter, ModifierKeys.Control | ModifierKeys.Shift);
                    Check(page.CopyBtn.IsEnabled && !page.MoveBtn.IsEnabled && main.ToastSaid == "Files can only be copied to a server, not moved.", "to it, files are copied and not moved, and the key says so: " + main.ToastSaid);
                    page.Transfer(false);
                    Check(await Until(() => left.NamesForTest.Contains("news.txt") && left.NamesForTest.Contains("Site (2)")) && File.ReadAllText(Path.Combine(served, "news.txt")) == "news" && File.Exists(Path.Combine(served, "Site (2)", "index.txt")) &&
                        File.Exists(Path.Combine(mine, "news.txt")), "and are listed there, with a number where the name was taken: " + string.Join(", ", left.NamesForTest));
                    left.PickForTest("Site");
                    left.OpenPicked();
                    await page.Settled();
                    left.PickForTest("index.txt");
                    page.PressPanel(left);
                    Check(await Until(() => V.All<TextBox>(page).Any(box => box.Text == "hello from there")), "a text there is shown in the details");
                    page.Do(ItemMenu.Act.Recycle);
                    Check(File.Exists(Path.Combine(served, "Site", "index.txt")), "nothing there is deleted");
                    left.Up();
                    await page.Settled();
                    Check(left.Folder == ftp.Root && left.One?.Name == "Site", "Up leads to the folder above: " + left.Folder);
                    left.Up();
                    await page.Settled();
                    Check(left.Folder == null, "and from the top of a server to This PC: " + left.Folder);

                    var working = ServerFolder.With(ftp.Root);
                    string serverSaid = null;
                    await Answers("Connect", asks =>
                    {
                        V.All<PasswordBox>(asks).Single().Password = "wrong";
                        V.All<CheckBox>(asks).Single().IsChecked = false;
                    }, async () =>
                    {
                        var ends = main.Dispatcher.InvokeAsync(async () =>
                        {
                            await Until(() => (serverSaid = Says()).Contains("The server did not accept the name and password"));
                            foreach (var asks in main.OwnedWindows.OfType<Window>().Where(window => window.IsVisible).ToArray()) asks.Close();
                        }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                        ServerDialog.Ask(main, "ftp://" + ServerFolder.Address(ftp.Root), to => serverSaid = "let in");
                        await ends;
                    });
                    Check(serverSaid.Contains("The server did not accept the name and password") && ServerFolder.With(ftp.Root) == working, "a wrong password for a server in use is refused, and the one in use stays: " + serverSaid);

                    Directory.CreateDirectory(Path.Combine(served, "Site", "Private"));
                    File.WriteAllText(Path.Combine(served, "Site", "odd"), "odd");
                    ftp.Called["odd"] = "a:b.sql";
                    ftp.Lists = folder => folder == "Private" ? "550 not yours" : null;
                    string arrived = Path.Combine(root, "Kept");
                    right.Open(Directory.CreateDirectory(arrived).FullName);
                    left.Open(ftp.Root + @"\Site");
                    await page.Settled();
                    left.PickForTest("a:b.sql/Private");
                    page.PressPanel(left);
                    page.Transfer(false);
                    Check(await Until(() => main.ToastSaid.StartsWith("Not everything was copied")) && main.ToastSaid.Contains("Private: ") && File.ReadAllText(Path.Combine(arrived, "a_b.sql")) == "odd",
                        "a name Windows does not allow arrives under one it does, and a folder that may not be read is named: " + main.ToastSaid);
                    string[] unpacked = null;
                    main.Toast("-");
                    FileDrag.Dragged = (files, movable) => { files.Unpack(); unpacked = files.Paths; };
                    left.DragForTest();
                    FileDrag.Dragged = null;
                    Check(unpacked != null && unpacked.All(path => File.Exists(path) || Directory.Exists(path)) && unpacked.Any(path => path.EndsWith("a_b.sql")) && main.ToastSaid.Contains("Private: "), "and so when they are dragged to another program: " + main.ToastSaid);
                    ServerFolder.Logout(ftp.Root);
                }
                page.PressPanel(left);

                // ---- two folders compared
                string oneDir = Path.Combine(root, "One"), twoDir = Path.Combine(root, "Two");
                void Has(string folder, string name, string text, int minutes)
                {
                    string path = Path.Combine(folder, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, text);
                    File.SetLastWriteTimeUtc(path, new DateTime(2026, 5, 1, 10, minutes, 0, DateTimeKind.Utc));
                }
                foreach (string folder in new[] { oneDir, twoDir })
                {
                    Has(folder, "same.txt", "same", 0);
                    Has(folder, @"In\both.txt", "both", 0);
                }
                Has(oneDir, "changed.txt", "old", 0);
                Has(twoDir, "changed.txt", "new!", 30);
                Has(oneDir, "left.txt", "x", 0);
                Has(twoDir, @"In\right.txt", "x", 0);
                Has(twoDir, @"New\a.txt", "x", 0);
                left.Open(oneDir);
                right.Open(twoDir);
                await page.Settled();
                page.PressPanel(left);
                page.PickOthers();
                Check(left.PickedPaths().Select(Path.GetFileName).SequenceEqual(new[] { "changed.txt", "left.txt" }) && right.PickedPaths().Select(Path.GetFileName).Except(new[] { "In" }).SequenceEqual(new[] { "New", "changed.txt" }),
                    "what differs is picked in both lists: " + string.Join(", ", left.PickedPaths().Concat(right.PickedPaths()).Select(Path.GetFileName)));
                page.Compare();
                var compared = main.GetView<CompareView>(CompareView.Page);
                var window = CompareWindow.Open;
                Check(await Until(() => compared.Lines.IsVisible) && window != null && main.CurrentPage == "commander" && compared.Lines.Match is { Same: 2, Changed: 1, OnlyLeft: 1, OnlyRight: 2 } && compared.Lines.Match.Tree.GetPath(compared.Lines.Match.Left) == oneDir,
                    "both folders are compared file by file in a window of their own, the left panel at the left");
                var twoSides = compared.Lines.Match;
                long bar = compared.Lines.BarBytesForTest;
                compared.TypeForTest("changed");
                Check(await Until(() => compared.Lines.List.Items.Count == 1 && compared.Lines.IdleForTest) && compared.Lines.BarBytesForTest > 0 && compared.Lines.BarBytesForTest < bar, "the bar is that of the files the filter lists");
                compared.TypeForTest("");
                Check(await Until(() => compared.Lines.List.Items.Count == twoSides.Lines && compared.Lines.IdleForTest) && compared.Lines.BarBytesForTest == bar, "without one it is that of all files again");
                var inBoth = compared.Lines.List.Items.Cast<FolderCompare.Line>().Single(one => one.Left == @"In\both.txt");
                var hover = Settings.Current.PathsOnHover;
                Settings.Current.PathsOnHover = PathsOnHover.Full;
                bool allOfIt = inBoth.LeftFull == Path.Combine(oneDir, "In", "both.txt") && HoverPath.Say(inBoth.LeftFull, compared.Lines) == inBoth.LeftFull;
                Settings.Current.PathsOnHover = PathsOnHover.FromFolder;
                Check(allOfIt && HoverPath.Say(inBoth.LeftFull, compared.Lines) == @"In\both.txt" && HoverPath.Say(inBoth.RightFull, compared.Lines) == @"In\both.txt" && HoverPath.Say(inBoth.LeftFull, left) == @"In\both.txt" &&
                    HoverPath.Say(inBoth.RightFull, left) == inBoth.RightFull && HoverPath.Say(oneDir, left) == oneDir && HoverPath.Say("Some words", left) == "Some words", "pointed at, a file says its full path, or where it is in the open folder if that is chosen");
                PathText shown = null;
                await Until(() => (shown = V.All<PathText>(compared.Lines.List).FirstOrDefault(text => text.IsVisible && text.Full == Path.Combine(oneDir, "In", "both.txt"))) != null);
                void Tip(bool opens) => shown.RaiseEvent((RoutedEventArgs)Activator.CreateInstance(typeof(ToolTipEventArgs), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new object[] { opens }, null));
                typeof(Tips).GetField("_key", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, System.Windows.Input.Key.Tab);   // (as reached by it: the pointer is elsewhere)
                var tips = new List<object> { shown.ToolTip };
                foreach (bool opens in new[] { true, false })
                {
                    Tip(opens);
                    tips.Add(shown.ToolTip);
                }
                Settings.Current.PathsOnHover = PathsOnHover.Full;
                Tip(true);
                tips.Add(shown.ToolTip);
                Tip(false);
                Check(tips.SequenceEqual(new object[] { shown.Full, @"In\both.txt", shown.Full, shown.Full }), "its tip opens that way, and is whole again after it: " + string.Join(" | ", tips));
                Settings.Current.PathsOnHover = hover;
                int errors = ErrorLog.All().Count;
                using (new FileStream(Path.Combine(oneDir, "same.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    compared.Lines.CheckBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(await Until(() => compared.Lines.ToldForTest != null) && compared.Lines.ToldForTest.StartsWith("The check finished, but 1 file could not be read.") && compared.Lines.ToldForTest.Contains(Path.Combine(oneDir, "same.txt")),
                        "a file in use is named with the reason, and that the check finished: " + compared.Lines.ToldForTest);
                }
                var record = ErrorLog.All();
                Check(record.Count == errors + 1 && record[0].Page == CompareView.Page && record[0].Files.Single() is var unread && unread.Path.StartsWith(Path.Combine(oneDir, "same.txt")) && unread.Reason.Length > 0,
                    "and it is in the error log: " + string.Join(" | ", record[0].Files));
                await Until(() => compared.CanRefresh);
                compared.Lines.CheckBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(await Until(() => compared.Lines.ToldForTest?.StartsWith("The check finished. No further differences.") == true) && compared.Lines.Match.Failed.Length == 0 && ErrorLog.All().Count == errors + 1, "checked again when it is free, it says that it finished and found nothing more: " + compared.Lines.ToldForTest);
                await Until(() => compared.CanRefresh);
                Has(oneDir, @"In\right.txt", "x", 0);
                compared.Refresh();
                Check(await Until(() => compared.Lines.Match.Same == 3) && compared.Lines.Match.OnlyRight == 1, "Refresh reads them again");
                await Until(() => compared.CanRefresh && compared.Lines.IdleForTest);
                var missing = compared.Lines.CopyMenu();
                foreach (string extra in new[] { "0 new.txt", "1 new.txt" }) Has(oneDir, extra, "new", 0);
                compared.Refresh();
                bool readAgain = await Until(() => compared.Lines.Match.OnlyLeft == 3 && compared.Lines.IdleForTest);
                missing.Items.OfType<MenuItem>().First(item => item.IsEnabled && item.Command == null && (item.Header + "").StartsWith(twoDir.Replace("_", "__"), StringComparison.OrdinalIgnoreCase)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var toCopy = main.GetView<CopyView>("copy");
                Check(readAgain && await Until(() => main.CurrentPage == "copy" && !toCopy.EmptyList && !toCopy.ListBusy) && toCopy.Listed.Select(file => file.Path).SequenceEqual(new[] { Path.Combine(oneDir, "left.txt") }),
                    "a menu opened before Refresh still copies the files it named: " + string.Join(" | ", toCopy.Listed.Select(file => file.Path)));
                toCopy.ClearList.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                foreach (string extra in new[] { "0 new.txt", "1 new.txt" }) File.Delete(Path.Combine(oneDir, extra));
                main.ShowView("commander");
                await page.Settled();
                window.Close();
                Check(CompareWindow.Open == null && main.CurrentPage == "commander" && left.Folder == oneDir && right.Folder == twoDir, "its cross closes it, and the panels are there as they were");
                page.Compare();
                Check(await Until(() => CompareWindow.Open != null && main.GetView<CompareView>(CompareView.Page) is var again && again != compared && again.Lines.IsVisible), "it opens again");
                CompareWindow.Open?.Close();
                left.Open(Path.Combine(twoDir, "In"));
                await page.Settled();
                page.Compare();
                Check(CompareWindow.Open == null && main.ToastSaid == "Choose two folders that are not inside each other.", "a folder is not compared with one inside it, and that is said");

                // ---- on paper
                left.Open(from);
                await page.Settled();
                var paper = left.PaperForTest(new Size(794, 251));
                int sheets = paper.PageCount;
                var sheet = left.PaperForTest(new Size(794, 1123));
                var printed = new System.Windows.Media.Imaging.RenderTargetBitmap(794, 1123, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                printed.Render(sheet.GetPage(0).Visual);
                using (var file = File.Create(output + ".paper.png"))
                {
                    var paperPng = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    paperPng.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(printed));
                    paperPng.Save(file);
                }
                paper.Only(2, 3);
                Check(sheets == (left.NamesForTest.Length + 3) / 4 && sheet.PageCount == 1 && paper.PageCount == 2 && paper.GetPage(1).Visual != null, $"the list goes on paper, {sheets} small pages or one, or the pages that are wanted");
                string onDisk = Path.Combine(root, "list.xps");
                using (var xps = new System.Windows.Xps.Packaging.XpsDocument(onDisk, FileAccess.ReadWrite))
                {
                    var written = new TaskCompletionSource<Exception>();
                    var writer = System.Windows.Xps.Packaging.XpsDocument.CreateXpsDocumentWriter(xps);
                    writer.WritingCompleted += (s, e) => written.TrySetResult(e.Error);
                    writer.WriteAsync(left.PaperForTest(new Size(794, 251)));
                    var wrote = await Task.WhenAny(written.Task, Task.Delay(8000)) == written.Task ? written.Task.Result : new TimeoutException();
                    Check(wrote == null && xps.GetFixedDocumentSequence().DocumentPaginator.PageCount == sheets, "page by page, while the list can be used: " + wrote?.Message);
                }

                // ---- sound in the details
                string tone = Path.Combine(from, "tone.wav");
                var samples = new byte[44 + 8000];
                using (var wave = new BinaryWriter(new MemoryStream(samples)))
                {
                    wave.Write("RIFF".ToCharArray()); wave.Write(36 + 8000); wave.Write("WAVEfmt ".ToCharArray()); wave.Write(16); wave.Write((short)1); wave.Write((short)1);
                    wave.Write(8000); wave.Write(8000); wave.Write((short)1); wave.Write((short)8); wave.Write("data".ToCharArray()); wave.Write(8000);
                    for (int i = 0; i < 8000; i++) wave.Write((byte)128);
                }
                File.WriteAllBytes(tone, samples);
                bool wide = page.Preview.SideOpen;
                page.Preview.SideOpen = true;
                await Until(() => left.NamesForTest.Contains("tone.wav"));
                left.PickForTest("tone.wav");
                Player Plays() => V.All<Player>(page).FirstOrDefault();
                await Until(() => Plays() != null);
                bool closed = Plays()?.Busy == false;
                Plays()?.Turn();
                bool plays = await Until(() => Plays().Playing && V.All<Slider>(Plays()).First() is { IsEnabled: true, Maximum: > .9 and < 1.2 });
                Check(closed && plays, "a sound plays in the details, and nothing opens the file before");
                Check(await Until(() => !Plays().Busy, 4000) && Renames(tone), "at its end the file is free again");
                Plays().Turn();
                await Until(() => V.All<Slider>(Plays()).First().IsEnabled);
                left.PickForTest("a.txt");
                Check(Plays() == null && await Until(() => Renames(tone), 1500), "another item picked, it stops");
                bool Renames(string file)
                {
                    try { File.Move(file, file + "2"); File.Move(file + "2", file); return true; }
                    catch (IOException) { return false; }
                }
                File.Delete(tone);
                page.Preview.SideOpen = wide;
                await Until(() => !left.NamesForTest.Contains("tone.wav"));

                // ---- tabs closed, and opened again
                int tabs = left.Tabs.Count;
                left.Add(to);
                left.Add(Path.Combine(from, "Named"));
                left.Close(left.Current);
                left.Close(left.Current);
                page.Reopen();
                page.Reopen();
                await page.Settled();
                Check(left.Tabs.Count == tabs + 2 && FilePanel.Same(left.Folder, Path.Combine(from, "Named")) && left.Tabs.Any(tab => tab.Path != null && FilePanel.Same(tab.Path, to)), "tabs that were closed open again, the last one first");
                left.Close(left.Current);
                left.Close(left.Current);
                left.GoTo(0);
                left.Open(from);
                await page.Settled();

                // ---- the size of folders, colors and the list as a file
                string deep = Directory.CreateDirectory(Path.Combine(from, "Named", "Below", "Deeper")).FullName;
                File.WriteAllBytes(Path.Combine(deep, "one.bin"), new byte[3000]);
                string SizeOf(string name) { left.PickForTest(name); return left.One?.Size; }
                Check(SizeOf("Named") == "", "a folder no scan knows shows no size");
                Hit(Of("Count folder sizes", left.ViewsForTest));
                await page.Settled();
                Check(SizeOf("Named") == Format.Bytes(3000) && SizeOf("New folder") == Format.Bytes(0), "with Count folder sizes it is counted, down to the last folder in it: " + SizeOf("Named"));
                File.WriteAllBytes(Path.Combine(deep, "two.bin"), new byte[5000]);
                page.FilesChanged(new[] { Path.Combine(deep, "two.bin") });
                await page.Settled();
                Check(SizeOf("Named") == Format.Bytes(8000), "and once more after SpaceTide put a file into it: " + SizeOf("Named"));
                File.WriteAllBytes(Path.Combine(deep, "at once.bin"), new byte[500]);
                main.Dispatcher.Invoke(() => page.FilesChanged(new[] { deep }), DispatcherPriority.Send);
                Check(await Until(() => !left.Busy) && SizeOf("Named") == Format.Bytes(8500), "the counting ends also when it was asked for before everything else: " + SizeOf("Named"));
                File.Delete(Path.Combine(deep, "at once.bin"));
                File.WriteAllBytes(Path.Combine(deep, "three.bin"), new byte[1000]);
                left.Refresh();
                await page.Settled();
                Check(SizeOf("Named") == Format.Bytes(9000), "Refresh counts again too: " + SizeOf("Named"));
                ExploreView.CsvPathForTest = Path.Combine(root, "list.csv");
                left.SaveList();
                Check(await Until(() => File.Exists(ExploreView.CsvPathForTest) && !main.Works) && File.ReadAllLines(ExploreView.CsvPathForTest) is var lines && lines.Length == left.NamesForTest.Length + 1 &&
                    lines.Any(line => line.StartsWith("Named,Folder,9000,")) && lines.Any(line => line.StartsWith("a.txt,") && line.EndsWith(Export.Quote(Path.Combine(from, "a.txt")))), "the list is written as a CSV file, in its order");
                ExploreView.CsvPathForTest = null;
                Hit(Of("Count folder sizes", left.ViewsForTest));
                await page.Settled();
                Check(SizeOf("Named") == "", "without it their sizes go again");
                Directory.Delete(Path.Combine(from, "Named", "Below"), true);
                string plain = left.One?.Ink;
                Hit(Of("Color by file type", left.ViewsForTest));
                left.PickForTest("a.txt");
                Check(plain == null && left.One?.Ink == "NameInk" + FileTypes.OfName("a.txt") && page.TryFindResource(left.One.Ink) != null, "file names take the color of their type where that is wanted: " + left.One?.Ink);
                left.PickForTest("Named");
                Check(left.One?.Ink == null, "a folder's name stays as it is");
                Hit(Of("Color by file type", left.ViewsForTest));
                left.PickForTest("a.txt");
                double shared = left.One?.BarShare ?? 0;
                Hit(Of("Size bars", left.ViewsForTest));
                left.PickForTest("a.txt");
                Check(shared > 0 && left.One?.BarShare == 0 && left.One.BarInk == null, $"the size bars of the list go where they are not wanted ({shared:P0} before)");
                Hit(Of("Size bars", left.ViewsForTest));
                await CheckNewerScans(main, page, left, right, root, Check);
                await CheckFullScans(main, page, left, right, root, Check);
                await CheckNewWithRights(main, page, left, root, Answers, done => Until(done), Check);

                // ---- a copied picture or text as a file (given here: the person's clipboard is left alone)
                var words = PasteHere.Content(new DataObject(DataFormats.UnicodeText, "Grüße 日本"));
                var picture = PasteHere.Content(new DataObject(DataFormats.Bitmap, System.Windows.Media.Imaging.BitmapSource.Create(2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[16], 8)));
                var png = PasteHere.Content(new DataObject("PNG", new MemoryStream(new byte[] { 1, 2, 3 })));
                words.Write(Path.Combine(root, "words.txt"));
                picture.Write(Path.Combine(root, "picture.png"));
                png.Write(Path.Combine(root, "as it was.png"));
                var seen = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(Path.Combine(root, "picture.png"))));
                Check(words.Ending == ".txt" && File.ReadAllText(Path.Combine(root, "words.txt")) == "Grüße 日本" && picture.Ending == ".png" && seen.PixelWidth == 2 && seen.Format.Masks.Count == 3 /* nothing of it can be seen through */ &&
                    File.ReadAllBytes(Path.Combine(root, "as it was.png")).Length == 3 && PasteHere.Content(new DataObject()).Write == null, $"a copied text or picture becomes a file, one that can be seen: {words.Ending} {picture.Ending} {seen.PixelWidth} {seen.Format}");

                // ---- deleted from the list
                string asks = null, nine = Path.Combine(from, "file 9.txt"), ten = Path.Combine(from, "file 10.txt");
                async Task Deletes(string button, ModifierKeys mods)
                {
                    page.PressPanel(left);
                    left.PickForTest("file 9.txt/file 10.txt");
                    left.ToList();
                    asks = null;
                    await Answers(button, window => asks = window.Title, () => Press(Key.Delete, mods));
                }
                await Deletes("Cancel", ModifierKeys.None);
                Check(asks == "Move 2 files to Recycle Bin?" && File.Exists(nine) && File.Exists(ten), "Del asks first, and Cancel leaves the files: " + asks);
                string stays = Path.Combine(from, "file 11.txt");
                File.WriteAllText(stays, "x");
                await Until(() => Names(left).Contains("file 11.txt"));
                left.PickForTest("file 11.txt");
                left.ToList();
                await Answers("Cancel", null, () => Press(Key.Delete));
                await Until(() => !main.Works);
                await Task.Delay(300);
                File.Delete(stays);
                Check(await Until(() => !Names(left).Contains("file 11.txt")) && left.PickedCount == 0, "after a no, nothing is picked in its place when that file goes later: " + left.One?.Name);
                await Deletes("Move 2 files to Recycle Bin", ModifierKeys.None);
                Check(await Until(() => !File.Exists(nine) && !File.Exists(ten) && !Names(left).Contains("file 9.txt")), "they go to the Recycle Bin and leave the list: " + Names(left));
                Check(await Until(() => left.One?.Name == "large.bin" && left.ListHasKeys), "the next one is picked for the next key: " + left.One?.Name);
                Check(await Until(() => main.UndoNote != null && !main.Works), "Undo is offered");
                main.UndoForTest();
                Check(await Until(() => File.Exists(nine) && File.Exists(ten) && Names(left).Contains("file 9.txt") && !main.Works), "and brings them back, into the list too: " + Names(left));
                await Deletes("Delete 2 files permanently", ModifierKeys.Shift);
                Check(await Until(() => !File.Exists(nine) && !Names(left).Contains("file 9.txt")) && asks == "Delete 2 files permanently?", "Shift+Del deletes them for good, after asking: " + asks);

                // (how they go can be changed in the question itself)
                string over = Path.Combine(from, "over.txt");
                async Task ByWay(string method, string button)
                {
                    File.WriteAllText(over, new string('x', 9000));
                    await Until(() => Names(left).Contains("over.txt"));
                    left.PickForTest("over.txt");
                    left.ToList();
                    string first = null, then = null;
                    bool safe = false, levels = false;
                    await Answers(button, window =>
                    {
                        first = window.Title;
                        void Pick(string way) { V.All<RadioButton>(window).First(one => Equals(one.Content, way)).IsChecked = true; window.UpdateLayout(); }
                        Picker Methods() => V.All<Picker>(window).FirstOrDefault(one => one.IsVisible);
                        bool Verify() => V.All<CheckBox>(window).Any(one => one.IsVisible && Equals(one.Content, "Verify final write"));
                        levels = Methods() == null && !Verify();
                        Pick("Delete permanently");
                        levels &= Methods() != null && !Verify() && Equals(Methods().Choices.Single(one => one.IsChecked == true).Content, "Without overwriting") && window.Title == "Delete 1 file permanently?";
                        Methods().Choices.First(one => Equals(one.Content, method)).IsChecked = true;
                        window.UpdateLayout();
                        levels &= Verify() == (method != "Without overwriting");
                        Pick("Recycle Bin");
                        levels &= Methods() == null && window.Title == first;
                        Pick("Delete permanently");   // (with the method from before)
                        then = window.Title;
                        safe = V.All<Button>(window).First(one => one.IsCancel).IsDefault;
                        V.KeepPicture(window.Content, "delete-" + method);
                    }, () => Press(Key.Delete));
                    Check(first == "Move 1 file to Recycle Bin?" && then == button + "?" && safe && levels, $"{method}: chosen in the question, which says so then: {first} > {then}, {safe}, {levels}");
                    Check(await Until(() => !File.Exists(over) && !Names(left).Contains("over.txt") && !main.Works), "and it is gone right here");
                }
                await ByWay("Without overwriting", "Delete 1 file permanently");
                await ByWay("Overwrite with random data", "Overwrite and delete 1 file");
                Check(main.CurrentPage == "commander" && main.UndoNote == null, "without leaving Files, and with no Undo offered");

                // ---- several folders to Recover
                bool togetherThere = false;
                await Answers("Cancel", window => togetherThere = new[] { album, to }.All(folder => V.All<TextBlock>(window).Any(text => text.IsVisible && text.Text.Contains(Path.GetFileName(folder)))), () => { main.AddToRecover(album, to); return Task.CompletedTask; });
                Check(togetherThere && main.CurrentPage == "recover", "several folders go to Recover together: " + told);
                main.ShowView("commander");
                await page.Settled();

                // ---- sent to Copy / Move
                left.PickForTest("a.txt");
                page.Do(ItemMenu.Act.ToMove);
                var sentTo = main.GetView<CopyView>("copy");
                bool moving = await Until(() => main.CurrentPage == "copy" && !sentTo.EmptyList && !sentTo.ListBusy) && sentTo.MoveMode.IsChecked == true;
                main.ShowView("commander");
                await page.Settled();
                left.PickForTest("b.txt");
                page.Do(ItemMenu.Act.ToCopy);
                Check(moving && await Until(() => main.CurrentPage == "copy" && sentTo.Picked.Total == 2) && sentTo.CopyMode.IsChecked == true, "the page Copy / Move opens on what was asked for: " + (moving ? "Move" : "Copy") + ", then " + (sentTo.CopyMode.IsChecked == true ? "Copy" : "Move"));
                sentTo.ClearList.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                main.ShowView("commander");
                await page.Settled();
                page.PressPanel(left);

                // ---- a large folder
                string many = Path.Combine(root, "Many");
                Directory.CreateDirectory(many);
                for (int i = 0; i < 5000; i++) File.WriteAllText(Path.Combine(many, $"n{i}.txt"), "");
                right.Open(many);
                await page.Settled();
                right.PickForTest("n10.txt/n4000.txt");
                right.ScrolledForTest = 2500;
                await page.Settled();
                double scrolled = right.ScrolledForTest;
                File.WriteAllText(Path.Combine(many, "zz.txt"), "");
                Check(await Until(() => right.NamesForTest.Length == 5001 && !right.Busy) && Math.Abs(right.ScrolledForTest - scrolled) < 1 && scrolled > 2000 && right.PickedCount == 2, $"a list that is read again stays where it is scrolled to, with its picks: {scrolled:N0}, then {right.ScrolledForTest:N0}");
                File.Delete(Path.Combine(many, "zz.txt"));
                await Until(() => right.NamesForTest.Length == 5000 && !right.Busy);
                right.PickAllForTest();
                Check(right.NamesForTest.Length == 5000 && right.PickedPaths().Length == 5000 && right.NamesForTest[4999] == "n4999.txt" && right.RowsMade < 200, $"5,000 files are listed and picked with {right.RowsMade} rows made");

                // ---- the same files as tiles
                var grid = (RangeList)right.ListForTest;
                page.PressPanel(right);
                right.ToList();
                foreach (var view in new[] { PanelView.List, PanelView.Tiles, PanelView.Thumbnails, PanelView.Large })
                {
                    right.PickForTest("n10.txt/n4000.txt");
                    right.View = view;
                    await page.Settled();
                    Check(GridColumns.GetNoHeads(grid) && !V.All<GridViewColumnHeader>(grid).Any(h => h.IsVisible) &&
                        Of("Columns", right.ViewsForTest) == null && Of("Sort by", right.ViewsForTest) != null, $"as {view}: no column headers, with sorting in Options");
                    int across = grid.Tiles?.Across ?? 0, picked = right.PickedCount, made = V.All<RangeItem>(grid).Count();
                    await Press(Key.Home);
                    int home = grid.SelectedIndex;
                    await Press(Key.Down);
                    int down = grid.SelectedIndex;
                    await Press(Key.Right, ModifierKeys.Shift);
                    int both = right.PickedCount;
                    await Press(Key.End);
                    var last = grid.ItemContainerGenerator.ContainerFromIndex(4999) as FrameworkElement;
                    bool there = grid.SelectedIndex == 4999 && last != null && V.InSight(last) && last.IsKeyboardFocusWithin;
                    await Press(Key.Up);
                    int up = grid.SelectedIndex;
                    Check(across > 0 && picked == 2 && home == 0 && down == across && both == 2 && there && up == 4999 - across && made < 300 && V.All<RangeItem>(grid).Count() < 300,
                        $"as {view}: {across} beside each other, {made} of 5,000 made, picks stay, and the keys go from tile to tile (home {home}, down {down}, both {both}, end {there}, up {up})");
                }
                Check(right.Kept.Contains("?4"), "a tab keeps its view: " + right.Kept.Replace(root, ""));
                var drawn = new System.Windows.Media.Imaging.WriteableBitmap(300, 200, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null);
                drawn.WritePixels(new Int32Rect(0, 0, 300, 200), Enumerable.Repeat(0x2060C0, 60000).ToArray(), 1200, 0);
                var coder = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(drawn) } };
                using (var file = File.Create(Path.Combine(album, "a picture.png"))) coder.Save(file);
                var scrolls = GridColumns.ScrollOf(grid);
                scrolls.ScrollToEnd();
                await Idle();
                double below = scrolls.VerticalOffset;
                right.Open(album);
                await page.Settled();
                Check(below > 1000 && scrolls.VerticalOffset == 0, $"another folder is shown from its top, not from where the one before was scrolled to: {below:N0}, {scrolls.VerticalOffset:N0}");
                TilePicture Shown() => V.All<TilePicture>(grid).FirstOrDefault(tile => (tile.Of as PanelRow)?.Name == "a picture.png");
                Check(await Until(() => Shown()?.PictureForTest != null), $"a picture is shown as one: {Shown()?.PictureForTest?.PixelWidth} × {Shown()?.PictureForTest?.PixelHeight}");
                Check(V.All<TilePicture>(grid).Where(tile => (tile.Of as PanelRow)?.IsFolder == true).All(tile => tile.PictureForTest == null), "and folders by the sign of their kind");
                // (the picture stays when the tiles get another size, and when the list is filled again)
                var firstShot = Shown().PictureForTest;
                right.View = PanelView.Tiles;
                await page.Settled();
                Check(firstShot != null && ReferenceEquals(Shown()?.PictureForTest, firstShot), "a smaller tile takes the picture that is there");
                right.View = PanelView.Photos;
                await page.Settled();
                Check(GridColumns.GetNoHeads(grid) && !V.All<GridViewColumnHeader>(grid).Any(h => h.IsVisible), "Photos has no column headers");
                Check(await Until(() => Shown()?.PictureForTest is { } larger && !ReferenceEquals(larger, firstShot)), "a larger one gets one of its size");
                bool panesOpen = page.Preview.SideOpen;
                page.Preview.SideOpen = !panesOpen;
                await page.Settled();
                var rowsThen = grid.ItemsSource;
                page.Lay("v1(1,1)");
                Check(rowsThen != null && ReferenceEquals(grid.ItemsSource, rowsThen), "another layout does not make the rows of the panels anew");
                await page.Settled();
                int withoutPicture = 0;
                void LookAtIt(object s, EventArgs e) { if (Shown() is { ActualWidth: > 0, PictureForTest: null }) withoutPicture++; }
                CompositionTarget.Rendering += LookAtIt;
                File.Copy(Path.Combine(album, "a picture.png"), Path.Combine(album, "a new picture.png"));
                bool cameIn = await Until(() => V.All<TilePicture>(grid).Any(tile => (tile.Of as PanelRow)?.Name == "a new picture.png" && tile.PictureForTest != null));
                CompositionTarget.Rendering -= LookAtIt;
                Check(cameIn && withoutPicture == 0, $"a file is copied in: its picture comes, and those that were there stay (seen without one {withoutPicture} times)");
                File.Delete(Path.Combine(album, "a new picture.png"));
                page.Preview.SideOpen = panesOpen;
                page.Lay("h1(1,1)");
                await page.Settled();
                File.Delete(Path.Combine(album, "a picture.png"));
                await Until(() => Shown() == null);
                right.View = PanelView.Details;
                await page.Settled();
                Check(!GridColumns.GetNoHeads(grid) && V.All<GridViewColumnHeader>(grid).Any(h => h.IsVisible) &&
                    Of("Columns", right.ViewsForTest) != null, "Details restores the column headers and Columns menu");
                Check(grid.Tiles == null && V.All<System.Windows.Controls.GridViewRowPresenter>(grid).Any(), "and Details has rows and columns again");

                // ---- sorted from the right-click menu, with headings and without
                string mixed = Path.Combine(root, "Mixed");
                Directory.CreateDirectory(Path.Combine(mixed, "Folder"));
                foreach (var (name, size, days) in new[] { ("a.txt", 1000, 3), ("b.doc", 3000, 2), ("c.txt", 2000, 1) })
                {
                    File.WriteAllBytes(Path.Combine(mixed, name), new byte[size]);
                    File.SetLastWriteTime(Path.Combine(mixed, name), DateTime.Now.AddDays(-days));
                }
                Directory.SetLastWriteTime(Path.Combine(mixed, "Folder"), DateTime.Now.AddDays(-9));
                const string largest = "Largest, newest or Z first", smallest = "Smallest, oldest or A first";
                MenuItem Orders(FilePanel panel) => Of("Sort by", page.MenuForTest(panel));
                async Task<string> By(FilePanel panel, string order)
                {
                    Hit(Of(order, Orders(panel)));
                    await page.Settled();
                    return Names(panel);
                }
                right.Open(mixed);
                await page.Settled();
                foreach (var view in new[] { PanelView.Details, PanelView.Thumbnails })
                {
                    right.View = view;
                    await page.Settled();
                    Hit(Of("Type", Of("Sort by", right.ViewsForTest)));
                    await page.Settled();
                    Check(Names(right) == "Folder|b.doc|a.txt|c.txt" && Of("Type", Orders(right)).IsChecked,
                        $"as {view}: Options sorts by type and the right-click menu shows the same order");
                    string size = await By(right, "Size"), least = await By(right, smallest), type = await By(right, "Type"), change = await By(right, "Last change"), names = await By(right, "Name");
                    Check(size == "Folder|b.doc|c.txt|a.txt" && least == "Folder|a.txt|c.txt|b.doc" && type == "Folder|b.doc|a.txt|c.txt" && change == "c.txt|b.doc|a.txt|Folder" && names == "Folder|a.txt|b.doc|c.txt",
                        $"as {view}: the menu of a folder sorts it by {size}; {least}; {type}; {change}; {names}");
                }
                right.PickForTest("b.doc");
                Check(Of("Name", Orders(right)) is { IsChecked: true } && Of(smallest, Orders(right)) is { IsChecked: true } && Of("Size", Orders(right)) is { IsChecked: false }, "the menu of a file has the orders too, with a mark at the one in use");
                await By(right, "Size");
                left.Open(null);
                right.Open(null);
                right.View = PanelView.Tiles;
                await page.Settled();
                page.Lay("h1(v1(1,1),v1(1,1),v1(1,1))");
                var six = page.PanelsForTest;
                foreach (var p in six) { p.Open(null); p.View = PanelView.Tiles; }
                await page.Settled();
                right.View = PanelView.Thumbnails;
                await page.Settled();
                Check(six.Length == 6 && six.All(p => p.View == (p == right ? PanelView.Thumbnails : PanelView.Tiles)), "only the chosen This PC panel switches to thumbnails");
                int firstTab = right.Current;
                right.Add(null);
                right.View = PanelView.Details;
                right.ShowHidden(true);
                Hit(Of("Filter while typing", right.ViewsForTest));
                Hit(Of("Size bars", right.ViewsForTest));
                Check(right.Tab.Typing && !right.Tab.Bars && !left.Tab.Typing && left.Tab.Bars && !settings.CommanderTyping && settings.CommanderBars,
                    "list options change in this panel alone and leave new panel defaults alone");
                right.GoTo(firstTab);
                await page.Settled();
                Check(right.View == PanelView.Thumbnails && right.Tabs[firstTab + 1].Places == PanelView.Details, "two This PC tabs have independent views");
                page.KeepForTest();
                again = new CommanderView(main);
                var reopened = again.PanelsForTest[Array.IndexOf(six, right)];
                Check(reopened.View == PanelView.Thumbnails && reopened.Tabs[firstTab + 1].Places == PanelView.Details && again.PanelsForTest.Count(p => p.View == PanelView.Tiles) == 5,
                    "the six views and the inactive tab survive reopening");
                Check(!right.ShowsHidden && !reopened.ShowsHidden && reopened.Tabs[firstTab + 1].Hidden &&
                    reopened.Tabs[firstTab + 1].Typing && !reopened.Tabs[firstTab + 1].Bars && !reopened.Tab.Typing && reopened.Tab.Bars,
                    "each tab remembers whether it shows hidden items");
                again.Detach();
                right.Close(firstTab + 1);
                page.PressPanel(right);
                page.Lay("h1(1,1)");
                right.View = PanelView.Tiles;
                await page.Settled();
                int drives = right.NamesForTest.Count(name => name.EndsWith(":)", StringComparison.Ordinal));
                string usual = Names(right);
                Check(right.View == PanelView.Tiles && Orders(right).Items.OfType<MenuItem>().Count() == 4 && Of("Name", Orders(right)).IsChecked, "This PC as tiles can be sorted by name and size, and keeps its usual order when a folder of the same tab is sorted by size: " + usual);
                string leftOrder = Names(left);
                string turned = await By(right, largest);
                Check(turned.Split('|').Take(drives).SequenceEqual(usual.Split('|').Take(drives).Reverse()) && turned.Split('|').OrderBy(name => name).SequenceEqual(usual.Split('|').OrderBy(name => name)) && Names(left) == leftOrder && !left.Tab.PlacesDown && right.Tab.PlacesDown,
                    $"from Z on, the {drives} drives stay over the folders, and the other panel keeps its order: {turned}; {Names(left)}");
                page.KeepForTest();
                var savedOrder = new FilePanel(main, page) { Kept = right.Kept };
                Check(savedOrder.Tab.PlacesDown && savedOrder.Tab.PlacesKey == "name" && !settings.CommanderPlacesDown && settings.CommanderPlacesKey == "name",
                    "the saved tab keeps its drive order without changing the default");
                Check(await By(right, smallest) == usual && !settings.CommanderPlacesDown, "and the usual one comes back");
                right.Open(mixed);
                right.View = PanelView.Details;
                await page.Settled();
                Check(Names(right) == "Folder|b.doc|c.txt|a.txt", "the folder is still sorted by size: " + Names(right));
                await By(right, "Name");

                // ---- the folder tree
                left.Open(album);
                left.TreeOpen = true;
                await page.Settled();
                bool smallTree = left.ActualWidth < 300;
                if (smallTree)
                {
                    Check(left.TreeOpen && left.TreeForTest?.IsVisible != true, "the list keeps its place until there is room beside the tree");
                    page.Lay("v1(1,1)");
                    await page.Settled();
                }
                var tree = left.TreeForTest ?? throw new InvalidOperationException("The folder tree did not open beside the list.");
                bool At(string folder) => tree.ListForTest.SelectedItem is FolderTree.Branch branch && FilePanel.Same(branch.Path, folder);
                Check(await Until(() => At(album)), "the tree opens the way to the folder on show: " + (tree.ListForTest.SelectedItem as FolderTree.Branch)?.Path);
                Check(tree.SaidForTest.Contains(">+Album & 50%, two*") && tree.SaidForTest.Contains(">-From|"), "what it is in is open, it is not");
                await tree.TurnForTest(album);
                Check(tree.SaidForTest.Contains(">-Album & 50%, two*") && tree.SaidForTest.Contains(">+Inner|"), "its arrow opens it");
                Directory.CreateDirectory(Path.Combine(album, "Later"));
                Check(await Until(() => tree.SaidForTest.Contains(">+Later|")), "a folder made in it comes by itself");
                Directory.Move(Path.Combine(album, "Later"), Path.Combine(album, "While renaming"));
                Directory.Move(Path.Combine(album, "While renaming"), Path.Combine(album, "LATER"));
                Check(await Until(() => tree.SaidForTest.Contains(">+LATER|") && !tree.SaidForTest.Contains("Later")),
                    "the tree shows a change of case in a folder's name");
                Directory.Delete(Path.Combine(album, "LATER"));
                Check(await Until(() => !tree.SaidForTest.Contains("Later") && !tree.SaidForTest.Contains("LATER")), "and goes when it is deleted");
                left.Open(inner);
                await page.Settled();
                Check(await Until(() => At(inner)), "it follows into another folder");
                await tree.TurnForTest(from);
                Check(At(from), "closed over the marked one, the mark goes to what is still in sight");
                await Idle();
                tree.ListForTest.ScrollIntoView(tree.ListForTest.SelectedItem);
                tree.UpdateLayout();
                var rowOf = (FrameworkElement)tree.ListForTest.ItemContainerGenerator.ContainerFromIndex(tree.ListForTest.SelectedIndex);
                var called = V.All<NameText>(rowOf).First();
                called.RaiseEvent(new MouseButtonEventArgs(InputManager.Current.PrimaryMouseDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
                await page.Settled();
                Check(FilePanel.Same(left.Folder, from) && left.Kept.Contains("+>"), "a click on a folder shows it in the panel, and the panel keeps its tree: " + left.Kept.Replace(root, ""));
                left.TreeOpen = false;
                if (smallTree) page.Lay("h1(1,1)");
                left.Open(from);

                right.Open(to);
                await page.Settled();
                var crooked = TextAlignCheck.Find(page, "Commander");
                Check(crooked.Count == 0, "the page's texts line up");
                foreach (string line in crooked) Say(line);

                // ---- panels kept under a name (last: its panels are new ones)
                MenuItem Entry(string text, ItemsControl of = null) => (of ?? page.LayoutsForTest).Items.OfType<MenuItem>().FirstOrDefault(item => Equals(item.Header, text));
                void Choose(MenuItem item) => item?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                page.Lay("h1(1,v1(1,1))");
                var three = page.PanelsForTest;
                three[0].Open(from);
                three[0].Add(many);
                three[1].Open(to);
                three[0].View = PanelView.Thumbnails;
                three[1].TreeOpen = true;
                await page.Settled();
                page.PressPanel(three[1]);
                string third = three[2].Folder;
                string offers = null;
                await Answers("Save preset", window =>
                {
                    var box = V.All<TextBox>(window).First();
                    offers = box.Text;
                    box.Text = "Three_of <them>";
                }, () => { page.SaveSetForTest(); return Task.CompletedTask; });
                Check(offers.StartsWith("Many, ") && Entry("Three__of them>") != null, "the panels are kept under a name, and one is offered: " + offers);
                page.Lay("1");
                page.PanelsForTest[0].Open(null);
                await page.Settled();
                Choose(Entry("Three__of them>"));
                await page.Settled();
                three = page.PanelsForTest;
                Check(three.Length == 3 && FilePanel.Same(three[0].Folder, many) && three[0].Tabs.Count == 2 && FilePanel.Same(three[1].Folder, to) && three[1].Active && three[1].ListHasKeys && three[2].Folder == third && three[0].View == PanelView.Thumbnails && !three[0].TreeOpen && three[1].TreeOpen && three[0].NamesForTest?.Length == 5000,
                    "and one click opens them again, with their folders, tabs and places: " + string.Join("; ", three.Select(panel => $"{panel.Folder}, {panel.Tabs.Count} tabs, {panel.NamesForTest?.Length} rows{(panel.Active ? ", in use" : "")}{(panel.ListHasKeys ? ", has the keyboard" : "")}")).Replace(root, "").Replace(root, ""));
                string replaces = null;
                page.Lay("h1(1,1)");
                await Answers("Replace preset", window =>
                {
                    V.All<TextBox>(window).First().Text = "three_OF them>";
                    replaces = string.Join("|", V.All<TextBlock>(window).Select(block => block.Text));
                }, () => { page.SaveSetForTest(); return Task.CompletedTask; });
                Check(replaces.Contains("A preset with that name already exists.") && Entry("Three__of them>") == null && Entry("three__OF them>") != null, "the same name replaces it, and says so before");
                await Answers("Delete preset", null, () => { Choose(Entry("three__OF them>", Entry("Delete preset…"))); return Task.CompletedTask; });
                Check(settings.CommanderSets == "" && Entry("three__OF them>") == null && Entry("Delete preset…") == null, "deleted it is gone from the menu");
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                Labels.WaitForSave();
                Labels.FileForTest = null;
                Labels.ForgetForTest();
                TransferHere.Answer = null;
                FilesOut.Given = null;
                PasteHere.Started = null;
                PasteHere.Really = false;
                foreach (var panel in main.GetView<CommanderView>("commander").PanelsForTest) panel.Open(null);
                await Idle();
                for (int i = 0; i < 20 && Directory.Exists(root); i++)
                {
                    try { Directory.Delete(root, true); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
                }
            }
            Say(all ? "COMMANDER PASSED" : "COMMANDER FAILED");
            return all;
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            [return: MarshalAs(UnmanagedType.Interface)] object BindToHandler(IntPtr context, [MarshalAs(UnmanagedType.LPStruct)] Guid what, [MarshalAs(UnmanagedType.LPStruct)] Guid kind);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr context, [MarshalAs(UnmanagedType.LPStruct)] Guid kind, out IShellItem item);

        /// <summary>An item inside a ZIP file as Windows itself gives it to a program it is dropped on.</summary>
        static System.Runtime.InteropServices.ComTypes.IDataObject InZipByWindows(string path)
        {
            SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out var item);
            return (System.Runtime.InteropServices.ComTypes.IDataObject)item.BindToHandler(IntPtr.Zero, new Guid("b8c0bd9f-ed24-455c-83e6-d5390c4fe8c4"), typeof(System.Runtime.InteropServices.ComTypes.IDataObject).GUID);
        }
    }
}
