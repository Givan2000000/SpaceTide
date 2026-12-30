#if TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    internal partial class CommanderView
    {
        internal Task RenderSteps { get; private set; } = Task.CompletedTask;

        /// <summary>The page for a picture, step by step with "|" between: "1=folder" (that panel shows it), "tab=folder" (one more in the
        /// panel in use), "use:2", "layout:h1(1,1)", "add", "pick:3" or "pick:name", "filter:text", "columns", "details", "hidden", "pins:folder;folder",
        /// "pin-menu:2" (the right-click menu of that pin) and "pin-more" (what the line has no room for), both with the cross of the line,
        /// "search:words" and "in:Drive" (or Folder, Pc), "guide" (the Search guide), "places" (the menu of its locations), "scans" (what the arrow beside Refresh offers),
        /// "carry:1>.9,.5" (that panel, or 1.2 its second tab, held over that place of the room) and "drop" (let go there),
        /// "times=folder" (how long the panel in use takes to open it, twenty times, into the file of SPACETIDE_TIMES).</summary>
        public void PrepareForRender(string action) => RenderSteps = Prepare(action);

        async Task Prepare(string action)
        {
            foreach (string step in (action ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string told = step.Substring(step.IndexOfAny(new[] { ':', '=' }) + 1);
                if (int.TryParse(step.Split('=')[0], out int panel) && step.Contains("=")) _shown[panel - 1].Open(told.Length == 0 ? null : told);
                else if (step.StartsWith("tab=")) _active.Add(told);
                else if (step.StartsWith("times=")) await Time(told);
                else if (step.StartsWith("use:")) Use(_shown[int.Parse(told) - 1]);
                else if (step.StartsWith("layout:")) Lay(told);
                else if (step.StartsWith("pins:"))   // (these are pinned, with ";" between)
                {
                    Settings.Current.Pinned.Clear();
                    Settings.Current.Pinned.AddRange(told.Split(';'));
                    Pinned.Fill();
                }
                else if (step.StartsWith("pin-"))
                {
                    int at = step == "pin-more" ? -1 : int.Parse(told) - 1;
                    var menu = at < 0 ? Pinned.MoreForTest : Pinned.MenuForTest(Pins.All[at]);
                    menu.PlacementTarget = at < 0 ? Pinned.RestForTest : Pinned.PinsForTest[at];
                    menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                    menu.IsOpen = true;
                    Pinned.HideForTest.Visibility = Visibility.Visible;
                }
                else if (step == "add") AddPanel(_active);
                else if (step.StartsWith("carry:"))
                {
                    var (what, to) = (told.Split('>')[0].Split('.'), told.Split('>')[1].Split(',').Select(share => double.Parse(share, System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                    if (!Room.CarriesForTest) CarryForTest(_shown[int.Parse(what[0]) - 1], what.Length > 1 ? int.Parse(what[1]) - 1 : -1);
                    Room.CarryForTest(new Point(Room.ActualWidth * to[0], Room.ActualHeight * to[1]));
                    await Task.Delay(500);
                }
                else if (step == "drop") Room.DropForTest(true);
                else if (step.StartsWith("filter:")) { _active.Filter(true); _active.FilterForTest(told); }
                else if (step.StartsWith("search:"))
                {
                    _active.Search(true);
                    _active.SearchField.Text = told;
                }
                else if (step.StartsWith("in:")) _active.PlaceForTest = (SearchPlace)Enum.Parse(typeof(SearchPlace), told);
                else if (step == "guide") _main.ToggleSearchGuide();
                else if (step.StartsWith("pick:")) _active.PickForTest(told);
                else if (step == "large") LargeLook = true;
                else if (step == "columns") _active.ColumnsOpen = true;
                else if (step.StartsWith("mark:")) MarkForTest(_shown[int.Parse(told) - 1]);
                else if (step.StartsWith("view:")) _active.View = (PanelView)int.Parse(told);
                else if (step.StartsWith("key:"))
                {
                    _active.ToList();
                    _main.PressForTest((System.Windows.Input.Key)Enum.Parse(typeof(System.Windows.Input.Key), told), default);
                }
                else if (step.StartsWith("drop:"))   // (what is picked, dropped on that panel)
                {
                    var on = _shown[int.Parse(told) - 1];
                    DropMark.Choose(_main, _active.PickedPaths(), _active.PickedFolders, on.Folder, FilePanel.NameOf(on.Folder), DragDropEffects.Copy | DragDropEffects.Move, _ => { });
                }
                else if (step.StartsWith("label:"))   // (label:4,5,note: color, sign and note of what is picked)
                {
                    var parts = told.Split(new[] { ',' }, 3);
                    Labels.Set(_active.PickedPaths(), mark => (mark.Color, mark.Sign, mark.Note) = (int.Parse(parts[0]), int.Parse(parts[1]), parts[2]));
                }
                else if (step.StartsWith("play"))   // (play:900: the sound or film picked, as long as told)
                {
                    await Task.Delay(400);
                    var plays = _look.StagedForTest as Player;
                    plays.Turn();
                    await Task.Delay(int.Parse(told));
                    plays.Turn();
                }
                else if (step == "menu")
                {
                    var menu = MenuOf(_active);
                    menu.PlacementTarget = _active;
                    menu.IsOpen = true;
                }
                else if (step == "scans") ButtonMenu.Toggle((Button)_active.Steps.Children[4], ButtonMenu.MenuOf(_active.Steps.Children[4]));
                else if (step == "places") _active.ChoosePlace();
                else if (step.StartsWith("login:")) ServerFolder.Login(told.Split(',')[0], new SignIn { Password = told.Split(',')[1] });
                else if (step.StartsWith("ftp:")) ServerDialog.Ask(_main, told.Length == 0 ? null : told, _ => { });
                else if (step.StartsWith("server-key:")) ServerDialog.Trusted(_main, "example.com", new NewServerException("SHA256:mVPwvezndPv/ARoIadVY98vAC0g+P/5633yTC4d/wXE", told == "changed"));
                else if (step == "compare") { Compare(); await Task.Delay(400); }
                else if (step == "check")   // (its contents read, and what is said of it)
                {
                    _main.GetView<CompareView>(CompareView.Page).Lines.CheckBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    await Task.Delay(700);
                }
                else if (step.StartsWith("comparing:"))   // (in the middle of it, with the tasks open: comparing:900, into a picture of its own)
                {
                    Compare();
                    await Task.Delay(int.Parse(told));
                    await _main.PictureOfTasks();
                }
                else if (step == "others") PickOthers();
                else if (step == "tree") _active.TreeOpen = true;
                else if (step == "details") Looks.SideOpen = true;
                else if (step == "hidden") _active.ShowHidden(true);
                else if (step == "inks") foreach (var one in _shown) { one.Tab.Inks = true; one.Relist(); }
                else if (step == "no-bars") foreach (var one in _shown) { one.Tab.Bars = false; one.Relist(); }
                else if (step == "counts") foreach (var one in _shown) { one.Tab.Counts = true; one.CountsChanged(); }
                await Settled();
            }
            await Settled();
        }

        async Task Time(string folder)
        {
            var took = new List<double>();
            for (int i = 0; i < 20; i++)
            {
                _active.Open(null);
                await Settled();
                var watch = Stopwatch.StartNew();
                _active.Open(folder);
                // (listed, laid out and drawn)
                do await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                while (_active.Busy);
                took.Add(watch.Elapsed.TotalMilliseconds);
            }
            var read = Enumerable.Range(0, 20).Select(i =>
            {
                var watch = Stopwatch.StartNew();
                var all = new FolderContents(folder, default);
                double listed = watch.Elapsed.TotalMilliseconds;
                all.Order("name", false, default);
                return (Listed: listed, Ordered: watch.Elapsed.TotalMilliseconds - listed);
            }).ToArray();
            static double Middle(IEnumerable<double> all) => all.OrderBy(x => x).ElementAt(10);
            File.AppendAllText(Environment.GetEnvironmentVariable("SPACETIDE_TIMES"), FormattableString.Invariant(
                $"{_active.NamesForTest.Length} items: open {Middle(took):F1} ms (first {took[0]:F1}, longest {took.Max():F1}); reading {Middle(read.Select(x => x.Listed)):F1}, ordering {Middle(read.Select(x => x.Ordered)):F1}; memory {GC.GetTotalMemory(false) >> 20} MB\r\n"));
        }

        internal FilePanel[] PanelsForTest => _shown;
        /// <summary>Taken hold of by its dots, or in the middle of a tab.</summary>
        internal void CarryForTest(FilePanel panel, int tab = -1)
        {
            var held = tab < 0 ? panel.Grip : panel.TabForTest(tab);
            Carry(panel, tab, held.TranslatePoint(new Point(held.ActualWidth / 2, held.ActualHeight / 2), panel));
        }
        internal void PressPanel(FilePanel panel) => Use(panel);
        internal void KeepForTest() => Remember();
        internal void MarkForTest(FilePanel panel) => Mark(panel);
        internal (Button Swap, Button Same, Button Compare) SeveralForTest => (_swap, _same, _compare);
        internal Button PanelCountForTest => _selection;
        internal ContextMenu StepMenuForTest(FilePanel panel, FolderColumns.Step step, FolderColumns.Column column) => OfStep(panel, step, column);
        internal System.Windows.Controls.ContextMenu LayoutsForTest => LayoutMenu();
        internal void SaveSetForTest() => SaveSet();
        internal FilePanel OtherForTest => Other;
        internal void PreviousForTest(FilePanel panel) => Use(panel);
        internal UIElement LookForTest => _look?.StagedForTest;

        /// <summary>Every list on show is read and drawn.</summary>
        internal async Task Settled()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                if (clock.ElapsedMilliseconds > 60000)
                    throw new InvalidOperationException("Not settled within a minute: " + string.Join("; ", _shown.Select(panel => panel.Folder + " " + panel.BusyWith)) + "; details " + _look?.BusyWith + "; large " + (LargeLook ? _large.BusyWith : ""));
                // (what was begun while the window had nothing to do goes on only then, too: it is not held up by asking all the time)
                await Task.Delay(10);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
            while (_shown.Any(panel => panel.Busy) || _look?.BusyForTest == true || LargeLook && _large.BusyForTest);
            await Task.Delay(60);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        }
    }
}

namespace Spacetide.UI.Controls
{
    internal partial class PanelRoom
    {
        Action<Point> _follows;
        internal bool CarriesForTest => _carried != null;
        internal string SaysForTest => _hand.IsVisible ? string.Join("|", ((System.Windows.Controls.StackPanel)_hand.Child).Children.OfType<System.Windows.Controls.TextBlock>().Where(text => text.IsVisible).Select(text => text.Text)) : "";
        internal void CarryForTest(Point to) => _follows(to);
        internal void DropForTest(bool lands) => _carried(lands ? _at : (Point?)null);

        /// <summary>Where the panels are shown to come to, the one carried first; none while nothing is.</summary>
        internal Rect[] AheadForTest => !_ahead.IsVisible ? new Rect[0] : _ahead.Children.OfType<System.Windows.Controls.Border>().Where(frame => frame.IsVisible && GetZIndex(frame) >= 0)
            .OrderByDescending(GetZIndex).Select(frame => new Rect(System.Windows.Controls.Canvas.GetLeft(frame), System.Windows.Controls.Canvas.GetTop(frame),
                (double)frame.GetAnimationBaseValue(WidthProperty), (double)frame.GetAnimationBaseValue(HeightProperty))).ToArray();
    }

    internal partial class FilePanel
    {
        internal bool Busy => _reading != null || _later.IsEnabled || _counting != null;

        internal string BusyWith => (_reading != null ? "reads " : "") + (_later.IsEnabled ? "waits " + _later.Interval.TotalMilliseconds : "") + (_counting != null ? "counts" : "");
        internal string[] NamesForTest => _all == null ? null : _shown.Select(at => _all.Name(at)).ToArray();
        internal string SaidForTest => Status.Text + "|" + SizeNow.Text + "|" + (HiddenNow.IsVisible ? (string)HiddenNow.Content : "");
        internal void FilterForTest(string text) => _names.Text = text;
        internal void PickAllForTest() => PickAll();
        internal SearchBox FilterBox { get { Filter(true); return _names; } }
        internal System.Windows.Controls.ListView LongForTest(string[] names, long[] sizes)
        {
            _reading?.Cancel();
            (_all, _order, _problem) = (new Views.FolderContents(@"X:\Made up", names, sizes), null, false);
            Choose();
            List(-1, -1, new int[0], false, null);
            return Files;
        }
        internal FrameworkElement ListForTest => Files;
        internal double ScrolledForTest { get => GridColumns.ScrollOf(Files).VerticalOffset; set => GridColumns.ScrollOf(Files).ScrollToVerticalOffset(value); }
        internal FrameworkElement TabForTest(int at) => Strip[at];
        internal int RowsMade => Files.ItemsSource is LazyRows<PanelRow> rows ? Enumerable.Range(0, rows.Count).Count(at => rows.Made(at) != null) : 0;
        internal FrameworkElement RowForTest(string name) => (FrameworkElement)Files.ItemContainerGenerator.ContainerFromIndex(Array.FindIndex(_shown, at => _all.Name(at) == name));
        internal void ShowForTest(string name)
        {
            Files.ScrollIntoView(Files.Items[Array.FindIndex(_shown, at => _all.Name(at) == name)]);
            UpdateLayout();
        }

        internal int ColumnsForTest => ((System.Windows.Controls.GridView)Files.View).Columns.Count;
        internal string TypeForTest(string name) => new PanelRow(_all, _all.Find(name), 0, Tab).Type;
        internal void SortForTest(string key)
        {
            _sort.Set(key, key != "name");
            Sort(key, key != "name");
        }

        /// <summary>So many from the top, or those with these names (a "/" between).  The keyboard is on the first.</summary>
        internal void PickForTest(string what)
        {
            var names = int.TryParse(what, out int count) ? null : what.Split('/');
            var places = Enumerable.Range(0, _shown.Length).Where(place => names == null ? place < count : names.Contains(_all.Name(_shown[place]), StringComparer.OrdinalIgnoreCase)).ToArray();
            Files.SelectedIndex = places.Length > 0 ? places[0] : -1;
            Files.Pick(places);
        }
    }
}
#endif
