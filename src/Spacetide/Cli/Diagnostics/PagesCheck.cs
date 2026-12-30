using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>What every page has is in the same place on every page: the row with the place, the line of the list, the search box
    /// under it with its buttons and its guide, and the strip at the bottom.  One that differs from Explore is named.</summary>
    public partial class MainWindow
    {
        async Task<bool> CheckPages(string output)
        {
            var lines = new List<string>();
            int failed = 0;
            void Note(bool ok, string what)
            {
                if (!ok) failed++;
                lines.Add((ok ? "PASS " : "FAIL ") + what);
            }
            async Task Settle()
            {
                UpdateLayout();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                UpdateLayout();
            }
            Rect Of(FrameworkElement part) => part.TransformToVisual(this).TransformBounds(new Rect(part.RenderSize));
            double Inset(Rect outside, Rect inside) => HostInUse.FlowDirection == FlowDirection.RightToLeft ? outside.Right - inside.Right : inside.Left - outside.Left;
            string Say(Rect at) => $"{at.X:0.#},{at.Y:0.#} {at.Width:0.#}x{at.Height:0.#}";
            var pages = new[] { "explore", "home", "files", "types", "changes", "rename", "copy", "commander", "delete", "clean", "dupes", "apps", "recover", "drives", "log", "settings", "about" };
            // (a folder of its own for the log's one entry, so that no one's log is written to)
            string usualData = Environment.GetEnvironmentVariable("SPACETIDE_DATA"), logData = Path.Combine(Path.GetTempPath(), "spacetide-pages-" + Guid.NewGuid().ToString("N"));
            void UseData(string folder) => Environment.SetEnvironmentVariable("SPACETIDE_DATA", folder);
            async Task ShowLog()
            {
                var log = GetView<Views.LogView>("log");
                log.Reload();
                await log.Settled();
                await Settle();
            }
            foreach (double width in new[] { 1040.0, 1500, 1920 })
            {
                Width = width;
                var first = new Dictionary<string, (string Page, string Is)>();
                // (on a screen of another scale, what is counted from the other side comes out up to a pixel off)
                double pixel = 1 / VisualTreeHelper.GetDpi(this).PixelsPerDip;
                bool Near(string one, string two)
                {
                    static string[] Parts(string of) => System.Text.RegularExpressions.Regex.Split(of, @"(-?[0-9]+(?:\.[0-9]+)?)");
                    var (a, b) = (Parts(one), Parts(two));
                    return pixel != 1 && a.Length == b.Length && a.Zip(b, (x, y) => x == y || double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double m) &&
                        double.TryParse(y, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double n) && Math.Abs(m - n) <= pixel + 0.11).All(same => same);
                }
                foreach (string page in pages)
                {
                    ShowView(page);
                    await Settle();
                    if (page == "log")
                    {
                        // empty, it has nothing to filter; with an entry it is a page like the others
                        try
                        {
                            UseData(Path.Combine(logData, "empty"));
                            await ShowLog();
                            Note(PageBox is not { IsVisible: true } && !FocusPageBox(), $"{width:0} {page}: no box while it is empty");
                            UseData(logData);
                            Directory.CreateDirectory(Core.Organize.OrganizeRun.LogFolder);
                            if (!Directory.EnumerateFiles(Core.Organize.OrganizeRun.LogFolder).Any())
                                File.WriteAllText(Core.Organize.OrganizeRun.NewLogFile(new DateTime(2026, 1, 1)), "# One move\r\nmove\told\tnew\t3\t1\t1\t1\r\n");
                            await ShowLog();
                        }
                        finally { UseData(usualData); }
                    }
                    void Same(string what, string now)
                    {
                        if (!first.TryGetValue(what, out var was)) first[what] = (page, now);
                        else Note(was.Is == now || Near(was.Is, now), $"{width:0} {page}: {what} {now}" + (was.Is == now ? "" : $", on {was.Page} {was.Is}"));
                    }
                    void CheckGuide()
                    {
                        var guide = Of(GuideCard);
                        var room = Of(PageRoom);
                        Note(GuideCard.IsVisible && _pane?.IsVisible == true && room.Contains(guide) && guide.Height < room.Height &&
                            guide.Width > 0 && guide.Width <= 449 && guide.Height > 0 && !guide.IntersectsWith(Of(GuideAnchor)),
                            $"{width:0} {page}: the guide fits over the page and leaves its button free ({Say(guide)} in {Say(room)})");
                    }
                    foreach (var part in new FrameworkElement[] { BackBtn, UpBtn, RefreshBtn, RefreshMore }) if (part.IsVisible && page != "about") Same(part.Name, Say(Of(part)));
                    var row = Of(NavigationBand);
                    var top = (HostInUse.Content as IPageBar)?.Bar.Top;
                    Same("the row", Say(row));
                    Note(ViewMenu.IsVisible, $"{width:0} {page}: the menu View is there");
                    Same("the menu View", Say(Of(ViewMenu)));
                    var panels = HostInUse.Content as Views.CommanderView;
                    if (panels != null)
                        Note(OwnMenu == panels.Current.ViewButton && panels.PanelsForTest.All(panel => panel.ViewButton.IsVisible && Of(panel).Contains(Of(panel.ViewButton))),
                            $"{width:0} {page}: every panel has its own visible Options menu and the keyboard follows the active one");
                    else if (OwnMenu is { IsVisible: true } options)
                    {
                        // on the first line of its list, right after the other menus there
                        var head = Of(top);
                        var where = Of(options);
                        bool mirrored = HostInUse.FlowDirection == FlowDirection.RightToLeft;
                        double After(Rect part) => mirrored ? part.X - where.Right : where.X - part.Right;
                        var menus = Descendants<FrameworkElement>(top.Head).Where(p => p.IsVisible && p is System.Windows.Controls.Primitives.ButtonBase or TextBlock { Text: { Length: > 0 } } && Of(p).Y > -1000 && After(Of(p)) >= 0).ToList();
                        double left = menus.Count > 0 ? menus.Min(p => After(Of(p))) : mirrored ? head.Right - where.Right : where.X - head.X;
                        // (close to another command without a plate, further from a plate, and with neither where the list's signs are)
                        string after = menus.Count == 0 ? "the edge" : UI.Controls.OneLine.GetFlat(menus.OrderBy(p => After(Of(p))).First()) ? "the menu before it" : "a plate";
                        Same("the Options after " + after, $"{left:0.#} after it, {where.Y - head.Y:0.#} under its top, {where.Width:0.#} wide");
                    }
                    else Note(page is "home" or "dupes" or "settings" or "about" || top?.IsVisible != true, $"{width:0} {page}: the list has its Options");
                    void Level(string what, params DependencyObject[] line)
                    {
                        var words = line.SelectMany(part => Descendants<TextBlock>(part)).Where(t => t.IsVisible && t.Text.Length > 0 && t.ActualHeight < 24 && Of(t).Y > -1000 && t.TemplatedParent is not SearchBox)
                            .Where(t => !line.SelectMany(part => Descendants<SearchBox>(part)).Any(b => b.IsAncestorOf(t))).Select(t => (t.Text, At: Of(t).Y + t.BaselineOffset)).ToList();
                        if (words.Count < 2) return;
                        var off = words.Where(w => Math.Abs(w.At - words[0].At) > 0.6).ToList();
                        Note(off.Count == 0, $"{width:0} {page}: the words of {what} stand on one line" + (off.Count == 0 ? "" : $": \"{words[0].Text}\" at {words[0].At:0.##}, " + string.Join(", ", off.Select(w => $"\"{w.Text}\" at {w.At:0.##}"))));
                    }
                    if (page != "about") Level("the row", PaneHeader);
                    if (top?.Head != null) Level("the list's line", top.Head);
                    foreach (var head in Descendants<Border>(HostInUse).Where(b => b.IsVisible && b.Style == FindResource("PaneHead")))
                        if (Of(head).Y < row.Bottom - 8) Level("the row and the head beside it", PaneHeader, head);
                        else Level("a pane's head", head);
                    if (HostInUse.Content is Views.ExploreView { ChartHead: { IsVisible: true } chart } && Of(chart).Y < row.Bottom - 8) Level("the row and the chart's head beside it", PaneHeader, chart);
                    foreach (var strip in Descendants<Border>(HostInUse).Where(b => b.IsVisible && b.Style == FindResource("PageStrip")).Take(1))
                        Same("the strip", $"{Of(strip).Y:0.#} {strip.ActualHeight:0.#}");
                    // under its list, as wide as the list, right on what stands at the page's bottom
                    foreach (var foot in Descendants<UI.Controls.ListFoot>(HostInUse).Where(f => f.IsVisible && f.ActualHeight > 0 && top?.IsVisible == true && Math.Abs(Inset(Of(top), Of(f))) < 1).Take(1))
                    {
                        var words = Descendants<TextBlock>(foot).First(t => t.IsVisible && t.Text.Length > 0);
                        Same("the line under the list", $"{foot.ActualHeight:0.#} high, {Inset(Of(foot), Of(words)):0.#} before its words, {top.ActualWidth - foot.ActualWidth:0.#} narrower than its list");
                        Level("the line under the list", foot);
                    }
                    var box = PageBox;
                    if (panels != null)
                    {
                        FocusManager.SetFocusedElement(this, BackBtn);
                        FocusPageBox();
                        await Settle();
                        Note(FocusManager.GetFocusedElement(this) == panels.Current.SearchField, $"{width:0} {page}: Ctrl+F goes to the search of the panel in use");
                        CloseStart();
                        ToggleSearchGuide();
                        await Settle();
                        CheckGuide();
                        ToggleSearchGuide();
                        panels.Current.Search(false);
                        await Settle();
                        continue;
                    }
                    if (box == null)
                    {
                        Note(page is "about" or "home", $"{width:0} {page}: no box");
                        continue;
                    }
                    // the box is as wide as its list, and in every list at the same distance from its edges
                    var at = Of(box);
                    var host = Of(HostInUse);
                    double before = Inset(host, at);
                    double line = top.Head == null ? UI.Controls.ListTop.Line - (UI.Controls.ListTop.Alone - at.Height) / 2 : 0;   // (the sections of Settings have no line over it)
                    Same("the box", $"{before:0.#},{at.Y - host.Y + line:0.#}, {at.Height:0.#} high, {top.ActualWidth - at.Width:0.#} narrower than its list");
                    var buttons = Descendants<FrameworkElement>(box).Where(b => b is System.Windows.Controls.Primitives.ButtonBase && b.IsVisible).ToList();
                    if (page != "settings")   // (its rows are asked by words alone)
                        Same(box.HasGuide ? "the search's buttons" : "the box's buttons", string.Join(" ", buttons.Select(b => $"{at.Width - b.TranslatePoint(default, box).X:0.#}x{b.ActualHeight:0.#}")));
                    var title = top == null ? null : Descendants<TextBlock>(top).FirstOrDefault(t => t.IsVisible && t.Text.Length > 0 && t.Style == FindResource("PaneTitle") && Of(t).Y > -1000);   // (a part without room stands far outside)
                    if (title != null) Same("the list's title", $"{Of(title).Y - host.Y + title.BaselineOffset:0.#}");
                    FocusManager.SetFocusedElement(this, BackBtn);
                    FocusPageBox();
                    Note(FocusManager.GetFocusedElement(this) == box, $"{width:0} {page}: Ctrl+F goes to its box");
                    CloseStart();
                    if (page == "settings") continue;
                    bool search = page is "explore" or "files" or "types";
                    Note(box.HasGuide == search && buttons.Any(b => b.Name == "PART_Guide") == search, $"{width:0} {page}: the guide is there for the search, not for a list's filter");
                    if (!search && page != "rename") continue;
                    // neither guide moves what it explains
                    var rules = HostInUse.Content as Views.RenameView;
                    FrameworkElement button = search ? buttons.First(b => b.Name == "PART_Guide") : rules.RuleGuide, explains = search ? top : rules.RulesPane;
                    if (!button.IsVisible) continue;
                    void Press() => ((System.Windows.Controls.Primitives.ToggleButton)button).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    bool Pressed() => ((System.Windows.Controls.Primitives.ToggleButton)button).IsChecked == true;
                    var was = Of(explains);
                    Press();
                    await Settle();
                    CheckGuide();
                    Note(Pressed() && Of(explains) == was, $"{width:0} {page}: the guide stays pressed without resizing the list or rules");
                    Press();
                    await Settle();
                    Note(_pane == null && !Pressed() && Of(explains) == was, $"{width:0} {page}: the same button closes it");
                    Press();
                    await Settle();
                    Note(Pressed() && Of(explains) == was && GuideCard.Child == _pane, $"{width:0} {page}: re-opening keeps the same layout");
                    ShowView("about");
                    Note(_pane == null && !Pressed(), $"{width:0} {page}: it closes with the page");
                }
            }
            // Back takes back what was done last, a folder or a page, and both where one click opened a folder on another page
            var state = AppState.I;
            var tree = state.Tree;
            IEnumerable<int> Folders(int of) => Enumerable.Range(tree.ChildStart[of], tree.ChildCount[of]).Select(i => tree.ChildList[i]).Where(node => tree.IsDir(node));
            int outer = Folders(tree.Root).First(node => Folders(node).Any()), inner = Folders(outer).First();
            int beside = Folders(tree.Root).First(node => node != outer);
            string Now() => $"{_current} {tree.GetPath(state.Folder)} of {tree.GetPath(state.ExploreRoot)}";
            async Task Along(string what, int location, params Action[] steps)
            {
                ShowView("explore");
                state.OpenExploreLocation(location);
                await Settle();
                var places = new List<string> { Now() };
                foreach (var step in steps)
                {
                    step();
                    await Settle();
                    places.Add(Now());
                }
                for (int i = places.Count - 2; i >= 0; i--)
                {
                    bool page = places[i].Split(' ')[0] != _current;
                    Note(BackBtn.IsEnabled && (state.PageBack == _current) != page, $"{what}: Back says that it leads to {(page ? "a page" : "a folder")}");
                    NavigateBack();
                    await Settle();
                    Note(Now() == places[i] && ForwardBtn.IsEnabled, $"{what}: Back {places.Count - 1 - i} leads to {places[i]} ({Now()})");
                }
                for (int i = 1; i < places.Count; i++)
                {
                    NavigateForward();
                    await Settle();
                    Note(Now() == places[i] && BackBtn.IsEnabled, $"{what}: Forward {i} leads to {places[i]} ({Now()})");
                }
                Note(!ForwardBtn.IsEnabled, $"{what}: Forward ends where one was last");
            }
            await Along("the whole scan", tree.Root, () => state.Navigate(outer), () => ShowView("files"), () => Actions.ShowInExplore(inner), () => state.Navigate(tree.Root),
                () => ShowView("settings"), () => ShowFileTypesIn(outer), () => ShowView("changes"));
            await Along("out of the location", outer, () => state.Open(inner), () => ShowView("files"), NavigateUp, NavigateUp);
            await Along("shown from outside the location", outer, () => state.Navigate(inner), () => ShowView("changes"), () => Actions.ShowInExplore(beside));
            // a folder on the way is gone
            ShowView("explore");
            state.OpenExploreLocation(tree.Root);
            await Settle();
            foreach (var step in new Action[] { () => state.Navigate(beside), () => state.Navigate(outer), () => ShowView("files"), () => state.Navigate(inner) })
            {
                step();
                await Settle();
            }
            tree.Remove(beside);
            foreach (string place in new[] { "files " + tree.GetPath(outer), "explore " + tree.GetPath(outer), "explore " + tree.GetPath(tree.Root) })
            {
                NavigateBack();
                await Settle();
                Note(Now() == place + " of " + tree.GetPath(state.ExploreRoot), $"a folder is gone: Back leads to {place} ({Now()})");
            }
            try { Directory.Delete(logData, true); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return FinishCheck(Path.ChangeExtension(output, ".txt"), lines, "PAGES", failed == 0);
        }
    }
}
