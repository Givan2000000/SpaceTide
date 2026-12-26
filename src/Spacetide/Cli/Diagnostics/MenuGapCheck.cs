#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// Every list and menu a control opens stands <see cref="ButtonMenu.Gap"/> clear of it - under it, over it
        /// when there is no room under it, and a submenu beside its menu - measured where Windows put each one.  On a page
        /// from right to left it begins at the right end of its control and a submenu opens to the left.  A
        /// popup is kept on a screen, so the window is put on the screen meanwhile (its top left, not activated) and
        /// back afterwards.  Writes <c>&lt;output&gt;.menus.txt</c>, which ends with MENU GAPS PASSED, and a picture of
        /// each (<c>&lt;output&gt;.menu-&lt;name&gt;.png</c>).
        /// </summary>
        async Task CheckMenuGaps(string output)
        {
            var report = new List<string>();
            bool passed = true;
            double homeLeft = Left, homeTop = Top;
            var hwnd = new WindowInteropHelper(this).Handle;
            string Beside(bool onwards) => onwards != Reading.FromRight ? "right of" : "left of";   // the way the page is read
            const double Shadow = 8;   // a menu's room for it, beside its card
            // onwards, or back where the window has no room for this card there
            bool Onwards(FrameworkElement menu, FrameworkElement card)
            {
                Rect a = Screen(menu), b = Screen(card), window = Screen(this);
                return (Reading.FromRight ? a.Left - window.Left : window.Right - a.Right) >= b.Width;
            }

            async Task Settle()
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);   // a menu fades or slides in
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            async Task PlaceWindow(double left, double top)
            {
                Left = left;
                Top = top;
                await Settle();
            }
            Rect Screen(FrameworkElement e)
            {
                var a = e.PointToScreen(new Point(0, 0));
                var b = e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight));
                return new Rect(a, b);
            }
            ContextMenu OpenMenu() => PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).Where(v => v != null)
                .SelectMany(v => Descendants<ContextMenu>(v)).FirstOrDefault(m => m.IsOpen);
            // the card that is seen: the first box with an outline (behind a menu's is its shadow, and around a
            // popup's the room that makes the gap)
            Border CardIn(DependencyObject top) => top is Border outlined && outlined.BorderThickness.Top > 0 ? outlined
                : top is Popup popup ? (popup.Child == null ? null : CardIn(popup.Child)) : top == null ? null : Find<Border>(top, b => b.BorderThickness.Top > 0);
            async Task<ContextMenu> Press(ButtonBase button)
            {
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Settle();
                return OpenMenu();
            }

            // the room between what was pressed and the card that opened, in the units of the page, and on which side
            void Measure(string name, FrameworkElement from, FrameworkElement card, string side, bool sideways = false, bool monitorEdge = false, bool lined = false)
            {
                if (from == null || card == null || !card.IsVisible)
                {
                    passed = false;
                    report.Add($"FAIL {name}: nothing opened (the control: {(from == null ? "not found" : from.IsVisible ? "shown" : "hidden")}, " +
                        $"what opens: {(card == null ? "not found" : "hidden")})");
                    return;
                }
                Rect a = Screen(from), b = Screen(card);
                // Inline popups inherit the page's zoom as well as display DPI. ContextMenu has its own root.
                double unit = sideways ? b.Width / card.ActualWidth : b.Height / card.ActualHeight;
                bool after = sideways ? b.Left + b.Right > a.Left + a.Right : b.Top + b.Bottom > a.Top + a.Bottom;
                double px = sideways ? (after ? b.Left - a.Right : a.Left - b.Right) : (after ? b.Top - a.Bottom : a.Top - b.Bottom);
                string where = sideways ? (after ? "right of" : "left of") : (after ? "under" : "over");
                double gap = px / unit;
                var window = Screen(this);
                window.Inflate(1, 1);
                bool inside = window.Contains(b);
                double wanted = sideways ? 0 : ButtonMenu.Gap;   // (a submenu touches its menu)
                bool ok = (inside || monitorEdge) && where == side && Math.Abs(gap - wanted) <= 1 / unit + 0.01;
                if (!inside && !monitorEdge) report.Add($"FAIL {name} extends outside the window: {b} in {window}");
                if (lined)   // its first edge is the control's; where the window ends too soon for that, it ends where the window does
                {
                    double beside = (Reading.FromRight ? a.Right - b.Right : b.Left - a.Left) / unit;
                    double room = (Reading.FromRight ? a.Right - window.Left : window.Right - a.Left) / unit - card.ActualWidth;
                    double end = (Reading.FromRight ? b.Left - window.Left : window.Right - b.Right) / unit;
                    if (Math.Abs(beside) > 1 / unit + 0.01 && (room > Shadow + 1 || end > Shadow + 2))
                    { ok = false; report.Add($"FAIL {name} begins {beside:0.##} from where its control begins, {end:0.##} from the window's end"); }
                }
                passed &= ok;
                report.Add($"{(ok ? "PASS" : "FAIL")} {name}: {where} it, {gap:0.##} apart ({px:0} px; wanted {side} it, {wanted} apart)");
                Picture(name, from, card);
            }

            // the window with the popups over it where they are on the screen: a popup is a window of its own, which
            // a picture of the page leaves out
            void Picture(string name, FrameworkElement from, FrameworkElement card)
            {
                var scale = VisualTreeHelper.GetDpi(RootBorder);
                BitmapSource Shot(FrameworkElement v)
                {
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(v.ActualWidth * scale.DpiScaleX), (int)Math.Ceiling(v.ActualHeight * scale.DpiScaleY),
                        96 * scale.DpiScaleX, 96 * scale.DpiScaleY, PixelFormats.Pbgra32);
                    bitmap.Render(v);
                    return bitmap;
                }
                var layers = new[] { from, card }.Select(e => PresentationSource.FromVisual(e)?.RootVisual as FrameworkElement)
                    .Where(root => root != null && root != this).Distinct().Prepend(RootBorder).ToList();
                var area = Rect.Union(Screen(from), Screen(card));
                area.Inflate(24 * scale.DpiScaleX, 24 * scale.DpiScaleY);
                area.Intersect(layers.Select(Screen).Aggregate(Rect.Union));
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen())
                    foreach (var layer in layers)
                    {
                        var at = Screen(layer);
                        dc.DrawImage(Shot(layer), new Rect(at.X - area.X, at.Y - area.Y, at.Width, at.Height));
                    }
                var picture = new RenderTargetBitmap((int)Math.Ceiling(area.Width), (int)Math.Ceiling(area.Height), 96, 96, PixelFormats.Pbgra32);
                picture.Render(drawing);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(picture));
                string file = output + ".menu-" + new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant() + ".png";
                using (var stream = File.Create(file)) png.Save(stream);
            }

            try
            {
                var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
                GetMonitorInfo(MonitorFromWindow(hwnd, 1 /* the main screen */), ref info);
                var scale = VisualTreeHelper.GetDpi(this);
                double screenLeft = 0, screenTop = 0;
                for (int i = 0; i < 2; i++)   // again once it is there: that screen's scale may not be the one it had off them
                {
                    scale = VisualTreeHelper.GetDpi(this);
                    screenLeft = info.rcWork.Left / scale.DpiScaleX;
                    screenTop = info.rcWork.Top / scale.DpiScaleY;
                    await PlaceWindow(screenLeft + 40, screenTop + 40);
                }
                // the window moved up or down until the control is half way down the screen: room over and under it
                async Task MiddleOfScreen(FrameworkElement control)
                {
                    if (control == null) return;
                    double y = control.TranslatePoint(new Point(0, control.ActualHeight / 2), this).Y;
                    await PlaceWindow(screenLeft + 40, (info.rcWork.Top + info.rcWork.Bottom) / 2.0 / scale.DpiScaleY - y);
                }

                // Explore: Expand, Columns, the menus View (and its Units) and Options, the charts
                ShowView("explore");
                await Settle();
                var page = GetView<ExploreView>("explore");
                Settings.Current.ExploreTreeWidth = 60;   // (room for every button of the list's line)
                page.ApplyPaneLayout();
                await Settle();
                foreach (var (name, button) in new (string, ButtonBase)[] { ("Expand", page.DepthButton), ("Columns", page.ColumnsButton),
                    ("View", ViewMenu), ("Options", OwnMenu), ("Charts", page.ViewMore) })
                {
                    if (!button.IsVisible) { report.Add($"---- {name}: not on the page"); continue; }
                    var menu = await Press(button);
                    var card = CardIn(menu);
                    // In the stacked layout the chart selector can be too tall for the lower pane.
                    bool above = false;
                    if (button == page.ViewMore && card != null)
                    {
                        var room = Screen(this);
                        var anchor = Screen(button);
                        above = room.Bottom - anchor.Bottom < Math.Min(Screen(card).Height + 2 * ButtonMenu.Gap * scale.DpiScaleY, anchor.Top - room.Top);
                    }
                    Measure(name, button, card, above ? "over" : "under", lined: button != page.ViewMore);
                    if (name == "View" && menu != null)
                    {
                        var units = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, Words.Get("Units")));
                        units.IsSubmenuOpen = true;
                        await Settle();
                        var popup = (Popup)units.Template.FindName("PART_Popup", units);
                        var parentCard = CardIn(menu);
                        var childCard = CardIn(popup);
                        bool onwards = Onwards(parentCard, childCard);
                        Measure("View, Units", parentCard, childCard, Beside(onwards), sideways: true);

                        var parentBounds = Screen(parentCard);
                        var childBounds = Screen(childCard);
                        var rowBounds = Screen(units);
                        var across = new POINT
                        {
                            X = (int)((Reading.FromRight == onwards ? parentBounds.Left + childBounds.Right : parentBounds.Right + childBounds.Left) / 2),
                            Y = (int)((rowBounds.Top + rowBounds.Bottom) / 2)
                        };
                        var popupSource = (HwndSource)PresentationSource.FromVisual(childCard);
                        var hit = popup.Child.InputHitTest(popup.Child.PointFromScreen(new Point(across.X, across.Y)));
                        bool crosses = hit != null && WindowFromPoint(across) == popupSource.Handle;
                        passed &= crosses;
                        report.Add($"{(crosses ? "PASS" : "FAIL")} View, Units receives pointer input at the edge of its menu");
                        units.IsSubmenuOpen = false;
                    }
                    if (menu != null) menu.IsOpen = false;
                    await Settle();
                }
                // Also require the chart selector to open below the button with the chart above the folders.
                void PositionChart(string label) => Pick(page.ChartOptionsForTest, Words.Get("Chart position"), Words.Get(label));
                PositionChart("Above the folders");
                await Settle();
                var charts = await Press(page.ViewMore);
                Measure("Charts above the folders", page.ViewMore, CardIn(charts), "under");
                if (charts != null) charts.IsOpen = false;
                PositionChart("Below the folders");
                await Settle();
                var edge = new ContextMenu { PlacementTarget = MaxBtn };   // (at the right end of the window)
                var row = new MenuItem { Header = "Formats" };
                row.Items.Add(new MenuItem { Header = "Image" });
                edge.Items.Add(row);
                ButtonMenu.Open(edge);
                await Settle();
                row.IsSubmenuOpen = true;
                await Settle();
                Measure("Submenu at the window's edge", CardIn(edge), CardIn((Popup)row.Template.FindName("PART_Popup", row)), Beside(false), sideways: true);
                row.IsSubmenuOpen = false;
                edge.IsOpen = false;
                await Settle();

                var context = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.MousePoint };
                context.Items.Add(new MenuItem { Header = "Open" });
                // the longest one, of a file in the treemap, in a window as small as it gets and wherever it is clicked: whole, no scroll bar
                double width = Width, height = Height;
                Width = MinWidth;
                Height = MinHeight;
                page.ShowChart(ChartKind.Treemap);
                await Settle();
                var tree = AppState.I.Tree;
                foreach (int node in new[] { Enumerable.Range(0, tree.Count).First(n => tree.IsAlive(n) && !tree.IsDir(n) && tree.Size[n] > 0),
                    tree.Children(tree.Root).First(n => tree.IsAlive(n) && tree.IsDir(n)) })
                    foreach (double part in new[] { 0.02, 0.5, 0.98 })
                    {
                        var menu = page.TreemapMenu(node, new Point());
                        menu.PlacementTarget = this;
                        menu.Placement = PlacementMode.MousePoint;
                        MenuPopup.FromPointer(menu, new Point(ActualWidth / 2, ActualHeight * part));
                        menu.IsOpen = true;
                        await Settle();
                        var body = Find<ScrollViewer>(menu, _ => true);
                        var bounds = Screen(CardIn(menu));
                        bool whole = body.ScrollableHeight == 0 && bounds.Top >= info.rcWork.Top && bounds.Bottom <= info.rcWork.Bottom;
                        passed &= whole;
                        report.Add($"{(whole ? "PASS" : "FAIL")} The menu of a {(tree.IsDir(node) ? "folder" : "file")} at {part:P0} of a window {ActualHeight:0} high is whole: " +
                            $"{menu.Items.Count} rows, {bounds.Height:0} px, {body.ScrollableHeight:0} left to scroll");
                        if (part == 0.5) Picture("item" + (tree.IsDir(node) ? "folder" : "file"), page.ChartCard, CardIn(menu));
                        menu.IsOpen = false;
                        await Settle();
                    }
                Width = width;
                Height = height;
                await Settle();

                foreach (double y in new[] { ActualHeight - 4, 4 })
                {
                    var point = new Point(ActualWidth - 4, y);
                    MenuPopup.FromPointer(context, point);
                    context.IsOpen = true;
                    await Settle();
                    var bounds = Screen(CardIn(context));
                    var anchor = PointToScreen(point);
                    bool correct = Screen(this).Contains(bounds) && (y == 4 ? bounds.Top >= anchor.Y - 1 : bounds.Bottom <= anchor.Y + 1);
                    context.IsOpen = false;
                    await Settle();
                    correct &= context.Placement == PlacementMode.MousePoint && double.IsPositiveInfinity(context.MaxHeight);
                    passed &= correct;
                    report.Add($"{(correct ? "PASS" : "FAIL")} Right-click at {anchor} opens inside the window ({bounds}) and resets on close");
                }

                var measure = page.Measures;
                var face = Find<Button>(measure, _ => true);
                var list = Find<Popup>(measure, _ => true);
                face.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Settle();
                Measure("Measure picker", face, CardIn(list), "under");
                list.IsOpen = false;
                await Settle();

                // with no room under it: Expand at the foot of the screen opens its menu over it
                double fromTop = page.DepthButton.TranslatePoint(new Point(0, page.DepthButton.ActualHeight), this).Y;
                await PlaceWindow(screenLeft + 40, info.rcMonitor.Bottom / scale.DpiScaleY - fromTop - 4);
                var flipped = await Press(page.DepthButton);
                Measure("Expand, no room under it", page.DepthButton, CardIn(flipped), "over", monitorEdge: true);
                if (flipped != null) flipped.IsOpen = false;
                await PlaceWindow(screenLeft + 40, screenTop + 40);

                // the status line's "Updating" card
                var chip = UpdatingChip.Visibility;
                UpdatingChip.Visibility = Visibility.Visible;
                await Settle();
                UpdatingPopup.IsOpen = true;
                await Settle();
                Measure("Updating", UpdatingChip, CardIn(UpdatingPopup), "over");
                UpdatingPopup.IsOpen = false;
                UpdatingChip.Visibility = chip;

                // how many tasks run at once: low in the window, it opens upwards
                bool tasksOpen = _tasksOpen;
                _tasksOpen = true;
                ShowTasks();
                await Settle();
                await MiddleOfScreen(WorkMode);
                var tasks = await Press(WorkMode);
                bool under = CardIn(tasks) is Border modes && Screen(WorkMode).Bottom + Screen(modes).Height + 2 * ButtonMenu.Gap * scale.DpiScaleY <= Screen(this).Bottom;
                Measure("Tasks at once", WorkMode, CardIn(tasks), under ? "under" : "over");
                if (tasks != null) tasks.IsOpen = false;
                await Settle();
                _tasksOpen = tasksOpen;
                ShowTasks();

                // Rename: "Add a rule" stands under the rules. After many it is low in the window, and its menu opens over it.
                ShowView("rename");
                var rename = GetView<RenameView>("rename");
                async Task Rules(int count)
                {
                    rename.PrepareForRender("|" + string.Join("|", Enumerable.Repeat("tidy", count)));
                    await rename.RenderSteps;
                    await Settle();
                }
                await Rules(60);
                var adding = await Press(rename.AddStep);
                Measure("Rename, Add a rule after many", rename.AddStep, CardIn(adding), "over");
                if (adding != null) adding.IsOpen = false;
                await Rules(1);
                foreach (var button in new[] { rename.Presets, rename.AddStep })
                {
                    await MiddleOfScreen(button);   // (the task list above left the window's top over the edge of the monitor)
                    var menu = await Press(button);
                    Measure("Rename, " + button.Content, button, CardIn(menu), "under");
                    if (button == rename.Presets && menu != null)
                    {
                        var extensions = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, Words.Get("Extensions")));
                        extensions.IsSubmenuOpen = true;
                        await Settle();
                        var popup = (Popup)extensions.Template.FindName("PART_Popup", extensions);
                        Measure("Rename presets, Extensions", CardIn(menu), CardIn(popup), Beside(Onwards(CardIn(menu), CardIn(popup))), sideways: true);
                        extensions.IsSubmenuOpen = false;
                    }
                    if (menu != null) menu.IsOpen = false;
                    await Settle();
                }
                var rule = rename.AddStep.ContextMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, Words.Get("Build whole name")));
                rule.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Settle();
                var insert = Find<Button>(rename, b => Equals(b.Content, Words.Get("Insert variable")));
                var variables = await Press(insert);
                Measure("Insert variable", insert, CardIn(variables), "under");
                var scroller = Find<ScrollViewer>(variables, _ => true);
                scroller.ScrollToEnd();
                await Settle();
                var formats = variables.Items.OfType<MenuItem>().Last();
                bool reachable = Screen(CardIn(variables)).Contains(Screen(formats));
                passed &= reachable;
                report.Add($"{(reachable ? "PASS" : "FAIL")} Last variable row is reachable");
                formats.IsSubmenuOpen = true;
                await Settle();
                var formatPopup = (Popup)formats.Template.FindName("PART_Popup", formats);
                var formatCard = CardIn(formatPopup);
                bool fits = formatCard != null && Screen(this).Contains(Screen(formatCard));
                passed &= fits;
                report.Add($"{(fits ? "PASS" : "FAIL")} Date formats submenu stays inside the window");
                formats.IsSubmenuOpen = false;
                variables.IsOpen = false;

                // Recover's calendar
                await PlaceWindow(screenLeft + 40, screenTop + 40);
                ShowView("recover");
                await Settle();
                var recover = GetView<RecoverView>("recover");
                recover.DateFilter.PickForTest(Words.Get("Custom range"));
                await Settle();
                recover.DateFrom.IsDropDownOpen = true;
                await Settle();
                var calendar = (recover.DateFrom.Template.FindName("PART_Popup", recover.DateFrom) as Popup)?.Child as Calendar;
                Measure("Recover, calendar", recover.DateFrom, calendar == null ? null : CardIn(calendar), "under");
                var dates = Find<DateNavigator>(calendar, _ => true);
                void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                void KeyPress(UIElement element, Key key) => element.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(element), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Button Tile(DateTime date) => dates.Tiles.Children.OfType<Button>().Single(b => b.IsVisible && Equals(b.Tag, date));
                Click(dates.Year);
                await Settle();
                Measure("Calendar years", recover.DateFrom, CardIn(calendar), "under");
                dates.YearNumber.Text = "0000";
                bool invalid = !dates.Go.IsEnabled;
                dates.YearNumber.Text = "2024";
                KeyPress(dates.YearNumber, Key.Enter);
                await Settle();
                Measure("Calendar months", recover.DateFrom, CardIn(calendar), "under");
                Click(Tile(new DateTime(2024, 2, 1)));
                await Settle();
                var leapDay = new DateTime(2024, 2, 29);
                bool browsed = recover.DateFrom.SelectedDate == null && recover.DateFrom.IsDropDownOpen && Tile(leapDay).IsEnabled;
                Click(Tile(leapDay));
                bool picked = recover.DateFrom.SelectedDate == leapDay && !recover.DateFrom.IsDropDownOpen;
                await Settle();
                recover.DateFrom.IsDropDownOpen = true;
                await Settle();
                Measure("Calendar selection", recover.DateFrom, CardIn(calendar), "under");
                var chosen = Tile(leapDay);
                bool arrows = chosen.IsKeyboardFocused;
                KeyPress(chosen, Reading.Along(Key.Right));
                arrows &= Tile(new DateTime(2024, 3, 1)).IsKeyboardFocused && recover.DateFrom.SelectedDate == leapDay;
                Click(dates.Month);
                Click(dates.Next);
                KeyPress(dates.Month, Key.Escape);
                bool cancelled = recover.DateFrom.SelectedDate == leapDay && !recover.DateFrom.IsDropDownOpen;
                await Settle();
                recover.DateFrom.IsDropDownOpen = true;
                await Settle();
                Click(dates.Today);
                bool today = recover.DateFrom.SelectedDate == DateTime.Today && !recover.DateFrom.IsDropDownOpen;
                await Settle();
                recover.DateFrom.IsDropDownOpen = true;
                await Settle();
                Click(dates.Clear);
                bool cleared = recover.DateFrom.SelectedDate == null && !recover.DateFrom.IsDropDownOpen;
                bool datesOk = invalid && browsed && picked && arrows && cancelled && today && cleared;
                passed &= datesOk;
                report.Add($"{(datesOk ? "PASS" : "FAIL")} Calendar browsing {browsed}, invalid year {invalid}, leap day {picked}, " +
                    $"arrow across months {arrows}, Escape {cancelled}, Today {today}, Clear {cleared}");
                recover.DateFilter.PickForTest(Words.Get("Any time"));
                ShowView("explore");
            }
            catch (Exception e)
            {
                passed = false;
                report.Add("FAIL the check stopped: " + e);
            }
            finally
            {
                await PlaceWindow(homeLeft, homeTop);
            }
            report.Add(passed ? "MENU GAPS PASSED" : "MENU GAPS FAILED");
            File.WriteAllLines(output + ".menus.txt", report);
        }
    }
}
#endif
