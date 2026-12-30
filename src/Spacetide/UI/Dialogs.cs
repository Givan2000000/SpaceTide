using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Spacetide.UI
{
    /// <summary>Theme-matching message boxes.</summary>
    public static class Dialogs
    {
        const double CardMargin = 18, CardSide = 20, CardEnd = 16;

        /// <summary>
        /// Puts what a dialog holds on the card every dialog of the app shares, as its window's content: one look, at
        /// the size of the main window's interface.
        /// </summary>
        /// <param name="panes">What it holds goes from edge to edge, or has sections of its own: they stand on the same ground as on a page.</param>
        internal static Border Card(Window window, FrameworkElement content, bool panes = false)
        {
            var card = new LayoutBorder(10)
            {
                Background = (Brush)Application.Current.FindResource("CardBg"),
                BorderBrush = (Brush)Application.Current.FindResource("BorderBrush"),
                BorderThickness = new Thickness(1),
                Padding = panes ? new Thickness() : new Thickness(CardSide, CardEnd, CardSide, CardEnd),
                Margin = new Thickness(CardMargin),
                LayoutTransform = new ScaleTransform(MainWindow.UiScale, MainWindow.UiScale),
                Child = content,
            };
            window.Content = Shadowed(card);
            return card;
        }

        /// <summary>The most room there is for what a dialog's card holds, in the interface's own units: the screen's,
        /// or that of <paramref name="within"/> where a dialog keeps to its owner's window.</summary>
        /// <param name="padded">The card keeps its usual distance around what it holds.</param>
        internal static Size Room(Window within = null, bool padded = true)
        {
            var screen = MainWindow.RoomOnScreen(within);
            double width = screen.Width, height = screen.Height;
            if (within != null && within.IsVisible)
            {
                width = Math.Min(width, within.ActualWidth);
                height = Math.Min(height, within.ActualHeight);
            }
            return new Size(Math.Max(240, width / MainWindow.UiScale - 2 * (CardMargin + (padded ? CardSide : 0) + 1)),
                Math.Max(200, height / MainWindow.UiScale - 2 * (CardMargin + (padded ? CardEnd : 0) + 1)));
        }

        /// <summary>
        /// A dialog card with its shadow, for a window of its own.  The shadow is drawn by a plain border behind the
        /// card, never by the card: WPF draws everything under an effect into a bitmap first, and the text in it came
        /// out blurred.  The card's margin (room for the shadow) and interface size move to the pair.
        /// </summary>
        static FrameworkElement Shadowed(Border card)
        {
            var shadow = new Border
            {
                IsHitTestVisible = false,
                Background = card.Background,
                CornerRadius = card.CornerRadius,
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Opacity = 0.5, Color = Colors.Black },
            };
            // a see-through window draws text in grey shades only, unless what is under the text is known to be opaque
            // (the card is): then Windows' sharper ClearType text comes back
            RenderOptions.SetClearTypeHint(card, ClearTypeHint.Enabled);
            var pair = new Grid { Margin = card.Margin, LayoutTransform = card.LayoutTransform, FlowDirection = Reading.Flow };
            card.Margin = new Thickness(0);
            card.LayoutTransform = null;
            pair.Children.Add(shadow);
            pair.Children.Add(card);
            return pair;
        }

        /// <summary>A borderless window for a dialog card, with the main window's text settings: text on whole pixels,
        /// drawn the way Windows draws it (a window of its own does not inherit them).</summary>
        internal static Window NewWindow(Window owner, string title)
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = false,
                Title = title,
                UseLayoutRounding = true,
                WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            };
            w.SetResourceReference(TextOptions.TextFormattingModeProperty, "Letters");
            w.SetResourceReference(TextOptions.TextRenderingModeProperty, "Edges");
            if (owner != null && owner.IsVisible) w.Owner = owner;
            return w;
        }

#if TESTS
        /// <summary>Set for a picture: questions are drawn over this page, as they open, in place of being asked.</summary>
        internal static Grid PictureIn;

        static bool Pictured(Window window)
        {
            if (PictureIn == null || window.Content is not FrameworkElement card) return false;
            window.Content = null;
            card.LayoutTransform = null;
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            var over = new Grid { Background = Views.V.Res("Scrim"), Children = { card } };
            Grid.SetRowSpan(over, PictureIn.RowDefinitions.Count);
            Grid.SetColumnSpan(over, 2);
            PictureIn.Children.Add(over);
            return true;
        }
