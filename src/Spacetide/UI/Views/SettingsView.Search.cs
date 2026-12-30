using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        StackPanel _nothing;
        TextBlock _nothingTitle;
        string[] _markWords;
        bool _near;
        int _marking;   // the search whose words are to be marked: a later one calls off an earlier one's marks
        int _builds;        // which build of the page this is: sections still to come from an earlier one are left out
        int _shownGroups;   // the sections of the search's results on the page so far
        const int FirstScreen = 12;   // settings: about what a window shows

        /// <summary>
        /// The other words people use for a setting, by its name: found by them as by its own ("dark mode" finds Light
        /// or dark, "zoom" Interface size).  Not shown anywhere.
        /// </summary>
        static readonly Dictionary<string, string> SearchWords = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Display language"] = "language windows automatic locale idioma langue sprache lingua язык 语言 言語 언어 اللغة भाषा bahasa",
            ["Regional format"] = "region locale country culture language date time number clock 24-hour 12-hour am pm decimal comma calendar format windows automatic",
            ["Save and reopen scans"] = "cache restore remember last scan results startup open",
            ["Refresh on startup"] = "update rescan check open start launch changes f5 last scan",
            ["Show startup scan progress"] = "progress card update",
            ["Always start as administrator"] = "admin elevated elevation uac rights permissions run as fast scan",
            ["Color-blind mode"] = "colorblind colour blindness deuteranopia protanopia tritanopia red green accessibility contrast palette",
            ["Start page"] = "first home default launch opens tab section",
            ["Fast scan reminder"] = "admin notice message prompt warning administrator restart",
            ["Copy and move in File Explorer"] = "quick transfer copy move paste cut clipboard verify shell ctrl+v chooser keyboard shortcut handler teracopy default ask immediate restore previous",
            ["New panels open"] = "commander pane start folder location drives view sort order ascending descending columns layout thumbnails tiles photos dual two panes onecommander q-dir total commander file manager",
            ["Open folders with"] = "commander one click single click double click navigate navigation mouse",
            ["Details"] = "commander preview pane picture text information",
            ["Folder columns"] = "commander miller columns tree parent folders",
            ["Show hidden items"] = "commander hidden files system dot files",
            ["Color by file type"] = "commander names ink highlight categories extensions",
            ["Count folder sizes"] = "commander folder size calculate directories",
            ["Filter while typing"] = "commander quick filter jump type ahead find name",
            ["Use this window in SpaceTide too"] = "paste drop drag copy move inside app explore commander panels transfer window tasks",
            ["Review before pasting"] = "confirm ask first explorer paste options destination replace skip file managers transfers",
            ["Progress bar in File Explorer"] = "copy move paste window load loading motion animation still segmented pacman pac man indicator transfer",
            ["Keep the copy window open"] = "transfer summary results window automatic close paste report successful problems",
            ["Auto verify"] = "check each copy integrity read back after copying files explorer paste verify all files at the end verification automatic",
            ["Hash algorithm"] = "checksum xxhash xxh64 xxh3 chainhash duplicate verification compare",
            ["SpaceTide… in the right-click menu"] = "context menu right click shell integration analyze send to shortcut open folder drive background scan with spacetide",
            ["Copy, Move and Paste commands from older versions of SpaceTide"] = "remove legacy old preview right click shortcut context menu file explorer paste and replace",
            ["Remove remaining scan commands"] = "file explorer context menu right click shortcut open folder drive background",
            ["Tasks at once"] = "run several number queue parallel jobs concurrent one at a time background",
            ["Show tray icon"] = "notification area system tray systray clock corner hide remove always",
            ["Keep running in the system tray"] = "notification area background minimize close icon clock startup sign in tasks after closing",
            ["Low space warning"] = "disk space alerts threshold percentage gigabytes free nearly full warn",
            ["Start in the tray at sign-in"] = "startup boot login logon autostart autorun with windows scheduled scans permissions",
            ["Show alerts"] = "disk space alerts notification warning popup message card low free space full drive used off disable",
            ["When a drive fills up quickly"] = "disk space alerts notification warning used grows growth",
            ["Drives to watch"] = "disk space alerts notification warning monitor ignore exclude usb stick",
            ["Restore default settings"] = "reset defaults factory original",
            ["Light or dark"] = "theme dark mode night mode light mode colors color scheme appearance windows same follow",
            ["Dark theme"] = "palette colors look skin accent high contrast retro terminal blueprint winamp",
            ["Light theme"] = "palette colors look skin accent high contrast retro windows",
            ["Accent color"] = "theme highlight color custom",
            ["Selected items"] = "selection color highlight chosen custom row tile tab",
            ["Buttons"] = "shape style flat raised outlined round plate",
            ["Corners"] = "round square radius edges",
            ["Row height"] = "density compact spacing padding lists",
            ["Symbols before names"] = "icons files folders tiles dots none",
            ["Folder colors"] = "icons yellow contents kind same fill file count size",
            ["Size bars"] = "size proportion bars behind rows stripes line column background",
            ["Moving charts"] = "motion animation ripple flow copy move",
            ["Icon theme"] = "icons symbols style pack shapes outline line pixel retro navigation toolbar files folders",
            ["Icons of the pages"] = "tabs title row symbols navigation names",
            ["Page names"] = "sidebar navigation tabs title bar list menu tools ctrl+b side",
            ["Page icon colors"] = "icons navigation colours colorful monochrome multicolor accent",
            ["Simple view"] = "fewer tools more tools basic beginner minimal sidebar",
            ["Classic layout"] = "compact dense density padding rounded edges windows square corners tight spacing",
            ["Interface size"] = "scale zoom font text size dpi bigger smaller compact large screen fits content",
            ["Font"] = "typeface letters type family lettering",
            ["Sharpness"] = "cleartype smoothing antialiasing crisp blurry fuzzy font rendering letters",
            ["Text in the window"] = "font color colour letters foreground words",
            ["Text on charts"] = "font color colour letters labels names black white",
            ["Zoom"] = "scale magnify bigger smaller text size font ctrl wheel reset mouse",
            ["Width of the page list"] = "navigation menu tools list narrow wide panel drag edge",
            ["Divider size"] = "splitter resize grab handle pane",
            ["Task animation"] = "icons spinner chomper pacman pac man pulse progress indicator busy loading",
            ["Progress bars"] = "task load loading motion animation still sweep blocks segmented chomper pacman pac man progress indicator",
            ["Animations"] = "motion fade transitions effects reduce slide pages notifications windows",
            ["Memory use"] = "ram usage megabytes percent status line graph",
            ["How drives are scanned"] = "mft fast scan standard scan ntfs fat exfat method automatic administrator folder by folder",
            ["Folders read at once"] = "threads parallel cores cpu speed workers",
            ["Scan priority"] = "background games cpu performance slow low",
            ["Refresh changed folders"] = "change journal usn f5 update",
            ["Names in permission reports"] = "sid domain controller users groups security ntfs look up account ids",
            ["Track changes while SpaceTide is closed"] = "change journal helper background follow sign-in standard scans remember",
            ["Faster duplicate search"] = "raw fast hashing compare read duplicates directly from the drive administrator",
            ["Frequency"] = "schedule automatic timer hourly daily weekly monthly interval days time locations",
            ["Sizes"] = "on disk logical cloud onedrive allocated size on disk",
            ["Units"] = "kib mib gib 1024 1000 binary decimal",
            ["Size unit"] = "bytes kb mb gb tb pb format",
            ["Decimal places"] = "digits precision rounding decimals format",
            ["Paths on hover"] = "relative path absolute path full tooltip tip point pointer mouse location",
            ["Last change"] = "file date time format timestamp modified seconds age absolute relative",
            ["Default sorting for Disk usage"] = "sort order column name size files date ascending descending",
            ["Maintain sorting in Disk usage"] = "sort order column keep remember reset",
            ["Compare bars with"] = "percentage percent relative absolute parent folder total location windirstat share",
            ["Bold large folders"] = "highlight threshold emphasis treesize percentage emphasize share",
            ["Bar color"] = "size proportion bars color tree gradient levels windirstat kind type age folder level",
            ["Level colors"] = "size proportion bars color tree palette swatches",
            ["Hide empty folders"] = "empty folders zero bytes",
            ["Show free space"] = "drive capacity available unused disk space tree",
            ["Show unaccounted space"] = "unknown missing disk space tree",
            ["Show hard links"] = "hardlinks hardlink shared file names ntfs tree several paths",
            ["Ignored paths"] = "exclude exclusions ignore skip hide filtering files folders directories",
            ["Hidden folders"] = "exclude ignore skip filter patterns regex regular expressions wildcard leave out semicolons",
            ["Hidden files"] = "exclude ignore skip filter patterns regex regular expressions wildcard leave out semicolons",
            ["Only files named"] = "include filter patterns regex regular expressions wildcard show",
            ["Record every scan"] = "history snapshots changes growth",
            ["Remember recent searches"] = "history privacy suggestions",
            ["Recent searches"] = "history privacy suggestions clear search box terms",
            ["Data folder"] = "appdata location settings ini files",
            ["Portable preferences"] = "import export transfer settings ini copy themes charts new computer language appearance layout carry",
            ["Import scan history"] = "portable data old backup restore snapshots changes",
            ["Chart to customize"] = "graph visualization",
            ["Function keys at the bottom"] = "f1 f12 row bar buttons commander",
            ["All keys and commands"] = "shortcuts look up keyboard",
            ["Paste with SpaceTide"] = "ctrl+v file explorer",
            ["Copy window in File Explorer"] = "theme transfer move conflicts dark light colors",
            ["Copies at once in File Explorer"] = "queue transfers jobs parallel limit physical drive simultaneous paste",
            ["Files copied at once"] = "threads parallel limit speed",
            ["Verify moves between drives"] = "check destination delete original",
            ["Skip write confirmation for moves"] = "data loss risk flush ntfs",
            ["Wait until each copy is on the drive"] = "write confirmation cache flush usb network",
            ["Notes above lists"] = "hints tips messages",
            ["Chart shortcuts"] = "toolbar menu order four",
            ["Shared color presets"] = "save apply",
            ["Folder map free space"] = "capacity unaccounted drive",
            ["Older snapshots"] = "keep fewer daily weekly thin",
            ["Delete snapshots older than"] = "limit age days keep",
            ["Saved scan results"] = "reopen",
            ["Transfer history"] = "copies moves limit size oldest",
            ["Undo history"] = "renames moves records",
            ["Keep Undo history for moves"] = "paths file ids",
            ["Action log"] = "deletions permanent",
            ["Speed test results"] = "drive health benchmark",
            ["Hide files by size"] = "leave out filter",
            ["Hide files by age"] = "leave out changed days filter",
            ["Time between scans"] = "interval last scan",
            ["Scan time"] = "local clock",
            ["Days and time"] = "weekly local clock",
            ["Locations to scan"] = "saved groups drives",
            ["Scheduled scans so far"] = "when took found",
            ["Check automatically"] = "update updates newest version website spacetide.app reminders",
            ["Check for updates"] = "check now new versions website update manually",
            ["Skipped version"] = "update skip show again",
            ["Treemap gradient strength"] = "highlights shadows",
            ["Treemap brightness"] = "darken lighten",
            ["Treemap selection outline"] = "selected color",
            ["Treemap legend"] = "color key",
        };

        /// <summary>What the page says when the search finds nothing: the words it looked for, and some to try.</summary>
        FrameworkElement NothingFound()
        {
            _nothing = new StackPanel { Margin = V.Space(top: 40), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 480 };
            var sign = new ContentControl { Style = V.StyleOf("EmptySign") };
            sign.SetResourceReference(TagProperty, "IcSearch");
            _nothing.Children.Add(sign);
            _nothingTitle = V.Text("", "EmptyTitle");
            _nothingTitle.TextWrapping = TextWrapping.Wrap;
            _nothing.Children.Add(_nothingTitle);
            var hint = new TextBlock { Text = Words.Get("Check the spelling, or try one of these:"), Style = V.StyleOf("Sub"), TextAlignment = TextAlignment.Center, Margin = V.Space(top: 6) };
            _nothing.Children.Add(hint);
            StackPanel tries = null;
            foreach (string key in new[] { "Theme", "Zoom", "Tray", "Schedule", "Units", "Filters", "Treemap", "History" })
            {
                if (key == "Theme" || key == "Units")   // (two rows of four)
                    _nothing.Children.Add(tries = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = V.Space(top: tries == null ? 14 : 0) });
                string word = Words.Get(key);
                var button = V.Button(word, (s, e) =>
                {
                    _search.Text = word;
                    _search.Focus();
                    _search.CaretIndex = word.Length;
                }, "Quiet");
                button.Margin = V.Space(left: 4, right: 4, bottom: 8);
                tries.Children.Add(button);
            }
            return _nothing;
        }

        /// <summary>The top of a section's part of the search's results, with the way to the section itself.</summary>
        FrameworkElement GroupHeading(Category c)
        {
            var row = new DockPanel { Margin = V.Space(top: 14, bottom: 2) };
            var label = new TextBlock { Text = string.Format(Words.Get("Open {0}"), c.Name), Margin = V.Space(right: 7), Foreground = V.Res("Text"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var arrow = V.Icon("IcChevronRight", 9, V.Res("Text2"));
            arrow.Margin = V.Space(top: 1, bottom: -1);
            var open = new Button
            {
                Style = V.StyleOf("LinkButton"),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { label, arrow } },
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = string.Format(Words.Get("Show every setting in {0}"), c.Name),
            };
            System.Windows.Automation.AutomationProperties.SetName(open, label.Text);
            open.Click += (s, e) => ShowCategory(c.Key);
            DockPanel.SetDock(open, Dock.Right);
            row.Children.Add(open);
            var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(V.Icon(c.Icon, 15, V.Res(c.Ink)));
            var title = V.Text(c.Name, "H3");
            title.Margin = V.Space(left: 9);
            title.VerticalAlignment = VerticalAlignment.Center;
            name.Children.Add(title);
            c.GroupCount = V.Text("", "H3", weight: FontWeights.Normal);
            c.GroupCount.Margin = V.Space(left: 9);
            c.GroupCount.VerticalAlignment = VerticalAlignment.Center;
            c.GroupCount.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            name.Children.Add(c.GroupCount);
            row.Children.Add(name);
            return row;
        }

        /// <summary>
        /// Leaves on the page the settings that have every word of the search box in them (<see cref="SettingsSearch"/>):
        /// in their name, their sentence, their choices and buttons, the heading of their card or the name of their
        /// section ("appearance" shows that section whole), or the other words people use for them.  When none has
        /// every word, the ones a letter or two off are shown instead, and the page says so.  What was found is marked
        /// in each name and sentence once it is on screen, unless more is typed first: the marks cost more than the
        /// search.  Without a search the page is as <see cref="Build"/> made it.
        /// </summary>
        void Filter()
        {
            _marking++;
            if (!_searched)
            {
                SyncNav();
                return;
            }
            string[] words = SettingsSearch.Words(_search.Text, _categories.Select(c => c.Name).Concat(Charts.All.Select(chart => chart.Name)));
            bool near = false;
            int total = FindMatches(words, false);
            if (total == 0) total = FindMatches(words = SettingsSearch.Words(_search.Text), false);
            if (total == 0)
            {
                total = FindMatches(words, true);
                near = total > 0;
            }
            foreach (var card in _cards)
            {
                if (card.Section.Found == 0) continue;   // the section itself is hidden
                bool above = false;
                foreach (var (row, line) in card.Rows)
                {
                    Show(row, row.Match);
                    if (line != null) Show(line, row.Match && above);
                    above |= row.Match;
                }
                Show(card.Card, above);
            }
            string query = _search.Text.Trim();
            int sections = 0, shownRows = 0;
            for (int i = 0; i < _categories.Length; i++)
            {
                var c = _categories[i];
                int n = c.Found;
                if (n > 0) sections++;
                if (i < _shownGroups)
                {
                    Reveal(c, n > 0);
                    shownRows += n;
                }
                string count = n == 1 ? Words.Get("1 setting") : string.Format(Words.Get("{0} settings"), n);
                if (c.GroupCount.Text != count) c.GroupCount.Text = count;
            }
            _summary.Text = total == 0 ? "" : near
                ? string.Format(Words.Get(total == 1 ? "Nothing matches “{0}” exactly. This setting is the closest."
                    : "Nothing matches “{0}” exactly. These {1} settings are the closest."), query, total)
                : total == 1 ? Words.Get("1 setting matches.")
                : string.Format(Words.Get(sections > 1 ? "{0} settings in {1} sections match."
                    : "{0} settings match."), total, sections);
            if (total == 0)
            {
                if (_nothing == null) _body.Children.Add(NothingFound());
                _nothingTitle.Text = string.Format(Words.Get("No settings match “{0}”"), query);
            }
            if (_nothing != null) Show(_nothing, total == 0);
            while (_shownGroups < _categories.Length && shownRows < FirstScreen) shownRows += ShowNextGroup();
            SyncNav();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PlacePreview));   // (the letters typed come first)
            _markWords = Array.Exists(words, w => w.Length >= 2) ? words : null;
            _near = near;
            QueueViewport();
        }

        bool _viewportQueued;

        // Read positions after layout. A scroll and several keystrokes can share one pass over the latest results.
        void QueueViewport()
        {
            if (_viewportQueued || !_searched) return;
            _viewportQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PaintViewport));
        }

        void PaintViewport()
        {
            _viewportQueued = false;
            if (!_searched || _scroll.ViewportHeight <= 0) return;
            foreach (var card in _cards)
            {
                if (!card.Card.IsVisible) continue;
                foreach (var (row, _) in card.Rows)
                {
                    if (!row.Match || row.MarkedQuery == _marking || !row.IsArrangeValid || !row.IsVisible) continue;
                    double top = row.TranslatePoint(new Point(), _scroll).Y;
                    if (top >= _scroll.ViewportHeight) return;
                    if (top + row.ActualHeight <= 0) continue;
                    Mark(row, _markWords, _near);
                    row.MarkedQuery = _marking;
                }
            }
        }

        /// <summary>
        /// Puts the sections of the search's results on the page in their order: those that fill the window with the
        /// letter typed, the others in batches between keystrokes.  A word
        /// that finds most settings shows at once instead of after all of them are laid out.
        /// </summary>
        void QueueRemainingGroups()
        {
            if (_shownGroups == _categories.Length) return;
            int build = _builds;
            void Continue()
            {
                if (build != _builds) return;
                int count = 0;
                while (_shownGroups < _categories.Length && count < FirstScreen) count += ShowNextGroup();
                if (_shownGroups < _categories.Length) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Continue));
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Continue));
        }

        /// <summary>Every section of the search's results on the page now: to go to one of them, or to the first setting.</summary>
        void ShowAllGroups()
        {
            while (_searched && _shownGroups < _categories.Length) ShowNextGroup();
        }

        /// <summary>The next section of the results on the page, over "nothing found"; how many settings it shows.</summary>
        int ShowNextGroup()
        {
            var c = _categories[_shownGroups++];
            Reveal(c, c.Found > 0);
            return c.Found;
        }

        static void Show(UIElement element, bool visible)
        {
            var value = visible ? Visibility.Visible : Visibility.Collapsed;
            if (element.Visibility != value) element.Visibility = value;
        }

        int FindMatches(string[] words, bool near)
        {
            foreach (var c in _categories) c.Found = 0;
            int total = 0;
            foreach (var card in _cards)
            {
                int name = SettingsSearch.Fold(card.Section.Name, null).Length;
                foreach (var (row, _) in card.Rows)
                {
                    if (row.Folded == null)
                    {
                        var text = new StringBuilder(card.Section.Name).Append(' ').Append(card.Heading).Append(' ')
                            .Append(row.Keys).Append(' ').Append(row.TitleText).Append(' ');
                        if (row.AboutText != App.DataDir) text.Append(row.AboutText).Append(' ');   // (the folders of a path are no words of a setting)
                        Says(row.Control, text);
                        row.Folded = SettingsSearch.Fold(text.ToString(), null);
                    }
                    if (near && row.FoldedWords == null) row.FoldedWords = SettingsSearch.Split(row.Folded);
                    row.Match = SettingsSearch.Matches(row.Folded, row.FoldedWords, words, near, name);
                    if (row.Match) { card.Section.Found++; total++; }
                }
            }
            return total;
        }

        /// <summary>Everything a row says, as the search reads it: its texts, and what its choices and buttons are called.</summary>
        static void Says(object part, StringBuilder into)
        {
            if (part is string label) into.Append(label).Append(' ');
            else if (part is TextBlock text) into.Append(text.Text).Append(' ');
            else if (part is RadioButton { Tag: string choice }) into.Append(choice).Append(' ');   // shown as what it looks like
            else if (part is DependencyObject parent)
                foreach (object child in LogicalTreeHelper.GetChildren(parent)) Says(child, into);
        }

        /// <summary>The words found, marked in a row's name and sentence (null: as they were written).</summary>
        static void Mark(SettingRow row, string[] words, bool near)
        {
            if (words == null && !row.TitleMarked && !row.AboutMarked) return;
            row.TitleMarked = Mark(row.Title, row.TitleText, words, near, row.TitleMarked);
            if (row.About != null) row.AboutMarked = Mark(row.About, row.AboutText, words, near, row.AboutMarked);
        }

        /// <summary>Marks the words in one text; whether any were.</summary>
        static bool Mark(TextBlock block, string text, string[] words, bool near, bool wasMarked)
        {
            var marks = words == null ? null : SettingsSearch.Marks(text, words, near);
            if (marks == null || marks.Count == 0)
            {
                // the text is still what it was, so setting it again would change nothing: the marks are taken off
                if (wasMarked)
                {
                    block.Inlines.Clear();
                    block.Inlines.AddRange(Reading.Runs(text));
                }
                return false;
            }
            block.Inlines.Clear();
            block.Inlines.AddRange(Reading.Runs(text, marks, V.Res("MatchMark")));
            return true;
        }

        /// <summary>Enter or Down in the search box: the keyboard to the first setting found.</summary>
        bool FocusFirstResult()
        {
            foreach (var card in _cards)
            {
                if (card.Section.Found == 0 || card.Card.Visibility != Visibility.Visible) continue;
                // Early matches may contain only disabled controls. Continue into later sections if needed.
                if (card.Section.Slot.Visibility != Visibility.Visible) ShowAllGroups();
                foreach (var (row, _) in card.Rows)
                {
                    if (row.Visibility != Visibility.Visible) continue;
                    var target = FirstFocusable(row.Control);
                    if (target == null) continue;
                    target.Focus();
                    if (target is FrameworkElement element) element.BringIntoView();
                    return true;
                }
            }
            return false;
        }

        /// <summary>The chosen one of a row of segments, else the first control in it that takes the keyboard.</summary>
        static UIElement FirstFocusable(DependencyObject root)
        {
            UIElement first = null;
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                if (node is Control element && element.Focusable && element.IsVisible && element.IsEnabled)
                {
                    if (element is RadioButton radio && radio.IsChecked == true) return radio;
                    first ??= element;
                }
                for (int i = VisualTreeHelper.GetChildrenCount(node) - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(node, i));
            }
            return first;
        }
    }
}
