using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        /// <summary>Shows the Explore filters on this page (Explore's filter button): the section, at its filters.</summary>
        internal void ShowExploreFilters() => ShowCard("explore", "Filters");

        DispatcherTimer _filterTimer;
        TextBlock _filterState;
        Button _clearFilters;

        /// <summary>
        /// Folder list, drive details and filters affect Explore only. The other pages keep the full scan.
        /// </summary>
        void AddExploreSettings(Panel page)
        {
            var f = S.ExploreFilter;

            var folders = FilterBox("explore-hide-folders", Words.Get("Folder names or paths"), f.HideFolders, v => f.HideFolders = v);
            var files = FilterBox("explore-hide-files", Words.Get("File names to hide"), f.HideFiles, v => f.HideFiles = v);
            var only = FilterBox("explore-only-files", Words.Get("File names to show"), f.OnlyFiles, v => f.OnlyFiles = v);
            var patternBoxes = new[] { folders, files, only };
            foreach (var box in patternBoxes)
                box.FilterChanged += (s, e) =>
                {
                    if (f.Regex == box.RegexEnabled) return;
                    f.Regex = box.RegexEnabled;
                    foreach (var other in patternBoxes)
                        other.RegexEnabled = f.Regex;
                    FiltersChanged(false);
                };

            var sizeValue = NumberBox("explore-hide-size", Words.Get("Size"), f.SizeValue > 0 ? f.SizeValue.ToString("0.###", CultureInfo.CurrentCulture) : "", text =>
            {
                // (either decimal sign, as every other size that is typed)
                f.SizeValue = double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v < 1e15 ? v : 0;
            });
            var size = new StackPanel { Orientation = Orientation.Horizontal };
            size.Children.Add(V.Segments("settings-explore-size-side", f.SizeLarger, v => { f.SizeLarger = v; FiltersChanged(false); },
                (Words.Get("Smaller than"), false), (Words.Get("Larger than"), true)));
            sizeValue.Margin = V.Space(left: 8, right: 8);
            size.Children.Add(sizeValue);
            size.Children.Add(V.Segments("settings-explore-size-unit", f.SizeUnit, v => { f.SizeUnit = v; FiltersChanged(false); },
                ("KB", 1), ("MB", 2), ("GB", 3)));

            var ageValue = NumberBox("explore-hide-age", Words.Get("Days"), f.AgeDays > 0 ? f.AgeDays.ToString(CultureInfo.CurrentCulture) : "", text =>
            {
                f.AgeDays = int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int v) && v > 0 ? Math.Min(v, 36500) : 0;
            });
            var age = new StackPanel { Orientation = Orientation.Horizontal };
            age.Children.Add(V.Segments("settings-explore-age-side", f.AgeNewer, v => { f.AgeNewer = v; FiltersChanged(false); },
                (Words.Get("Older than"), false), (Words.Get("Newer than"), true)));
            ageValue.Margin = V.Space(left: 8, right: 8);
            age.Children.Add(ageValue);
            var days = V.Text(Words.Get("days"));
            days.VerticalAlignment = VerticalAlignment.Center;
            age.Children.Add(days);

            _filterState = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 260, VerticalAlignment = VerticalAlignment.Center,
                Style = V.StyleOf("Caption") };
            var clear = _clearFilters = V.Button(Words.Get("Clear filters"), (s, e) =>
            {
                f.Clear();
                FiltersChanged(false);
                Build();
            });
            ShowFilterState();

            page.Children.Add(Section("Chart",
                Row("Chart", null, Picker.Of("", "settings-explore-chart", S.Chart, value =>
                {
                    _main.GetView<ExploreView>("explore").ShowChart(value);
                    Build();
                }, S.ChartOrder.Select(kind => (Charts.Of(kind).Name, kind)).ToArray())),
                ColorsLead(S.Chart)));
            page.Children.Add(Section("Folder list",
                Row("Default sorting for Disk usage", "How each drive or folder is sorted when you open it.",
                    Choice("default-sorting", S.ExploreDefaultSort, v =>
                    {
                        S.ExploreDefaultSort = v;
                        _main.GetView<ExploreView>("explore").DefaultSortChanged();
                    }, (Words.Get("Size"), "size"), (Words.Get("Name"), "name"), (Words.Get("Files"), "files"), (Words.Get("Last change"), "changed"))),
                Row("Maintain sorting in Disk usage", "Your sorting is kept when you open another drive or folder.",
                    Toggle(S.ExploreKeepSort, v => S.ExploreKeepSort = v)),
                Row("Compare bars with", "What a full bar stands for.",
                    Choice("bar-comparison", S.CompareBars, v =>
                    {
                        S.CompareBars = v;
                        _main.RedrawRows();
                    }, (Words.Get("Both"), BarComparison.Both), (Words.Get("Location"), BarComparison.Location), (Words.Get("Parent folder"), BarComparison.Parent))),
                Row("Folder levels", "Shows which folder each item is in while folders are open.",
                    Choice("folder-levels", S.FolderLevels, v =>
                    {
                        S.FolderLevels = v;
                        _main.LevelsChanged();
                    }, (Words.Get("Lines"), FolderLevels.Lines), (Words.Get("Colored lines"), FolderLevels.Colors), (Words.Get("Shades"), FolderLevels.Shades),
                        (Words.Get("Colored names"), FolderLevels.Names), (Words.Get("None"), FolderLevels.None))),
                Row("Bold large folders", "Makes your biggest folders stand out.",
                    Choice("bold-folders", S.BoldFolderPercent, v =>
                    {
                        S.BoldFolderPercent = v;
                        _main.GetView<ExploreView>("explore").RefreshFolderNames();
                    }, (Words.Get("Off"), 0), Share(5), Share(10), Share(25), Share(50))),
                Row("Hide empty folders", null,
                    Toggle(S.HideEmptyFolders, v => _main.GetView<ExploreView>("explore").SetHideEmptyFolders(v)))));
            page.Children.Add(Section("Drive details",
                Row("Show free space", "Lists the free space of a drive along with its folders.",
                    Toggle(S.TreeFreeSpace, v => _main.GetView<ExploreView>("explore").SetTreeDetails(free: v))),
                Row("Show unaccounted space", "Space Windows uses outside your files, such as restore points.",
                    Toggle(S.TreeUnaccounted, v => _main.GetView<ExploreView>("explore").SetTreeDetails(unaccounted: v))),
                Row("Show hard links", "Files that show up in several places but take their space only once.",
                    Toggle(S.TreeHardLinks, v => _main.GetView<ExploreView>("explore").SetTreeDetails(links: v)))));
            page.Children.Add(Section("Filters",
                Row("Hidden folders", "Names or full paths, with a semicolon between them.", folders),
                Row("Hidden files", "Names with a semicolon between them. *.tmp hides every .tmp file.", files),
                More("explore-filters", "More filters", f.Regex || f.OnlyFiles.Trim().Length > 0 || f.SizeValue > 0 || f.AgeDays > 0 || f.HideHidden || f.HideSystem || f.Paused,
                    Row("Only files named", "Leave empty to show all files.", only),
                    Row("Hide files by size", "Leave empty to show all sizes.", size),
                    Row("Hide files by age", "Leave empty to show old and new files.", age),
                    Row("Hide hidden items", "Leaves out what Windows hides too.",
                        Toggle(f.HideHidden, v => { f.HideHidden = v; FiltersChanged(false, false); })),
                    Row("Hide system items", "Leaves out files that belong to Windows.",
                        Toggle(f.HideSystem, v => { f.HideSystem = v; FiltersChanged(false, false); })),
                    Row("Pause filters", "Shows everything for now. Your filters are kept.",
                        Toggle(f.Paused, v => { f.Paused = v; FiltersChanged(false, false); }))),
                Row("Filter results", "Only changes what you see in Disk usage.",
                    Pair(_filterState, clear))));
        }

        /// <summary>A box of patterns, applied a moment after typing stops.</summary>
        SearchBox FilterBox(string id, string hint, string text, Action<string> set)
        {
            var box = new SearchBox
            {
                Input = SearchBox.PatternInput.List, Text = text, Tag = hint, Width = 270, ShowSearchTools = false, RegexEnabled = S.ExploreFilter.Regex,
                RegexToolTip = Words.Get("Use regular expressions in all three pattern fields of Disk usage. Separate patterns with semicolons.")
            };
            AutomationProperties.SetAutomationId(box, "settings-" + id);
            AutomationProperties.SetName(box, hint);
            box.TextChanged += (s, e) =>
            {
                set(box.Text);
                FiltersChanged(true);
            };
            return box;
        }

        TextBox NumberBox(string id, string hint, string text, Action<string> set)
        {
            var box = new TextBox { Text = text, Tag = hint, Width = 70 };
            AutomationProperties.SetAutomationId(box, "settings-" + id);
            box.TextChanged += (s, e) =>
            {
                set(box.Text.Trim());
                FiltersChanged(true);
            };
            return box;
        }

        /// <summary>
        /// The filters changed: Explore shows its view again (made anew on all cores) and the change is saved.  Typing
        /// waits until it stops for a moment, so a name is not filtered letter by letter.
        /// </summary>
        void FiltersChanged(bool typing, bool save = true)
        {
            if (typing)
            {
                if (_filterTimer == null)
                {
                    _filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    _filterTimer.Tick += (s, e) => { _filterTimer.Stop(); FiltersChanged(false); };
                }
                _filterTimer.Stop();
                _filterTimer.Start();
                return;
            }
            _filterTimer?.Stop();
            if (save) S.Save();   // a toggle or a choice saves by itself
            ExploreScope.I.FiltersChanged();
            ShowFilterState();
        }

        void ShowFilterState()
        {
            if (_filterState == null) return;
            var f = S.ExploreFilter;
            string problem = f.Problem(Words.Get);
            var tree = AppState.I.Tree;
            string text;
            if (problem != null) text = problem;
            else if (f.RuleCount == 0) text = Words.Get("No filters are on.");
            else if (f.Paused) text = Words.Get("Paused. Disk usage shows everything.");
            else if (tree == null) text = Words.Get("Applies to the next scan you open.");
            else if (tree.LiveSession != null) text = Words.Get("Applies when the scan finishes.");
            else
            {
                var view = ExploreScope.I.Tree;
                if (ExploreScope.I.Problem != null) problem = Words.Get(ExploreScope.I.Problem);
                text = problem ?? (view.FilteredFiles == 0 ? Words.Get("Nothing in this scan matches.") :
                    string.Format(Words.Get(view.FilteredFiles == 1 ? "{0} file hidden ({1})." : "{0} files hidden ({1})."), view.FilteredFiles.ToString("N0"), Format.Bytes(view.FilteredBytes)));
            }
            _filterState.Text = text;
            if (_clearFilters != null) _clearFilters.IsEnabled = f.RuleCount > 0;
            if (problem != null) _filterState.Foreground = V.Res("DangerBrush");
            else _filterState.ClearValue(TextBlock.ForegroundProperty);
        }
    }
}
