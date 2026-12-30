using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// The card by the clock that tells of a drive that is almost full, or of one that grew a lot since the last scheduled scan.  It comes
    /// without taking the keyboard from what is being done, stays until it is closed, and waits while a film or a game fills the screen.
    /// </summary>
    internal sealed class SpaceAlert
    {
        internal sealed class Item
        {
            /// <summary>The drive; null for drives and folders that are scanned together.</summary>
            internal string Root;
            /// <summary>Its volume, or the root of one that has none, such as a network drive.</summary>
            internal string Id;
            internal string Name;
            /// <summary>Watched unless its box is cleared.</summary>
            internal bool Disk;
            internal long Free, Total;
            internal bool Low;
            /// <summary>The sentence on how much it grew, and the scan that shows what did.</summary>
            internal string Grew, Scan;

            internal double Used => Total <= 0 ? -1 : Math.Max(0, Math.Min(1, 1 - Free / (double)Total));
        }

        const double CardWidth = 420, Side = 20;
        static SpaceAlert _open;

        readonly Window _window;
        readonly bool _example;
        readonly List<Item> _items = new List<Item>();
        readonly List<Action> _figures = new List<Action>();   // each brings a part of the card up to date
        readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        TextBlock _says;
        Decorator _tank;   // of the only place on the card
        int _growth;    // what growth was told of from, before the box was ticked
        bool _atTop;    // the clock is at the top of the screen

        SpaceAlert(bool example)
        {
            _example = example;
            var app = Application.Current;
            var main = app.MainWindow;
            _window = Dialogs.NewWindow(null, "SpaceTide");
            app.MainWindow = main;   // (started in the tray there is none, and the first window that is made becomes it)
            (_window.WindowStartupLocation, _window.ShowActivated, _window.Topmost) = (WindowStartupLocation.Manual, false, !App.Unattended);
            var room = SystemParameters.WorkArea;
            (_window.Left, _window.Top) = App.Unattended && main != null ? (main.Left, main.Top) : (room.Right - CardWidth, room.Bottom - CardWidth);
            KeyboardNavigation.SetTabNavigation(_window, KeyboardNavigationMode.Cycle);
            _window.SourceInitialized += (s, e) =>
            {
                var source = (HwndSource)PresentationSource.FromVisual(_window);
                SetWindowLong(source.Handle, -20, GetWindowLong(source.Handle, -20) | 0x80);   // (a tool window: not among those of Alt+Tab)
                source.AddHook(Hook);
            };
            _window.SizeChanged += (s, e) => Place();
            _window.DpiChanged += (s, e) => _window.Dispatcher.BeginInvoke(new Action(Place));
            _window.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Close();
            };
            _timer.Tick += (s, e) => Mind();
            Theme.Changed += Fill;
        }

        /// <summary>A question of SpaceTide's takes every window of it out of use that is there.  This one has nothing to do with it.</summary>
        static IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x000A /* WM_ENABLE */ && wParam == IntPtr.Zero) Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => EnableWindow(window, true)));
            return IntPtr.Zero;
        }

        // ------------------------------------------------------------------ what it tells

        /// <summary>These too, on the card that is there or on a new one.</summary>
        internal static void Show(List<Item> news, bool example = false)
        {
            if (news.Count == 0) return;
            if (example || _open?._example == true) Close();
            _open ??= new SpaceAlert(example);
            _open.Add(news);
        }

        internal static void Close()
        {
            var card = _open;
            if (card == null) return;
            _open = null;
            card._timer.Stop();
            Theme.Changed -= card.Fill;
            card._window.Close();
        }

        /// <summary>What it looks like: the drive with Windows on it, as if it had just got almost full.</summary>
        internal static async void ShowExample()
        {
            var drive = await Task.Run(() => BackgroundTasks.Known(Path.GetPathRoot(Environment.SystemDirectory)));
            drive.Free = Settings.Current.LowSpaceOf(drive.Total) / 10 * 9;
            Show(new List<Item> { drive }, example: true);
        }

        void Add(List<Item> news)
        {
            foreach (var item in news)
            {
                item.Low = _example || Settings.Current.AlertsTold.ContainsKey(item.Id);
                int at = _items.FindIndex(known => Same(known.Id, item.Id));
                if (at < 0) _items.Add(item);
                else
                {
                    if (item.Grew == null) (item.Grew, item.Scan) = (_items[at].Grew, _items[at].Scan);
                    _items[at] = item;
                }
            }
            _items.Sort((a, b) => a.Low != b.Low ? b.Low.CompareTo(a.Low) : string.Compare(a.Root ?? a.Id, b.Root ?? b.Id, StringComparison.OrdinalIgnoreCase));
            Fill();
            _timer.Start();
            Mind();
        }

        /// <summary>After a look at the drives: the figures of now.  One that has room again is off the card, and so is one that was taken out.</summary>
        internal static void Follow(List<SpaceWatch.Drive> drives)
        {
            var card = _open;
            if (card == null || card._example) return;
            bool others = false;
            foreach (var item in card._items.ToArray())
            {
                if (item.Root == null || item.Id == item.Root) continue;   // (what a look does not see)
                var now = drives.Find(drive => Same(drive.Id, item.Id));
                if (now != null && now.Total <= 0) continue;   // (its box was cleared, or it has not answered yet)
                bool low = now != null && Settings.Current.AlertsTold.ContainsKey(item.Id);
                if (now == null || !low && item.Grew == null)
                {
                    card._items.Remove(item);
                    others = true;
                    continue;
                }
                others |= low != item.Low;
                (item.Free, item.Total, item.Low) = (now.Free, now.Total, low);
            }
            if (card._items.Count == 0) Close();
            else if (others) card.Fill();
            else foreach (var show in card._figures) show();
        }

        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ what it looks like

        void Fill()
        {
            _figures.Clear();
            _tank = null;
            var low = _items.FindAll(item => item.Low);
            var words = new StackPanel { Margin = new Thickness(Side, 13, Side, 18), Children = { Sender() } };
            if (_items.Count == 1) words.Children.Add(One(_items[0]));
            else
            {
                words.Children.Add(_says = Headline(Words.Get(low.Count > 0 ? "Low space warning" : "Disk space alerts")));
                _says.Margin = V.Space(top: 12, bottom: 4);
                var rows = new StackPanel();
                foreach (var item in _items) rows.Children.Add(Row(item));
                words.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 290, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            }
            AutomationProperties.SetLiveSetting(_says, AutomationLiveSetting.Assertive);

            var ways = new FillPanel { MinItemWidth = 150, Gap = 10, ShareRow = true, FitContent = true, Margin = V.Space(top: 18) };
            if (_items.Count == 1)
                ways.Children.Add(Way(_items[0].Low ? string.Format(Words.Get("See what fills {0}"), Short(_items[0])) : Words.Get("What changed"), "Primary", Look(_items[0])));
            ways.Children.Add(Way(Words.Get("Free up space"), _items.Count == 1 ? null : "Primary", () => BackgroundTasks.ShowMain("clean")));
            words.Children.Add(ways);

            var close = V.Button(null, (s, e) => Close(), "CloseButton");
            (close.HorizontalAlignment, close.VerticalAlignment, close.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 9, 10, 0));
            var foot = new Border { Style = V.StyleOf("PopFoot"), Padding = new Thickness(Side, 11, Side, 11), Child = Again(low) };
            DockPanel.SetDock(foot, Dock.Bottom);
            Dialogs.Card(_window, new DockPanel { Width = CardWidth, Children = { foot, new Grid { Children = { words, close } } } }, panes: true);
        }

        /// <summary>Whose card it is: it comes up beside those of other programs.</summary>
        FrameworkElement Sender()
        {
            var sign = V.Icon("IcLogo", 15, V.Res("Accent"));
            var name = V.Text("SpaceTide", weight: FontWeights.SemiBold);
            name.Margin = V.Space(left: 7);
            var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, name } };
            if (_example)
            {
                var example = V.Text(Words.Get("Example"), brush: V.Res("Muted"));
                example.Margin = V.Space(left: 10);
                line.Children.Add(example);
            }
            return line;
        }

        static TextBlock Headline(string text, double size = 17) => new TextBlock { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };

        /// <summary>One place, with its water as Overview draws it.</summary>
        FrameworkElement One(Item item)
        {
            var tank = _tank = new Decorator { Width = 84, Height = 84, Margin = V.Space(right: 16), VerticalAlignment = VerticalAlignment.Top };
            _says = item.Low ? Headline(Format.Naming(Words.Get("{0} is almost full"), item.Name)) : Headline(item.Grew, 15);   // (a whole sentence)
            var facts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _says } };
            if (item.Root != null) facts.Children.Add(Free(item));
            if (item.Low && item.Grew != null)
            {
                var grew = V.Text(item.Grew, brush: V.Res("Text2"));
                (grew.TextWrapping, grew.Margin) = (TextWrapping.Wrap, V.Space(top: 6));
                facts.Children.Add(grew);
            }
            double shown = double.NaN;
            Follow(() =>
            {
                if (shown == item.Used) return;
                shown = item.Used;
                tank.Child = Water(item);
            });
            DockPanel.SetDock(tank, Dock.Left);
            return new DockPanel { Margin = V.Space(top: 14), Children = { tank, facts } };
        }

        static WaterGauge Water(Item item)
        {
            if (item.Used < 0) return new WaterGauge('P', -1, V.Icon("IcFiles", 30, V.Res("Text2")));
            var share = V.Text(Format.Percent(item.Used), weight: FontWeights.SemiBold);
            share.HorizontalAlignment = HorizontalAlignment.Center;
            share.VerticalAlignment = VerticalAlignment.Center;
            return new WaterGauge(item.Root[0], item.Used, share);
        }

        /// <summary>One of several.</summary>
        FrameworkElement Row(Item item)
        {
            var sign = item.Used < 0 ? V.Icon("IcFiles", 18, V.Res("Text2")) : (FrameworkElement)new SmallTank(item);
            sign.Margin = V.Space(right: 12);
            sign.VerticalAlignment = VerticalAlignment.Center;
            if (sign is SmallTank) Follow(sign.InvalidateVisual);
            var facts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = V.Text(item.Low ? item.Name : item.Grew, weight: item.Low ? FontWeights.SemiBold : (FontWeight?)null);
            if (!item.Low) name.TextWrapping = TextWrapping.Wrap;
            facts.Children.Add(name);
            if (item.Root != null) facts.Children.Add(Free(item));
            if (item.Low && item.Grew != null)
            {
                var grew = V.Text(item.Grew, "Sub");
                grew.TextWrapping = TextWrapping.Wrap;
                facts.Children.Add(grew);
            }
            var show = Way(Words.Get("Show"), "Chip", Look(item));
            show.MinHeight = 0;
            show.Margin = V.Space(left: 12);
            show.ToolTip = item.Low ? string.Format(Words.Get("See what fills {0}"), Short(item)) : Words.Get("What changed");
            AutomationProperties.SetName(show, (string)show.ToolTip);
            DockPanel.SetDock(sign, Dock.Left);
            DockPanel.SetDock(show, Dock.Right);
            return new DockPanel { Margin = V.Space(top: 10), Children = { sign, show, facts } };
        }

        /// <summary>"43 GB free of 931 GB"</summary>
        TextBlock Free(Item item)
        {
            var free = V.Text(null, brush: V.Res("Text2"));
            (free.TextWrapping, free.Margin) = (TextWrapping.Wrap, V.Space(top: 3));
            Follow(() => free.Text = string.Format(Words.Get("{0} free of {1}"), Format.Bytes(item.Free), Format.Bytes(item.Total)));
            return free;
        }

        void Follow(Action show)
        {
            _figures.Add(show);
            show();
        }

        sealed class SmallTank : FrameworkElement
        {
            readonly Item _item;
            internal SmallTank(Item item) => (_item, Width, Height) = (item, 34, 34);
            protected override void OnRender(DrawingContext dc) => WaterGauge.Paint(dc, RenderSize, 5, _item.Used, _item.Root[0]);
        }

        // ------------------------------------------------------------------ what can be done

        /// <summary>"D:", also where its name is long.</summary>
        static string Short(Item item) => ScanSet.ShortName(item.Root);

        static Action Look(Item item) => () =>
        {
            if (item.Low) BackgroundTasks.ShowMain(drive: item.Root);
            else BackgroundTasks.ShowMain("changes", item.Scan);
        };

        /// <summary>A button that leads into SpaceTide: the card has done what it is for.</summary>
        static Button Way(string text, string style, Action go)
        {
            var button = V.Button(text, (s, e) =>
            {
                Close();
#if TESTS
                if (WentForTest != null) { WentForTest(text); return; }
#endif
                go();
            }, style);
            button.MinHeight = 38;
            return button;
        }

        /// <summary>At the bottom left the way not to be told again, which works at once and can be taken back while the card is there.</summary>
        FrameworkElement Again(List<Item> low)
        {
            string text = low.Count == 0 ? Words.Get("Don’t show again")
                : Format.Naming(Words.Get("Don’t show again for {0}"), MainWindow.PlaceNames(low.ConvertAll(item => item.Root)));
            var box = new CheckBox
            {
                Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, ToolTip = Words.Get("You can change this in Settings."), VerticalAlignment = VerticalAlignment.Center,
                IsChecked = low.Count == 0 ? Settings.Current.AlertGB == 0 : low.TrueForAll(item => !Settings.Current.WatchedSpace()(item.Id, item.Disk)),
            };
            AutomationProperties.SetName(box, text);
            box.Click += (s, e) =>
            {
                var settings = Settings.Current;
                bool quiet = box.IsChecked == true;
                if (low.Count == 0)
                {
                    if (quiet) _growth = settings.AlertGB;
                    settings.AlertGB = quiet ? 0 : Math.Max(1, _growth);
                }
                foreach (var item in low) settings.WatchSpaceOf(item.Id, item.Disk, !quiet, item.Name);
                settings.Save();
                (Application.Current.MainWindow as MainWindow)?.ShowAlertSettings();
            };
            var change = Way(Words.Get("Settings"), null, () => BackgroundTasks.ShowMain("settings", settingsCategory: "general", settingsCard: "Disk space alerts"));
            change.MinHeight = 0;
            change.Margin = V.Space(left: 14);
            DockPanel.SetDock(change, Dock.Right);
            return new DockPanel { Children = { change, box } };
        }

        // ------------------------------------------------------------------ when and where

        /// <summary>Something fills the screen, or a talk is being given: the card waits until that is over.</summary>
        bool Waits
        {
            get
            {
                if (_example || App.Unattended || SHQueryUserNotificationState(out int state) != 0) return false;
#if TESTS
                state = StateForTest ?? state;
#endif
                // ("busy", 2, it also is for as long as another program has a see-through window over everything, which hides nothing)
                return state == 2 ? Covered() : state is 3 or 4 or 6;
            }
        }

        /// <summary>In the corner of the screen where the taskbar is with the clock, there is a window that fills the whole screen.</summary>
        static bool Covered()
        {
            if (!ClockScreen(out var info, out bool left, out bool top)) return true;
            var screen = info.rcMonitor;
            var window = GetAncestor(WindowFromPoint(new Spot { X = left ? screen.Left + 3 : screen.Right - 4, Y = top ? screen.Top + 3 : screen.Bottom - 4 }), 2 /* the one it is part of */);
            return window != IntPtr.Zero && GetWindowRect(window, out var at) && at.Left <= screen.Left && at.Top <= screen.Top && at.Right >= screen.Right && at.Bottom >= screen.Bottom &&
                !(ExplorerPaste.Class(window) is "Progman" or "WorkerW");   // (the desktop)
        }

        /// <summary>The screen with the clock, and on which side of it the clock is.</summary>
        static bool ClockScreen(out MainWindow.MONITORINFO screen, out bool left, out bool top)
        {
            screen = new MainWindow.MONITORINFO { cbSize = Marshal.SizeOf(typeof(MainWindow.MONITORINFO)) };
            IntPtr bar = FindWindow("Shell_TrayWnd", null), clock = bar == IntPtr.Zero ? bar : FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            bool known = GetWindowRect(clock, out var at) && at.Right > at.Left;
            bool found = MainWindow.GetMonitorInfo(MainWindow.MonitorFromWindow(known ? clock : bar, 1 /* else the main screen */), ref screen);
            left = known && at.Left + at.Right < screen.rcWork.Left + screen.rcWork.Right;
            top = known && at.Top + at.Bottom < screen.rcWork.Top + screen.rcWork.Bottom;
            return found;
        }

        /// <summary>Every two seconds while there is a card: it comes and goes with what fills the screen, and stays by the clock.</summary>
        void Mind()
        {
            if (Waits)
            {
                if (_window.IsVisible) _window.Hide();
                return;
            }
            if (_window.IsVisible)
            {
                Place();
                return;
            }
            _window.Show();
            Place();
            Rise();
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(_says)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        /// <summary>Into the corner of the screen where the clock is, in the pixels of that screen.</summary>
        void Place()
        {
            var window = new WindowInteropHelper(_window).Handle;
            if (window == IntPtr.Zero || App.Unattended || !ClockScreen(out var screen, out bool left, out _atTop)) return;
            var (room, scale) = (screen.rcWork, VisualTreeHelper.GetDpi(_window));
            int width = (int)Math.Ceiling(_window.ActualWidth * scale.DpiScaleX), height = (int)Math.Ceiling(_window.ActualHeight * scale.DpiScaleY);
            MainWindow.SetWindowPos(window, IntPtr.Zero, left ? room.Left : room.Right - width, _atTop ? room.Top : room.Bottom - height, 0, 0, 0x0001 | 0x0004 | 0x0010);   // (its size, its place among the windows and the keyboard stay)
        }

        /// <summary>It comes up from behind the taskbar.</summary>
        void Rise()
        {
            int time = Settings.Current.Moves(360);
            if (time == 0 || App.Unattended) return;
            var way = new TranslateTransform();
            ((UIElement)_window.Content).RenderTransform = way;
            var rise = new DoubleAnimation(_atTop ? -_window.ActualHeight : _window.ActualHeight, 0, TimeSpan.FromMilliseconds(time)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            rise.Completed += (s, e) => (_tank?.Child as WaterGauge)?.Sway();
            way.BeginAnimation(TranslateTransform.YProperty, rise);
        }

#if TESTS
        /// <summary>The card that is there, and what a button that leads into SpaceTide does in a check.</summary>
        internal static Window Shown => _open?._window;
        internal static List<Item> Told => _open?._items;
        internal static Action<string> WentForTest;
        /// <summary>What Windows says of the screen (SHQueryUserNotificationState).</summary>
        internal static int? StateForTest;
#endif

        struct Spot { public int X, Y; }

        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string type, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string title);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out MainWindow.RECT rect);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Spot spot);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint which);
        [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr window, bool enable);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);
    }
}
