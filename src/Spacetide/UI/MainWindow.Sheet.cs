using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>A button of the status line that opens a sheet, stays lit while it is open, and closes it again.</summary>
    public sealed class SheetButton : RadioButton
    {
        protected override void OnToggle() => IsChecked = IsChecked != true;
    }

    // What opens from the status line glides up over the page and down again: the tasks, the action log and the scan history.
    // A log is no page one goes to: the page under it stays as it is, and is there again as soon as the log is closed.
    public partial class MainWindow
    {
        FrameworkElement _sheet;   // the log that is open

        /// <summary>What is in use: the open log, else the page.</summary>
        internal object InUse => _sheet ?? ViewHost.Content;

        ContentControl HostInUse => _sheet != null ? SheetHost : ViewHost;

        /// <summary>The page itself, also while a log lies over it.</summary>
        string PageUnder => _sheet != null ? AppState.I.Page : _current;

        static bool IsSheet(string key) => key is "log" or "scans";

        void OpenSheet(string key)
        {
            if (ViewHost.Content == null) ShowView("home");
            if (Arranging) SetArranging(false);
            if (_chartRoom != ChartRoom.Page && _views.TryGetValue("explore", out var chartPage)) (chartPage as ExploreView)?.LeaveFull();
            CloseStart();
            bool opened = _sheet == null;
            _sheet = GetView(key);
            _current = key;
            MarkSheet(key);
            SheetHost.Content = _sheet;
            SheetStart.Content = (_sheet as IPageBar)?.Bar.Start;
            ShowCurrentCard();
            LeaveTasks();
            ShowTasks();
            UpdateStatus();
            (_sheet as IActivatable)?.Activated();
            UpdateNavigation();
            SheetRoom.IsHitTestVisible = true;
            if (!opened) return;
            bool fresh = SheetRoom.Visibility != Visibility.Visible;
            SheetRoom.Visibility = Visibility.Visible;
            Glide(SheetFrame, true, fresh);
            Dim(true);
        }

        void MarkSheet(string key)
        {
            _navSuppress = true;
            NavLog.IsChecked = key == "log";
            NavScans.IsChecked = key == "scans";
            _navSuppress = false;
        }

        /// <summary>The page under it is there again, as it was.</summary>
        internal void CloseSheet()
        {
            if (_sheet != null) ShowView(PageUnder, rememberPane: false);
        }

        /// <summary>The sheet goes down; what is shown next is up to the caller.</summary>
        void LowerSheet()
        {
            if (_sheet == null) return;
            if (Arranging) SetArranging(false);
            _sheet = null;
            MarkSheet(null);
            SheetRoom.IsHitTestVisible = false;
            Dim(false);
            Glide(SheetFrame, false, gone: () =>
            {
                if (_sheet != null) return;   // (opened again meanwhile)
                SheetRoom.Visibility = Visibility.Collapsed;
                SheetHost.Content = SheetStart.Content = null;
            });
        }

        void Dim(bool on) => SheetScrim.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(Settings.Current.GlideTime)));

        void Sheet_Unchecked(object sender, RoutedEventArgs e)
        {
            // (the other one of the two was chosen: it opens in the same place)
            if (!_navSuppress && NavLog.IsChecked != true && NavScans.IsChecked != true) CloseSheet();
        }

        void SheetClose_Click(object sender, RoutedEventArgs e) => CloseSheet();

        void SheetScrim_Down(object sender, MouseButtonEventArgs e) => CloseSheet();

        /// <summary>The name of the page under the sheet leads back to it, as that of every other page does.</summary>
        void Page_Click(object sender, RoutedEventArgs e)
        {
            if (_sheet != null && e.OriginalSource is RadioButton { IsChecked: true } page && _navMap.TryGetValue(PageUnder, out var under) && page == under) CloseSheet();
        }

        /// <summary>Brings a card up from the status line, or down behind it.</summary>
        /// <param name="whole">It was not on screen: it comes all the way.</param>
        static void Glide(FrameworkElement card, bool up, bool whole = false, Action gone = null)
        {
            if (whole) card.UpdateLayout();
            double from = whole ? card.ActualHeight : (card.RenderTransform as TranslateTransform)?.Y ?? 0;
            var slide = new TranslateTransform();
            card.RenderTransform = slide;
            void End()
            {
                if (card.RenderTransform != slide) return;   // (it was sent the other way meanwhile)
                card.RenderTransform = Transform.Identity;
                gone?.Invoke();
            }
            int time = Settings.Current.GlideTime;
            if (time == 0)
            {
                End();
                return;
            }
            var way = new DoubleAnimation(from, up ? 0 : card.ActualHeight, TimeSpan.FromMilliseconds(time))
                { EasingFunction = new CubicEase { EasingMode = up ? EasingMode.EaseOut : EasingMode.EaseIn } };
            way.Completed += (s, e) => End();
            slide.BeginAnimation(TranslateTransform.YProperty, way);
        }
    }
}
