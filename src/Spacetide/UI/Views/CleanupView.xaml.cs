using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What can go without a loss: temporary files, the caches of Windows, browsers and apps, and the build folders of projects,
    /// in one list with a box to mark each, and what Windows' own tools can free beside it.  Whatever is cleaned is asked about
    /// once, with all of it listed.
    /// </summary>
    internal partial class CleanupView : UserControl, IActivatable, IDetachable, IThemeAware, IPageBar, IPageMenu, IRefreshable, IHoldsWork
#if TESTS
        , IRenderPrep
#endif
    {
        static readonly string[] Groups = { "Windows", "Browsers", "Apps", "Developers", CleanRow.Builds, "winapp2.ini", "winapp3.ini", WinappStore.Registry, CleanRow.Tools, CleanRow.Done };

        readonly MainWindow _main;
        readonly DriveRoom _drives = new DriveRoom();
        readonly SearchBox _filter = new SearchBox
        {
            Tag = Words.Get("Filter by name"),
            Answers = NameSearch.RowFacts.Size | NameSearch.RowFacts.Date | NameSearch.RowFacts.Path,
            ToolTip = Words.Get("Enter words or a pattern, or turn on .* for a regular expression. Marks stay when a filter hides them."),
        };
        readonly Figure _amount = new Figure(Words.Get("Suggested")), _all = new Figure(Words.Get("Can be cleaned")), _free = new Figure(Words.Get("Free after"));
        readonly HeaderSort _sort, _toolSort;
        readonly GridColumns _widths, _toolWidths;
        readonly Dictionary<string, CleanRow> _headings = Groups.ToDictionary(group => group, group => new CleanRow(group) { Folded = group == CleanRow.Done });
        readonly List<CleanRow> _rows = new List<CleanRow>();
        List<CleanRow> _builds = new List<CleanRow>();
        CleanRow[] _shown = Array.Empty<CleanRow>();
        CleanRow _chosen;
        CleanupOutcome.Result _result;
        bool _selecting, _due;
        int _format;
        PageBar _bar;

#if TESTS   // the developer copy only: tests and screenshots use it
        /// <summary>The made-up drive's items: nothing of this PC is measured, and none of its apps is named.</summary>
        internal static bool NothingRunningForScreenshots;

        public void ScrollToDev() => Items.ScrollIntoView(_builds.LastOrDefault() ?? _headings[CleanRow.Builds]);
#endif

        public CleanupView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            Figures.Children.Add(_amount);
            Figures.Children.Add(_all);
            Figures.Children.Add(_free);
            Top.Box = _filter;
            _sort = new HeaderSort(Items, (key, down) => Refilter()).Column(NameColumn, "name", false).Column(SizeColumn, "size", true)
                .Column(NoteColumn, "note", false).Column(WhatColumn, "what", false).Column(ActColumn, "action", false).Column(PlaceColumn, "folder", false);
            _sort.Set("size", true);
            _widths = new GridColumns(Items, "clean").Marks(MarkColumn, step: 22).Add(NameColumn, "name", min: 240, least: 180, max: 300, texts: () => Listed(row => row.Also is string also ? row.Name + "    " + also : row.Name), pad: 48)
                .Add(SizeColumn, "size", min: 76, max: 130, texts: () => Listed(row => row.Size), semiBold: true)
                .Add(NoteColumn, "note", min: 70, max: 150, texts: () => Listed(row => row.Note))
                .Add(WhatColumn, "what", min: 200)
                .Add(ActColumn, "action", min: 90, max: 206, texts: () => Listed(row => row.Shield ? row.Act + "    " : row.Act), pad: GridColumns.ButtonPad)
                .Add(PlaceColumn, "folder", min: 120)
                .Fill(WhatColumn, PlaceColumn, NameColumn).GiveWay(WhatColumn, ActColumn, NoteColumn).BarsTo(SizeColumn).Choose(_sort, NameColumn, column => column != PlaceColumn);
            ButtonMenu.Under(ColumnsButton, _widths.Menu);
            ButtonMenu.Under(MarkMenu, MarkChoices);
            _toolSort = new HeaderSort(Tools, (key, down) => ShowTools()).Column(ToolColumn, "name", false).Column(ToolSizeColumn, "size", true)
                .Column(ToolNoteColumn, "note", false).Column(ToolActColumn, "action", false);
            _toolSort.Set("size", true);
            _toolWidths = new GridColumns(Tools, "clean.tools").Add(ToolColumn, "name", min: 130, least: 88, max: 260, texts: () => ToolRows().Select(row => row.ShortName))
                .Add(ToolSizeColumn, "size", min: 76, max: 130, texts: () => ToolRows().Select(row => row.Size), semiBold: true)
                .Add(ToolNoteColumn, "note", min: 70, max: 180, texts: () => ToolRows().Select(row => row.Note))
                .Add(ToolActColumn, "action", min: 100, max: 190, texts: () => ToolRows().Select(row => row.Act), pad: GridColumns.ButtonPad - 8)
                .Fill(ToolColumn).Whole(ToolColumn, 260).GiveWay(ToolNoteColumn, ToolActColumn).BarsTo(ToolSizeColumn);

            _filter.FilterChanged += (s, e) => FilterChanged();
            _filter.LeadsTo(Items, match: row => row is CleanRow { Heading: false });
            Panes.SideChanged += PanesChanged;
            Stack.LowerChanged += PanesChanged;
            Beside.SizeChanged += (s, e) => { if (e.HeightChanged) ShowPicture(); };
            Chosen.SizeChanged += (s, e) => { if (e.WidthChanged) MakeRoom(); };   // (its text has other lines then)
            _drives.Known += () => { if (_result != null) Outcome.ShowDrive(_drives); Later(); };
            Map.Picked += Choose;
            RowOnChart.Follow(Items, row => row is CleanRow item ? Map.BoxOf(item) : -1, Map.Point);
            Map.Left += Unchoose;
            Map.MenuWanted += (row, at) =>
            {
                bool details = _chosen != null;
                Choose(row);
                OpenMenu(Items, row, atMouse: at == null, leave: details, onMap: at);
            };
            Folders.Closed += CloseFolders;
            Folders.RightsWanted += AskForRights;
            Folders.Changed += row => { row.Changed(); Later(); };
            Outcome.Closed += () => { _result = null; ShowSide(); };
            Outcome.RefreshWanted += () => { _result = null; ShowSide(); _main.Rescan(); };
            foreach (var list in new[] { Items, Tools })
            {
                list.ContextMenu = new ContextMenu();   // without one, the event does not come
                list.ContextMenuOpening += Rows_ContextMenuOpening;
                PathCopy.Keys(list, () => list.SelectedItems.Cast<CleanRow>().Select(row => row.Path).Where(path => path != null));
            }
            InitProjects();
            InitLists();
            main.Activated += Main_Activated;
        }

        /// <summary>Stops listening to the window and the scan (the page is being replaced).</summary>
        public bool HoldsWork => _items != null && Everything().Any(row => row.Wanted);

        public void Detach()
        {
            DetachProjects();
            Folders.Stop();
            _main.Activated -= Main_Activated;
        }

        /// <summary>The map and its key take their colors again.</summary>
        public void ThemeChanged()
        {
            Total();
            foreach (var row in Everything().Where(row => row.Lit)) row.Changed();   // (the color-blind mode has more colors of boxes)
            Map.InvalidateVisual();
        }

        internal void ExclusionsChanged()
        {
            _measuredAt = DateTime.MinValue;
            if (!IsVisible) return;
            Measure(force: true);
            FindBuilds(force: true);
        }

        public void Activated()
        {
            if (_items == null && _asked) return;   // Explorer opened the bin directly. Measure other items after the review.
#if TESTS
            if (NothingRunningForScreenshots) { Load(); return; }   // (a picture is taken of the page as it is right after this)
#endif
            // the first time the page is there before what it lists: the click that opened it is answered at once
            if (_items == null) Dispatcher.BeginInvoke(new Action(Load), System.Windows.Threading.DispatcherPriority.Background);
            else Load();
        }

        void Load()
        {
            if (_items == null) Build();
            else if (_format != Format.SizeFormatKey)
                foreach (var row in Everything().Concat(_headings.Values)) row.Changed();
            _format = Format.SizeFormatKey;
            _drives.Forget();
            if ((DateTime.Now - _measuredAt).TotalSeconds > 30) Measure(force: false);
            FindBuilds();
            UpdateLists();
            Later();
        }

        // ---- the row under the title, and its menus

        public PageBar Bar => _bar ??= new PageBar { Start = PlaceBar(), Top = Top };

        public void FillMenu(PageMenu menu)
        {
            Panes.Offer(menu);
            menu.Add(Words.Get("Windows' own tools"), () => Stack.LowerOpen = !Stack.LowerOpen, on: Stack.LowerOpen);
            menu.Add(Words.Get("Cleaning lists"), () => OpenLists(!_listsOpen), on: _listsOpen, tip: Words.Get("Turn on winapp2.ini and winapp3.ini"));
            menu.Line();
            menu.Add(Words.Get("Expand all"), () => FoldAll(false), "IcChevronDown", enabled: _headings.Values.Any(heading => heading.Folded && heading.Under.Count > 0));
            menu.Add(Words.Get("Collapse all"), () => FoldAll(true), "IcChevronUp", enabled: _headings.Values.Any(heading => !heading.Folded));
            menu.Line();
            // (measuring again has its button over the list, and Refresh in this row)
            menu.Add(Words.Get("Action log"), () => _main.ShowView("log"), "IcHistory", tip: Words.Get("File changes made by SpaceTide on this PC"));
            if (!Elevation.IsAdministrator) menu.Add(Words.Get("Restart as administrator…"), AskForRights, "IcShield");
        }

        void AskForRights()
        {
            if (Dialogs.Confirm(_main, Words.Get("Restart as administrator?"),
                    Words.Get("As administrator SpaceTide can measure and clean the folders of Windows too. What is marked now is not marked after the restart.") + "\n\n" +
                    Words.Get("Windows will ask for your permission."), Words.Get("Restart as administrator")))
                _main.RestartAsAdmin();
        }

        void AsAdmin_Click(object sender, RoutedEventArgs e) => AskForRights();

        // ---- the list

        IEnumerable<CleanRow> Everything() => _rows.Concat(_ruled).Concat(_builds);

        IEnumerable<CleanRow> ToolRows() => _rows.Where(row => row.Group == CleanRow.Tools);

        /// <summary>The tools have their own table at the right; without room for it they are the last group of the list.</summary>
        bool ToolsInList => Stack.LowerOpen && !(Panes.SideShown && Stack.LowerShown);

        /// <summary>What the columns are as wide as: of all rows, also those a filter hides or a group has folded, so that they stay where they are.</summary>
        IEnumerable<string> Listed(Func<CleanRow, string> text) =>
            _headings.Values.Concat(Everything()).Where(row => row.Group != CleanRow.Tools || ToolsInList).Take(150).Select(text);

        /// <summary>The names that a row's section is found by: of the heading it is under and of what it is; for a registry entry also that of the list it comes from.</summary>
        static string SectionOf(CleanRow row) => Words.Get(row.Group) + (row.Clean ? "\n" + Words.Get(CleanRow.Done) : "") + (row.Keys ? "\n" + row.Rule.List.Name : "");

        Func<CleanRow, bool> _fits = row => true;   // whether the filter leaves a row in the list

        // A new search opens the matching sections. While looking through the results they fold
        // as usual, without changing how the list was left before the search.
        bool[] _foldsBeforeFilter;

        void FilterChanged()
        {
            if (!string.IsNullOrWhiteSpace(_filter.Text))
            {
                _foldsBeforeFilter ??= Array.ConvertAll(Groups, group => _headings[group].Folded);
                FoldAll(false);
                return;
            }
            if (_foldsBeforeFilter != null)
            {
                for (int i = 0; i < Groups.Length; i++) _headings[Groups[i]].Folded = _foldsBeforeFilter[i];
                _foldsBeforeFilter = null;
            }
            Refilter();
        }

        /// <param name="still">Rows that are listed keep their places.</param>
        void Refilter(bool still = false)
        {
            if (_items == null) return;
            var places = new Dictionary<CleanRow, int>();
            if (still)
                foreach (var row in _shown) places.Add(row, places.Count);
            var filter = _filter.ReadQuery();
            bool filtered = !string.IsNullOrWhiteSpace(_filter.Text);
            _fits = row =>
            {
                if (!filtered) return true;
                string name = filter.ReadsName ? row.Name : "";
                return NameSearch.Matches(new NameSearch.Row
                {
                    Name = name, Text = filter.ReadsText ? name + "\n" + row.What + "\n" + SectionOf(row) : null,
                    Folder = row.Path ?? "", Size = row.Bytes, Modified = row.Folder?.LastChange ?? 0
                }, filter);
            };
            var sections = Everything().ToLookup(row => row.Section);
            var shown = new List<CleanRow>();
            long most = 0;
            int fitting = 0, counted = 0;
            foreach (string group in Groups)
            {
                // (what is typed finds the tools here too, so that nothing on the page is said not to be there; their table stays as it is)
                bool twice = group == CleanRow.Tools && !ToolsInList;
                if (twice && !(filtered && Stack.LowerOpen)) continue;
                var all = sections[group];
                var rows = filtered ? all.Where(_fits).ToList() : all.ToList();
                counted += all.Count();
                fitting += rows.Count;
                var heading = _headings[group];
                heading.Under = rows;
                if (rows.Count == 0 && (filtered || group != CleanRow.Builds)) continue;
                heading.Aside = group == CleanRow.Builds ? _source == null ? null : string.Format(Words.Get("in {0}"), SourceName) :
                    ToolList.Count(rows.Count, "item", "items");
                shown.Add(heading);
                foreach (var row in twice && rows.Count > 0 ? all : rows) most = Math.Max(most, row.Bytes);
                if (heading.Folded) continue;
                var sorted = Sorted(rows, _sort);
                shown.AddRange(still ? sorted.OrderBy(row => places.TryGetValue(row, out int place) ? place : int.MaxValue) : sorted);
            }
            bool changed = !shown.SequenceEqual(_shown);
            foreach (var row in shown.Where(row => row.Most != most))
            {
                row.Most = most;
                if (!changed) row.Changed();
            }
            _shown = shown.ToArray();
            if (changed) Relist(Items, _shown);
            Empty.Show(filtered && shown.Count == 0, filter.Problem);
            Filtered.Say(fitting, counted, _filter.PatternNotice);
            Filtered.Show(_filter.Clear, (filtered ? ActiveFilterBar.Typed(_filter.Text.Trim()) : null, _filter.Clear, null));
            Total();
            _widths.ContentChanged();
            ShowTools();
        }

        void ShowTools()
        {
            if (ToolsInList || !Stack.LowerOpen) return;
            var tools = ToolRows().ToList();
            // (those that a filter has in the list as well have one bar in both)
            long most = _shown.FirstOrDefault(row => row.Group == CleanRow.Tools)?.Most ?? (tools.Count == 0 ? 0 : tools.Max(row => row.Bytes));
            foreach (var row in tools.Where(row => row.Most != most))
            {
                row.Most = most;
                row.Changed();
            }
            var sorted = Sorted(tools, _toolSort).ToArray();
            if (Tools.ItemsSource is not IEnumerable<CleanRow> now || !now.SequenceEqual(sorted)) Relist(Tools, sorted);
            _toolWidths.ContentChanged();
        }

        /// <summary>
        /// Other rows in a list, or in another order: what is selected stays selected.  A few that come or go do so in place:
        /// for a list that is new as a whole every row in sight is made again.
        /// </summary>
        void Relist(ListView list, CleanRow[] rows)
        {
            var selected = list.SelectedItems.Cast<CleanRow>().ToArray();
            _selecting = true;
            if (list.ItemsSource is not ObservableCollection<CleanRow> now || !ComeAndGo(now, rows))
            {
                list.ItemsSource = new ObservableCollection<CleanRow>(rows);
                foreach (var row in selected)
                    if (Array.IndexOf(rows, row) >= 0)
                        if (list.SelectionMode == SelectionMode.Single) list.SelectedItem = row;
                        else list.SelectedItems.Add(row);
            }
            _selecting = false;
        }

        static bool ComeAndGo(ObservableCollection<CleanRow> now, CleanRow[] rows)
        {
            const int few = 3000;   // (each is told by itself; those out of sight cost next to nothing)
            if (Math.Abs(now.Count - rows.Length) > few) return false;
            var wanted = new HashSet<CleanRow>(rows);
            var stay = now.Where(wanted.Contains).ToList();
            var there = new HashSet<CleanRow>(stay);
            if (now.Count - stay.Count + rows.Length - stay.Count > few || !rows.Where(there.Contains).SequenceEqual(stay)) return false;
            for (int i = now.Count - 1; i >= 0; i--)
                if (!there.Contains(now[i])) now.RemoveAt(i);
            for (int i = 0; i < rows.Length; i++)
                if (!there.Contains(rows[i])) now.Insert(i, rows[i]);
            return true;
        }

        static IEnumerable<CleanRow> Sorted(List<CleanRow> rows, HeaderSort sort)
        {
            int way = sort.Descending ? -1 : 1;
            var names = Organizer.LogicalComparer.Instance;
            // (each row's text is read once; the numbers come first, and equal ones stand by name)
            var keys = rows.Select(row => (Row: row, Number: sort.Key == "size" ? row.Bytes : 0,
                Text: (sort.Key switch { "note" => row.Note, "what" => row.What, "action" => row.Act, "folder" => row.Path, _ => null }) ?? "", row.Name)).ToList();
            keys.Sort((a, b) =>
            {
                int compared = a.Number.CompareTo(b.Number);
                if (compared == 0) compared = names.Compare(a.Text, b.Text);
                return compared != 0 ? way * compared : sort.Key == "name" ? way * names.Compare(a.Name, b.Name) : names.Compare(a.Name, b.Name);
            });
            return keys.Select(key => key.Row);
        }

        // Once for all that changes in one go: sizes come in one after the other while the items are measured.
        void Later()
        {
            if (_due) return;
            _due = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _due = false;
                // (while they are measured the rows keep their places, so that nothing jumps about under the mouse)
                if (_measuring && _shown.Length > 0) Total();
                else Refilter();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // ---- what is suggested, can be cleaned and is marked

        /// <summary>What the groups of the list add up to: also what is to be reviewed first, needs rights, or waits for an app to be closed.</summary>
        static bool Counts(CleanRow row) => row.Group != CleanRow.Tools && row.Bytes > 0;

        IEnumerable<CleanupItem> SafeNow() => _rows.Where(row => row.Suggested && row.CanMark).Select(row => row.Item);

        /// <summary>The numbers of the page, from its rows.</summary>
        void Total()
        {
            if (_items == null) return;
            // Count once, including marks that are waiting on an app or permissions.
            long suggested = 0, can = 0, bytes = 0, more = 0;
            int marked = 0;
            bool wanted = false;
            foreach (var row in Everything())
            {
                if (row.Suggested && row.CanMark) suggested += row.Bytes;
                if (Counts(row)) can += row.Bytes;
                if (row.HasBox && row.NeedsRights) more += row.Bytes;
                if (!row.Wanted) continue;
                wanted = true;
                if (row.Marked == false) continue;
                marked++;
                bytes += row.MarkedBytes;
            }
            can -= Twice(Counts);
            more -= Twice(row => row.HasBox && row.NeedsRights);
            bytes -= Twice(row => row.Wanted && row.Marked != false);
            // A heading counts only its matching rows, also while new measurements come in.
            foreach (var heading in _headings.Values)
            {
                heading.CountMarks();
                heading.Sum = heading.Under.Count == 0 ? -1 : SumOf(heading.Under);
                heading.Changed();
            }
            ClearMarks.IsEnabled = wanted;
            Found.Text = _measuring ? _queued ? Words.Get("Measurement queued") : string.Format(Words.Get("Measuring… {0}"), Format.Bytes(suggested)) :
                string.Format(Words.Get("{0} suggested"), Format.Bytes(suggested));
            Spent.Show(_measuring ? null : _took);
            CanBe.Text = Panes.SideShown || can == suggested ? "" : string.Format(Words.Get("{0} can be cleaned here"), Format.Bytes(can));
            MarkSuggested.IsEnabled = suggested > 0;
            AsAdmin.Visibility = more > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (more > 0)
            {
                AsAdmin.Content = string.Format(Words.Get("{0} more as administrator"), Format.Bytes(more));
                AsAdmin.ToolTip = Words.Get("Run SpaceTide as administrator to include the items marked Needs administrator.");
            }

            ShowStrip(marked, bytes, onlyKeys: marked > 0 && bytes == 0 && Everything().All(row => row.Marked == false || row.Keys));
            if (Panes.SideShown) ShowFigures(suggested, can, marked, bytes);
        }

        void ShowStrip(int marked, long bytes, bool onlyKeys)
        {
            // marked, but in use by a running app: say so, or the sum looks smaller than expected for no reason
            var waiting = Waiting();
            var apps = waiting.Select(row => row.Item.BlockingName).Distinct().ToArray();
            var wait = apps.Length == 0 ? null : new Fact(Format.Bytes(SumOf(waiting)), apps.Length == 1 ? string.Format(Words.Get("Once {0} is closed"), apps[0]) :
                string.Format(Words.Get("Once {0} are closed"), string.Format(Words.Get("{0} and {1}"), string.Join(", ", apps.Take(apps.Length - 1)), apps.Last())));
            if (marked == 0) Marked.Say(Words.Get("Nothing marked"), wait);
            else Marked.Show(ItemSymbol.Sign("IcBroom", "DangerText"), string.Format(Words.Get(marked == 1 ? "1 item marked" : "{0} items marked"), marked.ToString("N0")),
                Words.Get(onlyKeys ? "Registry entries, saved to a backup first" : "Deleted permanently, not moved to the Recycle Bin"), onlyKeys ? null : new Fact(Format.Bytes(bytes), Words.Get("Frees")), wait);
            Clean.IsEnabled = marked > 0 && !_measuring;
            Clean.Content = marked == 0 ? Words.Get("Clean marked items…") : marked == 1 ? Words.Get("Clean 1 marked item…") :
                string.Format(Words.Get("Clean {0} marked items…"), marked.ToString("N0"));
        }

        /// <summary>Marked, but an app that uses them is running.</summary>
        List<CleanRow> Waiting() => _rows.Concat(_ruled).Where(row => row.Wanted && row.Blocked && row.HasBox && !row.NeedsRights).ToList();

        void ShowFigures(long suggested, long can, int marked, long bytes)
        {
            bool marks = marked > 0, unknown = _measuring && can == 0;
            _amount.Caption = Words.Get(marks ? "Marked" : "Suggested");
            if (marks) _amount.Show(Format.Bytes(bytes), ToolList.Count(marked, "item", "items"), "Success");
            else if (unknown) _amount.Show(Format.Unknown, Words.Get("not measured yet"));
            else _amount.Show(Format.Bytes(suggested), Words.Get("safe to delete now"), suggested > 0 ? "Success" : "Text");
            _all.Visibility = marks || _measuring || can != suggested ? Visibility.Visible : Visibility.Collapsed;   // (the same number twice says nothing)
            _all.Show(unknown ? Format.Unknown : Format.Bytes(can), can == suggested ? "" : Words.Get("including items to review") + "|");   // (whole or not at all)
            _all.Picture.Meter(can > 0 ? (marks ? bytes : suggested) / (double)can : 0, V.Res("SuccessFill"));

            // the drive most of it is on; the Recycle Bin holds files of every drive, and is left out here
            var most = Everything().Where(row => row.Path != null && (marks ? row.Marked != false : row.Suggested && row.CanMark))
                .GroupBy(row => char.ToUpperInvariant(row.Path[0])).Select(on => (on.First().Path, Bytes: SumOf(on.ToList(), marks)))
                .OrderByDescending(on => on.Bytes).FirstOrDefault();
            var drive = _drives.Of(most.Path ?? Environment.SystemDirectory);
            _free.Visibility = drive == null ? Visibility.Collapsed : Visibility.Visible;
            if (drive != null)
            {
                _free.Caption = string.Format(Words.Get("Free on {0} after"), DriveRoom.Short(drive));
                var (after, before) = Format.Apart(drive.FreeBytes + most.Bytes, drive.FreeBytes);
                _free.Show(after, string.Format(Words.Get("{0} free now"), before));
                _free.Picture.FreeRoom(drive.FreeBytes, most.Bytes);
            }
            MapKey.Say(Words.Get(can > 0 ? "Click a box to see what it is" : _queued ? "Measurement queued" : _measuring ? "Measuring cleanup items" : "Nothing to clean right now"), can == 0 ? 0 : 2);
            if (can > 0) MapKey.Add(CleanMap.Key(), Words.Get(marks ? "Marked" : "Suggested"), 0);
            Map.Show(Everything().Where(Counts), marks, _fits);
        }

        // ---- marking

        void Mark(IEnumerable<CleanRow> rows, bool on)
        {
            foreach (var row in rows)
            {
                row.Mark(on);
                if (Folders.Row == row) Folders.MarksChanged();
            }
            Later();
        }

        void Box_Click(object sender, RoutedEventArgs e) => Toggle((CleanRow)((FrameworkElement)sender).DataContext);

        /// <summary>Marks a row, or takes its mark off; one of several that are selected stands for all of them.</summary>
        void Toggle(CleanRow row)
        {
            if (row.Heading) { MarkSection(row, !row.FullyMarked); return; }
            bool on = row.Marked != true;
            Mark(Items.SelectedItems.Contains(row) ? Items.SelectedItems.Cast<CleanRow>().Where(other => !other.Heading && other.CanMark).ToList() : new List<CleanRow> { row }, on);
        }

        /// <summary>Marks what is listed under a heading, or clears all marks there.  It says so when rules of a list are left out.</summary>
        void MarkSection(CleanRow heading, bool on)
        {
            Mark(on ? heading.Under.Where(row => row.WithSection).ToList() : heading.Under, on);
            var left = heading.Under.Where(row => on && row.CanMark && row.Marked == false).ToList();
            int expert = left.Count(row => row.Rule?.List == WinappStore.Three);
            if (left.Count > expert) _main.Toast(ToolList.Say(left.Count - expert, "1 rule was left unmarked: it has a warning or may contain sign-ins or settings. You can still mark it yourself.",
                "{0} rules were left unmarked: they have a warning or may contain sign-ins or settings. You can still mark them yourself."));
            else if (expert > 0) _main.Toast(Words.Get("Rules of winapp3.ini are marked one by one."));
        }

        // (what waits for an app to be closed is marked too: the strip says so)
        IEnumerable<CleanRow> SuggestedRows() => _rows.Where(row => row.Suggested && row.HasBox && !row.NeedsRights);

        void MarkSuggested_Click(object sender, RoutedEventArgs e) => Mark(SuggestedRows().ToList(), true);

        void ClearMarks_Click(object sender, RoutedEventArgs e) => Mark(Everything().ToList(), false);

        ContextMenu MarkChoices()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            void Offer(string text, IEnumerable<CleanRow> rows)
            {
                var some = rows.Where(row => row.CanMark).ToList();
                items.Add(text, () => Mark(rows.ToList(), true), keys: some.Count > 0 ? Format.Bytes(some.Sum(row => row.Bytes)) : null, enabled: some.Count > 0);
            }
            Offer(Words.Get("Suggested"), SuggestedRows());
            Offer(Words.Get("Build folders unused for 3+ months"), _builds.Where(row => row.Old));
            items.Line();
            items.Add(Words.Get("Clear marks"), () => Mark(Everything().ToList(), false), enabled: Everything().Any(row => row.Wanted));
            return menu;
        }

        // ---- the mouse, the keys and the menu of a row

        void Items_Click(object sender, MouseButtonEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.None && e.OriginalSource is DependencyObject hit && ItemsControl.ContainerFromElement(Items, hit) is ListViewItem { Content: CleanRow { Heading: true } heading })
                Fold(heading, !heading.Folded);
        }

        void Fold(CleanRow heading, bool folded)
        {
            heading.Folded = folded;
            Refilter();
        }

        void FoldAll(bool folded)
        {
            foreach (var heading in _headings.Values) heading.Folded = folded;
            Refilter();
        }

        void Rows_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.DoubleClicked((ListView)sender, e) is CleanRow { Heading: false } row) Act(row);
        }

        void Rows_KeyDown(object sender, KeyEventArgs e)
        {
            var list = (ListView)sender;
            if (list.SelectedItem is not CleanRow row || Keyboard.Modifiers != ModifierKeys.None) return;
            if (row.Heading && e.Key == Key.Space && row.HasBox) { if (row.CanMark) Toggle(row); }
            else if (row.Heading)
            {
                var key = Reading.Along(e.Key);
                if (key is not (Key.Left or Key.Right or Key.Enter or Key.Space)) return;
                bool fold = key == Key.Left || !row.Folded && key is Key.Enter or Key.Space;
                if (fold != row.Folded) Fold(row, fold);
            }
            else if (e.Key == Key.Space) { if (row.CanMark) Toggle(row); }
            else if (e.Key is Key.Enter or Key.Delete)
            {
                if (e.Held()) { }
                else if (list.SelectedItems.Count == 1) Act(row);
                else if (list.SelectedItems.Cast<CleanRow>().Where(other => !other.Heading && !other.Measuring && other.CanMark && other.Part?.Files != 0).ToList() is { Count: > 0 } some) _ = Run(some);
                else _main.Toast(Words.Get("Nothing to clean right now"));
            }
            else if (e.Key == Key.Escape && _chosen != null) CloseChosen_Click(null, null);
            else return;
            e.Handled = true;
        }

        void Act_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is CleanRow row) Act(row);
        }

        public bool CanRefresh => !_measuring;
        public string RefreshTip => Words.Get("Measure again") + " (F5)";

        public void Refresh()
        {
            Measure(force: true);
            FindBuilds(force: true);
        }

        // Back from closing an app: what waited for it can be cleaned now.
        async void Main_Activated(object sender, EventArgs e)
        {
            var blocked = IsVisible ? _rows.Concat(_ruled).Where(row => row.Blocked).ToArray() : Array.Empty<CleanRow>();
            if (blocked.Length == 0 || _measuring) return;
            var still = await Task.Run(() =>
            {
                // (an app is asked for once, however many rows wait for it)
                var known = new Dictionary<string, bool>();
                return Array.ConvertAll(blocked, row => known.TryGetValue(row.Item.BlockingName, out bool runs) ? runs : known[row.Item.BlockingName] = InUse(row));
            });
            for (int i = 0; i < blocked.Length; i++)
                if (!still[i])
                {
                    blocked[i].Blocked = false;
                    blocked[i].Changed();
                }
            if (Array.IndexOf(still, false) >= 0) Later();
        }

        void Rows_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var list = (ListView)sender;
            if (!ToolList.PickRowAt(list, e) || list.SelectedItem is not CleanRow row) { e.Handled = true; return; }
            list.ContextMenu = row.Heading ? SectionMenu(row) : RowMenu(list, row);
        }

        /// <summary>What can be done with all that is listed under a heading.</summary>
        ContextMenu SectionMenu(CleanRow heading)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            bool boxes = heading.Under.Any(row => row.HasBox);
            if (boxes)
            {
                items.Add(Words.Get("Mark all in this section"), () => MarkSection(heading, true), "IcCheck", enabled: heading.CanMark && !heading.FullyMarked, keys: heading.FullyMarked ? null : "Space",
                    tip: heading.Group == WinappStore.Three.Name ? Words.Get("Rules of winapp3.ini are marked one by one.") : null);
                items.Add(Words.Get("Clear marks in this section"), () => MarkSection(heading, false), "IcClose", enabled: heading.Under.Any(row => row.Wanted), keys: heading.FullyMarked ? "Space" : null);
                items.Line();
            }
            items.Add(Words.Get(heading.Folded ? "Expand" : "Collapse"), () => Fold(heading, !heading.Folded), heading.Folded ? "IcChevronDown" : "IcChevronUp", enabled: heading.Under.Count > 0);
            items.Add(Words.Get("Expand all"), () => FoldAll(false), "IcChevronDown", enabled: _headings.Values.Any(other => other.Folded && other.Under.Count > 0));
            items.Add(Words.Get("Collapse all"), () => FoldAll(true), "IcChevronUp", enabled: _headings.Values.Any(other => !other.Folded));
            return menu;
        }

        void OpenMenu(ListView list, CleanRow row, bool atMouse, bool leave = false, Point? onMap = null)
        {
            if (list.SelectedItem != row) return;
            var menu = list.ContextMenu = RowMenu(list, row);
            if (leave)   // (on the map, where the wheel turned back does it too)
            {
                var back = new MenuItem { Header = Words.Get("Close details"), Icon = V.Icon("IcZoomOut", 14, V.Res("Text2")) };
                back.Click += (s, e) => Unchoose();
                menu.Items.Insert(0, new Separator());
                menu.Items.Insert(0, back);
            }
            menu.PlacementTarget = list;
            menu.Placement = atMouse ? System.Windows.Controls.Primitives.PlacementMode.MousePoint : System.Windows.Controls.Primitives.PlacementMode.Center;
            if (onMap != null) ChartKeys.Place(menu, Map, onMap);
            menu.IsOpen = true;
        }

        /// <summary>What can be done with a row, its own action first; with several, what can be done with all of them.</summary>
        ContextMenu RowMenu(ListView list, CleanRow row)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            var rows = list.SelectedItems.Cast<CleanRow>().Where(other => !other.Heading).ToList();
            var boxes = rows.Where(other => other.CanMark).ToList();
            if (rows.Count == 1 && row.Act != null) items.Add(row.Act, () => Act(row), enabled: row.CanAct, tip: row.ActTip).FontWeight = FontWeights.SemiBold;
            if (boxes.Count > 0) items.Add(Words.Get("Marked"), () => Mark(boxes, boxes.Any(other => other.Marked != true)), on: boxes.All(other => other.Marked == true), keys: "Space");
            if (rows.Count == 1 && row.Rule != null) items.Add(Words.Get("Show the rule"), () => ShowRule(row), "IcList");
            var paths = rows.SelectMany(PathsOf).ToList();
            if (paths.Count == 0) return menu;
            items.Line();
            if (rows.Count == 1)
            {
                if (InTree(row) >= 0) items.Add(Words.Get("Show in Disk usage"), () => ShowInExplore(row), "IcTreemap");
                ItemMenu.AddOpening(items, _main, row.Path, true);
                items.Line();
            }
            PathCopy.Add(menu, this, () => paths, paths.Count > 1 ? Words.Get("Copy paths") : null);
            if (paths.Count > 1) return menu;
            items.Line();
            items.Add(Words.Get("Properties"), () => Actions.ShowProperties(row.Path), "IcInfo");
            return menu;
        }

        static IEnumerable<string> PathsOf(CleanRow row) =>
            row.Folder != null ? new[] { row.Path } : row.Item.Folders.Select(path => path.TrimEnd('\\'));
    }
}
