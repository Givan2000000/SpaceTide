#if TESTS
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
using Spacetide.Core.Duplicates;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetDlgItemInt(IntPtr dialog, int item, uint value, bool signed);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool PostMessageW(IntPtr dialog, int message, IntPtr w, IntPtr l);

        // Exercise the real Windows color picker, including cancellation. Only interact with this window's own popup.
        void PickColor(Button add, uint? color)
        {
            var owner = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            bool answered = false;
            var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(40) };
            timer.Tick += (s, e) =>
            {
                IntPtr dialog = GetWindow(owner, 6);   // GW_ENABLEDPOPUP
                if (dialog == IntPtr.Zero || dialog == owner || GetWindow(dialog, 4) != owner) return;
                timer.Stop();
                // The Red, Green and Blue edits of the expanded CHOOSECOLOR dialog.
                bool ready = !color.HasValue || SetDlgItemInt(dialog, 706, color.Value >> 16 & 255, false) &&
                    SetDlgItemInt(dialog, 707, color.Value >> 8 & 255, false) && SetDlgItemInt(dialog, 708, color.Value & 255, false);
                answered = PostMessageW(dialog, 0x111, (IntPtr)(ready && color.HasValue ? 1 : 2), IntPtr.Zero) && ready;
            };
            timer.Start();
            try { add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            finally { timer.Stop(); }
            if (!answered) throw new InvalidOperationException("Could not answer the color picker.");
        }

        /// <summary>
        /// Settings: its sections in the list beside the page, one on show at a time, and the search over all of them.
        /// A search finds a setting by its name, its sentence, a choice of its, the heading of its card, the name of
        /// its section or another word people use for it - every word, capitals or not, and under a fold without the
        /// fold being opened - and leaves out every other row and every card and section without one, with one line
        /// between two rows that stay; the list says how many each section has.  When nothing has the words as
        /// typed, what a letter or two off would find is shown, and the page says so.  The words are marked where
        /// they were found.  The search holds when the page is built again, and an empty box shows the section that
        /// was on show.  Then every setting added with the sections, each doing what it says, and Restore defaults.
        /// </summary>
        async Task CheckSettings(string dir)
        {
            // Searching and clearing must restore every label, including the space left on each drive.
            // Compare the same reading twice. The alert checks below explicitly switch back to live drives.
            var drives = HomeView.FakeDrives;
            try
            {
                HomeView.FakeDrives ??= await Task.Run(ScanSet.LocalDrives);
                await CheckSettingsPage(dir);
            }
            finally { HomeView.FakeDrives = drives; }
        }

        async Task CheckSettingsPage(string dir)
        {
            ShowView("settings");
            var settings = (SettingsView)GetView("settings");
            // Start the tour with all theme choices available. Both Classic layouts are checked below.
            if (Settings.Current.Theme != ThemeMode.Dark || Settings.Current.ClassicLayout)
            {
                bool compact = Settings.Current.UseClassicLayout;
                Settings.Current.ClassicLayout = false;
                Settings.Current.Theme = ThemeMode.Dark;
                Theme.Apply(ThemeMode.Dark);
                if (compact) ApplyLayout(redraw: false);
                Recolor();
                settings.Refresh();
            }
            var box = settings.SearchField;
            string[] keys = settings.CategoryKeys.ToArray();
            var page = settings.Scroller;   // the cards, without the list of sections beside them
            // every text that shows; the rows (their names are the texts set to this size); the lines between rows
            HashSet<string> Says() => new HashSet<string>(Descendants<TextBlock>(page).Where(t => t.IsVisible).Select(t => t.Text).Concat(settings.HeadTexts));
            int Rows() => Descendants<TextBlock>(page).Count(t => t.IsVisible && t.ReadLocalValue(TextBlock.FontSizeProperty) is double size && size == 13.5);
            int Lines() => Descendants<Border>(page).Count(b => b.IsVisible && b.Height == 1);
            int Cards() => Descendants<Border>(page).Count(b => b.IsVisible && ReferenceEquals(b.Style, V.StyleOf("Card")));
            // the same of the picture of what the settings change
            HashSet<string> Pictured() => new HashSet<string>(settings.ShownPreview == null ? new string[0] : Descendants<TextBlock>(settings.ShownPreview).Where(t => t.IsVisible).Select(t => t.Text));
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            async Task<HashSet<string>> Typed(string text)
            {
                box.Text = text;
                await Idle();
                return Says();
            }
            async Task<HashSet<string>> Open(string key)
            {
                settings.ShowCategory(key);
                await Idle();
                return Says();
            }
            RadioButton Nav(string key) => Descendants<RadioButton>(settings).Single(r =>
                AutomationProperties.GetAutomationId(r) == "settings-section-" + key);
            // how many settings the list beside the page says a section has while the page is searched
            int Found(string key)
            {
                string status = AutomationProperties.GetItemStatus(Nav(key));
                return string.IsNullOrEmpty(status) ? -1 : int.Parse(status.Split(' ')[0]);
            }
            // the frame every section shares, wide and narrow; empty when nothing is wrong with it
            async Task<string> CheckLayout()
            {
                var wrong = new List<string>();
                double widthBefore = settings.Width;
                foreach (double width in new[] { double.NaN, 820 })
                {
                    settings.Width = width;
                    settings.HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
                    Rect Place(FrameworkElement part) => part.TransformToAncestor(settings).TransformBounds(new Rect(part.RenderSize));
                    (double Left, double Top, double Width, double Right, double Column) first = default;
                    foreach (string key in keys)
                    {
                        void Wrong(string what) => wrong.Add($"{key}{(double.IsNaN(width) ? "" : ", narrow")}: {what}");
                        await Open(key);
                        page.UpdateLayout();
                        bool beside = settings.Room.ColumnDefinitions[1].ActualWidth > 0;
                        // The preview shares the space left after navigation and zoom, in the page's units.
                        if (beside != (double.IsNaN(width) && settings.Room.ActualWidth >= SettingsView.PreviewBeside))
                            Wrong("the picture is not where this width has it");
                        var cards = Descendants<Border>(page).Where(b => b.IsVisible && ReferenceEquals(b.Style, V.StyleOf("Card"))).Select(Place).ToList();
                        if (cards.Any(c => Math.Abs(c.Left - cards[0].Left) > 0.5 || Math.Abs(c.Width - cards[0].Width) > 0.5)) Wrong("cards beside each other");
                        if (key == "transfers" && !Settings.Current.UseClassicLayout &&
                            page.ExtentHeight > cards.Last().Bottom - Place(page).Top + page.VerticalOffset + 1)
                            Wrong("the page scrolls past the last section");
                        var places = (Math.Round(cards[0].Left), Math.Round(cards[0].Top), Math.Round(cards[0].Width), Math.Round(Place(page).Right), Math.Round(settings.Room.ColumnDefinitions[0].ActualWidth));
                        if (first == default) first = places;
                        else if (first != places) Wrong($"columns {places} instead of {first}");
                        if (Descendants<ScrollViewer>(page).Any(s => s != page && s.IsVisible && s.ComputedVerticalScrollBarVisibility == Visibility.Visible)) Wrong("a scroll bar inside a card");
                        var preview = settings.ShownPreview;
                        if (preview == null || !preview.IsVisible || preview.ActualHeight < 50 || preview.ActualWidth < 200) { Wrong("no picture of what it changes"); continue; }
                        var setting = Descendants<Control>(preview).FirstOrDefault(c => (c.IsHitTestVisible || c.Focusable && c.IsTabStop && !Untabbed(c)) && c is ButtonBase or TextBox or ComboBox or Slider or ListBox && !Equals(AutomationProperties.GetName(c), Words.Get("Play")));
                        if (setting != null) Wrong("a setting in the picture: " + setting);
                        if (Descendants<ScrollViewer>(preview).Any()) Wrong("the picture scrolls");
                        var at = Place(preview);
                        double end = beside ? settings.ActualHeight : Place(page).Top;
                        if (at.Bottom > end + 0.5) Wrong($"the picture is cut ({at.Bottom:0} of {end:0})");
                        page.ScrollToEnd();
                        await Idle();
                        if (Place(preview) != at) Wrong("the picture scrolls away");
                    }
                    bool Untabbed(DependencyObject part)
                    {
                        for (; part != null && part != settings; part = VisualTreeHelper.GetParent(part))
                            if (System.Windows.Input.KeyboardNavigation.GetTabNavigation(part) == System.Windows.Input.KeyboardNavigationMode.None) return true;
                        return false;
                    }
                }
                settings.Width = widthBefore;
                settings.HorizontalAlignment = HorizontalAlignment.Stretch;
                // it answers to a change, and nothing of it is left once the page is
                async Task Answers(string key, string choose, Func<bool> shown)
                {
                    await Open(key);
                    if (shown()) wrong.Add($"{key}: shows “{choose}” before it is chosen");
                    var before = Mode(choose).GroupName;
                    var was = Descendants<RadioButton>(page).Single(b => b.GroupName == before && b.IsChecked == true);
                    Mode(choose).IsChecked = true;
                    await Idle();
                    if (!shown()) wrong.Add($"{key}: does not show “{choose}”");
                    string name = was.Content as string ?? was.Tag as string;
                    Mode(name).IsChecked = true;
                    await Idle();
                }
                await Answers("general", Settings.TasksChoices.Single(item => item.Value == 1).Label,
                    () => Settings.Current.TasksAtOnce == 1 && Pictured().Contains("Waiting"));
                var tray = Descendants<TextBlock>(settings.ShownPreview).Single(t => t.Text == "System tray and alerts");
                var frame = ((DockPanel)((DockPanel)tray.Parent).Parent).Children.OfType<Border>().Single();
                if (frame.Child.Clip is not RectangleGeometry clip || clip.Rect != new Rect(frame.Child.RenderSize) ||
                    clip.RadiusX != Math.Max(0, frame.CornerRadius.TopLeft - frame.BorderThickness.Left))
                    wrong.Add("general: the tray can cover the frame corners");
                await Answers("sizes", "Logical", () => Pictured().Contains("Logical size"));
                await Answers("layout", "At the side", () => Descendants<TextBlock>(settings.ShownPreview).First(t => t.Text == "Disk usage").TranslatePoint(new Point(), settings.ShownPreview).Y >
                    Descendants<TextBlock>(settings.ShownPreview).First(t => t.Text == "Overview").TranslatePoint(new Point(), settings.ShownPreview).Y + 5);
                await Answers("schedule", "Daily", () => !Pictured().Contains("Off"));
                await Open("motion");
                if (Moving.InSight == 0) wrong.Add("motion: nothing moves in it");
                // A preview can fit while its last sample is cut off inside it. Check the
                // actual progress bars and the drawing area, including the layout changes.
                double heightBefore = settings.Height;
                foreach (int height in new[] { 493, 560, 635, 753, 790 })
                {
                    settings.Height = height;
                    await Idle();
                    var preview = settings.ShownPreview;
                    var bars = Descendants<ProgressBar>(preview).Where(b => b.IsVisible && AutomationProperties.GetName(b) == "Progress bar preview").ToArray();
                    if (bars.Length != 2 || bars.Any(b => b.ActualHeight <= 0 || b.TranslatePoint(new Point(0, b.ActualHeight), settings).Y > settings.ActualHeight))
                        wrong.Add($"motion at {height}: a task is cut off");
                    var route = Descendants<Controls.RoutePicture>(preview).Single();
                    if (settings.Room.ColumnDefinitions[1].ActualWidth > 0 && (route.ActualHeight < 140 || route.ActualWidth + 30 < preview.ActualWidth))
                        wrong.Add($"motion at {height}: the moving chart only fills {route.RenderSize} of {preview.RenderSize}");
                }
                // In a short window the section named by a result may be beyond the end of the list.
                await Open("data");
                settings.Height = 420;
                await Idle();
                if (!V.InSight(Nav("data"))) wrong.Add("the selected section was lost on resize");
                await Open("general");
                if (!V.InSight(Nav("general"))) wrong.Add("the first section did not come back into view");
                await Typed("scheduled scans");
                if (Found("changes") < 1 || Found("schedule") < 1 || !V.InSight(Nav("changes")) || !V.InSight(Nav("schedule")))
                    wrong.Add("a matching section is out of view");
                await Open("data");
                if (!V.InSight(Nav("data"))) wrong.Add("the section opened from search is out of view");
                var list = V.Above<ScrollViewer>(Nav("data"));
                list.ScrollToTop();
                await Idle();
                if (!V.InSight(Nav("general"))) wrong.Add("the list cannot scroll away from the selected section");
                settings.Height = heightBefore;
                await Idle();
                ShowView("home");
                await Idle();
                if (settings.ShownPreview != null) wrong.Add("the picture is kept while the page is not on show");
                int left = Moving.InSight;
                ShowView("settings");
                await Idle();
                if (left > 0) wrong.Add(left + " still move while the page is not on show");
                return string.Join("; ", wrong);
            }
            // three paths of the open scan, one in another: added, taken off by a cross and by Clear list, and put back
            async Task<string> CheckIgnoreList()
            {
                var wrong = new List<string>();
                var rules = Settings.Current.Exclusions;
                var scan = AppState.I.Tree.FullIndex;
                var tops = scan.Children(scan.Root).Where(n => scan.IsDir(n) && scan.Files[n] > 0).Take(2).ToArray();
                var paths = new[] { scan.GetPath(tops[0]), scan.GetPath(tops[1]), scan.GetPath(scan.Children(tops[0]).First(scan.IsDir)) };
                await Open("ignore");
                ListBox List() => Descendants<ListBox>(page).Single(l => AutomationProperties.GetName(l) == "Ignored paths");
                string[] Listed() => List().Items.Cast<object>().Select(item => item.ToString()).ToArray();
                Button[] Offered(string name) => Descendants<Button>(page).Where(b => b.IsVisible && (Equals(b.Content, name) || AutomationProperties.GetName(b) == name)).ToArray();
                void Press(string name) => Offered(name).Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                async Task Expect(string when, params string[] expected)
                {
                    for (int i = 0; i < 40; i++)   // (the numbers are read off this thread)
                    {
                        await Task.Delay(25);
                        await Idle();
                        if (expected.Length == 0 || Descendants<TextBlock>(List()).Any(t => t.Text == Format.Bytes(scan.MetricOf(scan.FindByPath(expected[0]))))) break;
                    }
                    if (!Listed().SequenceEqual(expected)) wrong.Add($"{when}: {string.Join(" | ", Listed())}");
                    var says = Says();
                    foreach (string path in expected)
                        if (!says.Contains(ToolList.Count(scan.Files[scan.FindByPath(path)], "file", "files"))) wrong.Add($"{when}: no count of files");
                    long left = expected.Where(p => !expected.Any(o => o != p && p.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase))).Sum(p => scan.MetricOf(scan.FindByPath(p)));
                    if (!Pictured().Contains(Format.Bytes(left))) wrong.Add($"{when}: the picture does not say {Format.Bytes(left)}");
                    if (says.Contains(Words.Get("No ignored paths")) != (expected.Length == 0)) wrong.Add(when + ": the empty list");
                }
                foreach (string path in paths)
                {
                    Descendants<TextBox>(page).Single(b => AutomationProperties.GetName(b) == "Full file or folder path").Text = path;
                    Press("Add path");
                    await Idle();
                }
                await Expect("added", paths);
                double height = settings.Height;
                settings.Height = 320;   // (so that the page scrolls)
                await Idle();
                Descendants<ListBoxItem>(List()).First().RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -120) { RoutedEvent = PreviewMouseWheelEvent });
                await Idle();
                if (page.VerticalOffset == 0) wrong.Add("the wheel over the list does not scroll the page");
                page.ScrollToEnd();
                await Idle();
                if (Offered("Clear list").Single().TranslatePoint(new Point(), page).Y < 0) wrong.Add("the line with Undo and Clear list scrolls away with the list");
                settings.Height = height;
                if (Offered("Undo").Length > 0) wrong.Add("Undo before anything was taken off");
                Descendants<Button>(List()).ElementAt(1).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Expect("one taken off", paths[0], paths[2]);
                Press("Clear list");
                await Expect("all taken off");
                await Open("scanning");   // (another section: the page is still open)
                await Open("ignore");
                if (!Says().Contains(string.Format(Words.Get("{0} removed"), "2 paths"))) wrong.Add("no Undo in the page after Clear list");
                Press("Undo");
                await Expect("the list put back", paths[0], paths[2]);
                Press("Undo");
                await Expect("the first put back, where it was", paths);
                if (Offered("Undo").Length > 0) wrong.Add("Undo with nothing left to put back");
                Press("Clear list");
                await Expect("cleared again");
                ShowView("home");
                await Idle();
                ShowView("settings");
                await Idle();
                if (Offered("Undo").Length > 0) wrong.Add("Undo after the page was left");
                // a long list: a part of it, the rest when asked for, and the page's own scroll bar for all of it
                SetExclusions(new IgnoredPaths(Enumerable.Range(1, 300).Select(i => @"C:\SpaceTide sample\" + i)));
                await Open("general");
                await Open("ignore");
                if (Listed().Length != 100) wrong.Add($"{Listed().Length} rows of a long list");
                Press("200 more");
                await Idle();
                if (Listed().Length != 300 || Offered("200 more").Length > 0) wrong.Add($"{Listed().Length} rows after the button for more");
                if (Descendants<ScrollViewer>(page).Any(s => s != page && s.IsVisible && s.ComputedVerticalScrollBarVisibility == Visibility.Visible)) wrong.Add("the long list has a scroll bar of its own");
                // Clicking the cross on a different row must not bring the selection back into view.
                var list = List();
                list.SelectedIndex = 0;
                var kept = list.SelectedItem.ToString();
                var removed = list.Items[70].ToString();
                var cross = Offered("Remove " + removed).Single();
                cross.BringIntoView();
                await Idle();
                if (!cross.Focus()) wrong.Add("the cross did not take focus");
                await Idle();
                double offset = page.VerticalOffset;
                cross.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle();
                if (offset <= 0 || Math.Abs(page.VerticalOffset - offset) >= 1 ||
                    list.SelectedItem?.ToString() != kept || Listed().Contains(removed) || list.Items.Count != 299)
                    wrong.Add($"the cross should keep the selection and scroll position ({offset} to {page.VerticalOffset})");

                // Delete still continues on the following row.
                list.SelectedIndex = 70;
                var next = list.Items[71].ToString();
                var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(70);
                row.Focus();
                await Idle();
                row.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(row), Environment.TickCount, Key.Delete)
                    { RoutedEvent = Keyboard.KeyDownEvent });
                await Idle();
                if (list.SelectedItem?.ToString() != next || list.ItemContainerGenerator.ContainerFromIndex(70) is not ListBoxItem { IsKeyboardFocused: true })
                    wrong.Add("Delete did not move the keyboard to the next ignored path");
                SetExclusions(rules);
                await Idle();
                return string.Join("; ", wrong);
            }
            RadioButton Moves(string name) => Descendants<RadioButton>(page).Single(b => b.GroupName == "settings-movement" && b.Content as string == name);
            // a choice in a row of words, or one shown as what it looks like
            RadioButton Mode(string name) => Descendants<RadioButton>(page).Single(b => b.IsVisible && (b.Content as string == name || b.Tag as string == name));
            // (one that two sections have, such as the tray for the schedule: the one that shows)
            CheckBox Toggle(string name)
            {
                var boxes = Descendants<CheckBox>(page).Where(c => (AutomationProperties.GetLabeledBy(c) as TextBlock)?.Text == name).ToList();
                return boxes.Count == 1 ? boxes[0] : boxes.Single(c => c.IsVisible);
            }
            Button Named(string name) => Descendants<Button>(page).Single(b => b.IsVisible && AutomationProperties.GetName(b) == name);
            const string reset = "Restore defaults";

            // the keyboard in the search box makes the other sections ready, and takes nothing off the page
            async Task<bool> ReadyForSearch()
            {
                var before = Settings.Current.Schedule;
                Settings.Current.Schedule = new ScanSchedule { Kind = ScheduleKind.Every };
                await Open("schedule");   // (a section that is made anew each time while a schedule is on)
                int rows = Rows();
                settings.SearchField.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, 0, null, settings.SearchField) { RoutedEvent = System.Windows.Input.Keyboard.GotKeyboardFocusEvent });
                for (int i = 0; i < 10; i++) await Idle();
                bool kept = rows > 0 && Rows() == rows;
                Settings.Current.Schedule = before;
                return kept && settings.SectionsReady >= 8;
            }

            // Count the treemap's cards even when the preceding page left a different chart on screen.
            // The preview checks below switch through every chart.
            await Typed("");
            settings.EditChart(ChartKind.Treemap);
            await Idle();
            // every section in turn, picked in the list: its own cards and no other's, and the list says which is on show
            var seen = new Dictionary<string, HashSet<string>>();
            var seenRows = new Dictionary<string, int>();
            var tour = new List<string>();
            int allCards = 0;
            bool sectionsOk = keys.Length == 17;
            foreach (var key in keys)
            {
                Nav(key).IsChecked = true;
                await Idle();
                seen[key] = Says();
                int rows = Rows(), cards = Cards();
                allCards += cards;
                seenRows[key] = rows;
                tour.Add($"{key} {rows} rows on {cards} cards");
                sectionsOk &= rows > 0 && cards > 0 && keys.All(k => Nav(k).IsChecked == (k == key) && Nav(k).IsEnabled && Found(k) == -1);
            }
            var wrong = new List<string>();   // what is missing from a section, or in one it does not belong to
            bool Has(string key, params string[] texts) => Among(key, texts.Where(t => !seen[key].Contains(t)), "lacks");
            bool Lacks(string key, params string[] texts) => Among(key, texts.Where(seen[key].Contains), "has");
            bool Among(string key, IEnumerable<string> texts, string what)
            {
                foreach (string text in texts) wrong.Add($"{key} {what} “{text}”");
                return !wrong.Any(w => w.StartsWith(key + " " + what, StringComparison.Ordinal));
            }
            sectionsOk &= allCards == 48 &&
                Has("changes", "Size over time", "Chart", "Scheduled scans", "Scan automatically", "Scan history") &&
                Has("commander", "File manager", "Panels", "New panels", "New panels open", "Folders", "This PC", "Layout", "Columns", "Dragging between panels", "Preview", "Folder columns", "Files and folders", "Show hidden items", "Color by file type", "Size bars", "Count folder sizes", "Filter while typing", "Keys") &&
                Lacks("commander", "Auto verify") &&
                Has("keyboard", "Keyboard", "Keys", "Function keys at the bottom", "All keys and commands") && Lacks("general", "Function keys at the bottom", "Auto verify", "Copy and move in File Explorer") &&
                Has("explorer", "File Explorer", "Copy / Move", "Copy and move in File Explorer", "Review before pasting", "Copies at once in File Explorer",
                    "Copy window", "Copy window in File Explorer", "Progress bar in File Explorer", "Keep the copy window open", "Use this window in SpaceTide too",
                    "Right-click menu", "SpaceTide… in the right-click menu") && Lacks("explorer", "Auto verify") &&
                Has("transfers", "Copy / Move", "Performance", "Files copied at once", "Checking copies", "Verify moves between drives", "Auto verify") &&
                Lacks("transfers", "Copy and move in File Explorer", "Review before pasting") &&
                Has("ignore", "Ignore list", "Files and folders", "Ignored paths", "Add path", "No ignored paths") &&
                Has("general", "General", "Language and region", "Display language", "Regional format", "Startup", "Background work", "Disk space alerts", "Reset", "Save and reopen scans", "Tasks at once",
                    "Show tray icon", "Keep running in the system tray", "Show alerts", "Low space warning", "When a drive fills up quickly", "Drives to watch", "Example", reset) &&
                Lacks("general", "Light or dark", "Chart", "Units", "Chart to customize") &&
                Has("theme", "Choose a theme", "Where your theme’s colors are used", "Light or dark", "Dark theme", "Change this theme", "Accent color", "Selected items", "Buttons", "Corners", "Icons", "Icon theme",
                    "Symbols before names", "Folder colors", "Page icon colors", "Rows of a list", "Size bars", "Bar color", "Row height") && Lacks("theme", "Zoom", "Animations") &&
                Has("text", "Interface size", "Zoom", "Font", "Sharpness", "Text in the window", "Text on charts") &&
                Has("layout", "Classic layout", "Page names", "Simple view", "Divider size", "Memory use", "Notes above lists") &&
                    Lacks("layout", "Width of the page list", "Light or dark", "Save and reopen scans", "Units") &&
                Has("motion", "Movement", "Animations", "Moving charts", "Task animation", "Progress bars") && Lacks("motion", "Zoom") &&
                Has("explore", "Chart", "Folder list", "Default sorting for Disk usage", "Maintain sorting in Disk usage", "Filters", "Hide empty folders", "Hidden folders", "Compare bars with", "Bold large folders",
                    "Drive details", "Show free space", "Show unaccounted space", "Show hard links") && Lacks("explore", "Chart to customize") &&
                Has("charts", "Charts in Disk usage", "Customize a chart", "Page", "Chart shortcuts", "Chart to customize", "Colors", "Single colors", "Treemap brightness") &&
                Lacks("charts", "Chart", "Chart position", "Chart labels", "Chart colors", "Hidden folders") &&
                Has("scanning", "Speed", "How drives are scanned", "Scan priority", "Refreshing results", "Advanced scan options") && Lacks("scanning", "Frequency") &&
                Has("schedule", "Frequency", "Disk space alerts", "Settings") && Lacks("schedule", "How drives are scanned") &&
                Has("sizes", "File sizes", "Sizes", "Units", "Size unit", "Decimal places", "File dates", "Last change", "Paths", "Paths on hover") && Lacks("sizes", "Entries per page") &&
                Has("data", "Scan history", "Stored on this PC", "Record every scan", "Remember recent searches", "Recent searches", "Action log and Undo", "Copies", "Moves", "Keep Undo history for moves", "Transfer history", "Undo history");

            await Open("explorer");
            // File Explorer paste: one switch, and while it is on, how a paste goes
            bool pasting = ExplorerPaste.Enabled(ExplorerPaste.Status);
            var pasteChoices = Descendants<RadioButton>(page).Where(b => b.IsVisible && b.GroupName == "settings-explorer-paste").ToList();
            sectionsOk &= Has("explorer", "Copy and move in File Explorer") && !Descendants<Controls.Picker>(page).Any(p => p.IsVisible &&
                p.Choices.Any(c => Equals(c.Content, Words.Get("Paste with File Explorer")))) &&
                (pasting ? pasteChoices.Select(c => c.Content).SequenceEqual(new[] { Words.Get("Ask each time"), Words.Get("Always use SpaceTide") }) &&
                    pasteChoices.Count(c => c.IsChecked == true) == 1
                : pasteChoices.Count == 0);
            string frame = await CheckLayout(), ignoring = await CheckIgnoreList();
            bool madeAhead = await ReadyForSearch();
            var whole = await Open("general");
            int wholeRows = Rows(), wholeCards = Cards();
            var language = Descendants<Controls.Picker>(page).Single(p => p.IsVisible &&
                p.Choices.Any(c => Equals(c.Content, Words.Get("Use Windows display language"))));
            sectionsOk &= language.Choices.Count == Words.Languages.Length + 1 &&
                Words.Languages.All(l => language.Choices.Any(c => Equals(c.Content, l.Label)));
            // Another language than the one shown offers Restart now beside the choice; the shown one does not.
            Button LanguageRestart() => Descendants<Button>(page).Single(b =>
                AutomationProperties.GetAutomationId(b) == "settings-language-restart");
            bool restartOffer = LanguageRestart().Visibility != Visibility.Visible;
            language.Choices.Single(c => Equals(c.Content, "Español")).IsChecked = true;
            sectionsOk &= Settings.Current.DisplayLanguage == "es";
            restartOffer &= Words.Code == "es" || LanguageRestart().Visibility == Visibility.Visible &&
                Equals(LanguageRestart().Content, Words.Get("Restart now"));
            language.Choices.Single(c => Equals(c.Content, Words.Get("Use Windows display language"))).IsChecked = true;
            sectionsOk &= Settings.Current.DisplayLanguage == "";
            restartOffer &= (LanguageRestart().Visibility == Visibility.Visible) == (Words.Resolve("",
                System.Globalization.CultureInfo.CurrentUICulture, System.Globalization.CultureInfo.InstalledUICulture) != Words.Code);
            box.Focus();
            var choice = await Typed("treemap");
            int treemapRows = Rows();
            bool byChoice = choice.Contains("Charts") && choice.Contains("Customize a chart") &&
                            choice.Contains("Chart to customize") && !choice.Contains("Interface size") && !choice.Contains("Scanning") &&
                            choice.Contains("Color by") && choice.Contains("Colors") && choice.Contains("Single colors") && choice.Contains("Shading and light") && choice.Contains("What it shows") && choice.Contains("Shared color presets") && choice.Contains("Treemap gradient") &&
                            choice.Contains("Treemap gradient strength") && choice.Contains("Treemap free space") && choice.Contains("Treemap unaccounted space") &&
                            choice.Contains("Treemap legend") &&
                            choice.Contains("Treemap light direction") && choice.Contains("Treemap brightness") && choice.Contains("Treemap tile height") &&
                            choice.Contains("Treemap inner tile height") && choice.Contains("Treemap grid") && choice.Contains("Treemap selection outline") &&
                            choice.Contains("Treemap lighting defaults") && !choice.Contains("Classic treemap") && !choice.Contains("Use classic treemap") &&
                            !choice.Contains(reset) && choice.Contains("Treemap folder names") && treemapRows == 19 && Cards() == 4 && Lines() == treemapRows - 4 &&
                            choice.Contains("Chart") && Found("explore") == 1 && Found("charts") == 18 &&
                            keys.All(k => Nav(k).IsEnabled == (k == "charts" || k == "explore") && Nav(k).IsChecked != true);
            // the cards were built again for the search: the box is the one typed in, and typing goes on in it
            bool sameBox = box.IsVisible && ReferenceEquals(PageBox, box) && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(this), box);
            var presetResult = await Typed("Icicle presets");
            bool sharedPresetSearch = presetResult.Contains("Shared color presets") &&
                presetResult.Any(t => t.Contains("for any chart")) &&
                presetResult.Contains("1 setting matches.") && presetResult.Contains("1 setting") && Found("charts") == 1;
            var folded = await Typed("scan priority");
            bool underFold = folded.Contains("Scan priority") && !folded.Contains("How drives are scanned") && !folded.Contains("Advanced scan options") &&
                             Rows() == 1 && Cards() == 1 && Lines() == 0 && Found("scanning") == 1;
            folded = await Typed("hide files by age");
            underFold &= folded.Contains("Hide files by age") && !folded.Contains("More filters") && Rows() == 1 && Found("explore") == 1;
            var heading = await Typed("background work");   // the heading of a card: all of its rows
            bool byHeading = heading.Contains("Tasks at once") && heading.Contains("Keep running in the system tray") && !heading.Contains("Save and reopen scans") &&
                             Cards() == 1 && Rows() >= 2 && Lines() == Rows() - 1;
            var portable = await Typed("portable");
            bool portableResults = portable.Contains("Portable preferences") && portable.Contains("Import scan history") &&
                portable.Contains("Open History and data") && Found("data") == 2 && Rows() == 2 && Cards() == 1 && Lines() == 1;
            var section = await Typed("motion");   // the entire section, and a setting elsewhere that speaks of it
            bool bySection = portableResults && section.Contains("Moving charts") && section.Contains("Progress bars") && !section.Contains("Zoom") &&
                             Found("motion") == seenRows["motion"] && Lines() == Rows() - Cards();
            section = await Typed("appearance");   // carried between PCs with the other preferences
            bySection &= section.Contains("Portable preferences") && Found("data") == 1;
            var two = await Typed("FOLDERS  Read");   // two words, both needed, capitals or not
            bool twoWords = two.Contains("Folders read at once") && !two.Contains("Hidden folders") && !two.Contains("Always start as administrator");
            await Typed("a");
            page.ScrollToEnd();
            await Idle();
            double down = page.VerticalOffset;
            await Typed("an");   // other results: their first ones show
            bySection &= down > 0 && page.VerticalOffset == 0;
            var iconsFound = await Typed("icon pack");
            bySection &= iconsFound.Contains("Icon theme") && iconsFound.Contains("Outline") && iconsFound.Contains("Pixel") && Rows() == 1;
            var other = await Typed("night mode");   // a word people use that the page does not
            bool synonyms = other.Contains("Light or dark") && Rows() == 1;
            other = await Typed("open folder context menu");
            synonyms &= other.Contains("SpaceTide… in the right-click menu") && !other.Contains("Copy and move in File Explorer");
            other = await Typed("restore teracopy");
            synonyms &= other.Contains("Copy and move in File Explorer") && Rows() == 1;
            other = await Typed("colour");   // the British spelling
            synonyms &= other.Contains("Colors") && other.Contains("Single colors") &&
                other.Contains("Page") && other.Contains("Chart to customize");
            var typo = await Typed("Animatoins");   // two letters the wrong way round
            bool nearly = typo.Contains("Animations") && typo.Any(t => t.StartsWith("Nothing matches “Animatoins” exactly.", StringComparison.Ordinal)) &&
                          typo.Contains("Progress bar in File Explorer") && Found("explorer") == 1 &&
                          Found("motion") + Found("explorer") == Rows();
            typo = await Typed("shedule");   // a letter left out
            nearly &= typo.Contains("Frequency") && typo.Contains("Scheduled scans");
            var button = await Typed("restore default");   // the row with the button
            bool byButton = button.Contains("Restore default settings") && button.Contains(reset) && !button.Contains("No settings match “restore default”");
            const string emoji = "\U0001F680";
            var emojiResults = await Typed(emoji);
            bool emojiSearch = emojiResults.Contains($"No settings match “{emoji}”") && Rows() == 0;
            var nothing = await Typed("zzzz");
            bool noneFound = nothing.Contains("No settings match “zzzz”") && nothing.Contains("Check the spelling, or try one of these:") &&
                             !nothing.Contains(reset) && Rows() == 0 && Cards() == 0 && keys.All(k => !Nav(k).IsEnabled);
            Descendants<Button>(page).Single(b => b.IsVisible && b.Content as string == Words.Get("Zoom")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // a word to try
            await Idle();
            noneFound &= box.Text == "Zoom" && Says().Contains("Zoom") && !Says().Contains("No settings match “Zoom”") && Nav("text").IsEnabled;
            var theme = await Typed("theme");
            await Task.Delay(300);   // the page has faded in
            await Capture(Path.Combine(dir, "settings-search.png"));
            int themes = Rows(), themeCards = Cards();
            // the words found are marked, and the text is still what it was
            TextBlock AboutOf(string title)
            {
                var name = Descendants<TextBlock>(page).Single(t => t.IsVisible && t.Text == title && t.ReadLocalValue(TextBlock.FontSizeProperty) is double size && size == 13.5);
                return (TextBlock)((Panel)name.Parent).Children[1];
            }
            string[] MarkedIn(TextBlock t) => t.Inlines.OfType<System.Windows.Documents.Run>().Where(r => r.Background != null).Select(r => r.Text).ToArray();
            const string progressAndButtons = "For progress bars and main buttons.";
            var accentAbout = AboutOf("Accent color");
            bool marked = MarkedIn(Descendants<TextBlock>(page).First(t => t.IsVisible && t.Text == "Dark theme")).SequenceEqual(new[] { "theme" }) &&
                MarkedIn(accentAbout).Length == 0 && accentAbout.Text == progressAndButtons;
            settings.Refresh();   // as a setting changed on another page builds this one again
            await Idle();
            bool held = box.Text == "theme" && theme.Contains("Light or dark") && theme.Contains("Colors") &&
                theme.Contains("Copy window in File Explorer") && theme.Contains("File Explorer") && theme.Contains("Choose a theme") &&
                theme.Contains("Charts") && theme.Contains("Portable preferences") && theme.SetEquals(Says()) &&
                Rows() == themes && Cards() == themeCards && Lines() == themes - themeCards;
            ShowView("home");   // another page and back: the search is still in the box, as on the other pages
            ShowView("settings");
            await Idle();
            held &= box.Text == "theme" && ReferenceEquals(PageBox, box) &&
                theme.SetEquals(Says()) && Rows() == themes && Cards() == themeCards && Lines() == themes - themeCards;
            // The profile path itself is searchable in the Data folder row.
            bool pathMatch = App.DataDir.IndexOf("theme", StringComparison.OrdinalIgnoreCase) >= 0;
            bool listed = Found("explorer") == 1 && Found("theme") >= 1 && Found("charts") >= 1 && Found("data") == (pathMatch ? 2 : 1) && theme.Contains("Data folder") == pathMatch &&
                keys.Sum(k => Math.Max(0, Found(k))) == themes &&
                keys.All(k => Nav(k).IsEnabled == Found(k) > 0);
            Nav("charts").IsChecked = true;   // that section's part of the results comes up; the search stays
            await Idle();
            listed &= box.Text == "theme" && Rows() == themes;
            accentAbout = AboutOf("Accent color");
            await Typed("main PROGRESS");   // other words: the same text marked again, the earlier mark gone
            bool unmarked = ReferenceEquals(AboutOf("Accent color"), accentAbout) && MarkedIn(accentAbout).SequenceEqual(new[] { "progress", "main" }) &&
                accentAbout.Text == progressAndButtons;
            await Typed("highlight custom");   // found by other words for it: nothing to mark there, and the marks before are gone
            unmarked &= ReferenceEquals(AboutOf("Accent color"), accentAbout) && MarkedIn(accentAbout).Length == 0 && accentAbout.Text == progressAndButtons;
            // a first letter that finds most settings: the sections that fill the window come with it, the others once
            // that is on screen; the box emptied before then, none of them comes onto the section on show
            await Typed("");
            box.Text = "e";
            UpdateLayout();
            int firstScreen = Rows();
            await Idle();
            int allFound = Rows();
            bool inTurn = firstScreen >= 12 && firstScreen < allFound && keys.Sum(k => Found(k)) == allFound;
            box.Text = "";
            box.Text = "e";
            box.Text = "";
            await Idle();
            inTurn &= Rows() == wholeRows && Cards() == wholeCards;
            box.Text = "e";
            box.Text = "record every scan";
            UpdateLayout();
            bool interrupted = Says().Contains("Record every scan") && Found("data") > 0;
            await Typed("th");
            // The preceding query fits on one screen. WPF can still have that extent
            // until layout runs, and scrolling itself queues a layout command. The last setting found is scrolled
            // into view rather than the page's end: a card found can end in a long list (the history of changes).
            page.UpdateLayout();
            var lastTitle = Descendants<TextBlock>(page).LastOrDefault(t => t.IsVisible &&
                t.ReadLocalValue(TextBlock.FontSizeProperty) is double titleSize && titleSize == 13.5);
            lastTitle?.BringIntoView();
            page.UpdateLayout();
            await Idle();
            double searchOffset = page.VerticalOffset, searchEnd = page.ScrollableHeight;
            double lastY = lastTitle?.TranslatePoint(new Point(), page).Y ?? -1;
            bool scrolled = searchOffset > 0 && lastY >= 0 && lastY + lastTitle.ActualHeight <= page.ViewportHeight + 1;   // (a pixel of a scaled screen)
            var missedMarks = new List<string>();
            var visibleMarks = new List<string>();
            foreach (var title in Descendants<TextBlock>(page).Where(t => t.IsVisible &&
                         t.ReadLocalValue(TextBlock.FontSizeProperty) is double size && size == 13.5))
            {
                double y = title.TranslatePoint(new Point(), page).Y;
                if (y < 0 || y + title.ActualHeight > page.ViewportHeight + 1) continue;
                foreach (var label in ((Panel)title.Parent).Children.OfType<TextBlock>())
                {
                    var expected = SettingsSearch.Marks(label.Text, new[] { "th" }, false)
                        .Select(m => label.Text.Substring(m.Start, m.Length)).ToArray();
                    if (!MarkedIn(label).SequenceEqual(expected))
                    {
                        scrolled = false;
                        missedMarks.Add(title.Text);
                    }
                    visibleMarks.AddRange(expected);
                }
            }
            scrolled &= visibleMarks.Count > 0;
            // (with nothing to check at the bottom, what is there instead)
            string bottom = visibleMarks.Count > 0 ? "" : " (on screen: " + string.Join(" | ", Descendants<TextBlock>(page).Where(t =>
            {
                if (!t.IsVisible || string.IsNullOrEmpty(t.Text)) return false;
                double y = t.TranslatePoint(new Point(), page).Y;
                return y >= 0 && y + t.ActualHeight <= page.ViewportHeight;
            }).Take(12).Select(t => t.Text.Length > 40 ? t.Text.Substring(0, 40) : t.Text)) + ")";
            page.ScrollToTop();
            var again = await Typed("");
            bool back = again.SetEquals(whole) && Rows() == wholeRows && Cards() == wholeCards && Nav("general").IsChecked == true && keys.All(k => Nav(k).IsEnabled && Found(k) == -1);
            unmarked &= Descendants<TextBlock>(page).All(t => MarkedIn(t).Length == 0);
            // Enter in the box takes the keyboard to the first setting found; Ctrl+F brings it back
            await Typed("animations");
            box.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(box), 0, System.Windows.Input.Key.Enter)
            {
                RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
            });
            bool enter = Rows() == 1 && Descendants<RadioButton>(page).Any(b => b.IsFocused && b.GroupName == "settings-movement");
            bool ctrlF = settings.FocusSearch() && (box.IsFocused || box.IsKeyboardFocusWithin) && (!box.IsKeyboardFocusWithin || !settings.FocusSearch());
            bool plainWords = box.Template?.FindName("PART_Regex", box) is UIElement regex && regex.Visibility == Visibility.Collapsed;

            var hashes = await Typed("checksum");
            var hashChoices = Descendants<RadioButton>(page).Where(b => b.IsVisible && b.GroupName == "settings-content-hash").ToList();
            bool hashChoice = hashes.Contains("Hash algorithm") && Rows() == 1;
            foreach (var pick in new[] { HashChoice.ChainHash, HashChoice.XXH3, HashChoice.XXH64 })
            {
                var option = hashChoices.SingleOrDefault(c => Equals(c.Content, pick.ToString()));
                hashChoice &= (option != null) == (ContentHash.Resolve(pick) == pick);
                if (option == null) continue;
                option.IsChecked = true;
                hashChoice &= Settings.Current.HashAlgorithm == pick && ContentHash.Preference == pick;
            }

            var queue = await Typed("queue");
            bool queueFound = Rows() == 2 && queue.Contains("Tasks at once") && queue.Contains("Copies at once in File Explorer");
            MenuItem AtOnce(string label) => WorkMenu().Items.OfType<MenuItem>().Single(item => Equals(item.Header, label));
            RadioButton Together(string count) => Descendants<RadioButton>(page).Single(b => b.IsVisible && b.GroupName == "settings-workmode" && Equals(b.Content, count));
            Together("1").IsChecked = true;
            bool fromSettings = Settings.Current.TasksAtOnce == 1 && _oneAtATime && Equals(WorkMode.Content, "At once: 1") && AtOnce("1").IsChecked && !AtOnce("Auto").IsChecked;
            AtOnce("Auto").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            bool fromFooter = Together("Auto").IsChecked == true && _atOnce == 0 && Settings.Current.TasksAtOnce == 0 && box.Text == "queue" &&
                Equals(WorkMode.Content, "At once: Auto") && AtOnce("Auto").IsChecked && !AtOnce("1").IsChecked;
            await Typed("");
            await Open("general");
            Toggle("Save and reopen scans").IsChecked = false;
            await Idle();
            bool conditional = !Says().Contains("Refresh on startup");
            Toggle("Save and reopen scans").IsChecked = true;
            await Idle();
            conditional &= Says().Contains("Refresh on startup") && Toggle("Refresh on startup").IsChecked == false &&
                !Says().Contains("Show startup scan progress");
            Toggle("Refresh on startup").IsChecked = true;
            await Idle();
            conditional &= Settings.Current.UpdateAtStart == StartUpdate.Background && Toggle("Show startup scan progress").IsChecked == false;
            Toggle("Show startup scan progress").IsChecked = true;
            conditional &= Settings.Current.UpdateAtStart == StartUpdate.Visible;

            await Typed("disk space alerts");
            // the alerts: all of it is found by that name, whether SpaceTide keeps running or not, and each choice counts at once
            string[] alertRows = { "Low space warning", "When a drive fills up quickly", "Drives to watch", "Example" };
            Controls.Picker Limit(string has) => Descendants<Controls.Picker>(page).Single(p => p.IsVisible && p.Choices.Any(c => Equals(c.Content, has)) && p.Choices.Any(c => Equals(c.Content, "100 GB")));
            bool tray = Says().Contains("Disk space alerts") && Says().Contains("Show alerts") && alertRows.All(Says().Contains) && !Settings.Current.TrayMode && Settings.Current.SpaceAlerts;
            var (lowSpace, growth) = (Limit(Format.Percent(0.15, 0)), Limit(Words.Get("Off")));
            tray &= lowSpace != growth && lowSpace.Chosen == Format.Percent(0.1, 0) && growth.Chosen == "5 GB" && Math.Abs(lowSpace.ActualWidth - growth.ActualWidth) < 0.5;
            lowSpace.PickForTest(Format.Percent(0.15, 0), out bool share);
            tray &= share && Settings.Current.LowSpacePercent == 15 && Settings.Current.LowSpaceGB == 0;
            lowSpace.PickForTest("50 GB", out bool size);
            tray &= size && Settings.Current.LowSpaceGB == 50 && Settings.Current.LowSpaceOf(1L << 40) == 50L << 30;
            growth.PickForTest("100 GB", out bool grown);
            tray &= grown && Settings.Current.AlertGB == 100;
            // each drive of this PC that answers, not of the sample, with its box: a disk is watched, until it is taken off
            var sample = HomeView.FakeDrives;
            HomeView.FakeDrives = null;
            settings.ShowAlerts();
            var here = (await Task.Run(() => SpaceWatch.Look((id, disk) => true))).FindAll(drive => drive.Total > 0);
            var own = here.Find(drive => drive.Disk);
            CheckBox BoxOf(char letter) => Descendants<CheckBox>(page).SingleOrDefault(b => b.IsVisible && b.Content is DockPanel && System.Windows.Automation.AutomationProperties.GetName(b).Contains(letter + ":"));
            for (int i = 0; i < 100 && here.Exists(drive => !settings.Watchable.Contains(drive.Id)); i++) await Task.Delay(50);
            int Boxes() => here.Count(drive => BoxOf(drive.Letter)?.IsChecked == Settings.Current.WatchedSpace()(drive.Id, drive.Disk));
            var watched = new List<string>();
            void Watched(string what, bool right) => watched.Add((right ? "" : "NOT ") + what);
            void Tick(CheckBox box)
            {
                box.IsChecked = !box.IsChecked;
                box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }
            Watched($"each with its box ({Boxes()} of {here.Count})", here.Count > 0 && Boxes() == here.Count);
            Watched("a disk is watched", BoxOf(own.Letter)?.IsChecked == true);
            Tick(BoxOf(own.Letter));
            Watched("until it is taken off", !Settings.Current.WatchedSpace()(own.Id, own.Disk) && BoxOf(own.Letter)?.IsChecked == false);
            Toggle("Show alerts").IsChecked = false;
            await Idle();
            tray &= !Settings.Current.SpaceAlerts && Says().Contains("Show alerts") && !alertRows.Any(Says().Contains);
            Toggle("Show alerts").IsChecked = true;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);   // (built anew, before anything is drawn: the drives are there)
            Watched($"there at once on a page built anew ({Boxes()})", Boxes() == here.Count && BoxOf(own.Letter)?.IsChecked == false);
            await Idle();
            tray &= Settings.Current.SpaceAlerts && alertRows.All(Says().Contains) && Limit(Format.Percent(0.15, 0)).Chosen == "50 GB";
            Tick(BoxOf(own.Letter));
            Watched("and put back", Settings.Current.WatchedSpace()(own.Id, own.Disk) && Settings.Current.AlertDrives.Count == 0);
            tray &= !watched.Exists(part => part.StartsWith("NOT "));
            HomeView.FakeDrives = sample;
            settings.ShowAlerts();
            await Typed("systray");
            tray &= Toggle("Show tray icon").IsChecked == true;
            Toggle("Show tray icon").IsChecked = false;
            tray &= !Settings.Current.ShowTrayIcon;
            await Typed("scheduled scans");
            Mode("Weekly").IsChecked = true;
            await Idle();
            // (a check box at the end of its row has no words of its own)
            var weekdays = Descendants<CheckBox>(page).Where(c => c.IsVisible && c.Content != null).Select(c => c.Content as string);
            bool schedule = Says().Contains("Days and time") && Says().Contains("Locations to scan") && !Says().Contains("Day and time") &&
                weekdays.SequenceEqual(ScanSchedule.Week.Select(day => ScanSchedule.DayNames[day]));
            Mode("Monthly").IsChecked = true;
            await Idle();
            schedule &= Says().Contains("Day and time") && !Says().Contains("Days and time");
            await Open("schedule");
            schedule &= Pictured().Contains("Next three scheduled times") && Descendants<TextBlock>(settings.ShownPreview)
                .Count(t => t.IsVisible && t.Text == Settings.Current.Schedule.Clock) == 3;
            await Capture(Path.Combine(dir, "settings-monthly.png"));
            Mode("Interval").IsChecked = true;
            await Idle();
            Mode("6 hours").IsChecked = true;
            await Idle();
            schedule &= Settings.Current.Schedule.Hours == 6 && Pictured().Contains("Next three scheduled times");
            Mode("Selected locations").IsChecked = true;
            await Idle();
            schedule &= Settings.Current.ScheduleSelected && !Settings.Current.ScheduleAllDrives;
            Mode("Automatic").IsChecked = true;
            await Idle();
            // what the schedule is for, and what it needs for that: a record, and a program that is there at the time
            schedule &= Says().Contains("Keep a record of all your changes") && Pictured().Contains("Disk changes") && !Says().Contains("Record every scan");
            Settings.Current.KeepHistory = false;
            settings.Refresh();
            await Idle();
            Toggle("Record every scan").IsChecked = true;
            await Idle();
            schedule &= Settings.Current.KeepHistory && !Says().Contains("Record every scan") && !Says().Contains("Start in the tray at sign-in");
            Toggle("Keep running in the system tray").IsChecked = true;
            await Idle();
            schedule &= Settings.Current.TrayMode && Says().Contains("After a restart, the scans wait until you open SpaceTide.");
            Toggle("Start in the tray at sign-in").IsChecked = true;
            await Idle();
            schedule &= Settings.Current.StartInTray && !Says().Contains("After a restart, the scans wait until you open SpaceTide.") && Says().Contains("Starts with Windows, without opening the window.");
            await Open("general");
            schedule &= Toggle("Start in the tray at sign-in").IsChecked == true;
            await Open("schedule");
            Toggle("Keep running in the system tray").IsChecked = false;
            await Idle();
            schedule &= !Settings.Current.StartInTray && !Settings.Current.TrayMode;
            // a schedule that has nothing to scan says so instead of when it would
            Mode("Selected locations").IsChecked = true;
            await Idle();
            schedule &= Says().Contains("Choose at least one location.") && Pictured().Contains("Choose at least one location.");
            // (the drives are read beside the page, so that a sleeping one does not hold it up: they come a moment later)
            CheckBox ofC = null;
            for (int i = 0; i < 200 && ofC == null; i++)
            {
                ofC = Descendants<CheckBox>(page).FirstOrDefault(c => c.IsVisible && AutomationProperties.GetName(c).Contains("(C:)"));
                if (ofC == null) await Task.Delay(50);
            }
            schedule &= ofC != null && ofC.IsEnabled;
            if (ofC != null)
            {
                ofC.IsChecked = true;
                ofC.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await Idle();
                schedule &= Settings.Current.ScheduleVolumes.ContainsKey('C') && !Pictured().Contains("Choose at least one location.");
                ofC.IsChecked = false;
                ofC.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await Idle();
                schedule &= Settings.Current.SchedulesNothing && Pictured().Contains("Choose at least one location.");
            }
            Mode("Automatic").IsChecked = true;
            await Idle();
            schedule &= !Pictured().Contains("Choose at least one location.");
            Descendants<Button>(page).Single(b => b.IsVisible && Equals(b.Content, Words.Get("Settings"))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle();
            schedule &= Nav("general").IsChecked == true && Says().Contains("Show alerts") && Says().Contains("Keep running in the system tray");
            Toggle("Keep running in the system tray").IsChecked = true;
            await Idle();
            Toggle("Start in the tray at sign-in").IsChecked = true;
            await Idle();
            schedule &= Settings.Current.StartInTray && Settings.Current.TrayMode;
            Toggle("Keep running in the system tray").IsChecked = false;
            await Idle();
            schedule &= !Settings.Current.StartInTray && !Settings.Current.TrayMode;
            var folderMapOptions = await Typed("folder map");
            bool folderMap = folderMapOptions.Contains("Customize a chart") && folderMapOptions.Contains("Folder map levels") &&
                folderMapOptions.Contains("Folder map free space") && !folderMapOptions.Contains("Treemap gradient") &&
                folderMapOptions.Contains("Colors") && !folderMapOptions.Contains("Color by") &&
                folderMapOptions.Contains("Chart") && Found("explore") == 1 && Found("charts") == 6 && Rows() == 7 && Cards() == 3;
            string folderMapSaid = folderMap ? "" : $" ({Rows()} rows on {Cards()} cards: {string.Join(" | ", folderMapOptions)})";
            var charts = GetView<ExploreView>("explore");
            charts.ShowChart(ChartKind.FolderMap);
            Mode("2").IsChecked = true;
            Toggle("Folder map free space").IsChecked = false;
            folderMap &= Settings.Current.FolderMapLevels == 2 && !Settings.Current.FolderMapFreeSpace && charts.Legend.Children.Count == 2;

            charts.ToggleNames();
            charts.ShowChart(ChartKind.Icicle);
            bool sharedCharts = Settings.Current.ChartNames && charts.ChartForTest.ShowNames;
            charts.ShowChart(ChartKind.FolderMap);
            sharedCharts &= !charts.ChartForTest.ShowNames;
            await Typed("");
            await Open("schedule");
            Descendants<Button>(page).Single(b => b.IsVisible && Descendants<TextBlock>(b).Any(t => t.Text == Words.Get("Disk changes"))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle();
            schedule &= _current == "changes";
            // Chart position is offered only while the folder list is on screen.
            ShowView("explore");
            await Idle();
            void MoveChart(string label) => Pick(charts.ChartOptionsForTest, "Chart position", label);
            charts.ShowChart(ChartKind.Treemap);
            sharedCharts &= !charts.TreemapOptionsMenu().Items.OfType<MenuItem>().Any(i => Equals(i.Header, "Use classic treemap"));
            MoveChart("Right of the folders");
            sharedCharts &= Settings.Current.ExploreChartPosition == Reading.Side(ChartPosition.Right);
            MoveChart("Below the folders");
            sharedCharts &= Grid.GetRow(charts.ChartCard) == 2 && Settings.Current.ExploreChartPosition == ChartPosition.Bottom;
            charts.ShowChart(ChartKind.Treemap);
            sharedCharts &= Grid.GetRow(charts.ChartCard) == 2;
            MoveChart("Right of the folders");
            // (the words name the side of the screen, the setting the one of the page)
            sharedCharts &= Grid.GetColumn(charts.ChartCard) == (Reading.FromRight ? 0 : 2) &&
                Settings.Current.ExploreChartPosition == Reading.Side(ChartPosition.Right);

            int addedPanel = charts.PanelCountForTest;
            charts.AddChartPanel(ChartKind.Sunburst);
            ShowView("settings");
            await Idle();
            await Typed("sunburst");
            Mode("Activity").IsChecked = true;
            var extraSunburst = charts.PanelChartForTest(addedPanel);
            bool coloring = Settings.Current.Chart == ChartKind.Treemap && extraSunburst.Mode == ColorMode.Age && charts.ChartForTest.Mode != ColorMode.Age;
            await Typed("treemap");
            Mode("File types").IsChecked = true;
            coloring &= charts.ChartForTest.Mode == ColorMode.Type && charts.ColType.IsChecked == true && extraSunburst.Mode == ColorMode.Age;
            charts.ShowChart(ChartKind.Sunburst);
            coloring &= charts.ColAge.IsChecked == true && charts.ChartForTest.Mode == ColorMode.Age;
            charts.ColSunburstFolders.IsChecked = true;
            coloring &= extraSunburst.Mode == ColorMode.Age && charts.ChartForTest.Mode == ColorMode.Folder;
            await Typed("sunburst");
            coloring &= Mode("Activity").IsChecked == true;
            charts.ShowChart(ChartKind.Treemap);
            coloring &= charts.ColType.IsChecked == true;
            charts.RemovePanelForTest(addedPanel);

            await Typed("treemap");
            Mode("Lagoon").IsChecked = true;
            Mode("Flat").IsChecked = true;
            var map = Settings.Current.Treemap;
            bool palette = map.Theme == ChartTheme.Lagoon && map.Gradient == TileGradient.Flat && !Mode("Strong").IsEnabled;
            Mode("Cushion").IsChecked = true;
            Mode("Soft").IsChecked = true;
            palette &= Mode("Strong").IsEnabled && map.Gradient == TileGradient.Cushion && map.Strength == GradientStrength.Soft;
            var lagoon = map.Colours.ToArray();
            Mode("Custom").IsChecked = true;
            var treemapDeletePreset = Descendants<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == "TreemapDeletePreset");
            bool namedPalette = map.Colours.SequenceEqual(lagoon) && !treemapDeletePreset.IsEnabled;
            const string presetName = "Night sky";
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == Words.Get("Save color preset"));
                Descendants<TextBox>(dialog).Single().Text = presetName;
                Descendants<Button>(dialog).Single(b => b.Content as string == Words.Get("Save preset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }), DispatcherPriority.ApplicationIdle);
            Descendants<Button>(page).Single(b => b.IsVisible && AutomationProperties.GetAutomationId(b) == "TreemapSavePreset" && b.Content as string == Words.Get("Save preset…")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            namedPalette &= map.SelectedPreset == presetName && Mode("Custom").IsChecked != true && treemapDeletePreset.IsEnabled;
            Mode("Ember").IsChecked = true;
            Mode("Custom").IsChecked = true;
            namedPalette &= !map.Colours.SequenceEqual(lagoon);
            var presets = Descendants<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == "TreemapPresets");
            presets.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var presetMenu = presets.ContextMenu;
            namedPalette &= presetMenu.Items.Count == 1;
            presetMenu.Items.OfType<MenuItem>().Single(b => b.Header as string == presetName).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            presetMenu.IsOpen = false;
            namedPalette &= map.SelectedPreset == presetName && map.Colours.SequenceEqual(lagoon) && Mode("Custom").IsChecked != true;
            Mode("Custom").IsChecked = true;
            namedPalette &= map.SelectedPreset == null && map.Colours.SequenceEqual(lagoon);
            await Typed("");
            // the chart editor is the Charts section's own, with a preview of the chart it edits
            var chartsPage = await Open("charts");
            bool chartSection = chartsPage.Contains("Chart to customize") && chartsPage.Contains("Customize a chart") && chartsPage.Contains("Charts in Disk usage") &&
                !chartsPage.Contains("Save and reopen scans") && !chartsPage.Contains("Classic treemap") &&
                !chartsPage.Contains("Use classic treemap") && Cards() == 4;
            var activeChart = charts.ChartForTest;
            bool previews = true;
            var previewChecks = new List<string>();
            byte[] Picture(Controls.ChartPreview preview)
            {
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(318, 166, 96, 96, PixelFormats.Pbgra32);
                // Rendering an arranged child directly includes its offset in the settings page.
                // Paint its own bounds at the origin so the pixels belong to the chart.
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen()) dc.DrawRectangle(new VisualBrush(preview), null, new Rect(0, 0, 318, 166));
                bitmap.Render(drawing);
                var pixels = new byte[318 * 166 * 4];
                bitmap.CopyPixels(pixels, 318 * 4, 0);
                return pixels;
            }
            foreach (var info in Charts.All)
            {
                var picker = Descendants<Controls.Picker>(page).Single(p => p.IsVisible && p.Choices.Count == Charts.All.Length);
                var choiceForChart = picker.Choices.Single(r => Equals(r.Content, info.Name));
                bool changed = choiceForChart.IsChecked != true;
                choiceForChart.IsChecked = true;
                await Idle();
                bool focused = !changed || Descendants<Controls.Picker>(page).Any(p => p.IsVisible && p.Chosen == info.Name &&
                    Descendants<Button>(p).Any(b => b.IsFocused));
                var preview = Descendants<Controls.ChartPreview>(settings).Single(p => p.IsVisible);
                Mode("Ember").IsChecked = true;
                await Idle();
                byte[] ember = Picture(preview);
                Mode("Classic").IsChecked = true;
                await Idle();
                bool classic = Settings.Current.Appearance(info.Kind).Theme == ChartTheme.Classic && !ember.SequenceEqual(Picture(preview));
                var choose = Descendants<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == info.Kind + "Presets");
                choose.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var menu = choose.ContextMenu;
                menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, presetName)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                menu.IsOpen = false;
                await Idle();
                bool visible = preview.ActualHeight > 100 && AutomationProperties.GetName(preview).StartsWith(info.Name, StringComparison.Ordinal);
                bool independent = ReferenceEquals(activeChart, charts.ChartForTest);
                var appearance = Settings.Current.Appearance(info.Kind);
                bool applied = appearance.SelectedPreset == presetName;
                bool redrawn = !ember.SequenceEqual(Picture(preview));
                var modes = Descendants<RadioButton>(page).Where(r => r.GroupName == "settings-chart-coloring").ToArray();
                var expectedModes = info.Kind switch
                {
                    ChartKind.Treemap => new[] { "File types", "Extensions", "Items", "Activity" },
                    ChartKind.Sunburst => new[] { "Items", "Folders", "Files", "File types", "Activity" },
                    ChartKind.FolderMap => Array.Empty<string>(),
                    _ => new[] { "Items", "File types", "Activity" },
                };
                bool allModes = modes.Select(m => m.Content as string).SequenceEqual(expectedModes);
                // how a chart comes is the first of each row that is about its colors, and Explore offers them in the same order
                var untouched = new Settings();
                var palettes = Descendants<RadioButton>(page).Where(r => r.GroupName == "settings-treemap-theme").ToArray();
                bool defaultsFirst = AutomationProperties.GetName(palettes[0]) == (info.Kind == ChartKind.FolderMap ? "Default" : "Same as theme") && (modes.Length == 0 ||
                    Settings.ColoringsOf(info.Kind).First().Value == untouched.ChartColoringFor(info.Kind));
                if (info.Kind == ChartKind.Treemap)
                    defaultsFirst &= charts.ColourPicker.Choices.Where(c => c.Visibility == Visibility.Visible).Select(c => c.Content as string).SequenceEqual(expectedModes) &&
                        Descendants<RadioButton>(page).First(r => r.GroupName == "settings-treemap-gradient").Content as string == untouched.Treemap.Gradient.ToString() &&
                        Descendants<RadioButton>(page).First(r => r.GroupName == "settings-treemap-strength").Content as string == untouched.Treemap.Strength.ToString();
                var currentMode = modes.SingleOrDefault(m => m.IsChecked == true);
                foreach (var mode in modes)
                {
                    mode.IsChecked = true;
                    allModes &= appearance.SelectedPreset == presetName && appearance.Colours.SequenceEqual(lagoon);
                }
                if (currentMode != null) currentMode.IsChecked = true;
                await Idle();
                string group = info.Kind == ChartKind.Treemap ? "settings-treemap-gradient" :
                    info.Kind == ChartKind.FolderMap ? "settings-folder-map-levels" : "settings-chart-detail";
                var detail = Descendants<RadioButton>(page).Where(r => r.GroupName == group).ToArray();
                detail.First().IsChecked = true;
                await Idle();
                byte[] low = Picture(preview);
                detail.Last().IsChecked = true;
                await Idle();
                bool layout = !low.SequenceEqual(Picture(preview));
                previews &= focused && visible && independent && classic && applied && redrawn && allModes && defaultsFirst && layout;
                previewChecks.Add($"{info.Name}: picker focus {focused}, defaults first {defaultsFirst}, preview {visible}, Explore selection held {independent}, Classic preview changed {classic}, preset selected {applied}, picture changed {redrawn}, preset works in all color modes {allModes}, layout changed {layout}");
            }
            File.WriteAllLines(Path.Combine(dir, "chart-previews.txt"), previewChecks.Concat(new[] { previews ? "CHART PREVIEWS PASSED" : "CHART PREVIEWS FAILED" }));
            const string keptPreset = "Keep these colors";
            const string unusedPreset = "Unused colors";
            var editedKind = Charts.All.Last().Kind;
            var otherChart = Settings.Current.Appearance(ChartKind.Sunburst);
            bool madeUnused = otherChart.SavePreset(unusedPreset) == null;
            bool madePreset = otherChart.SavePreset(keptPreset) == null;
            var editedPreview = Descendants<Controls.ChartPreview>(settings).Single(p => p.IsVisible);
            await Idle();
            byte[] beforeDelete = Picture(editedPreview);
            var presetPicker = Descendants<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == editedKind + "Presets");
            var deletePreset = Descendants<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == editedKind + "DeletePreset");
            bool deleteAvailable = deletePreset.IsVisible && deletePreset.IsEnabled;
            bool warning = true, deletionSelection = true;
            void AnswerDeletion(string answer, string initial, string choose = null)
            {
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == Words.Get("Delete color preset?"));
                    var choices = Descendants<ListBox>(dialog).Single();
                    var confirm = Descendants<Button>(dialog).Single(b => Equals(b.Content, Words.Get("Delete preset")));
                    warning &= Descendants<TextBlock>(dialog).Any(t => t.Text.Contains("all chart types") && t.Text.Contains("original colors"));
                    deletionSelection &= Equals(choices.SelectedItem, initial) && confirm.IsEnabled == (initial != null);
                    if (choose != null) choices.SelectedItem = choose;
                    deletionSelection &= confirm.IsEnabled;
                    Descendants<Button>(dialog).Single(b => Equals(b.Content, answer)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }), DispatcherPriority.ApplicationIdle);
                deletePreset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            AnswerDeletion("Cancel", presetName, unusedPreset);
            bool cancelKeptPreset = Charts.All.Where(c => c.Kind != ChartKind.Sunburst)
                .All(c => Settings.Current.Appearance(c.Kind).SelectedPreset == presetName) && map.PresetNames.Contains(unusedPreset);
            AnswerDeletion("Delete preset", presetName);
            bool buttonStillAvailable = deletePreset.IsEnabled;
            AnswerDeletion("Delete preset", null, unusedPreset);
            await Idle();
            bool deleted = madePreset && otherChart.SelectedPreset == keptPreset && map.PresetNames.SequenceEqual(new[] { keptPreset }) &&
                Charts.All.Where(c => c.Kind != ChartKind.Sunburst).All(c => Settings.Current.Appearance(c.Kind).Theme ==
                    (c.Kind == ChartKind.Treemap ? ChartTheme.Tide : ChartTheme.Original));
            bool editorReset = Mode("Same as theme").IsChecked == true && !beforeDelete.SequenceEqual(Picture(editedPreview)) &&
                AutomationProperties.GetName(presetPicker) == "Choose preset";
            bool presetDeletion = deleteAvailable && warning && deletionSelection && cancelKeptPreset && deleted && editorReset && madeUnused && buttonStillAvailable;
            chartSection &= !seen["general"].Contains("Chart to customize") && !seen["theme"].Contains("Chart to customize");

            // the settings added with the sections, each doing what it says at once
            await Open("layout");
            // WPF resolves changed resources on a cached page when it rejoins the visual tree.
            double rowHeight = 0;
            async Task VisitExplore()
            {
                ShowView("explore");
                await Idle();
                rowHeight = Descendants<ListViewItem>(charts.TreeList).First(i => i.IsVisible).ActualHeight;
                ShowView("settings");
                await Idle();
            }
            double scaleBefore = UiScale;
            var scanBefore = AppState.I.Tree;
            var priorTheme = Settings.Current.Theme;
            Toggle("Classic layout").IsChecked = false;
            await VisitExplore();
            // the classic layout has square corners and rows closer to each other; its panes meet as on every other page
            double normalRows = rowHeight;
            var normalMargin = charts.Body.Margin;
            CornerRadius Round() => (CornerRadius)FindResource("ButtonCorners");
            var normalCorners = Round();
            bool Usual() => rowHeight == normalRows && Round() == normalCorners && charts.Body.Margin == normalMargin;
            bool Tight() => rowHeight < normalRows && Round() == new CornerRadius(0) && charts.Body.Margin == normalMargin &&
                UiScale == scaleBefore && AppState.I.Tree == scanBefore && GetView("explore") == charts;
            await Open("theme");
            Mode("Classic").IsChecked = true;
            await Idle();
            await VisitExplore();
            string how = $"{rowHeight} of {normalRows}, corners {Round()}, margin {charts.Body.Margin} of {normalMargin}";
            bool classicLayout = Settings.Current.Theme == ThemeMode.Classic && Theme.IsLight && !Settings.Current.ClassicLayout &&
                Theme.SurfaceArgb == Theme.Classic.Card && normalCorners.TopLeft > 0 && Tight();
            Mode(priorTheme == ThemeMode.Dark ? "Dark" : "Light").IsChecked = true;
            await Idle();
            await VisitExplore();
            classicLayout &= !Settings.Current.UseClassicLayout && Usual() && UiScale == scaleBefore;
            await Open("layout");
            Toggle("Classic layout").IsChecked = true;
            await VisitExplore();
            classicLayout &= Settings.Current.ClassicLayout && Tight();
            var compactChoices = await Open("theme");
            // The theme summary links to Size bars even in Classic. Only the choice of bar styles goes away.
            int BarStyles() => Descendants<RadioButton>(page).Count(b => b.IsVisible && b.GroupName == "settings-rowbars");
            classicLayout &= compactChoices.Contains("Bar color") && !compactChoices.Contains("Corners") && compactChoices.Contains("Size bars") && BarStyles() == 0;
            await Open("layout");
            Toggle("Classic layout").IsChecked = false;
            await Idle();
            var usualChoices = await Open("theme");
            classicLayout &= usualChoices.Contains("Bar color") && usualChoices.Contains("Corners") && usualChoices.Contains("Size bars") && BarStyles() == 5;
            Mode("Pixel").IsChecked = true;
            Mode("Multicolor").IsChecked = true;
            bool iconsChanged = Settings.Current.Icons == IconTheme.Pixel && Settings.Current.SidebarIcons == SidebarColors.Multicolor;
            // what someone changes about the theme shows at once, whichever theme it is, and goes back with one button
            uint Ink(string key) => ((SolidColorBrush)FindResource(key)).Color is Color c ? (uint)(c.A << 24 | c.R << 16 | c.G << 8 | c.B) : 0;
            // the picture beside the settings has the colors of the look that is on, and its rows the bars and the height chosen
            Controls.LookPreview Look() => Descendants<Controls.LookPreview>(settings).Single(p => p.IsVisible);
            TextBlock PicturedText(string text) => Descendants<TextBlock>(Look()).Single(t => t.Text == text);
            TextBlock Folder() => PicturedText("Users");
            bool PicturedInk() => new[] { Folder(), PicturedText("Video") }.All(t => ((SolidColorBrush)t.Foreground).Color == ((SolidColorBrush)FindResource("Text")).Color);
            bool pictured = PicturedInk();
            foreach (var lookSample in new[] { Look(), new Controls.LookPreview(true), new Controls.LookPreview(false) })
            {
                lookSample.ClickForTest(0);
                pictured &= Descendants<Controls.WaterGauge>(lookSample).Count() == 3 &&
                    Descendants<TextBlock>(lookSample).Select(t => t.Text).Intersect(new[] { 0.31, 0.68, 0.93 }.Select(n => Format.Percent(n, 0))).Count() == 3;
                lookSample.ClickForTest(-1);
                lookSample.ClickForTest(1);
                pictured &= !Descendants<Controls.WaterGauge>(lookSample).Any() && Descendants<Controls.ItemIcon>(lookSample).Any();
            }
            await Idle();
            pictured &= PicturedInk();
            RadioButton FolderMode(string title) => Descendants<RadioButton>(page).Single(b => b.GroupName == "settings-folders" && b.IsVisible && Equals(b.Content, title));
            int SwatchesShown() => Descendants<Button>(page).Count(b => b.IsVisible && AutomationProperties.GetAutomationId(b).StartsWith("FolderInk-", StringComparison.Ordinal));
            pictured &= FolderMode("Size").IsChecked == true && SwatchesShown() == FileTypes.All.Length + 1;
            FolderMode("File count").IsChecked = true;
            await Idle();
            pictured &= Settings.Current.FolderColors == FolderColoring.Count && SwatchesShown() == FileTypes.All.Length + 1;
            FolderMode("One color").IsChecked = true;
            await Idle();
            pictured &= Settings.Current.FolderColors == FolderColoring.One && SwatchesShown() == 1;
            FolderMode("Size").IsChecked = true;
            await Idle();
            foreach (string look in new[] { "Light", "Classic", "Dark" })
            {
                Mode(look).IsChecked = true;
                await Idle();
                pictured &= PicturedInk();
            }
            uint accentWas = Ink("Accent"), pickWas = Ink("SelectionBg");
            ButtonShape shapeWas = Theme.PlainLook.Shape;
            RadioButton Swatch(string group, string color) => Descendants<RadioButton>(page).Single(b => b.GroupName == "settings-" + group && AutomationProperties.GetName(b) == color);
            Swatch("accent", "#FFB054").IsChecked = true;
            await Idle();
            Swatch("pick", "#433672").IsChecked = true;
            await Idle();
            Mode("Outlined").IsChecked = true;
            await Idle();
            bool ownLook = Ink("Accent") == 0xFFFFB054 && Ink("SelectionBg") == 0xFF433672 && Theme.Look.Shape == ButtonShape.Frame && Swatch("accent", "#FFB054").IsChecked == true &&
                Mode("Outlined").IsChecked == true && Settings.Current.OwnLook;
            Mode("Solid").IsChecked = true;
            await Idle();
            ownLook &= Settings.Current.DarkTheme == "Solid" && Ink("Accent") == 0xFFFFB054 && Theme.Look.Shape == ButtonShape.Frame;
            Mode("Calm").IsChecked = true;
            await Idle();
            Descendants<Button>(page).Single(b => b.IsVisible && Equals(b.Content, "Use the theme’s own")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle();
            ownLook &= !Settings.Current.OwnLook && Ink("Accent") == accentWas && Ink("SelectionBg") == pickWas && Theme.Look.Shape == shapeWas && Settings.Current.OwnShape == -1;
            // The same controls people use, from the native picker to a saved theme and back.
            var lookSettings = Settings.Current;
            Button ThemeButton(string id) => Descendants<Button>(page).Single(b => AutomationProperties.GetAutomationId(b) == id);
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            async Task PickSwatch(string row, uint? color)
            {
                PickColor(ThemeButton(row + "Add"), color);
                await Idle();
            }
            async Task SaveLook(string name, bool invalid = false)
            {
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == "Save preset");
                    Descendants<TextBox>(dialog).Single().Text = name;
                    Click(Descendants<Button>(dialog).Single(b => Equals(b.Content, "Save preset")));
                    if (invalid && dialog.IsVisible) Click(Descendants<Button>(dialog).Single(b => Equals(b.Content, "Cancel")));
                }), DispatcherPriority.ApplicationIdle);
                Click(ThemeButton("ThemeSavePreset"));
                await Idle();
            }
            async Task DeleteLook(string name, bool cancel = false)
            {
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == "Delete preset?");
                    Descendants<ListBox>(dialog).Single().SelectedItem = name;
                    Click(Descendants<Button>(dialog).Single(b => Equals(b.Content, cancel ? "Cancel" : "Delete preset")));
                }), DispatcherPriority.ApplicationIdle);
                Click(ThemeButton("ThemeDeletePreset"));
                await Idle();
            }
            const string firstLook = "Ocean_1", secondLook = "Day";
            const uint blue = 0xFF79C8EC, deep = 0xFF235376;
            bool myColors = !ThemeButton("ThemeDeletePreset").IsEnabled;
            await PickSwatch("AccentColor", null);
            myColors &= lookSettings.OwnAccent == 0 && !lookSettings.AddedColors.ContainsKey("AccentColor");
            await PickSwatch("AccentColor", blue);
            await PickSwatch("AccentColor", blue);
            await PickSwatch("SelectionColor", deep);
            await PickSwatch("ShallowColor", 0xFF98DAFF);
            await PickSwatch("DeepColor", 0xFF103561);
            myColors &= lookSettings.OwnShallow == 0xFF98DAFF && lookSettings.OwnDeep == 0xFF103561 &&
                ((SolidColorBrush)Theme.DriveWater(0.5).Water).Color == Visuals.FromArgb(Theme.Mix(0xFF98DAFF, 0xFF103561, 0.5));
            Mode("Outlined").IsChecked = true;
            await Idle();
            myColors &= lookSettings.AddedColors["AccentColor"].SequenceEqual(new[] { blue }) && Ink("Accent") == blue &&
                lookSettings.AddedColors["SelectionColor"].SequenceEqual(new[] { deep }) && Ink("SelectionBg") == deep;
            await SaveLook(" " + firstLook + " ");
            await SaveLook("oCEAN_1", invalid: true);
            await SaveLook(" ", invalid: true);
            bool myThemes = lookSettings.SelectedThemePreset == firstLook && lookSettings.ThemePresets.Count == 1;
            ((MenuItem)Swatch("accent", "#79C8EC").ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Idle();
            myColors &= Ink("Accent") == accentWas && lookSettings.AddedColors["AccentColor"].Length == 0 &&
                Ink("SelectionBg") == deep && lookSettings.SelectedThemePreset == null;
            var deleteKey = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(this), Environment.TickCount, System.Windows.Input.Key.Delete) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent };
            Swatch("pick", "#235376").RaiseEvent(deleteKey);
            await Idle();
            myColors &= deleteKey.Handled && Ink("SelectionBg") == pickWas && lookSettings.AddedColors["SelectionColor"].Length == 0;
            ((MenuItem)Swatch("deep", "#103561").ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Idle();
            myColors &= lookSettings.OwnDeep == 0 && lookSettings.AddedColors["DeepColor"].Length == 0 && lookSettings.OwnShallow == 0xFF98DAFF;
            Mode("Light").IsChecked = true;
            await Idle();
            await SaveLook(secondLook);
            await DeleteLook(firstLook, cancel: true);
            myThemes &= lookSettings.SelectedThemePreset == secondLook && lookSettings.ThemePresets.Count == 2;
            var themeMenu = ThemeButton("ThemePresets");
            Click(themeMenu);
            themeMenu.ContextMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Ocean__1")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            themeMenu.ContextMenu.IsOpen = false;
            await Idle();
            myThemes &= lookSettings.OwnShallow == 0xFF98DAFF && lookSettings.OwnDeep == 0xFF103561;
            myThemes &= !Theme.IsLight && lookSettings.SelectedThemePreset == firstLook && Ink("Accent") == blue &&
                Ink("SelectionBg") == deep && Mode("Outlined").IsChecked == true && lookSettings.AddedColors["AccentColor"].Length == 0;
            await DeleteLook(secondLook);
            myThemes &= lookSettings.SelectedThemePreset == firstLook && lookSettings.ThemePresets.Count == 1;
            await DeleteLook(firstLook);
            myThemes &= !ThemeButton("ThemeDeletePreset").IsEnabled && lookSettings.ThemePresets.Count == 0 && Ink("Accent") == blue && Ink("SelectionBg") == deep;
            Click(Descendants<Button>(page).Single(b => b.IsVisible && Equals(b.Content, "Use the theme’s own")));
            await Idle();
            myColors &= lookSettings.OwnShallow == 0 && lookSettings.OwnDeep == 0 &&
                ((SolidColorBrush)Theme.DriveWater(0.5).Water).Color == Visuals.FromArgb(Theme.Look.PrimaryA);
            // A saved color can become another theme's own. There must still be one selected swatch, and it can be removed.
            var overlap = Theme.Looks(false).First(p => p.Accent != accentWas && !SettingsView.AccentChoices.Contains(p.Accent));
            await PickSwatch("AccentColor", overlap.Accent);
            Mode(overlap.Name).IsChecked = true;
            await Idle();
            var same = Swatch("accent", "The theme’s own");
            myColors &= same.IsChecked == true && same.ContextMenu != null;
            ((MenuItem)same.ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Idle();
            myColors &= lookSettings.AddedColors["AccentColor"].Length == 0 && Swatch("accent", "The theme’s own").IsChecked == true;
            Mode("Calm").IsChecked = true;
            await Idle();
            // Fill the row past its limit, remove an inactive choice, and verify that the active choice stays put.
            var shades = Enumerable.Range(0, Settings.MostAdded + 1).Select(i => 0xFF226080u + (uint)i).ToArray();
            foreach (uint shade in shades) await PickSwatch("SelectionColor", shade);
            myColors &= lookSettings.AddedColors["SelectionColor"].SequenceEqual(shades.Skip(1));
            ((MenuItem)Swatch("pick", "#226081").ContextMenu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Idle();
            myColors &= lookSettings.OwnPick == shades.Last() && lookSettings.AddedColors["SelectionColor"].SequenceEqual(shades.Skip(2));
            // Reset should keep the libraries, even though it clears the active overrides.
            await PickSwatch("AccentColor", blue);
            await SaveLook(firstLook);
            Click(Descendants<Button>(page).Single(b => b.IsVisible && Equals(b.Content, "Use the theme’s own")));
            await Idle();
            // the bars and the marks of the rows, and how much room these have
            async Task<TreeRow[]> Rowed()
            {
                await VisitExplore();
                return charts.TreeList.Items.OfType<TreeRow>().Take(8).ToArray();
            }
            double[] Bars() => Descendants<Controls.RowBar>(settings.ShownPreview).Where(b => b.IsVisible).Select(b => b.Share)
                .Concat(Descendants<Controls.FolderShareBar>(settings.ShownPreview).Where(b => b.IsVisible).Select(b => b.SolidFraction)).Select(share => Math.Round(share, 2)).OrderByDescending(share => share).ToArray();
            await Open("explore");
            // The picture has one row less when compact. Moving navigation to the side below can change which picture fits.
            bool Shares(params double[] shares) => Bars().SequenceEqual(settings.SmallPreview ? shares.Take(3).Append(0).OrderByDescending(share => share) : shares.Append(0).OrderByDescending(share => share));
            bool rowLook = Shares(1, 0.42, 0.21, 0.07) && Descendants<Controls.RowBar>(settings.ShownPreview).Count(b => b.IsVisible) == (settings.SmallPreview ? 4 : 5);
            await Open("theme");
            int PicturedBars(bool column) => column ? Descendants<Controls.FolderShareBar>(Look()).Count() : Descendants<Controls.RowBar>(Look()).Count(b => b.IsVisible);
            double picturedHeight = ((FrameworkElement)Folder().Parent).ActualHeight;
            int least = settings.SmallPreview ? 3 : 4;
            pictured &= PicturedBars(false) >= least && PicturedBars(true) == 0;
            Mode("Own column").IsChecked = true;
            await Idle();
            pictured &= PicturedBars(false) == 0 && PicturedBars(true) >= least;
            rowLook &= (await Rowed()).All(r => r.BarInk == null) && ((GridView)charts.TreeList.View).Columns.Contains(charts.BarColumn);
            Mode("Striped").IsChecked = true;
            rowLook &= (await Rowed()).All(r => r.BarInk != null) && Settings.Current.RowBars == RowBars.Stripes;
            Mode("Dots").IsChecked = true;
            Mode("Roomy").IsChecked = true;
            await Idle();
            pictured &= ((FrameworkElement)VisualTreeHelper.GetParent((DependencyObject)Folder().Parent)).ActualHeight > picturedHeight + 10;
            await VisitExplore();
            rowLook &= Settings.Current.ItemMarks == ItemMarks.Dots && Settings.Current.RowRoom == RowRoom.Roomy && rowHeight > normalRows + 4;
            await Open("motion");
            Mode("Orbit").IsChecked = true;
            Mode("Comet").IsChecked = true;
            Toggle("Moving charts").IsChecked = false;
            await Idle();
            bool drawn = Settings.Current.Animation == TaskAnimation.Orbit && Settings.Current.ProgressStyle == BarMotion.Comet && !Settings.Current.MovingCharts &&
                Descendants<Controls.DrawnProgress>(settings).Any(b => b.IsVisible && b.Kind == BarMotion.Comet && b.Unknown);
            bool CanPlay() => Descendants<Button>(settings.ShownPreview).Single(b => AutomationProperties.GetName(b) == "Play").IsEnabled;
            Moves("Off").IsChecked = true;   // a page that faded in before shows whole at once
            await Idle();
            bool canPlayOff = CanPlay();
            ShowView("about");
            var aboutPage = GetView("about");
            bool motion = !Settings.Current.Animations && !aboutPage.HasAnimatedProperties && aboutPage.Opacity == 1;
            ShowView("settings");
            await Idle();
            Moves("Normal").IsChecked = true;
            await Idle();
            motion &= !canPlayOff && CanPlay();
            ShowView("about");
            motion &= Settings.Current.Animations && aboutPage.HasAnimatedProperties;
            ShowView("settings");
            await Open("layout");
            Toggle("Classic layout").IsChecked = true;   // Restore defaults must switch back too.
            await Idle();
            await Open("text");
            TextBlock ZoomShown() => Descendants<TextBlock>(page).Single(t => AutomationProperties.GetName(t).StartsWith("Zoom ", StringComparison.Ordinal));
            double zoomWas = Settings.Current.Zoom;
            Named("Zoom in").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            bool zoom = Math.Abs(Settings.Current.Zoom - Settings.ClampZoom(zoomWas + 0.1)) < 0.001 && ZoomShown().Text == Format.Percent(Math.Round(Settings.Current.Zoom * 100) / 100, 0);
            ChangeZoom(+0.1);   // Ctrl and the wheel, anywhere: the row says it too
            zoom &= ZoomShown().Text == Format.Percent(Math.Round(Settings.Current.Zoom * 100) / 100, 0);
            Named("Reset zoom to 100%").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            zoom &= Math.Abs(Settings.Current.Zoom - 1) < 0.001 && ZoomShown().Text == Format.Percent(1, 0);
            Named("Zoom in").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // left changed, for Restore defaults
            // the font, how its letters are drawn and their colors: in the whole window at once, menus too
            double Wide() => NavExplore.ActualWidth;
            double usualWidth = Wide();
            var fonts = Descendants<RadioButton>(page).Where(b => b.IsVisible && b.GroupName == "settings-font").ToList();
            Mode("Verdana").IsChecked = true;
            await Idle();
            await Capture(Path.Combine(dir, "settings-fonts.png"));
            double otherWidth = Wide();
            bool letters = fonts.Count == Reading.Fonts.Length && fonts.All(b => b.FontFamily.Source == (string)b.Content && b.FontFamily.FamilyNames.Values.Contains((string)b.Content)) && Settings.Current.Font == "Verdana" && Reading.Font.Source == "Verdana, Segoe UI" && otherWidth > usualWidth + 2;
            Mode("Smooth").IsChecked = true;
            await Idle();
            var shownMenu = BuildViewMenu();
            shownMenu.PlacementTarget = ViewMenu;
            shownMenu.IsOpen = true;
            await Idle();
            var menuWord = Descendants<TextBlock>(shownMenu).First(t => t.IsVisible && t.Text.Length > 3);
            string drawnAs = $"{TextOptions.GetTextRenderingMode(this)}, {TextOptions.GetTextFormattingMode(this)}, in a menu {TextOptions.GetTextRenderingMode(menuWord)}, {TextOptions.GetTextFormattingMode(menuWord)}, {menuWord.FontFamily.Source}";
            shownMenu.IsOpen = false;
            letters &= drawnAs == "Grayscale, Ideal, in a menu Grayscale, Ideal, Verdana, Segoe UI";
            RadioButton Own(string which) => Descendants<RadioButton>(page).Single(b => b.IsVisible && b.GroupName == "settings-" + which && b.Content as string == "One color");
            Own("text").IsChecked = true;
            await Idle();
            Own("charttext").IsChecked = true;
            await Idle();
            letters &= Settings.Current.OwnText != 0 && Settings.Current.OwnChartText == 0xFF000000 && Descendants<Button>(page).Count(b => b.IsVisible && (AutomationProperties.GetName(b) ?? "").StartsWith("One color  #", StringComparison.Ordinal)) == 2;
            await Open("layout");
            Mode("At the side").IsChecked = true;
            await Idle();
            Mode("Wide").IsChecked = true;
            bool sidebar = Settings.Current.PagesAtSide && Settings.Current.SidebarWidth == 260 && RootGrid.ColumnDefinitions[0].Width.Value == 260;
            await Open("sizes");
            Mode("GB").IsChecked = true;
            Mode("2").IsChecked = true;
            bool sizes = Settings.Current.DisplayUnit == 4 && Settings.Current.DecimalPlaces == 2 && Format.Bytes(5L << 20).EndsWith(" GB", StringComparison.Ordinal) &&
                Format.Bytes(Format.DecimalUnits ? 3_000_000_000L : 3L << 30) == 3.0.ToString("N2", System.Globalization.CultureInfo.CurrentCulture) + " GB";
            Mode("With seconds").IsChecked = true;
            await Idle();
            Pick(charts.ColumnsMenu(), "Last change");
            Pick(charts.ColumnsMenu(), "Last change");   // (off and on again: chosen, it gives way to no other column)
            sizes &= Settings.Current.FileDates == FileDateStyle.Seconds && Pictured().Contains(Format.Bytes(1_325_379_584L)) &&
                Pictured().Contains(Settings.Current.LastChange(DateTime.Today.AddDays(-4).Add(new TimeSpan(14, 35, 20)).ToFileTimeUtc()));
            await Capture(Path.Combine(dir, "settings-file-dates.png"));
            var dateResults = await Typed("timestamp");
            sizes &= dateResults.Contains("Last change") && !dateResults.Contains("File list") && Found("sizes") == 1;
            await Open("explore");
            Mode("Parent folder").IsChecked = true;
            Mode(Format.Percent(0.25, 0)).IsChecked = true;
            await Idle();
            bool folderDisplay = Shares(1, 0.42, 0.5, 0.33) &&
                Descendants<TextBlock>(settings.ShownPreview).Any(t => t.IsVisible && t.Text == "Photos" && t.FontWeight == FontWeights.Bold) &&
                Descendants<TextBlock>(settings.ShownPreview).Any(t => t.IsVisible && t.Text == "Trips" && t.FontWeight == FontWeights.Normal);
            await Capture(Path.Combine(dir, "settings-folder-bars.png"));
            Mode("Location").IsChecked = true;
            await Idle();
            folderDisplay &= Settings.Current.CompareBars == BarComparison.Location && Shares(1, 0.42, 0.21, 0.07);
            Toggle("Hide empty folders").IsChecked = true;
            await Idle();
            bool exploreRows = Settings.Current.HideEmptyFolders && Bars().Length == (settings.SmallPreview ? 3 : 4);
            Toggle("Show free space").IsChecked = true;
            Toggle("Show unaccounted space").IsChecked = true;
            Toggle("Show hard links").IsChecked = true;
            await Idle();
            exploreRows &= Pictured().Contains("Free space") && Pictured().Contains("Unaccounted space");
            bool driveDetails = Settings.Current.TreeFreeSpace && Settings.Current.TreeUnaccounted && Settings.Current.TreeHardLinks;
            ShowView("explore");
            await Idle();
            var visibleFolders = Descendants<TextBlock>(charts.TreeList).Where(t => t.IsVisible && t.DataContext is TreeRow r && r.CanOpen && t.Text == r.Name).ToArray();
            folderDisplay &= visibleFolders.Length > 0 && visibleFolders.All(t => t.FontWeight ==
                (((TreeRow)t.DataContext).TotalFraction >= 0.25 ? FontWeights.Bold : FontWeights.Normal));
            var dated = Descendants<TextBlock>(charts.TreeList).FirstOrDefault(t => t.IsVisible && t.DataContext is TreeRow r && r.ModifiedText.Length > 0 && t.Text == r.ModifiedText);
            sizes &= dated?.DataContext is TreeRow datedRow && dated.Text == Settings.Current.LastChange(AppState.I.Tree.Modified[datedRow.Node]);
            ShowView("settings");
            await Idle();
            await Open("data");
            Toggle("Remember recent searches").IsChecked = false;
            int kept = Settings.Current.RecentSearches.Count;
            RecentSearches.Add("not kept");
            bool remember = !Settings.Current.RememberSearches && Settings.Current.RecentSearches.Count == kept;

            await Open("general");
            Together("1").IsChecked = true;
            var prefs = Settings.Current;
            prefs.RecentSearches.Add("example search");
            string shown = prefs.LastScan;
            prefs.ScanSets.Add(ScanSet.Canonical(new[] { Path.Combine(dir, "one"), Path.Combine(dir, "two") }));
            var savedSets = prefs.ScanSets.ToArray();
            var searches = prefs.RecentSearches.ToArray();
            prefs.ExploreFilter.HideFiles = "*.tmp";   // Explore's own settings go back too, and Explore shows the whole scan
            prefs.Bars = BarColoring.Accent;
            prefs.TreemapLight.Brightness = 120;
            prefs.ScanPriority = ScanPriority.Low;
            string region = Core.Region.Chosen;   // (these tests run in a region of their own)
            prefs.RegionalFormat = "fr-CH";
            Core.Region.Use("fr-CH");
            // Answer the real confirmation in its modal dispatcher loop. The render copy uses isolated settings.
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == Words.Get("Restore default settings?"));
                Descendants<Button>(dialog).Single(b => b.Content as string == Words.Get("Restore defaults")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }), DispatcherPriority.ApplicationIdle);
            Descendants<Button>(page).Single(b => b.Content as string == reset).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle();
            bool regionReset = Settings.Current.RegionalFormat.Length == 0 && Core.Region.Chosen.Length == 0;
            Core.Region.Use(region);
            myThemes &= !Settings.Current.OwnLook && Settings.Current.SelectedThemePreset == null &&
                Settings.Current.ThemePresets.ContainsKey(firstLook) && Settings.Current.AddedColors["AccentColor"].SequenceEqual(new[] { blue });
            bool defaults = regionReset && Settings.Current.Schedule.IsOff && Toggle("Refresh on startup").IsChecked == false &&
                !Says().Contains("Show startup scan progress") && !_oneAtATime && Together("Auto").IsChecked == true &&
                Settings.Current.LastScan == shown && Settings.Current.ScanSets.SequenceEqual(savedSets) &&
                Settings.Current.RecentSearches.SequenceEqual(searches) && Settings.Current.Treemap.PresetNames.SequenceEqual(new[] { keptPreset }) && Settings.Current.Chart == ChartKind.Treemap && Settings.Current.ExploreChartPosition == Settings.DefaultChartPosition &&
                !Settings.Current.TreemapFreeSpace && !Settings.Current.Simple && !Theme.IsLight &&
                Settings.Current.Animation == TaskAnimation.Spinner &&
                Settings.Current.ExploreFilter.RuleCount == 0 && Settings.Current.Bars == BarColoring.Kinds && Settings.Current.TreemapLight.IsDefault &&
                Settings.Current.ScanPriority == ScanPriority.Normal && ExploreScope.I.Tree == AppState.I.Tree;
            // and the settings added with the sections, each as it was at first and put in place again
            bool addedDefaults = iconsChanged && Settings.Current.Icons == IconTheme.SpaceTide && Settings.Current.SidebarIcons == SidebarColors.Neutral &&
                driveDetails && !Settings.Current.TreeFreeSpace && !Settings.Current.TreeUnaccounted && !Settings.Current.TreeHardLinks &&
                ReferenceEquals(NavHome.Tag, IconThemes.Sample(IconTheme.SpaceTide, "IcHome")) &&
                Settings.Current.CompareBars == BarComparison.Location && Settings.Current.BoldFolderPercent == 0 &&
                Settings.Current.FileDates == FileDateStyle.Relative && Settings.Current.LowSpacePercent == 10 && Settings.Current.LowSpaceGB == 0 && Settings.Current.AlertGB == 5 && Settings.Current.ShowTrayIcon &&
                Settings.Current.Movement == Movement.Windows && Settings.Current.MovingCharts && Settings.Current.ProgressStyle == BarMotion.Automatic &&
                Settings.Current.RowBars == RowBars.Behind && Settings.Current.ItemMarks == ItemMarks.Icons && Settings.Current.RowRoom == RowRoom.Standard && ((Thickness)FindResource("RowPadding")).Top == 3 && !Settings.Current.PagesAtSide &&
                Settings.Current.ShowNotes && Settings.Current.SearchSuggestions && Settings.Current.RememberSearches && Settings.Current.DisplayUnit == 0 && Format.DisplayUnit == 0 &&
                Settings.Current.DecimalPlaces == -1 && Format.DecimalPlaces == -1 && !Settings.Current.HideEmptyFolders &&
                Settings.Current.SidebarWidth == SidebarStandard && Math.Abs(Settings.Current.Zoom - 1) < 0.001;
            string lettersNow = $"{Settings.Current.Font}|{Reading.Font.Source}|{Settings.Current.LetterEdges}|{TextOptions.GetTextRenderingMode(this)}|{TextOptions.GetTextFormattingMode(this)}|{Settings.Current.OwnText}|{Settings.Current.OwnChartText}";
            double scale = UiScale * VisualTreeHelper.GetDpi(this).PixelsPerDip;
            string automatic = Math.Abs(scale - 1) < 0.001 ? "Display" : "Ideal";
            addedDefaults &= lettersNow == $"|Segoe UI|Automatic|Auto|{automatic}|0|0";
            await Open("text");
            addedDefaults &= ZoomShown().Text == Format.Percent(1, 0);
            await Open("layout");
            await VisitExplore();
            addedDefaults &= !Settings.Current.UseClassicLayout && Toggle("Classic layout").IsChecked == false &&
                Usual() && Mode("Title row").IsChecked == true;
            await Open("motion");
            addedDefaults &= Mode("Spinner").IsChecked == true && Moves("Same as Windows").IsChecked == true;
            await Open("general");
            hashChoice &= Settings.Current.HashAlgorithm == HashChoice.Auto && ContentHash.Preference == HashChoice.Auto;
            bool passed = frame == "" && ignoring == "" && madeAhead && sectionsOk && restartOffer && hashChoice && wholeRows >= 6 && byChoice && sameBox && underFold && byHeading && bySection && twoWords && synonyms && nearly && byButton && noneFound && emojiSearch &&
                          marked && unmarked && held && listed && inTurn && interrupted && scrolled && back && enter && ctrlF && plainWords &&
                          queueFound && fromSettings && fromFooter && conditional && tray && schedule && defaults && addedDefaults && palette && namedPalette && folderMap && sharedCharts &&
                          chartSection && coloring && ownLook && myThemes && myColors && rowLook && pictured && drawn && previews && sharedPresetSearch && presetDeletion && classicLayout && motion && zoom && letters && sidebar && sizes && exploreRows && folderDisplay && remember &&
                          Settings.Current.Treemap.Theme == ChartTheme.Tide && Settings.Current.Treemap.Gradient == TileGradient.Fade &&
                          Settings.Current.Treemap.Strength == GradientStrength.Strong && Settings.Current.ChartNames &&
                          Settings.Current.FolderMapLevels == Controls.FolderMapChart.LevelCount && Settings.Current.FolderMapFreeSpace;
            File.WriteAllText(Path.Combine(dir, "settings-search.txt"),
                $"Hash algorithm search, supported choices and reset to Auto: {hashChoice}" + Environment.NewLine +
                $"sections: {string.Join(", ", tour)}; each shows its own cards, marked in the list: {sectionsOk}{(wrong.Count > 0 ? " (" + string.Join(", ", wrong) + ")" : "")}; another display language offers Restart now: {restartOffer}" + Environment.NewLine +
                $"every section with its settings in the same column, one scroll bar in the same place, and a picture of what they change beside it or over it that holds no setting and is gone with the page: {(frame == "" ? "True" : "False (" + frame + ")")}" + Environment.NewLine +
                $"the ignore list says what each path hides and all of them together, and what is taken off can be put back for as long as the page is open: {(ignoring == "" ? "True" : "False (" + ignoring + ")")}" + Environment.NewLine +
                $"with the keyboard in the search box the other sections are made ahead, and the one on show stays: {madeAhead}" + Environment.NewLine +
                $"found by a choice (\"treemap\", {treemapRows} rows): {byChoice}; the box typed in stays, with the focus: {sameBox}; scan priority and a folded filter (\"hide files by age\"): {underFold}; " +
                $"by a card's heading (\"background work\"): {byHeading}; by a section's name (\"appearance\"): {bySection}; two words, capitals or not: {twoWords}; " +
                $"by other words for it (\"night mode\", \"open folder context menu\", \"restore teracopy\", \"colour\"): {synonyms}; a letter off (\"Animatoins\", \"shedule\"): {nearly}; the row with the button: {byButton}; " +
                $"nothing found says so and offers words to try: {noneFound}; pasted emoji: {emojiSearch}; the words marked: {marked}, marked again for other words: {unmarked}; " +
                $"\"theme\" ({themes} rows) holds when the page is built again and when it is left and opened again: {held}; the list counts what each section has: {listed}; " +
                $"\"e\" shows {firstScreen} settings with the letter and all {allFound} once they are on screen, none of them after the box is emptied: {inTurn}; a narrower query interrupts loading: {interrupted}; the scrolled results have their marks: {scrolled} (offset {searchOffset:F1} of {searchEnd:F1}, {visibleMarks.Count} expected){bottom}{(missedMarks.Count == 0 ? "" : " (missing in " + string.Join(", ", missedMarks) + ")")}; " +
                $"the box emptied, the section as it was: {back}{(again.SetEquals(whole) ? "" : $" (new: {string.Join(" | ", again.Except(whole))}, gone: {string.Join(" | ", whole.Except(again))})")}; Enter to the first setting found: {enter}; Ctrl+F to the box: {ctrlF}; no regular expression switch: {plainWords}" + Environment.NewLine +
                $"queue found: {queueFound}; run mode from Settings: {fromSettings}; from footer: {fromFooter}; startup refresh follows saved scans: {conditional}; tray alerts: {tray} (drives to watch: {string.Join(", ", watched)}); " +
                $"schedule controls: {schedule}; reset preserved saved data: {defaults}; the new settings reset: {addedDefaults}" + Environment.NewLine +
                $"Treemap theme, gradient and strength controls: {palette}; named preset save, recall and Custom: {namedPalette}; " +
                $"chart labels and shared layout: {sharedCharts}; Folder map settings: {folderMap}{folderMapSaid}; chart editor in Charts: {chartSection}; per-chart coloring: {coloring}; chart previews: {previews}" + Environment.NewLine +
                $"search shows the preset library as shared: {sharedPresetSearch}; Delete preset button available when presets exist: {deleteAvailable && buttonStillAvailable}; dialog selection: {deletionSelection}; " +
                $"preset deletion warns about all charts: {warning}; cancel keeps the preset selected: {cancelKeptPreset}; deletion resets only its charts: {deleted}; the editor returns to Original: {editorReset}" + Environment.NewLine +
                $"Color picker, duplicates, overlap, full row, right-click and Delete: {myColors}; theme save, recall, cancel, delete and reset: {myThemes}" + Environment.NewLine +
                $"Classic layout switches and restores in place: {classicLayout}{(classicLayout ? "" : " (rows " + how + ")")}; own colors and shapes on any theme: {ownLook}; bars, marks and room of the rows: {rowLook}; the same in the picture beside them: {pictured}; drawn progress: {drawn}; animations: {motion}; zoom: {zoom}; font, sharpness and text colors: {letters} ({usualWidth:0} to {otherWidth:0} wide, {drawnAs}; restored {lettersNow}); sidebar width: {sidebar}; size units, decimals and date display: {sizes}; folder preview and emphasis: {folderDisplay}; hide empty folders: {exploreRows}; remember recent searches: {remember}" + Environment.NewLine +
                (passed ? "SETTINGS SEARCH PASSED" : "SETTINGS SEARCH FAILED"));
            if (!passed) throw new InvalidOperationException("Settings checks failed. See settings-search.txt.");
        }
    }
}
#endif