#endif

        /// <param name="leave">What a click beside the card does, where that is more than closing it.</param>
        internal static bool? ShowModal(Window window, Action leave = null)
        {
#if TESTS
            if (Pictured(window)) return null;
#endif
            if (window.Owner is Window owner && window.Content is FrameworkElement card)
            {
                window.Content = null;
                window.Content = new ModalBackdrop(window, owner, card, leave ?? window.Close);
            }
            return window.ShowDialog();
        }

        // The backdrop and card share the modal window so the click never goes to its disabled owner.
        sealed class ModalBackdrop : Grid
        {
            readonly Border _card;
            readonly TranslateTransform _offset = new TranslateTransform();
            Point _dragStart;
            Vector _startOffset;

            internal ModalBackdrop(Window window, Window owner, FrameworkElement card, Action leave)
            {
                var fill = new FrameworkElementFactory(typeof(Border));
                fill.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
                var shade = new Button
                {
                    Name = "DialogBackdrop", Background = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0)),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Focusable = false, IsTabStop = false,
                    Template = new ControlTemplate(typeof(Button)) { VisualTree = fill },
                };
                AutomationProperties.SetName(shade, Words.Get("Dismiss dialog"));
                shade.SetBinding(WidthProperty, new Binding(nameof(ActualWidth)) { Source = owner });
                shade.SetBinding(HeightProperty, new Binding(nameof(ActualHeight)) { Source = owner });
                shade.Click += (s, e) => leave();
                Children.Add(shade);
                _card = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Child = card, RenderTransform = _offset,
                };
                Children.Add(_card);

                var origin = owner.PointToScreen(new Point());
                var dpi = VisualTreeHelper.GetDpi(owner);
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = origin.X / dpi.DpiScaleX;
                window.Top = origin.Y / dpi.DpiScaleY;

                // Use screen pixels after layout so the shade stays over the owner even on another monitor or
                // when the card is wider than the owner. WPF's CenterOwner can move it to the work-area edge.
                void AlignWithOwner()
                {
                    if (!IsLoaded || !owner.IsVisible) return;
                    var difference = owner.PointToScreen(new Point()) - shade.PointToScreen(new Point());
                    if (Math.Abs(difference.X) < 0.5 && Math.Abs(difference.Y) < 0.5) return;
                    var position = window.PointToScreen(new Point()) + difference;
                    const uint noSize = 0x0001, noZOrder = 0x0004, noActivate = 0x0010;
                    SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero, (int)Math.Round(position.X),
                        (int)Math.Round(position.Y), 0, 0, noSize | noZOrder | noActivate);
                }
                void OwnerMoved(object sender, EventArgs e) => AlignWithOwner();
                Loaded += (s, e) => AlignWithOwner();
                SizeChanged += (s, e) => AlignWithOwner();
                shade.SizeChanged += (s, e) => AlignWithOwner();
                owner.LocationChanged += OwnerMoved;
                window.Closed += (s, e) => owner.LocationChanged -= OwnerMoved;
            }

            [DllImport("user32.dll")]
            static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

            internal bool BeginDrag(MouseButtonEventArgs e)
            {
                _dragStart = e.GetPosition(this);
                _startOffset = new Vector(_offset.X, _offset.Y);
                return CaptureMouse();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!IsMouseCaptured) return;
                Vector offset = _startOffset + (e.GetPosition(this) - _dragStart);
                static double Within(double offset, double space)
                {
                    double limit = Math.Max(0, space / 2);
                    return Math.Max(-limit, Math.Min(limit, offset));
                }
                _offset.X = Within(offset.X, ActualWidth - _card.ActualWidth);
                _offset.Y = Within(offset.Y, ActualHeight - _card.ActualHeight);
            }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonUp(e);
                if (IsMouseCaptured) ReleaseMouseCapture();
            }
        }

        internal static void MoveCard(Window window, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            if (window?.Content is ModalBackdrop backdrop) e.Handled = backdrop.BeginDrag(e);
            else try { window?.DragMove(); } catch (InvalidOperationException) { }
        }

        /// <summary>
        /// A dialog's title with the x that closes it at the top right - the same on every dialog.  The buttons at the
        /// bottom are then only answers (Recycle / Cancel) or what the dialog does (Scan, Rename 12 files), never a
        /// second way to close.  The title row also moves the window when dragged.
        /// </summary>
        /// <param name="beside">What the title is followed by in its line.</param>
        internal static Grid Header(string title, Action close, bool error = false, FrameworkElement beside = null)
        {
            var g = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new TextBlock
            {
                Text = title,
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, beside == null ? 0 : 2),   // (written on one line with what is beside it)
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerBrush" : "Text");
            if (beside == null) g.Children.Add(t);
            else
            {
                beside.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Children = { t, beside } });   // (under the title where a line has no room for both)
            }
            var x = new Button { ToolTip = Words.Get("Close (Esc)"), Margin = new Thickness(0, 0, -8, 0), Focusable = false };
            x.SetResourceReference(FrameworkElement.StyleProperty, "CloseButton");
            x.Click += (s, e) => close();
            Grid.SetColumn(x, 1);
            g.Children.Add(x);
            g.MouseLeftButtonDown += (s, e) =>
            {
                if (e.OriginalSource is not System.Windows.Shapes.Path) MoveCard(Window.GetWindow(g), e);
            };
            return g;
        }

        public static bool Confirm(Window owner, string title, string message, string okText, bool danger = false, string cancelText = "Cancel", bool review = false, string[] paths = null,
            Views.ReviewTable.Items items = null, CheckBox choice = null)
            => Show(owner, title, message, okText, cancelText, danger, review: review, paths: paths, items: items, choice: choice) == true;

        /// <summary>What a question says, where a choice in it changes that.</summary>
        internal struct Asking
        {
            internal string Title, Message, Ok, Warning, Aside;
        }

        /// <summary>Asks how the items are to go, and whether; <paramref name="says"/> tells what the question is with what is chosen.</summary>
        internal static bool ConfirmDelete(Window owner, DeleteChoice way, Views.ReviewTable.Items items, Func<Asking> says)
        {
            var first = says();
            (items.Warning, items.Aside) = (first.Warning, first.Aside);
            return Show(owner, first.Title, first.Message, first.Ok, "Cancel", true, review: true, items: items, way: way, says: says) == true;
        }

        internal static void ConfirmBackgroundWrites(object sender, RoutedEventArgs e)
        {
            var box = (CheckBox)sender;
            if (!Confirm(Window.GetWindow(box), Words.Get("Allow background writes?"), Words.Get(Settings.BackgroundWriteWarning),
                Words.Get("Turn on"), danger: true, cancelText: "Leave off", review: true))
                box.IsChecked = false;
        }

        public static void Info(Window owner, string title, string message, bool review = false) => Show(owner, title, message, "OK", null, false, review: review);

        internal static bool ConfirmTracking(Window owner, char letter, bool driveNeedsSetup, bool appNeedsSetup)
        {
            bool confirmed = false;
            ShowModal(TrackingWindow(owner, letter, driveNeedsSetup, appNeedsSetup, r => confirmed = r == true));
            return confirmed;
        }

        static Window TrackingWindow(Window owner, char letter, bool driveNeedsSetup, bool appNeedsSetup, Action<bool?> answer)
        {
            string title = driveNeedsSetup ? string.Format(Words.Get("Faster rescans for {0}"), letter + ":") : Words.Get("Enable faster rescans in SpaceTide?");
            string message = driveNeedsSetup
                ? Words.Get("Windows can keep track of what changes on this drive. After one full scan, SpaceTide then only looks at those changes.") + "\n\n" +
                  string.Format(Words.Get("This takes about {0} MB on the drive."), Core.Scanning.UsnJournal.TargetMiB) + "\n\n" +
                  Words.Get("In our test with five drives, scanning again took 3 seconds instead of 30.")
                : Words.Get("Windows already keeps track of what changes on this drive. Let SpaceTide use that to scan faster? This applies to every drive that supports it.");
            if (driveNeedsSetup && appNeedsSetup) message += "\n\n" + Words.Get("This also turns on faster rescans in SpaceTide for all supported drives.");
            if (driveNeedsSetup && !Core.Elevation.IsAdministrator) message += "\n\n" + Words.Get("Windows will ask for administrator approval.");
            return MessageWindow(owner, title, message, driveNeedsSetup ? string.Format(Words.Get("Turn on for {0}"), letter + ":") : Words.Get("Enable faster rescans"), "Cancel", false, false, answer);
        }

        /// <summary>Several choices; returns the chosen index, or -1 when closed / cancelled.  The last button is
        /// treated as "Cancel"; <paramref name="dangerIndex"/> gets the warning style.</summary>
        public static int Choose(Window owner, string title, string message, string[] buttons, int dangerIndex = -1, int primaryIndex = 0,
            Task dismissWhen = null, FrameworkElement table = null, string warning = null)
        {
            owner = owner ?? Application.Current?.MainWindow;
            int result = -1;
            var w = ChoiceWindow(owner, title, message, buttons, dangerIndex, primaryIndex, r => result = r, table, warning);
            if (dismissWhen?.IsCompleted == true) return -1;
            if (dismissWhen != null)
            {
                var closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                w.Closed += (s, e) => closed.TrySetResult(true);
                w.Loaded += async (s, e) =>
                {
                    await Task.WhenAny(dismissWhen, closed.Task);
                    if (w.IsVisible) w.Close();
                };
            }
            ShowModal(w);
            return dismissWhen?.IsCompleted == true ? -1 : result;
        }

        static Window ChoiceWindow(Window owner, string title, string message, string[] buttons, int dangerIndex, int primaryIndex, Action<int> answer, FrameworkElement table = null, string warning = null)
        {
            var w = NewWindow(owner, title);
            var stack = new StackPanel();
            stack.Children.Add(Header(title, () => { answer(-1); w.Close(); }));
            stack.Children.Add(Message(message));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            // Cancel first and the main answer last, at the end of the band, as in every question
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                int index = i;
                var b = new Button { Content = buttons[i], MinWidth = 90, Margin = new Thickness(row.Children.Count == 0 ? 0 : 8, 0, 0, 0) };
                if (i == dangerIndex) b.Style = (Style)Application.Current.FindResource("Danger");
                else if (i == primaryIndex) b.Style = (Style)Application.Current.FindResource("Primary");
                if (i == buttons.Length - 1)
                {
                    b.IsCancel = true;
                    if (i == primaryIndex) { b.IsDefault = true; w.Loaded += (s, e) => b.Focus(); }
                }
                b.Click += (s, e) => { answer(index == buttons.Length - 1 ? -1 : index); w.Close(); };
                row.Children.Add(b);
            }
            var card = Card(w, stack);
            card.MaxWidth = table == null ? 600 : 720;   // (a table is as wide as its columns)
            Foot(card, row, table, warning);
            w.MouseLeftButtonDown += (s, e) => MoveCard(w, e);
            return w;
        }

        public static void Error(Window owner, string title, string message)
        {
            Keep(title + ". " + message);
            Show(owner, title, message, "OK", null, true, isError: true);
        }

        /// <summary>A run that broke off, or did not come about, for a reason of its own.</summary>
        internal static void Failure(Window owner, string title, string message)
        {
            Keep(title + ". " + message);
            Info(owner, title, message);
        }

        /// <summary>Into the error log, of the page that is open.</summary>
        static void Keep(string text, System.Collections.Generic.List<string> problems = null) =>
            Core.ErrorLog.Add((Application.Current?.MainWindow as MainWindow)?.CurrentPage, text, problems?.Select(Core.ErrorLog.Apart));

        /// <summary>An error nobody foresaw, over whatever is open.  Says whether it could be shown: it may be the drawing itself
        /// that fails.</summary>
        internal static bool Unforeseen(string title, string message)
        {
            bool drawn = false;
            Keep(title + ". " + message);
            var w = MessageWindow(Application.Current?.MainWindow, title, message, "OK", null, true, true, _ => { });
            w.ShowInTaskbar = w.Owner == null;   // (the window may be away in the notification area)
            w.ContentRendered += (s, e) => drawn = true;
            var wait = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Send) { Interval = TimeSpan.FromSeconds(3) };
            wait.Tick += (s, e) =>
            {
                wait.Stop();
                if (!drawn) w.Close();
            };
            wait.Start();
            try { ShowModal(w); }
            finally { wait.Stop(); }
            return drawn;
        }

        static bool? Show(Window owner, string title, string message, string okText, string cancelText, bool danger, bool isError = false, bool review = false, string[] paths = null,
            Views.ReviewTable.Items items = null, CheckBox choice = null, DeleteChoice way = null, Func<Asking> says = null)
        {
            owner = owner ?? Application.Current?.MainWindow;
            bool? result = null;
            var w = MessageWindow(owner, title, message, okText, cancelText, danger, isError, r => result = r, review, paths, items, choice, way, says);
            ShowModal(w);
            return result;
        }

        /// <summary>Asked or said in a window by itself: in front of File Explorer, whether or not the app's window is open.</summary>
        internal static bool Alone(string title, string message, string okText, string cancelText, Action<Window> shown)
        {
            bool? result = null;
            var w = MessageWindow(null, title, message, okText, cancelText, danger: cancelText != null, isError: false, r => result = r, review: true, null, null, null, null);
            w.ShowInTaskbar = true;
            w.Loaded += (s, e) => { shown(w); w.Activate(); };
            ShowModal(w);
            return result == true;
        }

        internal static void UndoProblems(Window owner, int restored, int alreadyBack, System.Collections.Generic.List<string> problems)
        {
            string summary = string.Format(Words.Get("Restored {0}."), restored.ToString("N0")) + " " +
                (alreadyBack > 0 ? string.Format(Words.Get("{0} already in place."), alreadyBack.ToString("N0")) + " " : "") +
                (problems.Count == 1 ? Words.Get("1 problem needs attention.") :
                    string.Format(Words.Get("{0} problems need attention."), problems.Count.ToString("N0")));
            string title = Words.Get("Undo needs attention");
            if (owner is MainWindow main && !Core.Elevation.IsAdministrator && problems.Exists(Core.Elevation.Lacks))
            {
                // (what is not back yet stays in the action log, to be undone with the rights)
                Keep(summary, problems);
                if (Confirm(owner, title, summary, Words.Get("Restart as administrator"), cancelText: "Close", review: true, items: Reasons(problems))) main.RestartAsAdmin();
                return;
            }
            Problems(owner, title, summary, problems);
        }

        /// <summary>What was not done, all of it, with the reason for each.</summary>
        /// <param name="problems">"D:\Photos\a.jpg: this file no longer exists" (no name holds a colon); what is no path is said as it is.</param>
        internal static void Problems(Window owner, string title, string summary, System.Collections.Generic.List<string> problems)
        {
            Keep(summary ?? title, problems);
            Reasons(owner, title, summary, problems);
        }

        /// <summary>The same for what was found out before anything was done: nothing failed, so none of it goes into the error log.</summary>
        internal static void Reasons(Window owner, string title, string summary, System.Collections.Generic.List<string> problems) =>
            Show(owner, title, summary, "OK", null, false, review: true, items: Reasons(problems));

        /// <summary>Each item with what is the matter with it, for the table of a question.</summary>
        internal static Views.ReviewTable.Items Reasons(System.Collections.Generic.List<string> problems) => new Views.ReviewTable.Items(problems.Count, i =>
        {
            var (path, reason) = Core.ErrorLog.Apart(problems[i]);
            return new Views.ReviewTable.Row(path, false, null, why: Words.Sentence(reason));
        }, null, detailIsSize: false);

        /// <summary>Fills a small window: its title with the cross, what it asks for, and its answers on their band.</summary>
        /// <param name="beside">What stands before the answers.</param>
        internal static void Fill(Window window, double width, UIElement[] body, Button[] answers, FrameworkElement beside = null)
        {
            var asks = new StackPanel { Width = width };
            asks.Children.Add(Header(window.Title, window.Close));
            foreach (var part in body) asks.Children.Add(part);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var answer in answers)
            {
                if (row.Children.Count > 0) answer.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(answer);
            }
            Foot(Card(window, asks), row, choice: beside);
            // (long answers make the window wider: what is asked goes along to its edges, not a block in the middle)
            var band = (FrameworkElement)((FrameworkElement)row.Parent).Parent;
            band.SizeChanged += (s, e) => asks.Width = Math.Max(width, band.DesiredSize.Width - 2 * CardSide);
        }

        /// <summary>The answers of a question on a band of their own at the end of its card.</summary>
        /// <param name="table">What is asked about, from edge to edge between the words and the answers.</param>
        /// <param name="warning">What to mind, over the band.</param>
        /// <param name="aside">A few words beside the answers.</param>
        /// <param name="choice">What goes with the answers, before them.</param>
        static (FrameworkElement Notes, TextBlock Note, TextBlock Aside) Foot(Border card, StackPanel answers, FrameworkElement table = null, string warning = null, string aside = null, FrameworkElement choice = null)
        {
            var said = (FrameworkElement)card.Child;
            var whole = new DockPanel();
            card.Child = whole;
            card.Padding = new Thickness(0);
            said.Margin = new Thickness(CardSide, CardEnd, CardSide, table == null ? CardEnd : 12);
            var inside = new DockPanel();
            answers.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(answers, Dock.Right);
            inside.Children.Add(answers);
            if (choice != null) inside.Children.Add(choice);
            TextBlock beside = null, note = null;
            FrameworkElement notes = null;
            if (aside != null) inside.Children.Add(beside = Words(aside, 0));
            var band = new Border { Style = Views.V.StyleOf("PopFoot"), Child = inside };
            DockPanel.SetDock(band, Dock.Bottom);
            whole.Children.Add(band);
            if (warning != null)
            {
                var sign = Views.V.Icon("IcAlert", 14, Views.V.Res("Warning"));
                sign.VerticalAlignment = VerticalAlignment.Top;
                var line = new DockPanel { Margin = new Thickness(CardSide, 12, CardSide, 12), Children = { sign, (note = Words(warning, 10)) } };
                notes = line;
                DockPanel.SetDock(line, Dock.Bottom);
                whole.Children.Add(line);
            }
            DockPanel.SetDock(said, Dock.Top);
            whole.Children.Add(said);
            if (table != null) whole.Children.Add(table);
            return (notes, note, beside);

            static TextBlock Words(string text, double left) => new TextBlock
            {
                Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left, 0, 14, 0),
                Foreground = Views.V.Res("Text"), FontSize = 12.5,
            };
        }

        /// <summary>What a message says. A long one scrolls, sooner on a small screen or with a large interface: its buttons stay in reach.</summary>
        static ScrollViewer Message(string text)
        {
            var message = new ScrollViewer
            {
                Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.FindResource("Text2"), FontSize = 13, LineHeight = 19 },
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = Math.Min(400, Math.Max(80, Room().Height - 105)),   // the title and the buttons
                Focusable = false,
            };
            // (one that fits is no stop for the Tab key)
            message.ScrollChanged += (s, e) => message.Focusable = message.ScrollableHeight > 0;
            return message;
        }

        /// <summary>The message box, ready to show: <paramref name="answer"/> gets true (OK), false (Cancel, the x or Esc).</summary>
        static Window MessageWindow(Window owner, string title, string message, string okText, string cancelText, bool danger, bool isError, Action<bool?> answer, bool review = false, string[] paths = null, Views.ReviewTable.Items items = null, CheckBox choice = null,
            DeleteChoice way = null, Func<Asking> says = null)
        {
            var w = NewWindow(owner, title);
            var stack = new StackPanel();
            var card = Card(w, stack);
            card.MaxWidth = 560;
            var head = Header(title, () => { answer(false); w.Close(); }, isError);
            stack.Children.Add(head);
            Action asked = null;   // (what is chosen in the question changed)
            if (items?.Summary != null) stack.Children.Add(new TextBlock { Text = items.Summary, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            if (way != null) stack.Children.Add(way.Row(() => asked?.Invoke()));
            ScrollViewer body = null;
            if (!string.IsNullOrEmpty(message))
            {
                body = Message(message);
                stack.Children.Add(body);
            }
            if (paths != null)
            {
                var list = new ListBox { ItemsSource = paths, MaxHeight = Math.Min(200, MainWindow.RoomOnScreen(owner).Height / MainWindow.UiScale / 4),
                    Margin = new Thickness(0, 10, 0, 0) };
                ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
                // An exclusion invalidates the batch being reviewed. Return to the updated list.
                Views.PathCopy.Attach<string>(list, path => path, ignored: () => { answer(false); w.Close(); });
                stack.Children.Add(list);
            }
            Views.ReviewTable table = null;
            if (items != null)
            {
                // the items, as the app's lists show them; wider than a plain question, so the names have room
                var room = Room(owner);
                card.MaxWidth = double.PositiveInfinity;
                card.Width = Math.Min(items.Largest >= 0 && items.DetailTitle != null ? 940 : 780, room.Width + 2 * CardSide);
                table = new Views.ReviewTable(items) { MaxHeight = Math.Min(470, Math.Max(140, room.Height - 240)), Margin = new Thickness(0, 0, 0, 10) };
                Views.PathCopy.Attach<Views.ReviewTable.Row>(table.List, row => row.Path, ignored: () => { answer(false); w.Close(); });
            }
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            bool careful = review && danger && way?.Recycles != true;   // Enter keeps everything as it is where the answer cannot be taken back
            // (an Enter still held down from the page behind answers nothing)
            if (review) w.PreviewKeyDown += (s, e) => e.Handled |= e.Key == Key.Enter && Views.V.Held(e);
            Button cancel = null;
            if (cancelText != null)
            {
                cancel = new Button { Content = Words.Get(cancelText), MinWidth = 90, Margin = new Thickness(0, 0, 8, 0), IsCancel = true, IsDefault = careful };
                cancel.Click += (s, e) => { answer(false); w.Close(); };
                buttons.Children.Add(cancel);
                if (careful) w.Loaded += (s, e) => cancel.Focus();
            }
            var ok = new Button
            {
                Content = okText,
                MinWidth = 90,
                IsDefault = !careful || cancelText == null,
                Style = (Style)Application.Current.FindResource(danger && !isError ? "Danger" : "Primary"),
            };
            ok.Click += (s, e) => { answer(true); w.Close(); };
            if (review && !careful) w.Loaded += (s, e) => ok.Focus();
            buttons.Children.Add(ok);
            if (choice != null)   // (over the answers: beside them it has no room in every language)
            {
                choice.Margin = new Thickness(0, 14, 0, 0);
                stack.Children.Add(choice);
            }
            var (notes, note, aside) = Foot(card, buttons, table, items?.Warning ?? (way == null ? null : ""), items?.Aside ?? (way == null ? null : ""));
            if (way != null)
            {
                notes.Visibility = note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                asked = () =>
                {
                    var now = says();
                    w.Title = head.Children.OfType<TextBlock>().First().Text = now.Title;
                    ((TextBlock)body.Content).Text = now.Message;
                    ok.Content = now.Ok;
                    note.Text = now.Warning ?? "";
                    notes.Visibility = note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                    aside.Text = now.Aside ?? "";
                    (cancel.IsDefault, ok.IsDefault) = (!way.Recycles, way.Recycles);
                };
            }
            w.MouseLeftButtonDown += (s, e) => MoveCard(w, e);
            w.KeyDown += (s, e) => { if (e.Key == Key.Escape) { answer(false); w.Close(); } };
            return w;
        }

#if TESTS   // the developer copy only: screenshots use it
        /// <summary>Screenshots: the message boxes as they open - "confirm" (a red answer and Cancel; with
        /// "--dialog-target delete" the one for deleting for good on an SSD that erases what is deleted), "info",
        /// "error", "unforeseen" - without a window.</summary>
        internal static FrameworkElement ForRender(string kind)
        {
            Window w;
            string[] args = Environment.GetCommandLineArgs();
            int target = Array.IndexOf(args, "--dialog-target");
            if (kind == "confirm" && target >= 0 && target + 1 < args.Length && args[target + 1] == "delete")
                w = MessageWindow(null, "Delete 1 file permanently?", "Skip the Recycle Bin. This cannot be undone.\n\n" + Core.Recover.TrimStatus.ErasedSentence, "Delete 1 file permanently", "Cancel", true, false, r => { });
            else if (kind == "confirm" && target >= 0 && target + 1 < args.Length && args[target + 1] is "delete-list" or "delete-over" or "rename-list")
            {
                // the questions of Delete and Rename, with their items in the review table
                string[] names = { "Family", "VID_20231106_212632.mp4", "IMG_4471.JPG", "IMG_4472.JPG", "notes from the trip.docx",
                    "Screen Recording 2026-11-02.mp4", "backup.zip", "IMG_4473.JPG", "IMG_4474.JPG", "IMG_4475.JPG" };
                long[] sizes = { 41_500_000_000, 4_350_000_000, 3_400_000, 3_100_000, 48_000, 912_000_000, 2_150_000_000, 2_900_000, 3_300_000, 3_000_000 };
                string Path(int i) => (i == 0 ? @"C:\Users\Alex\Videos\" : i < 4 || i > 6 ? @"C:\Users\Alex\Pictures\2023\" : @"C:\Users\Alex\Documents\") + names[i];
                var way = new DeleteChoice(args[target + 1] == "delete-over" ? Core.FileErasure.Method.Random : Core.FileErasure.Method.Recycle);
                string Ten(string words) => string.Format(Words.Get(words), Views.ToolList.Count(names.Length, "item", "items"));
                Asking Says() => new Asking { Title = Ten(way.Question), Message = way.Means, Ok = Ten(way.Answer), Aside = way.Overwrites ? way.Writes(sizes.Sum()) : null };
                w = args[target + 1] != "rename-list"
                    ? MessageWindow(null, Says().Title, Says().Message, Says().Ok, "Cancel", true, false, r => { }, review: true, way: way, says: Says,
                        items: new Views.ReviewTable.Items(names.Length, i => new Views.ReviewTable.Row(Path(i), i == 0, null, bytes: sizes[i],
                            modified: new DateTime(2026, 11 - i, 5).ToFileTimeUtc()), null, detailIsSize: true) { Largest = sizes[0] })
                    : MessageWindow(null, "Rename 1,000 files?", Words.Get("Each item gets the new name shown next to it. Undo restores the old names."),
                        "Rename 1,000 files", "Cancel", false, false, r => { }, review: true,
                        items: new Views.ReviewTable.Items(1000, i => new Views.ReviewTable.Row(Before(i), false,
                            "2023-11-" + (i % 28 + 1).ToString("00") + " " + System.IO.Path.GetFileName(Before(i))), Words.Get("New name"), detailIsSize: false));
                // (1,000 files, as many as the review pages through: the first nine of them those above)
                string Before(int i) => i < names.Length - 1 ? Path(i + 1) : @"C:\Users\Alex\Pictures\2023\IMG_" + (4467 + i) + ".JPG";
            }
            else if (kind == "tracking")
                w = TrackingWindow(null, 'D', true, false, r => { });
            else if (kind == "paste-copy")
                w = ChoiceWindow(null, Words.Get("Which SpaceTide should File Explorer use?"),
                    Views.SettingsView.PasteCopyQuestion(@"C:\Program Files\SpaceTide\SpaceTide.exe", new Version(1, 6, 0),
                        @"D:\Tools\SpaceTide 1.5\SpaceTide.exe", new Version(1, 5, 0)),
                    new[] { Words.Get("Use this copy"), Words.Get("Keep the other copy") }, -1, 1, r => { });
            else if (kind == "unforeseen")
                w = MessageWindow(null, Words.Get("Something went wrong"), App.Trouble("Object reference not set to an instance of an object.") +
                    "\n\n" + string.Format(Words.Get("Details were written to {0}"), @"C:\Users\Alex\AppData\Local\SpaceTide\crash.log"), "OK", null, true, true, r => { });
            else if (kind == "error")
                w = MessageWindow(null, "Some items were not moved", "The process cannot access the file because it is being used by another process.\n\nRescan to refresh the sizes.", "OK", null, true, true, r => { });
            else if (kind == "info")
                w = MessageWindow(null, "Too many files at once", "That finds 61,204 files - more than 50,000 at a time. Add a few letters to narrow it down, or select the ones you want.", "OK", null, false, false, r => { });
            else
                w = MessageWindow(null, "Move to Recycle Bin?", "\"VID_20231106_212632.mp4\" (4.05 GB) will be moved to the Recycle Bin.\n\nThe space is freed when you empty the Recycle Bin.", "Move to Recycle Bin", "Cancel", true, false, r => { });
            var shell = (FrameworkElement)w.Content;
            w.Content = null;
            return shell;
        }
#endif
    }
}
