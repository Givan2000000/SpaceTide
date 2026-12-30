using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // What the keyboard can do, in one table: the keys themselves, the window with all keys (F1), the row of function keys and the keys named in
    // menus all read it.  Which keys do it is the choice of a set (KeySet).
    public partial class MainWindow
    {
        KeyTable _keyTable;
        string _keysFor;         // the set and the pages the table was made for
        string _begun = "";      // the keys pressed so far where several make one ("g" of "g h")
        bool _sending;           // a key this window presses itself, for a list or a button

        internal KeyTable KeyTable
        {
            get
            {
                string made = Settings.Current.Keys + string.Join("|", Pins.All.Take(9));
                if (_keysFor != made) (_keysFor, _keyTable) = (made, new KeyTable(AllCommands(), Settings.Current.Keys));
                return _keyTable;
            }
        }

        // ------------------------------------------------------------------ the table

        List<Command> AllCommands()
        {
            var all = new List<Command>();
            string group = null;
            Command Add(string name, string windows, string commander, string vim, Action act, Func<bool> can = null, string shortly = null, bool always = false, bool repeats = false)
            {
                var command = new Command { Name = name, Group = group, Windows = windows, Commander = commander, Vim = vim, Do = act, Can = can, Short = shortly ?? name, Always = always, Repeats = repeats };
                all.Add(command);
                return command;
            }
            // of the files and folders picked in the list: Windows' key for it is the list's own
            void Files(string name, string windows, string commander, string vim, ItemMenu.Act act, string shortly = null) =>
                Add(name, windows, commander, vim, () => OnPicked(act), () => FilesPicked, shortly).ByList = act < ItemMenu.Act.ToCopy;

            var s = AppState.I;
            bool Explores() => InUse is ExploreView && s.Tree != null;
            bool Charts() => Explores() && Settings.Current.ExploreChartVisible;
            void Explore(Action<ExploreView> act) { if (InUse is ExploreView explore) act(explore); }
            bool InRows() => KeyList is { Items: { Count: > 0 } } list && list.IsKeyboardFocusWithin;
            bool InList() => InRows() || Keyboard.FocusedElement is IKeyChart;
            void Row(int place, Key key) { if (Keyboard.FocusedElement is IKeyChart) Send(key); else V.GoTo(KeyList, place); }

            group = Words.Get("Pages");
            EnsureNavMap();
            string[] numbered = Pages.Where(page => page != "commander").ToArray();   // (the others keep the digits people know)
            var letters = new Dictionary<string, string>
            {
                ["home"] = "h", ["explore"] = "e", ["files"] = "f", ["types"] = "y", ["changes"] = "c", ["commander"] = "w", ["rename"] = "r", ["copy"] = "m", ["delete"] = "d",
                ["clean"] = "k", ["dupes"] = "u", ["apps"] = "a", ["recover"] = "v", ["drives"] = "b", ["settings"] = "s", ["log"] = "l", ["scans"] = "n", ["errors"] = "i", ["notifications"] = "p",
            };
            foreach (var page in letters)
            {
                int at = Array.IndexOf(numbered, page.Key);   // (the same key for a page in a wide window and in a narrow one)
                string keys = page.Key switch { "settings" => "Ctrl+,", "log" => "Ctrl+Shift+H", "scans" => "Ctrl+H", _ => at is >= 0 and < 10 ? "Alt+" + (at + 1) % 10 : "" };
                Add((string)_navMap[page.Key].Content, keys, "", "g " + page.Value, () => { if (_sheet != null && page.Key == _current) CloseSheet(); else ShowView(page.Key); }, always: true).Page = _navMap[page.Key];
            }
            Add(Words.Get("Next page"), "Ctrl+Tab", "", "g t", () => NextPage(1), always: true, repeats: true);
            Add(Words.Get("Previous page"), "Ctrl+Shift+Tab", "", "g T", () => NextPage(-1), always: true, repeats: true);
            Add(Words.Get("Next section of the page"), "Ctrl+PgDn", "", "]", () => NextSection(1), () => Sections().Count > 1);
            Add(Words.Get("Previous section of the page"), "Ctrl+PgUp", "", "[", () => NextSection(-1), () => Sections().Count > 1);

            group = Words.Get("Getting around");
            Add(Words.Get("Back"), "Alt+Left", "", "H", NavigateBack, () => BackBtn.IsEnabled, repeats: true);
            Add(Words.Get("Forward"), "Alt+Right", "", "L", NavigateForward, () => ForwardBtn.IsEnabled, repeats: true);
            Add(Words.Get("Up one folder"), "Alt+Up|Backspace", "Ctrl+PgUp", "-", NavigateUp, () => UpBtn.IsEnabled, repeats: true);
            Add(Words.Get("Top folder"), "Alt+Home", "Ctrl+\\", "g /", () => { if (InUse is CommanderView panels) panels.Open(System.IO.Path.GetPathRoot(panels.Folder)); else s.Open(s.Tree.Root); }, () => UpBtn.IsEnabled);
            Add(Words.Get("Choose a location"), "Ctrl+L|Alt+D|F4", "Alt+F1|Alt+F2", "c d", () => { if (InUse is CommanderView panels) panels.Current.EditPath(); else Press(PageLocation.Content as ButtonBase); },
                () => InUse is CommanderView || PageLocation.Content is ButtonBase { IsVisible: true, IsEnabled: true }, Words.Get("Location"));
            Add(Words.Get("Add files or folders…"), "Ctrl+O", "", "a", () => Press(AddButton), () => AddButton is { IsVisible: true, IsEnabled: true });
            Add(Words.Get("Next part of the page"), "F6", "Tab", "w", () => NextPart(1), () => Parts().Count > 1 || !InList(), Words.Get("Next part"));
            Add(Words.Get("Previous part of the page"), "Shift+F6", "Shift+Tab", "W", () => NextPart(-1), () => Parts().Count > 1);
            Add(Words.Get("First row"), "", "", "g g", () => Row(0, Key.Home), InList);
            Add(Words.Get("Last row"), "", "", "G", () => Row(int.MaxValue, Key.End), InList);
            Add(Words.Get("Half a page down"), "", "", "Ctrl+D", () => HalfPage(1), InRows, repeats: true);
            Add(Words.Get("Half a page up"), "", "", "Ctrl+U", () => HalfPage(-1), InRows, repeats: true);
            foreach (var (letter, key) in new[] { ("h", Key.Left), ("j", Key.Down), ("k", Key.Up), ("l", Key.Right) })
                Add(letter == "h" ? Words.Get("Left, down, up, right") : null, "", "", letter, () => Send(key), repeats: true).Shown = Settings.Current.Keys == KeySet.Vim ? "h j k l" : "Left Down Up Right";

            group = Words.Get("Search and filter");
            Add(Words.Get("Search or filter the page"), "Ctrl+F|F3|Ctrl+E", "F7|Alt+F7|Ctrl+S", "/", () => { if (!FocusPageBox()) OpenSearch(); }, shortly: Words.Get("Search"), always: true);
            Add(Words.Get("Search all files and folders"), "Ctrl+Shift+F", "", "", OpenSearch, always: true);
            Add(Words.Get("Filters"), "Alt+F", "", "z /", () => { if (FiltersButton is Picker one) one.Open(); else Press(FiltersButton as ButtonBase); }, () => FiltersButton != null);
            Add(Words.Get("Guide"), "Alt+G", "", "z g", () => { if (InUse is RenameView rename) rename.ToggleGuide(); else
            {
                if (InUse is CommanderView panels && !panels.Current.Searches) panels.Current.Search(true);
                ToggleSearchGuide();
            } }, () => InUse is RenameView or ExploreView or CommanderView { Current: { Searchable: true } } || PageBox is { HasGuide: true, IsVisible: true });

            group = Words.Get("Files and folders");
            Add(Words.Get("Open"), "Enter", "F3", "e", () => Send(Key.Enter), InList).ByList = true;
            Files(Words.Get("Rename") + "…", "F2", "F2|Shift+F6", "c w", ItemMenu.Act.Name, Words.Get("Rename"));
            Files(Words.Get("Copy"), "Ctrl+C", "", "y y", ItemMenu.Act.Copy);
            Add(Words.Get("Copy path"), "Ctrl+Shift+C", "", "y p", () => { if (!OnPicked(ItemMenu.Act.CopyPath) && OpenFolder is { } folder) Actions.CopyPath(PathCopy.Format(new[] { folder }, PathCopy.Form.Quoted), this); }, () => FilesPicked || OpenFolder != null).ByList = true;
            Files(Words.Get("Cut"), "Ctrl+X", "", "d d", ItemMenu.Act.Cut);
            Add(Words.Get("Paste"), "Ctrl+V", "", "p p", PasteHereNow, () => InUse is ExploreView or RenameView or CopyView or DeleteFilesView or CommanderView || GoesToPasted).ByList = true;
            Files(Words.Get("Add to Copy / Move…"), "Ctrl+M", "F5", "t c", ItemMenu.Act.ToCopy, Words.Get("Copy"));
            Files(Words.Get("Move or sort…"), "", "F6", "t m", ItemMenu.Act.ToMove, Words.Get("Move"));
            Files(Words.Get("Add to Delete…"), "Ctrl+Del", "", "t d", ItemMenu.Act.ToDelete);
            Files(Words.Get("Add to Rename…"), "", "", "t r", ItemMenu.Act.ToRename);
            Add(Words.Get("Move to Recycle Bin"), "Del", "F8", "d D", () => { if (!OnPicked(ItemMenu.Act.Recycle)) Send(Key.Delete); }, InList, Words.Get("Delete")).ByList = true;
            Files(Words.Get("Delete permanently…"), "Shift+Del", "Shift+F8", "", ItemMenu.Act.Erase);
            Add(Words.Get("Open in File Explorer"), "Ctrl+Shift+E", "F4", "g x", () => { if (!OnPicked(ItemMenu.Act.Explorer) && OpenFolder is { } folder) Actions.OpenFolder(folder); }, () => FilesPicked || OpenFolder != null, "Explorer");
            Add(Words.Get("PowerShell here"), "Ctrl+T", "", "S", () => { if (!OnPicked(ItemMenu.Act.Prompt) && OpenFolder is { } folder) ItemMenu.Prompt(this, folder, true); }, () => FilesPicked || OpenFolder != null);
            Files(Words.Get("Show in Disk usage"), "Ctrl+G", "", "g o", ItemMenu.Act.Explore);
            Files(Words.Get("Pin or unpin the folder"), "Ctrl+D", "", "m", ItemMenu.Act.Pin);
            Files(Words.Get("Properties"), "Alt+Enter", "", "i", ItemMenu.Act.Properties);
            Add(Words.Get("Menu of the selected item"), "Shift+F10", "", "M", () => Send(Key.Apps, letGo: true), InList).ByList = true;   // (Windows opens it when the key is let go)
            for (int place = 0; place < Pins.All.Count && place < 9; place++)
            {
                string pinned = Pins.All[place];
                Add(string.Format(Words.Get("Pinned: {0}"), Pins.NameOf(pinned)), Pins.KeysOf(place), "", "' " + (place + 1), () => { if (InUse is CommanderView panels) panels.Open(pinned); else Pins.Open(this, pinned); });
            }

            var spare = new List<(Command Command, string Key)>();
            foreach (var command in CommanderView.Commands(() => InUse as CommanderView))
            {
                // (listed with the others; the keys themselves are answered by the page: some are for something else elsewhere)
                var set = Settings.Current.Keys;
                string own = command.KeysIn(set);
                command.Shown = KeyTable.Split(own).FirstOrDefault() ?? "";
                if (own.Length == 0 && command.Windows.Length > 0) spare.Add((command, KeyTable.Split(command.Windows)[0]));
                command.Windows = command.Commander = "";
                all.Add(command);
            }

            group = Words.Get("Selection");
            Add(Words.Get("Select and move down"), "Insert", "Insert|Space", "Space", MarkRow, InRows, repeats: true);
            Add(Words.Get("Select all"), "Ctrl+A", "+", "u a", () => { if (KeyList is RangeList list) list.Pick(0, list.Items.Count - 1); else (InUse as ExploreView)?.PickSiblings(); },
                () => KeyList is RangeList || InUse is ExploreView).ByList = true;
            Add(Words.Get("Invert selection"), "Ctrl+Shift+A", "*", "v", () => { if (KeyList is RangeList list) list.Invert(); else (InUse as ExploreView)?.PickSiblings(others: true); },
                () => KeyList is RangeList || InUse is ExploreView);
            Add(Words.Get("Expand the folder"), "+", "", "z o", () => Send(Reading.Along(Key.Right)), () => InUse is ExploreView && InRows());
            Add(Words.Get("Collapse the folder"), "-", "", "z c", () => Send(Reading.Along(Key.Left)), () => InUse is ExploreView && InRows());
            Add(Words.Get("Expand all"), "*", "", "z R", () => Explore(e => e.Unfold(true)), Explores);
            Add(Words.Get("Collapse all"), "", "", "z M", () => Explore(e => e.Unfold(false)), Explores);
            Add(Words.Get("Sort by name"), "Ctrl+Shift+N", "", "o n", () => SortBy("name", "ext", "app", "path", "folder", "folders", "drive", "action", "left"), () => Sorts);
            Add(Words.Get("Sort by size"), "Ctrl+Shift+S", "", "o s", () => SortBy("size", "reclaimable", "change", "frees", "written", "used", "left-size"), () => Sorts);
            Add(Words.Get("Sort by date"), "Ctrl+Shift+D", "", "o d", () => SortBy("changed", "age", "modified", "when", "installed"), () => Sorts);

            group = Words.Get("Charts");
            Add(Words.Get("Show or hide the chart"), "Alt+P", "Ctrl+Q", "z p", () => SidePane(true), () => SidePane(false));
            Add(Words.Get("Next chart"), "C", "", ".", () => Explore(e => e.NextChart(1)), () => Charts() && !Settings.Current.Simple);
            Add(Words.Get("Previous chart"), "Shift+C", "", ",", () => Explore(e => e.NextChart(-1)), () => Charts() && !Settings.Current.Simple);
            Add(Words.Get("Show or hide the names"), "N", "", "z n", () => Explore(e => e.ToggleNames()), Charts);
            Add(Words.Get("Full screen"), "F11", "", "z f", () => Explore(e => e.ToggleFullScreen()), Charts);

            group = Words.Get("Window");
            Add(Words.Get("All keys and commands"), "F1|Ctrl+K", "", "?|:", () => KeysDialog.Show(this), shortly: Words.Get("Keys"), always: true);
            Add(Words.Get("View"), "Alt+V", "F9", "z v", () => Press(ViewMenu), () => ViewMenu.IsVisible);
            Add(Words.Get("Options"), "Alt+M", "", "z m", () => Press(OwnMenu), () => OwnMenu?.IsVisible == true);
            Add(Words.Get("Main button of the page"), "Ctrl+Enter", "", "", () => MainButton(false), () => InUse is RenameView or CopyView or DeleteFilesView or DuplicatesView or CommanderView);
            Add(Words.Get("Refresh"), "F5|Ctrl+R", "Ctrl+R", "R", () => Refresh_Click(null, null), () => RefreshBtn.IsEnabled);
            Add(Words.Get("Run a full scan"), "Ctrl+F5|Ctrl+Shift+R", "", "", () => { if (InUse is CommanderView files) files.FullScan(); else RefreshScan(full: true); },
                () => InUse is CommanderView files ? files.Current.CanScan : (InUse is HomeView || PageLocation.Content != null) && InUse is not IRefreshable && RefreshBtn.IsEnabled);
            Add(Words.Get("Undo"), "Ctrl+Z", "", "u u", () => ApplicationCommands.Undo.Execute(null, this), () => ApplicationCommands.Undo.CanExecute(null, this)).ByList = true;
            Add(Words.Get("Tasks"), "Ctrl+J", "", "z t", () => ActivityButton_Click(null, null), always: true);
            Add(Words.Get("Pages at the side"), "Ctrl+B", "", "z s", ToggleSidebar, () => _chartRoom == ChartRoom.Page);
            Add(Words.Get("Larger"), "Ctrl++", "", "z +", () => ChangeZoom(+0.1), repeats: true);
            Add(Words.Get("Smaller"), "Ctrl+-", "", "z -", () => ChangeZoom(-0.1), repeats: true);
            Add(Words.Get("Normal size"), "Ctrl+0", "", "z 0", () => ChangeZoom(0));
            Add(Words.Get("Letters on every button"), "", "", "f", () => ShowLetters());
            Add(Words.Get("Close"), "Ctrl+W", "F10", "Z Z|Z Q", Close);
            // (Windows' key for it, where these keys have no other use for that one)
            foreach (var (command, key) in spare)
                if (!all.Any(other => KeyTable.Split(other.KeysIn(Settings.Current.Keys)).Contains(key))) command.Shown = key;
            return all;
        }

        // ------------------------------------------------------------------ a key is pressed

        // while text is typed, these belong to it
        static readonly string[] OfText = { "A", "C", "V", "X", "Y", "Z", "Left", "Right", "Up", "Down", "Home", "End", "Backspace", "Del", "Insert", "Space" };

        static bool WhileTyping(string said)
        {
            string key = said.Substring(said.LastIndexOf('+', Math.Max(said.Length - 2, 0)) + 1);
            return key.Length > 1 && key[0] == 'F' || said.StartsWith("Alt+", StringComparison.Ordinal) || said.StartsWith("Ctrl+", StringComparison.Ordinal) && Array.IndexOf(OfText, key) < 0;
        }

        /// <summary>Does what the key is for; false when it is for nothing here, or for what has the keyboard.</summary>
        /// <param name="under">A progress card lies over the page: only what leads elsewhere works.</param>
        bool Answer(string said, bool typing, bool again, bool under)
        {
            if (said == null || typing && _begun.Length == 0 && !WhileTyping(said)) return false;
            var table = KeyTable;
            bool several = _begun.Length > 0;
            if (again && several) return true;
            string plain = said.Replace("Shift+", "");
            if (!several && table.Set != KeySet.Vim && (KeyTable.IsPlain(plain) || plain == "Space") && TypeAhead.Going) return false;   // (a letter inside a name that is typed in the list)
            string keys = several ? _begun + " " + said : said;
            bool letter = table.Set == KeySet.Vim && KeyTable.IsPlain(said);   // (one without a use does nothing, rather than going to a name in the list)
            var (command, own) = table.Find(keys);
            if (command != null && (!under || command.Always))
            {
                EndTips();
                if (command.ByList && (!own || table.Set == KeySet.Windows) && KeyList?.IsKeyboardFocusWithin == true) return false;
                if (!command.Ready) return several || letter;
                if (!again || command.Repeats) command.Do();
                return true;
            }
            if (table.Begins(keys))
            {
                if (!again) ShowNext(keys);
                return true;
            }
            if (under) return false;
            EndTips();
            return several || letter;
        }

        void OnShortcut(object sender, KeyEventArgs e)
        {
            // Input forwarded to the owner during ShowDialog must not run a second command behind it.
            if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) { e.Handled = true; return; }
            var mods = Keyboard.Modifiers;
            if (_sending || (mods & ModifierKeys.Windows) != 0) return;
            bool typing = Keyboard.FocusedElement is TextBox;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            _altAlone = key == Key.LeftAlt && mods == ModifierKeys.Alt && (_altAlone || !e.Held());
            if (key == Key.Escape && Mouse.Captured is GridSplitter { Parent: TwoPanes panes } && panes.CancelResize())
            {
                e.Handled = true;
                return;
            }
            if (key == Key.Escape && mods == 0 && _updateCard?.IsOpen == true)   // (it opens by itself, and the keys stay in the page)
            {
                _updateCard.IsOpen = false;
                e.Handled = true;
                return;
            }
            if (Arranging && !BusyOverlay.IsVisible)
            {
                if (key != Key.Escape) return;
                if (Mouse.Captured is Thumb { IsDragging: true } thumb) thumb.CancelDrag();
                else SetArranging(false);
                e.Handled = true;
                return;
            }
            bool under = BusyOverlay.IsVisible;
            string said = KeyTable.Said(key, mods, Settings.Current.Keys == KeySet.Vim);
            if (_letters != null) e.Handled = LetterTyped(key);
            else if (key == Key.Escape && _begun.Length > 0)
            {
                EndTips();
                e.Handled = true;
            }
            else if (!under && key == Key.Escape && mods == 0 && _pane != null)
            {
                ShowGuide(null);
                e.Handled = true;
            }
            else if (!under && mods == 0 && _begun.Length == 0 && Keyboard.FocusedElement is IKeyChart && ChartKeys.Takes(key)) return;
            else if (!under && key == Key.Enter && mods == 0 && InUse is RenameView or DeleteFilesView or CopyView or DuplicatesView &&
                (e.Held() || EnterIsForPage(Keyboard.FocusedElement)))
            {
                e.Handled = true;
                if (!e.Held()) MainButton(typing);
            }
            else if (!under && key == Key.Escape && mods == 0 && InUse is ExploreView enlarged && enlarged.LeaveEnlarged()) e.Handled = true;
            else if (!under && key == Key.Escape && mods == 0 && _sheet != null && Keyboard.FocusedElement is not TextBox { Text: { Length: > 0 } })
            {
                CloseSheet();
                e.Handled = true;
            }
            else if (!under && _begun.Length == 0 && (!typing || said?.Length > 1 && said[0] == 'F') && OwnKey(said, e.Held())) e.Handled = true;
            else if (Answer(said, typing, e.Held(), under)) e.Handled = true;
            else if (!under) e.Handled = OfPage(key, mods, typing);
        }

        /// <summary>What a key is for on the page that is open: one of the page's own commands goes before those of the window.</summary>
        internal (Command Command, bool Own) Meant(string said)
        {
            var found = KeyTable.Find(said);
            var (command, own) = (InUse as CommanderView)?.Keys.Find(said) ?? default;
            return command != null && (own || !found.Own) ? (command, own) : found;
        }

        internal KeyTable PageKeys => (InUse as CommanderView)?.Keys;

        bool OwnKey(string said, bool again)
        {
            if (said == null || InUse is not CommanderView { Keys: { } keys } || Meant(said).Command is not { } command || !keys.Commands.Contains(command)) return false;
            string why = command.Ready ? null : command.Why?.Invoke();
            if (!command.Ready && why == null) return false;
            EndTips();
            if (why != null)
            {
                if (!again) Toast(why);
                return true;
            }
            if (!again || command.Repeats) command.Do();
            return true;
        }

        /// <summary>The page's own keys: Ctrl+V takes files copied in File Explorer.</summary>
        bool OfPage(Key key, ModifierKeys mods, bool typing) => InUse switch
        {
            _ when typing && FolderBox.TakesPaste(key, mods) => false,
            RenameView rename => rename.OnKey(key, mods, typing),
            DeleteFilesView delete => delete.OnKey(key, mods, typing),
            CopyView copy => copy.OnKey(key, mods, typing),
            _ => key == Key.V && mods == ModifierKeys.Control && GoesToPasted && PasteOnPage(typing)
        };

        /// <summary>Signs, which every keyboard has somewhere else, as they come: "/" and "?" of Vim.</summary>
        protected override void OnPreviewTextInput(TextCompositionEventArgs e)
        {
            if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) { e.Handled = true; return; }
            base.OnPreviewTextInput(e);
            if (e.Handled || Settings.Current.Keys != KeySet.Vim || Keyboard.FocusedElement is TextBox || Arranging || e.Text?.Length != 1 || char.IsLetterOrDigit(e.Text[0]) || e.Text[0] <= ' ') return;
            e.Handled = Answer(e.Text, typing: false, again: false, under: BusyOverlay.IsVisible);
        }

        /// <summary>Presses a key in place of the one that was pressed, so that lists, menus and buttons answer it as they always do.</summary>
        void Send(Key key, bool letGo = false)
        {
            if (Keyboard.FocusedElement is not DependencyObject at || PresentationSource.FromDependencyObject(at) is not { } source || !letGo && Keyboard.Modifiers != 0) return;
            _sending = true;
            try { InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = letGo ? Keyboard.PreviewKeyUpEvent : Keyboard.PreviewKeyDownEvent }); }
            finally { _sending = false; }
        }

        static void Press(ButtonBase button)
        {
            if (button is ToggleButton toggle) toggle.IsChecked = toggle is RadioButton and not SheetButton || toggle.IsChecked != true;
            button?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        }

        // ------------------------------------------------------------------ what the commands are for

        // The list that gets the keyboard if none had it: the page's first, in File manager that of the panel in use.
        ListBox PageList => InUse is CommanderView { Current: { Files: { IsVisible: true } files } } ? files : V.FirstList(HostInUse);

        /// <summary>The list with the keyboard, or that had it last on this page; else <see cref="PageList"/>.</summary>
        internal ListBox KeyList
        {
            get
            {
                ListBox list = null;
                _keysList?.TryGetTarget(out list);
                return list != null && Takes(list) ? list : PageList;
            }
        }

        // (with the keyboard on a chart, the box it is on)
        Func<(FileTree Tree, IList<int> Nodes)> Picks => Keyboard.FocusedElement is IKeyChart and UIElement chart ? ItemMenu.GetPicked(chart) : KeyList is { SelectedIndex: >= 0 } list ? ItemMenu.GetPicked(list) : null;

        bool FilesPicked => InUse is CommanderView panels ? panels.Current.PickedCount > 0 : Picks != null;

        /// <summary>The folder on show, or the one the chosen file is in.</summary>
        string OpenFolder => InUse is CommanderView panels ? panels.Folder : ShowsFolder && AppState.I is { ExploreRoot: >= 0 } s && !(s.Tree.IsSet && s.ExploreRoot == s.Tree.Root) ? s.Tree.GetPath(s.ExploreRoot) : null;

        bool OnPicked(ItemMenu.Act act)
        {
            if (InUse is CommanderView panels) return panels.Do(act);
            if (Picks?.Invoke() is not { Tree: { } tree, Nodes: { Count: > 0 } nodes }) return false;
            return ItemMenu.Do(act, this, tree, nodes);
        }

        void PasteHereNow()
        {
            if (InUse is ExploreView explore) _ = explore.Paste();
            else if (InUse is CommanderView panels) panels.Do(ItemMenu.Act.Paste);
            else OfPage(Key.V, ModifierKeys.Control, typing: false);
        }

        void MainButton(bool typing)
        {
            switch (InUse)
            {
                case RenameView rename: rename.DefaultAction(typing); break;
                case DeleteFilesView delete: delete.DefaultAction(typing); break;
                case CopyView copy: copy.DefaultAction(typing); break;
                case DuplicatesView duplicates: duplicates.DefaultAction(); break;
                case CommanderView panels: panels.DefaultAction(); break;
            }
        }

        ButtonBase AddButton => InUse switch
        {
            RenameView rename => rename.AddBtn,
            DeleteFilesView delete => delete.Picked.Add,
            CopyView copy => copy.Picked.Add,
            _ => null
        };

        /// <summary>All filters of the list in one menu, or the first of those beside each other.</summary>
        Control FiltersButton => V.All<FilterMenu>(HostInUse).FirstOrDefault(menu => menu.IsEnabled) ?? (Control)V.All<Picker>(HostInUse).FirstOrDefault(picker => picker.IsEnabled);

        bool Sorts => KeyList is { Items: { Count: > 1 } } list && HeaderSort.GetOf(list) != null;

        void SortBy(params string[] keys)
        {
            if (KeyList is { } list && HeaderSort.GetOf(list) is { } sort && keys.FirstOrDefault(sort.HasKey) is { } key) sort.Press(key);
        }

        void HalfPage(int way)
        {
            var list = KeyList;
            double row = (list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as FrameworkElement)?.ActualHeight ?? 26;
            V.GoTo(list, Math.Max(0, list.SelectedIndex + way * Math.Max(1, (int)(list.ActualHeight / Math.Max(row, 16) / 2))));
        }

        void MarkRow()
        {
            if (KeyList is RangeList list) list.MarkOn();
            else if (InUse is ExploreView explore && KeyList == explore.Folders) explore.MarkOn();
            else
            {
                Send(Key.Space);
                Send(Key.Down);
            }
        }

        /// <summary>The chart or map beside the page's list; says whether there is one to show or hide, and does it.</summary>
        bool SidePane(bool turn)
        {
            if (InUse is ExploreView explore)
            {
                if (turn) explore.ToggleCharts();
                return AppState.I.Tree != null;
            }
            var panes = InUse is CommanderView panels ? panels.Preview : V.All<TwoPanes>(HostInUse).FirstOrDefault(two => two.SideUseful && two.SideName != null);
            if (panes?.SideUseful != true) return false;
            if (turn) panes.SideOpen = !panes.SideOpen;
            return true;
        }

        void NextPage(int way)
        {
            var shown = PagesInOrder().OrderBy(key => Settings.Current.PagesAtSide ? PageTabs.GetGroup(_navMap[key]) : 0).Concat(new[] { "settings", "about" }).Where(key => _navMap[key].Visibility != Visibility.Collapsed).ToList();
            int at = shown.IndexOf(PageUnder);
            ShowView(shown[at < 0 ? 0 : (at + way + shown.Count) % shown.Count]);
        }

        /// <summary>The page's own tabs ("All", "Grew", "Shrank"; the topics of Settings).</summary>
        List<RadioButton> Sections()
        {
            var first = V.All<RadioButton>(HostInUse).FirstOrDefault(tab => tab.IsEnabled);
            return first?.Parent is Panel row ? row.Children.OfType<RadioButton>().Where(tab => tab.IsVisible && tab.IsEnabled).ToList() : new List<RadioButton>();
        }

        void NextSection(int way)
        {
            var tabs = Sections();
            var next = tabs[(tabs.FindIndex(tab => tab.IsChecked == true) + way + tabs.Count) % tabs.Count];
            Press(next);
            next.BringIntoView();
        }

        // ------------------------------------------------------------------ the parts of a page

        /// <summary>What the keyboard goes between on a page, from left to right: its lists, charts and maps, and columns of settings or rules.</summary>
        List<UIElement> Parts()
        {
            var parts = new List<UIElement>();
            Gather(HostInUse, parts);
            var places = parts.ToDictionary(part => part, part => part.TranslatePoint(new Point(FlowDirection == FlowDirection.RightToLeft ? -part.RenderSize.Width : 0, 0), HostInUse));
            return parts.OrderBy(part => Math.Round(places[part].X / 40)).ThenBy(part => places[part].Y).ToList();
        }

        static void Gather(DependencyObject within, List<UIElement> parts)
        {
            if (within is UIElement { IsVisible: false } or UIElement { IsEnabled: false } or TextBoxBase or SearchBox) return;
            if (within is UIElement { Focusable: true } part && within is ListBox or IKeyChart)
            {
                parts.Add(part);
                return;
            }
            int had = parts.Count;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(within); i++) Gather(VisualTreeHelper.GetChild(within, i), parts);
            if (parts.Count == had && within is ScrollViewer scroll && V.All<Control>(scroll).Any(control => control != scroll && control.Focusable && control.IsTabStop && control.IsEnabled)) parts.Add(scroll);
        }

        void NextPart(int way)
        {
            var parts = Parts();
            if (parts.Count == 0) return;
            int at = parts.FindIndex(part => part.IsKeyboardFocusWithin);
            var next = at < 0 ? parts.Find(part => part is ListBox) ?? parts[0] : parts[(at + way + parts.Count) % parts.Count];
            if (next is ListBox { SelectedItem: null } fresh && V.All<ListBoxItem>(fresh).FirstOrDefault(row => row.IsVisible && row.IsEnabled && row.TranslatePoint(default, fresh).Y >= 0) is { } first) first.Focus();
            else if (next is ListBox list) KeysTo(list);
            else if (next is ScrollViewer scroll) scroll.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            else next.Focus();
        }
    }
}
