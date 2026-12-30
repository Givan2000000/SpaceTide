using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>Two folders side by side in a window of their own, beside the one of the app: closed, what is at work in it stops.</summary>
    internal sealed partial class CompareWindow : Window
    {
        const double UsualWidth = 1180, UsualHeight = 720, SmallestWidth = 860, SmallestHeight = 460;
        static Size _left;   // as large as it was when it was closed last

        /// <summary>The one that is open; there is never a second one.</summary>
        internal static CompareWindow Open { get; private set; }

        readonly MainWindow _main;
        readonly CompareView _view;

        internal CompareWindow(MainWindow main, CompareView view)
        {
            (_main, _view, Open) = (main, view, this);
            InitializeComponent();
            Host.Content = view;
            view.Card = Card;
            view.Changed += ShowRefresh;
            view.Dropped += Close;
            var room = MainWindow.RoomOnScreen(main);
            double scale = MainWindow.UiScale;
            Width = Math.Min(room.Width, _left.Width > 0 ? _left.Width : Math.Min(UsualWidth * scale, room.Width * 0.94));
            Height = Math.Min(room.Height, _left.Height > 0 ? _left.Height : Math.Min(UsualHeight * scale, room.Height * 0.9));
            ApplyScale();
            ShowRefresh();
            SourceInitialized += (s, e) => ApplyEdge();
            StateChanged += (s, e) =>
            {
                MainWindow.ShowMaxState(this, Frame, MaxBtn, MaxIcon);
                ApplyEdge();
            };
            KeyDown += Window_KeyDown;
            Closed += (s, e) =>
            {
                if (WindowState == WindowState.Normal) _left = new Size(ActualWidth, ActualHeight);
                Open = null;
                Host.Content = null;
                (view.Changed, view.Dropped) = (null, null);
                main.CompareClosed(view);
            };
            // over the middle of the app; it does not stay in front of it, so it has no owner once it is there
            if (main.ShowActivated && main.IsVisible)
            {
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
                Owner = main;
                Show();
                Owner = null;
                return;
            }
            (ShowActivated, ShowInTaskbar) = (main.ShowActivated, main.ShowInTaskbar);
            if (!main.ShowActivated) (WindowStartupLocation, Left, Top) = (WindowStartupLocation.Manual, main.Left, main.Top);   // (a test's windows are off the screen)
            Show();
        }

        /// <summary>In front of the others, also from the taskbar.</summary>
        internal void Front()
        {
            if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
            if (ShowActivated) Activate();
        }

        internal void ApplyEdge() => MainWindow.EdgeOf(this, Frame);

        internal void ApplyScale()
        {
            double scale = MainWindow.UiScale;
            Reading.SetLetters(this, scale * VisualTreeHelper.GetDpi(this).PixelsPerDip);
            Root.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? null : new ScaleTransform(scale, scale);
            WindowChrome.GetWindowChrome(this).CaptionHeight = 38 * scale;
            var room = MainWindow.RoomOnScreen(this);
            (MinWidth, MinHeight) = (Math.Min(SmallestWidth * scale, room.Width), Math.Min(SmallestHeight * scale, room.Height));
        }

        protected override void OnDpiChanged(DpiScale before, DpiScale now)
        {
            base.OnDpiChanged(before, now);
            ApplyScale();
        }

        void ShowRefresh()
        {
            RefreshBtn.IsEnabled = _view.CanRefresh;
            RefreshBtn.ToolTip = _view.RefreshTip;
        }

        void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5 && _view.CanRefresh) _view.Refresh();
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) _view.FocusBox();
            else if (e.Key == Key.Escape && !_view.Works) Close();
            else return;
            e.Handled = true;
        }

        void Refresh_Click(object sender, RoutedEventArgs e) => _view.Refresh();
        void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Maximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        void Close_Click(object sender, RoutedEventArgs e) => Close();
    }

    public partial class MainWindow
    {
        /// <summary>Two folders side by side, in their own window.</summary>
        internal void Compare(string left, string right)
        {
            var view = GetView<CompareView>(CompareView.Page);
            if (CompareWindow.Open == null) new CompareWindow(this, view);
            else CompareWindow.Open.Front();
            _ = view.Show(left, right);
        }

        /// <summary>What is at work in it ends: other folders are compared, or it is closed.</summary>
        internal void StopComparing()
        {
            foreach (var card in _cards.Where(card => card.Page == CompareView.Page).ToList()) card.Stop?.Invoke();
        }

        internal void CompareClosed(CompareView view)
        {
            view.Stop();
            StopComparing();
            view.Lines.Detach();
            _views.Remove(CompareView.Page);
        }
    }
}
