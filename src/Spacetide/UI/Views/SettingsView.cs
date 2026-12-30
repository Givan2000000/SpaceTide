using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// Every preference in one place, in sections listed beside the page: one section shows at a time, and the search
    /// over them finds a setting in any of them.  Each row is one sentence and one control; changes apply at once and
    /// are saved automatically.  Every section looks alike: its settings in one column, which scrolls, and beside them,
    /// always in sight, what they change as it is now.  In a small window that picture stands over the settings, shorter.
    /// The page keeps its search, focus and scroll position when a setting changes elsewhere.
    /// </summary>
    public sealed partial class SettingsView : UserControl, IActivatable, IPageBar
    {
        readonly MainWindow _main;

        /// <summary>A section of the page: its place in the list beside it, and how it puts its cards on the page.</summary>
        sealed class Category
        {
            public string Key, Name, Icon, Ink;
            public Action<Panel> Add;
            public Func<bool, FrameworkElement> Preview;   // what its settings change, as it is now; the short form where there is little room
            public RadioButton Nav;
            public TextBlock NavCount;       // how many settings the search found in it
            public bool Reusable;            // these cards have no folds and CanReuse checks their live values
            public FrameworkElement SearchTitle;
            public int NavFound = -1;
            public readonly Decorator Slot = new Decorator { Visibility = Visibility.Collapsed };
            public StackPanel Group;         // its part of the search's results
            public TextBlock GroupCount;
            public readonly List<CardInfo> Cards = new List<CardInfo>();
            public int Found;                // how many of its settings the search found
        }

        readonly Category[] _categories;
        /// <summary>The section on show, while the app runs.</summary>
        static string _shown = "general";
        bool _syncingNav;

        // The settings and their preview side by side need this much room; the settings have their share of it, up to a line that is
        // still easily read from its name to its control, and the preview is shown whole where it is not lower than this.
        internal const double PreviewBeside = 900;
        const double SettingsShare = 0.56, WidestSettings = 756, WidestPreview = 760, WholePreview = 560, LeastHeight = 380;

        readonly SearchBox _search = new SearchBox { Tag = Words.Get("Filter settings") + "|" + Words.Get("Filter"), OffersRegex = false, ToolTip = null };
        readonly StackPanel _nav = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        readonly StackPanel _body = new StackPanel();
        readonly ScrollViewer _scroll;
        readonly TextBlock _where = new TextBlock { FontWeight = FontWeights.SemiBold }, _title = V.Text("", "PaneTitle");
        readonly TextBlock _summary = V.Text("", brush: V.Res("Muted"));
        readonly Pane _beside = new Pane { Margin = new Thickness(Pane.Line, 0, 0, 0) };
        readonly Decorator _besideSlot = new Decorator { Margin = V.Space(16, 6, 16, 12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        // (as high for every section, so that the settings under it stay in their place)
        readonly Border _above = new Border { Padding = V.Space(16, 0, 16, 12), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = V.Res("Line"), Height = 190 };
        readonly Grid _room = new Grid();
        bool _searched;   // the cards were built to be searched: every section's, nothing folded away
        readonly List<CardInfo> _cards = new List<CardInfo>();
        Category _building;   // the section whose cards are being made

        public PageBar Bar { get; }

        public SettingsView(MainWindow main)
        {
            _main = main;
            // A menu editor can change the Explorer commands while Settings is open.
            Loaded += (s, e) =>
            {
                _main.Activated += CheckExplorerCommands;
                FolderKinds.Ready += KindsReady;
            };
            Unloaded += (s, e) =>
            {
                _main.Activated -= CheckExplorerCommands;
                FolderKinds.Ready -= KindsReady;
                ForgetPreview();
                _takenOff.Clear();   // what was taken off the ignore list can be put back until the page is left
            };
            _categories = new[]
            {
                NewSection("general", "General", "IcCog", "Text2", AddGeneral, GeneralPreview, reusable: true),
                NewSection("keyboard", "Keyboard", "IcCase", "Accent2", AddKeyboard, KeyboardPreview, reusable: true),
                NewSection("explorer", "File Explorer", "IcOpenExternal", "FolderIcon", AddExplorer, ExplorerPreview, reusable: true),
                NewSection("theme", "Theme", "IcSparkle", "Accent", AddTheme, small => Scene(null, new LookPreview(small)), reusable: true),
                NewSection("charts", "Charts", "IcPie", "ItemInkImages", AddCharts, ShowChart),
                NewSection("text", "Text and size", "IcText", "ItemInkCode", AddText, small => Scene(null, new LookPreview(small)), reusable: true),
                NewSection("layout", "Layout", "IcArrange", "ItemInkArchives", AddLayout, LayoutPreview, reusable: true),
                NewSection("motion", "Motion", "IcPulse", "Accent2", AddMotion, MotionPreview, reusable: true),
                NewSection("sizes", "Sizes and dates", "IcSizes", "Warning", AddSizes, SizesPreview, reusable: true),
                NewSection("explore", "Disk usage", "IcTreemap", "FolderIcon", AddExploreSettings, ExplorePreview),
                NewSection("commander", "File manager", "IcColumns", "Accent", AddCommander, CommanderPreview, reusable: true),
                NewSection("changes", "Disk changes", "IcHistory", "Accent2", AddChanges, ChangesPreview),
                NewSection("transfers", "Copy / Move", "IcCopy", "Success", AddTransfers, TransfersPreview, reusable: true),
                NewSection("scanning", "Scanning", "IcSpeed", "Warning", AddScanning, ScanningPreview, reusable: true),
                NewSection("ignore", "Ignore list", "IcShield", "DangerText", AddIgnoreList, IgnorePreview),
                NewSection("schedule", "Scheduled scans", "IcCalendar", "Accent2", AddSchedule, SchedulePreview, reusable: true),
                NewSection("data", "History and data", "IcHistory", "Success", AddData, DataPreview),
            };
            foreach (var c in _categories)
            {
                string group = c.Key switch { "general" => "Application", "theme" => "Appearance", "explore" => "Tools", "scanning" => "Scans and storage", _ => null };
                if (group != null)
                {
                    var label = V.Text(Words.Get(group), "Label");
                    label.Margin = V.Space(left: 21, top: _nav.Children.Count == 0 ? 4 : 14, bottom: 5);
                    _nav.Children.Add(label);
                }
                _nav.Children.Add(NavItem(c));
                _body.Children.Add(c.Slot);
            }

            AutomationProperties.SetName(_search, Words.Get("Filter settings"));
            _search.FilterChanged += (s, e) =>
            {
                _looksAt = null;
                // When the chart changes, keep the other sections that are still current.
                if (Searching != _searched || (_searched && EditorKind() != _shownEditor)) SetSearchMode();
                else Filter();
                _scroll.ScrollToTop();   // other results, the best ones first
            };
            _search.PreviewKeyDown += (s, e) =>
            {
                if ((e.Key == Key.Enter || e.Key == Key.Down) && _searched && FocusFirstResult()) e.Handled = true;
            };
            var arrow = V.Icon("IcChevronRight", 9, V.Res("Muted"));
            arrow.Margin = V.Space(left: 9, top: 1, right: 9, bottom: -1);   // (on the middle of the letters)
            var name = V.Text(Words.Get("Settings"));
            Bar = new PageBar
            {
                Start = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { name, arrow, _where } },
                Top = new ListTop { Box = _search },
            };

            // (the bar lies in the room at the end of the rows: they are as wide whether a section scrolls or not)
            var content = new Border { Child = _body };
            content.SetResourceReference(Border.PaddingProperty, "SettingsPagePadding");
            _scroll = new ScrollViewer { Content = content, Style = V.StyleOf("PageScroll"), Resources = { ["PageBarMargin"] = new Thickness(-12, 0, 0, 0) } };
            _scroll.ScrollChanged += (s, e) =>
            {
                if (e.OriginalSource != _scroll) return;
                QueueViewport();
                KeepIgnoreHead();
            };
            _scroll.SizeChanged += (s, e) => FitIgnoreHint();
            _search.GotKeyboardFocus += (s, e) => BuildAhead();
            // what a search found is of many sections: the preview goes with the setting in hand
            _body.GotKeyboardFocus += (s, e) =>
            {
                if (!_searched || !(e.NewFocus is DependencyObject at)) return;
                _looksAt = Array.Find(_categories, c => c.Group?.IsAncestorOf(at) == true) ?? _looksAt;
                PlacePreview();
            };

            _summary.Margin = V.Space(left: 14);
            _summary.TextTrimming = TextTrimming.CharacterEllipsis;
            _summary.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(_above, Dock.Top);
            _room.Children.Add(new Pane { Child = Part(new DockPanel { Children = { _title, _summary } }, new DockPanel { Children = { _above, _scroll } }, 16) });
            _beside.Child = Part(V.Text(Words.Get("Preview"), "PaneTitle"), new Grid { ClipToBounds = true, Children = { _besideSlot } }, 16);
            Grid.SetColumn(_beside, 1);
            _room.Children.Add(_beside);
            _room.ColumnDefinitions.Add(new ColumnDefinition());
            _room.ColumnDefinitions.Add(new ColumnDefinition());
            _room.SizeChanged += (s, e) => PlacePreview();
            DockPanel.SetDock(Bar.Top, Dock.Top);
            var list = new ScrollViewer
            {
                Content = _nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
            };
            list.ScrollChanged += (s, e) =>
            {
                if (e.ViewportHeightChange != 0 || e.ExtentHeightChange != 0) ShowNavItem();
            };
            var navigation = new DockPanel { Children = { Bar.Top, list } };
            // each name on one line, with room for the count of what a search found in it and for the scroll bar of a low window
            _nav.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var panes = new TwoPanes();
            panes.BeginInit();
            (panes.Key, panes.Labels, panes.Usual, panes.LeastList, panes.LeastSide) = ("settings", "Categories|Settings", 0.16, Math.Min(260, Math.Ceiling(_nav.DesiredSize.Width) + 40), 440);
            (panes.List, panes.Side, panes.SidePlain) = (navigation, _room, true);
            panes.EndInit();
            Content = panes;
            TakeDropsForIgnoreList();
        }

        static DockPanel Part(FrameworkElement title, UIElement content, int indent)
        {
            var head = new Border { Style = V.StyleOf("PaneHead"), Height = ListTop.Alone, Padding = V.Space(left: indent, right: indent), Child = title };
            DockPanel.SetDock(head, Dock.Top);
            return new DockPanel { Children = { head, content } };
        }

        Category _looksAt;   // while the page is searched: the section of the setting in hand
        (Category Section, object Chart, bool Beside, bool Small) _shows;
        bool _previewQueued;

        /// <summary>What the section on show changes, beside its settings or, in a narrow window, shorter and over them.</summary>
        void PlacePreview()
        {
            double width = _room.ActualWidth, height = _room.ActualHeight;
            if (width == 0) return;
            bool beside = width >= PreviewBeside;
            double settings = beside ? Math.Min(WidestSettings, Math.Floor(width * SettingsShare)) : width;
            _room.ColumnDefinitions[0].Width = beside ? new GridLength(settings) : new GridLength(1, GridUnitType.Star);
            _room.ColumnDefinitions[1].Width = beside ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            _besideSlot.Width = beside ? Math.Min(WidestPreview, width - settings - 43) : 0;
            bool above = !beside && !_searched && height >= LeastHeight;
            Show(_beside, beside);
            Show(_above, above);
            var section = !beside && !above ? null : !_searched ? Shown : _looksAt ?? Array.Find(_categories, c => c.Found > 0);
            var shows = (section, section?.Key == "charts" ? (object)_shownEditor : null, beside, !beside || height < WholePreview);
            if (shows.Equals(_shows)) return;
            ForgetPreview();
            _shows = shows;
            Show((FrameworkElement)_beside.Child, section != null);   // (a search that finds nothing has nothing to show)
            if (section == null) return;
            var preview = section.Preview(shows.Item4);
            if (beside)
            {
                _besideSlot.VerticalAlignment = section.Key == "motion" ? VerticalAlignment.Stretch : VerticalAlignment.Top;
                _besideSlot.Child = preview;
            }
            else _above.Child = preview;
        }

        /// <summary>Nothing of it is kept while it is not seen.</summary>
        void ForgetPreview()
        {
            _shows = default;
            _besideSlot.Child = _above.Child = null;
            _besideChart = null;
        }

        /// <summary>The preview made again: something was changed.  Once, however much changes with it.</summary>
        void RefreshPreview()
        {
            if (_previewQueued) return;
            _previewQueued = true;
            // (figures read off the window's thread can be there before a page just opened is loaded)
            Dispatcher.BeginInvoke(IsLoaded ? DispatcherPriority.DataBind : DispatcherPriority.Input, new Action(() =>
            {
                _previewQueued = false;
                if (!IsLoaded) return;
                if (_besideChart != null)   // the same chart, drawn anew
                {
                    _besideChart.Update();
                    return;
                }
                ForgetPreview();
                PlacePreview();
            }));
        }

        static Category NewSection(string key, string name, string icon, string ink, Action<Panel> add, Func<bool, FrameworkElement> preview, bool reusable = false) =>
            new Category { Key = key, Name = Words.Get(name), Icon = icon, Ink = ink, Add = add, Reusable = reusable, Preview = preview };

        public void Activated()
        {
            if (_searched || !CurrentControls || !CanReuse(Shown)) Build();
            else
            {
                foreach (var c in _categories)
                    if (c != Shown) Discard(c);
                PlacePreview();
                QueueViewport();
            }
        }

        /// <summary>Shows the settings as they are now (something outside this page changed one).</summary>
        public void Refresh() => Build();

        internal void ShowTaskAnimation() => _search.Text = Words.Get("Task animation");

        /// <summary>Opens a section of the page, as a click on its name in the list does (the search is emptied).</summary>
        internal void ShowCategory(string key)
        {
            _shown = Array.Exists(_categories, c => c.Key == key) ? key : _categories[0].Key;
            if (_search.Text.Length > 0) _search.Text = "";   // builds the section
            else Build();
            _scroll.ScrollToTop();
        }

        /// <summary>Made again after a choice on it changed what it shows, with the keyboard where it was.</summary>
        void Rebuild()
        {
            var at = Keyboard.FocusedElement;
            string group = (at as RadioButton)?.GroupName;
            string title = at is CheckBox ? RowWith(row => row.Control == at)?.TitleText : null;
            // A shorter page can leave the old request past the bottom. Keep the
            // position actually on screen when those rows come back.
            double offset = _scroll.VerticalOffset;
            bool bottom = offset > 0 && offset >= _scroll.ScrollableHeight - 1;
            Build();
            _scroll.UpdateLayout();
            _scroll.ScrollToVerticalOffset(bottom ? _scroll.ScrollableHeight : Math.Min(offset, _scroll.ScrollableHeight));
            if (string.IsNullOrEmpty(group) && title == null) return;
            _scroll.UpdateLayout();
            if (title != null) RowWith(row => row.TitleText == title)?.Control.Focus();
            else FindChecked(_body, group)?.Focus();
        }

        SettingRow RowWith(Func<SettingRow, bool> wanted) => _cards.SelectMany(card => card.Rows).Select(at => at.Row).FirstOrDefault(wanted);

        static RadioButton FindChecked(DependencyObject root, string group)
        {
            if (root is RadioButton radio) return radio.GroupName == group && radio.IsChecked == true ? radio : null;
            for (int i = 0, count = VisualTreeHelper.GetChildrenCount(root); i < count; i++)
                if (FindChecked(VisualTreeHelper.GetChild(root, i), group) is RadioButton found) return found;
            return null;
        }

        internal void ShowCard(string section, string heading)
        {
            heading = Words.Get(heading);
            ShowCategory(section);
            _scroll.UpdateLayout();
            var card = _cards.Find(c => c.Heading == heading)?.Card;
            if (card != null) _scroll.ScrollToVerticalOffset(Math.Max(0, card.TranslatePoint(new Point(), (UIElement)_scroll.Content).Y - 8));
        }

        /// <summary>Ctrl+F: the keyboard to the search box, unless it is there already (then Ctrl+F is Search's).</summary>
        internal bool FocusSearch()
        {
            if (_search.IsKeyboardFocusWithin) return false;
            _search.Focus();
            _search.SelectAll();
            return true;
        }

#if TESTS
        internal ScrollViewer Scroller => _scroll;
        internal SearchBox SearchField => _search;
        /// <summary>What the section's settings change, beside them or over them; null while there is none.</summary>
        internal FrameworkElement ShownPreview => (FrameworkElement)(_besideSlot.Child ?? _above.Child);
        internal bool SmallPreview => _shows.Small;
        internal Grid Room => _room;
        internal int SectionsReady => _categories.Count(c => c.Group != null);
        /// <summary>The line over the settings: the section on show, or what a search found.</summary>
        internal IEnumerable<string> HeadTexts => new[] { _title.Text, _summary.Text };
        internal IEnumerable<string> CategoryKeys { get { foreach (var c in _categories) yield return c.Key; } }
#endif

        static Settings S => Settings.Current;

        bool Searching => _search.Text.Trim().Length > 0;

        Category Shown => Array.Find(_categories, c => c.Key == _shown) ?? _categories[0];

        // ------------------------------------------------------------------ the list of sections

        RadioButton NavItem(Category c)
        {
            var name = new TextBlock { Text = c.Name, Style = V.StyleOf("OwnInk"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var item = new RadioButton
            {
                Style = V.StyleOf("SettingsSection"), GroupName = "settings-section", Content = name,
                IsChecked = c.Key == _shown,
            };
            item.SetResourceReference(BorderBrushProperty, c.Ink);
            item.SetResourceReference(TagProperty, c.Icon);
            AutomationProperties.SetName(item, c.Name);
            AutomationProperties.SetAutomationId(item, "settings-section-" + c.Key);
            item.Checked += (s, e) =>
            {
                if (_syncingNav) return;
                if (_searched) { JumpTo(c); return; }   // the search's results stay: its part of them comes up
                _shown = c.Key;
                Build();
                _scroll.ScrollToTop();
            };
            c.Nav = item;
            return item;
        }

        static void AddNavCount(Category c)
        {
            var name = (TextBlock)c.Nav.Content;
            c.Nav.Content = null;
            // (beside the first line of a name that is too long for one)
            c.NavCount = new TextBlock { Style = V.StyleOf("OwnInk"), Opacity = 0.7, VerticalAlignment = VerticalAlignment.Top, Margin = V.Space(left: 8) };
            var content = new DockPanel();
            DockPanel.SetDock(c.NavCount, Dock.Right);
            content.Children.Add(c.NavCount);
            content.Children.Add(name);
            c.Nav.Content = content;
        }

        /// <summary>The list says which section is on show, or, while the page is searched, how much each has.</summary>
        void SyncNav()
        {
            _syncingNav = true;
            foreach (var c in _categories)
            {
                if (!_searched)
                {
                    c.Nav.IsChecked = c.Key == _shown;
                    if (c.NavFound == -1) continue;
                    c.NavFound = -1;
                    c.Nav.IsEnabled = true;
                    if (c.NavCount != null) Show(c.NavCount, false);
                    AutomationProperties.SetItemStatus(c.Nav, "");
                    continue;
                }
                int n = c.Found;
                c.Nav.IsChecked = false;   // the results are every section's; a click brings one's part up
                if (n == c.NavFound) continue;
                c.NavFound = n;
                c.Nav.IsEnabled = n > 0;
                if (n > 0)
                {
                    if (c.NavCount == null) AddNavCount(c);
                    c.NavCount.Text = n.ToString();
                }
                if (c.NavCount != null) Show(c.NavCount, n > 0);
                AutomationProperties.SetItemStatus(c.Nav, n == 1 ? Words.Get("1 setting found") : string.Format(Words.Get("{0} settings found"), n));
            }
            _syncingNav = false;
            ShowNavItem();
        }

        // Show all matching sections if they fit, otherwise the first, without taking focus from the search box.
        void ShowNavItem()
        {
            var first = (_searched ? Array.Find(_categories, c => c.Found > 0) : Shown)?.Nav;
            if (first == null) return;
            var last = _searched ? Array.FindLast(_categories, c => c.Found > 0)?.Nav : first;
            if (last != first && V.Above<ScrollContentPresenter>(first) is { } room)
            {
                double top = first.TranslatePoint(new Point(), _nav).Y;
                double bottom = last.TranslatePoint(new Point(0, last.ActualHeight), _nav).Y;
                if (bottom > top && bottom - top <= room.ActualHeight)
                {
                    if (!V.InSight(first) || !V.InSight(last)) _nav.BringIntoView(new Rect(0, top, _nav.ActualWidth, bottom - top));
                    return;
                }
            }
            if (!V.InSight(first)) first.BringIntoView();
        }

        /// <summary>A section's part of the search's results to the top of the page.</summary>
        void JumpTo(Category c)
        {
            if (c.Group == null || c.Found == 0) return;
            ShowAllGroups();
            _scroll.UpdateLayout();
            var at = c.Group.TranslatePoint(new Point(), (UIElement)_scroll.Content);
            _scroll.ScrollToVerticalOffset(Math.Max(0, at.Y - 8));
        }

        // ------------------------------------------------------------------ building blocks

        /// <summary>A card of the page, with what the search needs of it.</summary>
        sealed class CardInfo
        {
            public Border Card;
            public string Heading;
            public Category Section;
            public readonly List<(SettingRow Row, Border Line)> Rows = new List<(SettingRow Row, Border Line)>();
        }

        Border Section(string title, params FrameworkElement[] rows)
        {
            var card = new Border { Style = V.StyleOf("Card") };
            card.SetResourceReference(MarginProperty, "SectionMargin");
            card.SetResourceReference(Border.PaddingProperty, "SectionPadding");
            card.SetResourceReference(Border.BorderThicknessProperty, "SectionEdge");
            var sp = new StackPanel();
            title = Words.Get(title);
            sp.Children.Add(new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = V.Res("Line"), Padding = V.Space(top: 6, bottom: 8), Child = V.Text(title, "H3", size: 14) });
            var info = new CardInfo { Card = card, Heading = title, Section = _building };
            bool first = true;
            foreach (var row in rows)
            {
                if (row == null) continue;   // a row that does not apply as things are set
                if (row is MoreRows more)   // the page is searched: its rows are the card's, each with its own line
                {
                    sp.Children.Add(more);
                    info.Rows.AddRange(more.Rows);
                }
                else
                {
                    var line = first ? null : new Border { Height = 1, Background = V.Res("Line") };
                    if (line != null) sp.Children.Add(line);
                    sp.Children.Add(row);
                    if (row is SettingRow setting) info.Rows.Add((setting, line));
                }
                first = false;
            }
            card.Child = sp;
            _building.Cards.Add(info);
            return card;
        }

        Border Section(string title, List<FrameworkElement> rows) => Section(title, rows.ToArray());

        /// <summary>The rows under a collapsed group, each with the line over it.</summary>
        sealed class MoreRows : StackPanel
        {
            public readonly List<(SettingRow Row, Border Line)> Rows = new List<(SettingRow Row, Border Line)>();
        }

        /// <summary>The settings of a section most people leave alone, grouped by topic (the same fold as
        /// everywhere, <see cref="V.Fold"/>); open from the start when one of them was changed.  While the page is
        /// searched nothing is folded away: the rows come back as they are, for the search to show the ones it finds.</summary>
        FrameworkElement More(string key, string title, bool changed, params FrameworkElement[] rows)
        {
            var sp = new MoreRows();
            foreach (var r in rows)
            {
                if (r == null) continue;
                var line = new Border { Height = 1, Background = V.Res("Line") };
                sp.Children.Add(line);
                sp.Children.Add(r);
                if (r is SettingRow setting) sp.Rows.Add((setting, line));
            }
            if (_searched) return sp;
            title = Words.Get(title);
            var fold = V.Fold("settings-" + key, title, title, changed, sp);
            fold.Margin = V.Space(top: 2);
            return fold;
        }

        /// <summary>
        /// One setting: its name and sentence on the left, its control on the right - or its control under them, where the
        /// sentence would need more than two lines beside it (a narrow page, a wide control).
        /// </summary>
        sealed class SettingRow : Panel
        {
            internal readonly TextBlock Title, About;
            internal readonly string TitleText, AboutText;   // as written, for the marks of a search to be taken off again
            internal readonly FrameworkElement Control;
            internal readonly bool Wide;          // a list under its name, the whole width
            internal bool AboutBelow;            // keep a choice still when its explanation changes
            internal string Keys;                 // the other words people use for it
            internal string Folded;               // all it says, as the search compares it
            internal string[] FoldedWords;
            internal bool Match;
            internal int MarkedQuery;
            internal bool TitleMarked, AboutMarked;   // the search's words are marked in its name, in its sentence
            bool _stacked;

            const double Space = 24, LeastText = 230, Under = 10, Line = 17, Small = 60;

            internal SettingRow(string title, string about, FrameworkElement control, bool wide, string says = null)
            {
                TitleText = Words.Get(title);
                AboutText = says ?? Words.Get(about);   // (what it says now is put together already)
                Title = new TextBlock { Text = TitleText, FontSize = 13.5, Foreground = V.Res("Text"), TextWrapping = TextWrapping.Wrap };
                Children.Add(Title);
                if (!string.IsNullOrEmpty(AboutText))
                {
                    About = new TextBlock { Text = AboutText, Style = V.StyleOf("Caption"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = V.Space(top: 3), LineHeight = Line };
                    Children.Add(About);
                }
                Control = control;
                Wide = wide;
                SearchWords.TryGetValue(title, out string keys);
                Keys = TitleText == title ? keys : title + " " + keys;
                SetResourceReference(MarginProperty, "SettingMargin");
                Children.Add(control);
            }

            double TextHeight => Title.DesiredSize.Height + (About?.DesiredSize.Height ?? 0);

            protected override Size MeasureOverride(Size available)
            {
                var full = new Size(available.Width, double.PositiveInfinity);
                Control.Measure(Wide ? full : new Size(double.PositiveInfinity, double.PositiveInfinity));
                var control = Control.DesiredSize;
                double room = available.Width - control.Width - Space;
                _stacked = !Wide && room < LeastText;
                if (!Wide && !_stacked && About != null && control.Width > Small)   // (a check box leaves the sentence its room)
                {
                    About.Measure(new Size(room, double.PositiveInfinity));
                    _stacked = About.DesiredSize.Height > 2.5 * Line + About.Margin.Top;
                }
                if (_stacked)
                {
                    Control.Measure(full);
                    control = Control.DesiredSize;
                }
                bool under = Wide || _stacked;
                var label = under ? full : new Size(room, double.PositiveInfinity);
                Title.Measure(label);
                About?.Measure(label);
                double textWidth = Math.Max(Title.DesiredSize.Width, About?.DesiredSize.Width ?? 0);
                double width = Wide ? Math.Max(textWidth, control.Width) :
                    double.IsInfinity(available.Width) ? textWidth + Space + control.Width : available.Width;
                return new Size(width, under ? TextHeight + (_stacked ? Under : 0) + control.Height : Math.Max(TextHeight, control.Height));
            }

            protected override Size ArrangeOverride(Size final)
            {
                var control = Control.DesiredSize;
                bool under = Wide || _stacked;
                // (a name alone stands on the line of its button's words, which sit a little above the middle)
                double top = under ? 0 : (final.Height - TextHeight - (About == null ? 2 : 0)) / 2;
                double width = under ? final.Width : Math.Max(0, final.Width - control.Width - Space);
                Title.Arrange(new Rect(0, top, width, Title.DesiredSize.Height));
                About?.Arrange(new Rect(0, top + Title.DesiredSize.Height + (AboutBelow ? control.Height : 0), width, About.DesiredSize.Height));
                if (under)
                    Control.Arrange(new Rect(0, AboutBelow ? Title.DesiredSize.Height : TextHeight + (_stacked ? Under : 0),
                        Wide ? final.Width : Math.Min(control.Width, final.Width), control.Height));
                else
                    Control.Arrange(new Rect(final.Width - control.Width, (final.Height - control.Height) / 2, control.Width, control.Height));
                return final;
            }
        }

        static FrameworkElement Row(string title, string description, FrameworkElement control)
        {
            var row = new SettingRow(title, description, control, wide: false);
            AutomationProperties.SetLabeledBy(control, row.Title);
            if (description != null) AutomationProperties.SetHelpText(control, row.AboutText);
            return row;
        }

        /// <summary>A row whose content takes the whole width under its title (lists, samples to choose from).</summary>
        static FrameworkElement Wide(string title, FrameworkElement content, string about = null, bool aboutBelow = false)
        {
            content.Margin = V.Space(top: 8);
            return new SettingRow(title, about, content, wide: true) { AboutBelow = aboutBelow };
        }

        /// <summary>A setting was changed: it is saved straight away, and the preview shows it.</summary>
        void Changed()
        {
            S.Save();
            RefreshPreview();
        }

        /// <summary>One of several, each shown as what it looks like over its name.</summary>
        FillPanel Tiles<T>(string group, double width, T current, Action<T> set, IEnumerable<(string Label, T Value, FrameworkElement Sample)> options, bool even = false)
        {
            var tiles = new FillPanel { MinItemWidth = width, Gap = 4, FitContent = true, ShareRow = true, Even = even };
            foreach (var (label, value, sample) in options)
            {
                var tile = new RadioButton { Style = V.StyleOf("PickTile"), GroupName = "settings-" + group, Content = sample, Tag = label, IsChecked = Equals(value, current) };
                AutomationProperties.SetName(tile, label);
                tile.Checked += (s, e) =>
                {
                    set(value);
                    Changed();
                };
                tiles.Children.Add(tile);
            }
            return tiles;
        }

        static FrameworkElement Pair(FrameworkElement text, FrameworkElement button)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            text.Margin = V.Space(right: 14);
            text.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(text);
            sp.Children.Add(button);
            return sp;
        }

        /// <summary>On or off.</summary>
        CheckBox Toggle(bool value, Action<bool> set)
        {
            var c = new CheckBox { IsChecked = value };
            c.Checked += (s, e) => { set(true); Changed(); };
            c.Unchecked += (s, e) => { set(false); Changed(); };
            return c;
        }

        const int SideBySide = 460;

        /// <summary>One of several words: side by side, so that each is seen and one click away, or a drop-down where they are wider than this.</summary>
        FrameworkElement Choice<T>(string group, T current, Action<T> set, params (string Label, T Value)[] options)
        {
            void Take(T value)
            {
                set(value);
                Changed();
            }
            if (options.Sum(option => option.Label.Length * 7 + 22) > SideBySide) return Picker.Of("", "settings-" + group, current, Take, options);
            var host = V.Segments("settings-" + group, current, Take, options);
            host.HorizontalAlignment = HorizontalAlignment.Stretch;   // the row places it
            host.SetResourceReference(MarginProperty, "SettingChoiceMargin");
            return host;
        }
    }
}
