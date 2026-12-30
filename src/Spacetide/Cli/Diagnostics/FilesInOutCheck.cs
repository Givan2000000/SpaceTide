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
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;
using Spacetide.UI.Controls;
using Com = System.Runtime.InteropServices.ComTypes;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] keys);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHGetPathFromIDList(IntPtr item, System.Text.StringBuilder path);
        static string PathOf(IntPtr item)
        {
            var path = new System.Text.StringBuilder(300);
            return SHGetPathFromIDList(item, path) ? path.ToString() : null;
        }

        /// <summary>--view explore --action files-check: files between Explore and File Explorer, on files made for it: the keys, what would go on
        /// the clipboard and under the pointer, and drops as Windows brings them.  The clipboard and the pointer themselves are left alone,
        /// and no program is started.</summary>
        async Task<bool> CheckFilesInOut(string output)
        {
            var report = new List<string>();
            bool ok = true;
            void Check(bool pass, string what) { ok &= pass; report.Add((pass ? "PASS " : "FAIL ") + what); }
            async Task Idle() { for (int i = 0; i < 3; i++) await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
            async Task<bool> Until(Func<bool> done)
            {
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 15000; await Task.Delay(30)) if (done()) return true;
                return false;
            }
            string root = Path.Combine(Path.GetTempPath(), "spacetide-files-" + Guid.NewGuid().ToString("N"));
            string album = Path.Combine(root, "Album & 50%, two"), other = Path.Combine(root, "Other"), deep = Path.Combine(other, "deep");
            var names = new[] { "a.txt", "b 'quoted'.txt", "c, d & e.txt", "Ünï 日本 עברית.txt", "ocean.txt" };
            (string[] Paths, bool Cut)? given = null;
            (string Order, string Folder)? started = null;
            FilesOut.Given = (paths, cut) => given = (paths, cut);
            PasteHere.Started = (order, folder) => started = (order, folder);
            FileDrag.Dragged = (files, movable) => { };   // (nothing leaves the window)
            var shown = new List<string[]>();
            ShellOps.Picked = shown.Add;
            var view = GetView<ExploreView>("explore");
            var list = view.TreeList;
            var s = AppState.I;
            void Press(Key key, ModifierKeys mods = 0)
            {
                var was = new byte[256];
                GetKeyboardState(was);
                var keys = (byte[])was.Clone();
                foreach (var (mod, at, side) in new[] { (ModifierKeys.Control, 0x11, 0xA2), (ModifierKeys.Shift, 0x10, 0xA0), (ModifierKeys.Alt, 0x12, 0xA4) })
                    keys[at] = keys[side] = (byte)(mods.HasFlag(mod) ? 0x80 : 0);
                SetKeyboardState(keys);
                try
                {
                    foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                    {
                        var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), Environment.TickCount, key) { RoutedEvent = routed };
                        ((UIElement)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) ?? list).RaiseEvent(press);
                        if (press.Handled) break;
                    }
                }
                finally { SetKeyboardState(was); }
            }
            try
            {
                Directory.CreateDirectory(album);
                Directory.CreateDirectory(deep);
                foreach (string name in names) File.WriteAllText(Path.Combine(album, name), name);
                File.WriteAllText(Path.Combine(other, "big.bin"), new string('x', 5000));
                await OpenExplorerItem(root);
                await Until(() => s.Tree?.LiveSession == null && !IsBusy && s.Tree?.FindByPath(album) >= 0);
                await Idle();
                TreeRow Row(string path) => list.Items.OfType<TreeRow>().FirstOrDefault(r => !r.IsDetail && string.Equals(s.Tree.GetPath(r.Node), path, StringComparison.OrdinalIgnoreCase));
                var held = s.Tree;
                string added = Path.Combine(other, "since then.txt");
                File.WriteAllText(added, "x");
                await OpenExplorerFolder(other);
                await Until(() => !IsBusy && s.Tree.LiveSession == null && s.Tree.FindByPath(added) >= 0);
                Check(s.Tree.GetPath(s.Folder) == other && s.Tree.GetPath(s.ExploreRoot) == other && s.Tree.FindByPath(added) >= 0 && (!QuickToUpdate(held) || s.Tree.FindByPath(album) >= 0),
                    "a folder chosen in File Explorer opens in the scan that has it" + (QuickToUpdate(held) ? "" : " (this one cannot be brought up to date: it is scanned)"));
                File.Delete(added);
                await OpenExplorerItem(root);
                await RescanAsync();
                await Until(() => !IsBusy && s.Tree?.LiveSession == null && s.Tree?.FindByPath(album) >= 0 && s.Tree.FindByPath(added) < 0);
                await Idle();
                async Task Open(string path)
                {
                    s.Select(s.Tree.FindByPath(path));
                    await Idle();
                    if (Row(path) is { IsExpanded: false } row) { list.SelectedItem = row; Press(Reading.Along(Key.Right)); }
                    await Idle();
                }
                string[] Picked() => list.SelectedItems.OfType<TreeRow>().Select(r => s.Tree.GetPath(r.Node)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                await Open(root);
                await Open(album);
                await Open(other);
                string File0(int i) => Path.Combine(album, names[i]);
                Check(names.All(name => Row(Path.Combine(album, name)) != null), "the folder's files are listed");

                // ---- keys
                list.SelectedItem = Row(File0(2));
                await Idle();
                Press(Key.C, ModifierKeys.Control);
                Check(given is { Cut: false } copied && copied.Paths.SequenceEqual(new[] { File0(2) }), "Ctrl+C copies the file itself");
                given = null;
                Press(Key.X, ModifierKeys.Control);
                Check(given is { Cut: true } cut && cut.Paths.SequenceEqual(new[] { File0(2) }), "Ctrl+X cuts it");
                Press(Key.A, ModifierKeys.Control);
                await Idle();
                Check(Picked().SequenceEqual(names.Select(name => Path.Combine(album, name)).OrderBy(p => p, StringComparer.Ordinal)), "Ctrl+A picks everything in the folder of the row, and nothing else: " + Picked().Length);
                given = null;
                Press(Key.C, ModifierKeys.Control);
                Check(given is { } several && several.Paths.Length == names.Length, "Ctrl+C then takes all of them");
                object first = list.SelectedItem;
                list.SelectedItems.Clear();
                list.SelectedItem = first;
                await Idle();
                Check(view.FullInfo.Text.StartsWith(Path.GetFileName(s.Tree.GetPath(((TreeRow)first).Node))), "picked alone again, the strip speaks of it and not of the several before: " + view.FullInfo.Text);
                list.SelectedItem = Row(other);
                await Idle();
                started = null;
                Press(Key.V, ModifierKeys.Control);
                await Until(() => started != null);
                Check(started is { Order: null } into && into.Folder == other, "Ctrl+V on a folder pastes into it");
                list.SelectedItem = Row(File0(0));
                await Idle();
                started = null;
                Press(Key.V, ModifierKeys.Control);
                await Until(() => started != null);
                Check(started?.Folder == album, "Ctrl+V on a file pastes beside it");

                // ---- entries alike in the sorted column stay in the scan's order, whichever way it goes
                var some = Enumerable.Repeat(Enumerable.Range(1, s.Tree.Count - 1).Where(s.Tree.IsAlive), 20).SelectMany(ids => ids).ToArray();
                foreach (bool down in new[] { true, false })
                {
                    var sorted = (int[])some.Clone();
                    view.SortOrder("fileCount", down)(s.Tree, sorted);
                    long Files(int node) => s.Tree.IsDir(node) ? s.Tree.Files[node] : 1;
                    Check(sorted.SequenceEqual(down ? some.OrderByDescending(Files) : some.OrderBy(Files)), $"{some.Length} entries by file count, {(down ? "most" : "fewest")} first: those alike keep their order");
                }

                // ---- another name for one of them
                async Task Name(string path, Func<TextBox, Button, Func<string>, Task> use)
                {
                    s.Select(s.Tree.FindByPath(path));
                    await Idle();
                    list.SelectedItem = Row(path);
                    ((UIElement)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem))?.Focus();
                    var done = Dispatcher.InvokeAsync(async () =>
                    {
                        Window asks = null;
                        for (int i = 0; i < 150 && asks == null; i++, await Task.Delay(20))
                            asks = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w != this && w.Title == Words.Get("Rename"));
                        Check(asks != null, "F2 asks for the new name of " + Path.GetFileName(path));
                        if (asks == null) return;
                        asks.UpdateLayout();
                        var parts = Below(asks).ToList();
                        var box = parts.OfType<TextBox>().Single();
                        await Until(() => box.Text.Length > 0);
                        await use(box, parts.OfType<Button>().Single(b => b.IsDefault),
                            () => parts.OfType<TextBlock>().Single(t => System.Windows.Automation.AutomationProperties.GetLiveSetting(t) == System.Windows.Automation.AutomationLiveSetting.Polite).Text);
                        if (asks.IsVisible) asks.Close();
                    }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                    Press(Key.F2);
                    await done;
                }
                static IEnumerable<DependencyObject> Below(DependencyObject parent)
                {
                    for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
                    {
                        var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                        yield return child;
                        foreach (var below in Below(child)) yield return below;
                    }
                }
                async Task Give(string path, string name)
                {
                    await Name(path, async (box, rename, said) =>
                    {
                        box.Text = name;
                        await Until(() => rename.IsEnabled);
                        rename.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => !box.IsVisible);
                    });
                    string to = Path.Combine(Path.GetDirectoryName(path), name);
                    Check(await Until(() => s.Selected >= 0 && s.Tree.GetPath(s.Selected) == to) && Directory.GetFileSystemEntries(Path.GetDirectoryName(path)).Contains(to),
                        $"{Path.GetFileName(path)} is called {name}, in the scan too, and stays chosen: " + (s.Selected < 0 ? "none" : s.Tree.GetPath(s.Selected)) + ", " + s.Tree.FindByPath(to) + " (" + _lastRefresh + ")");
                }
                async Task Back(string path)
                {
                    Undo();
                    Check(await Until(() => s.Selected >= 0 && s.Tree.GetPath(s.Selected) == path) && Directory.GetFileSystemEntries(Path.GetDirectoryName(path)).Contains(path), "Undo gives the old name back: " + Path.GetFileName(path) + ", " + (s.Selected < 0 ? "none" : s.Tree.GetPath(s.Selected)) + ", " + s.Tree.FindByPath(path));
                    await Until(() => !IsBusy);
                    await Idle();
                }
                await Name(File0(4), async (box, rename, said) =>
                {
                    Check(box.SelectedText == "ocean" && !rename.IsEnabled && said() == album, "the name is picked without its extension: " + box.SelectedText + ", " + said());
                    foreach (var (name, can, says) in new[]
                    {
                        ("A.TXT", false, "This name is taken."), ("OCEAN.txt", true, album), ("ocean.md", true, "The extension changes from .txt to .md. The contents stay the same."),
                        ("ocean", true, "The extension changes from .txt to (no extension). The contents stay the same."), ("a:b.txt", false, null), ("ocean.txt ", false, null), ("con.txt", false, null), ("", false, null), ("ocean.txt", false, album)
                    })
                    {
                        box.Text = name;
                        await Until(() => rename.IsEnabled == can);
                        Check(rename.IsEnabled == can && (says == null ? said() != album && said().EndsWith(".") : said() == says), $"\"{name}\": " + said());
                    }
                });
                await Give(File0(4), "Ocean.TXT");
                await Back(File0(4));
                await Give(File0(4), "wave 🌊.txt");
                await Back(File0(4));
                s.Navigate(s.Tree.FindByPath(deep));
                await Give(other, "Another");
                Check(s.Tree.GetPath(s.Folder) == Path.Combine(root, "Another", "deep"), "the open folder in it stays open: " + s.Tree.GetPath(s.Folder));
                await Back(other);
                await Open(other);
                list.SelectedItem = Row(root);
                await Idle();
                Press(Key.F2);
                Check(ToastSaid == Words.Get("The scan starts at this folder. To rename it, open the folder above it first."), "the folder the scan starts at says why it keeps its name");
                CheckNoWindow();
                void CheckNoWindow() => Check(!Application.Current.Windows.OfType<Window>().Any(w => w.IsVisible && w != this && w.Title == Words.Get("Rename")), "and asks for none");

                // ---- shown in File Explorer
                var (opened, of, above) = await Task.Run(() => ShellOps.ShowInExplorer(new[] { File0(0), deep, File0(2), Path.Combine(album, "gone"), Path.Combine(root, @"gone\x") }));
                Check(opened == 2 && of == 3 && !above && shown.Count == 2 && shown[0].SequenceEqual(new[] { File0(0), File0(2) }) && shown[1].SequenceEqual(new[] { deep }), "several items: one window for each folder with all of its items picked, and what is gone left out");
                var items = ShellOps.Items(names.Select((name, i) => File0(i)).ToArray(), out var parent);
                Check(items.Length == names.Length && items.Select(PathOf).SequenceEqual(names.Select((name, i) => File0(i))) && PathOf(parent) == album, "Windows finds each of them by what it is given");
                foreach (var item in items.Append(parent)) Marshal.FreeCoTaskMem(item);
                string far = deep;
                while (far.Length < 300) Directory.CreateDirectory(@"\\?\" + (far += @"\" + new string('f', 40)));
                string near = ShellOps.NearestShown(far);
                Check(far.StartsWith(near) && near.Length > 200 && ShellOps.Reachable(near)?.Length <= ShellOps.LongestShown && Directory.Exists(ShellOps.Reachable(near)),
                    $"a path of {far.Length} characters is shown by its short names or its nearest folder ({near.Length})");
                string beside = Path.Combine(near, "a.txt");
                File.WriteAllText(@"\\?\" + beside, "x");
                // The length of the temporary folder can put even this file past Explorer's limit.
                if (ShellOps.Reachable(beside) == null)
                {
                    shown.Clear();
                    (opened, of, above) = await Task.Run(() => ShellOps.ShowInExplorer(new[] { near, beside }));
                    Check(opened == 1 && of == 1 && above && shown.Count == 1 && shown[0].SequenceEqual(new[] { ShellOps.Reachable(near) }),
                        "a folder and an unreachable child select the folder only once");
                    beside = File0(0);
                }
                shown.Clear();
                (opened, of, above) = await Task.Run(() => ShellOps.ShowInExplorer(new[] { far, beside }));
                Check(opened == 2 && of == 2 && above == (near != far) && shown.Any(items => items.Contains(ShellOps.Reachable(beside)) && !items.Contains(ShellOps.Reachable(near))),
                    "a path too long among others: each window has only what is in its folder, and the long one is told of");

                // ---- a folder only administrators may add to
                var rights = new DirectoryInfo(other).GetAccessControl();
                var deny = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User,
                    System.Security.AccessControl.FileSystemRights.CreateFiles, System.Security.AccessControl.AccessControlType.Deny);
                rights.AddAccessRule(deny);
                new DirectoryInfo(other).SetAccessControl(rights);
                started = null;
                await PasteHere.Give(this, new[] { File0(0) }, other, false);
                Check(started?.Order == "administrator copy " + File0(0), "files dropped on it: Windows is to ask for the rights (" + started?.Order + ")");
                await PasteHere.Clipboard(this, other);
                Check(started?.Order == "administrator", "pasted into it: Windows is to ask for them");
                rights.RemoveAccessRule(deny);
                new DirectoryInfo(other).SetAccessControl(rights);

                // ---- letters of a name
                list.SelectedItem = Row(album);
                ((UIElement)list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem)).Focus();
                var chart = view.VisibleChartKind;
                bool labels = Settings.Current.ChartNames;
                void Type(string letters)
                {
                    foreach (char letter in letters)
                    {
                        var at = (UIElement)Keyboard.FocusedElement;
                        var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), Environment.TickCount, Key.A + (letter - 'a')) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                        at.RaiseEvent(press);
                        if (press.Handled) continue;
                        at.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, at, letter.ToString())) { RoutedEvent = TextCompositionManager.TextInputEvent });
                    }
                }
                Type("ocean");
                Check(list.SelectedItem == Row(File0(4)) && view.VisibleChartKind.Equals(chart) && Settings.Current.ChartNames == labels, "letters go to the file whose name begins with them, a c or an n among them too: " + list.SelectedItem);

                // ---- what is given to other programs
                foreach (bool cutting in new[] { false, true })
                {
                    var formats = FilesOut.Formats(names.Select((name, i) => File0(i)).ToArray(), cutting);
                    var back = FileDrop.ReadHandle(formats[0].Memory);
                    Check(back.SequenceEqual(names.Select((name, i) => File0(i))) && formats[0].Format == 15 && formats.Count == (cutting ? 2 : 3),
                        (cutting ? "cut" : "copied") + ", every name comes back as it was: " + string.Join(" | ", back.Select(Path.GetFileName)));
                    foreach (var (_, memory) in formats) FilesOut.GlobalFree(memory);
                }
                var mixed = FilesOut.Formats(new[] { "not a path", File0(0) }, false);
                Check(FileDrop.ReadHandle(mixed[0].Memory).SequenceEqual(new[] { File0(0) }), "what is no whole path is given as text only");
                foreach (var (_, memory) in mixed) FilesOut.GlobalFree(memory);
                using (var data = new FilesData(() => new[] { File0(3), other }, DragDropEffects.Copy))
                {
                    var wrapped = new DataObject(data);
                    Check(wrapped.GetDataPresent(DataFormats.FileDrop) && FileDrop.Read(wrapped).SequenceEqual(new[] { File0(3), other }), "the object under the pointer gives its files to who asks");
                    var picture = FileDrag.Picture(list, "a name.txt", Controls.ItemSymbol.ForPath(File0(0), false));
                    Check(FileDrag.Show(data, picture, System.Windows.Media.VisualTreeHelper.GetDpi(list)), $"Windows takes the picture of the drag ({picture.PixelWidth} x {picture.PixelHeight})");
                    if (Arg("--drag-picture") is string file)
                    {
                        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
                        using var to = File.Create(file);
                        png.Save(to);
                    }
                }

                // ---- drops, through the very target Windows calls
                var hwnd = new WindowInteropHelper(this).Handle;
                IntPtr target = AdminDrop.TargetOf(hwnd);
                Check(target != IntPtr.Zero, "the window takes drops");
                (int, int) At(FrameworkElement on)
                {
                    var at = on.PointToScreen(new Point(Math.Min(60, on.ActualWidth / 2), on.ActualHeight / 2));
                    return ((int)at.X, (int)at.Y);
                }
                string outside = Path.Combine(root, "outside.txt");
                File.WriteAllText(outside, "x");
                async Task<(DragDropEffects Effect, string Said)> Drop(FrameworkElement on, string[] paths, int keys, bool letGo = true)
                {
                    started = null;
                    var (x, y) = At(on);
                    string said = null;
                    DragEventHandler listen = (o, e) => said = DropPointer.Shown ?? said;
                    AddHandler(DragDrop.DragOverEvent, listen, true);
                    var effect = AdminDrop.Drop(target, paths, x, y, keys, letGo);
                    RemoveHandler(DragDrop.DragOverEvent, listen);
                    await Idle();
                    if (effect != DragDropEffects.None) await UntilShort(() => started != null);
                    return (effect, said);
                }
                FrameworkElement On(string path)
                {
                    list.ScrollIntoView(Row(path));
                    list.UpdateLayout();
                    return (FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(Row(path));
                }
                var drop = await Drop(On(other), new[] { outside }, 0);
                Check(drop.Effect == DragDropEffects.Move && started?.Folder == other && started?.Order == "move " + outside && drop.Said == "Move to Other", $"dropped on a folder of the same drive: moved into it ({drop.Said})");
                drop = await Drop(On(other), new[] { outside }, 8);
                Check(drop.Effect == DragDropEffects.Copy && started?.Order == "copy " + outside && drop.Said == "Copy to Other", $"with Ctrl: copied ({drop.Said})");
                drop = await Drop(On(File0(0)), new[] { outside }, 8);
                Check(started?.Folder == album, "dropped on a file: into the folder it is in");
                drop = await Drop(On(other), new[] { other }, 0);
                Check(drop.Effect == DragDropEffects.None && started == null, "a folder is not dropped into itself");
                drop = await Drop(On(deep), new[] { other }, 0);
                Check(drop.Effect == DragDropEffects.None && started == null, "nor into a folder inside it");
                drop = await Drop(On(other), new[] { deep }, 0);
                Check(drop.Effect == DragDropEffects.None && started == null, "nor where it is already");
                // A folded tool has no drop target until the page names are shown at the side.
                bool side = Settings.Current.PagesAtSide;
                async Task ShowTarget(FrameworkElement tab)
                {
                    if (tab.IsVisible) return;
                    Settings.Current.PagesAtSide = true;
                    ApplySidebar();
                    await Idle();
                }
                await ShowTarget(NavCopy);
                drop = await Drop(NavCopy, new[] { outside, other }, 0);
                await Until(() => CurrentPage == "copy" && GetView<CopyView>("copy").Picked.Total == 2);
                var copies = GetView<CopyView>("copy").Picked;
                Check(CurrentPage == "copy" && copies.Total == 2 && drop.Effect == DragDropEffects.Copy && drop.Said == "Add to the list" &&
                    Enumerable.Range(0, 2).Select(i => copies.Items[i].Path).OrderBy(p => p).SequenceEqual(new[] { outside, other }.OrderBy(p => p)),
                    "dropped on the name of Copy / Move: on its list");
                await ShowTarget(NavDelete);
                drop = await Drop(NavDelete, new[] { outside }, 0);
                await Until(() => CurrentPage == "delete" && GetView<DeleteFilesView>("delete").Picked.Total == 1);
                var deletions = GetView<DeleteFilesView>("delete").Picked;
                Check(CurrentPage == "delete" && deletions.Total == 1 && deletions.Items[0].Path == outside &&
                    drop.Effect == DragDropEffects.Copy && drop.Said == "Add to the list", "dropped on the name of Delete: on its list");
                Settings.Current.PagesAtSide = side;
                ApplySidebar();
                await Idle();
                drop = await Drop(NavExplore, new[] { deep }, 0);
                Check(await Until(() => CurrentPage == "explore" && s.Tree != null && s.Folder >= 0 && s.Tree.GetPath(s.Folder) == deep), "dropped on the name of Explore: shown there (" + drop.Said + ")");
                drop = await Drop(NavSettings, new[] { deep }, 0);
                Check(drop.Effect == DragDropEffects.None, "the name of a page without files takes none");
                await ShowTarget(NavRename);
                AdminDrop.Drop(target, new[] { outside }, At(NavRename).Item1, At(NavRename).Item2, 0, letGo: false);
                Check(NavRename.IsVisible && !await UntilShort(() => CurrentPage == "rename"), "files that only pass over a page's name do not open it");
                Settings.Current.PagesAtSide = side;
                ApplySidebar();
                await Idle();

                // ---- what was moved away by another program
                await OpenExplorerItem(root);
                await Until(() => s.Tree?.FindByPath(File0(0)) >= 0);
                MovedAway.Expect(this, new[] { File0(0), File0(1) });
                MovedAway.Expect(this, new[] { File0(2) });   // (dragged after the cut: both are looked after)
                await Task.Delay(100);
                Check(s.Tree.FindByPath(File0(0)) is int still && still >= 0 && s.Tree.IsAlive(still), "cut, a file stays listed until it is gone");
                File.Delete(File0(0));
                MovedAway.Look(this);
                Check(await Until(() => s.Tree.FindByPath(File0(0)) is int gone && (gone < 0 || !s.Tree.IsAlive(gone))), "moved away by another program, it leaves the scan when the window is used again");
                Check(s.Tree.FindByPath(File0(1)) is int kept && kept >= 0 && s.Tree.IsAlive(kept), "the one that is still there stays");

                // ---- copied and moved for real, by this program itself: two at once, and the scan takes them in without another one
                string given3000 = Path.Combine(root, "Batch"), intoA = Path.Combine(other, "First"), intoB = Path.Combine(other, "Second");
                foreach (string folder in new[] { given3000, intoA, intoB }) Directory.CreateDirectory(folder);
                for (int i = 0; i < 3000; i++) File.WriteAllBytes(Path.Combine(given3000, $"b{i}.bin"), new byte[1000 + i]);
                await RescanAsync();
                await Until(() => !IsBusy && s.Tree?.FindByPath(given3000) >= 0 && s.Tree.FindByPath(intoB) >= 0);
                int Listed(string folder) => s.Tree.FindByPath(folder) is int at && at >= 0 ? s.Tree.Files[at] : -1;
                PasteHere.Started = null;
                Settings.Current.PasteInWindow = false;
                try
                {
                    string[] files = Directory.GetFiles(given3000);
                    var arrivals = GetView<ExploreView>("explore").Arrivals;
                    var copying = Task.WhenAll(PasteHere.Give(this, files, intoA, false), PasteHere.Give(this, files, intoB, false));
                    Check(await Until(() => arrivals.ActualHeight > 30 && arrivals.Children.OfType<WorkStrip>().Count(strip => strip.IsVisible) == 1),
                        "Disk usage shows the transfer under the list, one strip for two copies");
                    await copying;
                    Check(Directory.GetFiles(intoA).Length == 3000 && Directory.GetFiles(intoB).Length == 3000 && CurrentPage == "explore", "two copies of 3,000 files at once arrive whole, and Explore stays open");
                    Check(await Until(() => Listed(intoA) == 3000 && Listed(intoB) == 3000), $"the open scan has them: {Listed(intoA)} and {Listed(intoB)}");
                    await PasteHere.Give(this, Directory.GetFiles(intoA), other, true);
                    Check(Directory.GetFiles(intoA).Length == 0 && await Until(() => Listed(intoA) == 0 && s.Tree.FindByPath(Path.Combine(other, "b2999.bin")) >= 0), $"moved on, they are gone there and listed here: {Listed(intoA)}");
                    Check(Core.Copy.CopyHistory.Read().OrderByDescending(run => run.When).FirstOrDefault() is { Origin: "explore", Move: true }, "and the log has it as this page's");
                    Check(await Until(() => arrivals.Children.Count == 0 && arrivals.ActualHeight == 0), "the list gets the whole panel back after the move");
                }
                finally { PasteHere.Started = (order, folder) => started = (order, folder); }
                foreach (string folder in new[] { given3000, intoA, intoB }) Directory.Delete(folder, true);
                foreach (string file in Directory.GetFiles(other, "b*.bin")) File.Delete(file);

                // ---- a long list keeps its place when it is read again and when something is deleted
                string many = Path.Combine(root, "Many");
                string Many(int i) => Path.Combine(many, $"file {i:000}.bin");
                Directory.CreateDirectory(many);
                for (int i = 0; i < 200; i++) File.WriteAllBytes(Many(i), new byte[(400 - i) * 4096]);
                async Task Again()
                {
                    await RescanAsync();
                    await Until(() => !IsBusy && s.Tree?.LiveSession == null);
                    await Idle();
                }
                await Again();
                await Open(many);
                await Until(() => list.Items.Count > 200);
                var scroll = GridColumns.ScrollOf(list);
                double RowHeight() => LazyRows.RowIn(scroll, list.Items.Count);
                string Top() => list.Items[(int)Math.Round(scroll.VerticalOffset / RowHeight())] is TreeRow { IsDetail: false } row ? Path.GetFileName(s.Tree.GetPath(row.Node)) : "?";
                async Task Look(string path, int rowsAbove, string chosen)
                {
                    list.ScrollIntoView(Row(chosen));
                    await Idle();
                    list.SelectedItem = Row(chosen);
                    await Idle();
                    scroll.ScrollToVerticalOffset((list.Items.IndexOf(Row(path)) - rowsAbove) * RowHeight());
                    await Idle();
                }
                foreach (var (chosen, what) in new[] { (100, "the row chosen in sight"), (5, "the row chosen out of sight") })
                {
                    await Look(Many(100), 4, Many(chosen));
                    string top = Top();
                    await Again();
                    Check(top == "file 096.bin" && Top() == top && ((TreeRow)list.SelectedItem)?.Node == s.Tree.FindByPath(Many(chosen)), $"read again, {what}: {top} is still the first ({Top()})");
                    File.WriteAllBytes(Path.Combine(many, $"larger {chosen}.bin"), new byte[4096 * 1000]);   // (listed above all of them)
                    await Again();
                    Check(s.Tree.FindByPath(Path.Combine(many, $"larger {chosen}.bin")) >= 0 && Top() == top, $"with a file more above it too, {what}: {Top()}");
                    File.Delete(Many(100 + chosen));
                    _ = s.TakeOff(new[] { Many(100 + chosen) });
                    await Idle();
                    Check(Row(Many(100 + chosen)) == null && Top() == top, $"with one deleted, {what}: {Top()}");
                }
                await Look(Many(150), 6, Many(150));
                string wasFirst = Top();
                File.Delete(Many(150));
                _ = s.TakeOff(new[] { Many(150) });
                await Idle();
                Check(Top() == wasFirst && ((TreeRow)list.SelectedItem)?.Node == s.Tree.FindByPath(Many(151)), "the row chosen deleted: the next one takes its place, and nothing moves: " + Top());
                s.Select(s.Tree.FindByPath(Many(3)));
                await Idle();
                Check(Top() != wasFirst && list.Items.IndexOf(Row(Many(3))) * RowHeight() is double seen && seen >= scroll.VerticalOffset - 0.5 && seen < scroll.VerticalOffset + scroll.ViewportHeight, "what is chosen next in the chart is brought into sight: " + Top());

                V.GoTo(list, list.Items.IndexOf(Row(many)));
                await Idle();
                Press(Key.Subtract);
                await Idle();
                Check(Row(many) is { IsExpanded: false } && Row(Many(3)) == null, "minus closes the selected folder in either reading direction");
                Press(Key.Add);
                await Idle();
                Check(Row(many) is { IsExpanded: true } && Row(Many(3)) != null, "plus opens the same folder again");
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                FilesOut.Given = null;
                PasteHere.Started = null;
                FileDrag.Dragged = null;
                ShellOps.Picked = null;
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
            report.Add(ok ? "FILES IN AND OUT PASSED" : "FILES IN AND OUT FAILED");
            File.WriteAllLines(output + ".files.txt", report);
            return ok;

            async Task<bool> UntilShort(Func<bool> done)
            {
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 1200; await Task.Delay(30)) if (done()) return true;
                return false;
            }
        }
    }
}
