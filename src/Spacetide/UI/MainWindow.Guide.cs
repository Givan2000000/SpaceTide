using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // Both guides float by their button without taking space from the list.
    public partial class MainWindow
    {
        Func<GuidePane> _guide;
        GuidePane _pane;
        SearchBox _guided;      // the search whose guide is open

        /// <summary>Whether this guide is the open one.</summary>
        internal bool Guides(Func<GuidePane> guide) => _guide == guide;

        /// <summary>Opens a guide, or closes it when it is the open one.</summary>
        internal void ToggleGuide(Func<GuidePane> guide) => ShowGuide(Guides(guide) ? null : guide);

        /// <summary>Another panel of Commander is in use: the search guide goes with it.</summary>
        internal void SearchMoved()
        {
            CloseStart();
            if (_views.TryGetValue("commander", out var files)) (files as CommanderView)?.GuideChanged(Guides(MakeSearchGuide));
        }

        internal void ToggleSearchGuide()
        {
            CloseStart();
            ToggleGuide(MakeSearchGuide);
        }

        GuidePane MakeSearchGuide() => SearchGuide.Make(UseExample, AddFilter, folders: !Searching.FilesAlone);

        internal void ShowGuide(Func<GuidePane> guide)
        {
            if (_guide == guide) return;
            bool held = _pane?.IsKeyboardFocusWithin == true;
            _guide = guide;
            _pane = guide?.Invoke();
            if (_guided != null) _guided.GuideOpen = false;   // (its page may be the one that is left)
            _guided = Guides(MakeSearchGuide) ? Searching : null;
            if (_guided != null) _guided.GuideOpen = true;
            if (_views.TryGetValue("commander", out var files)) (files as CommanderView)?.GuideChanged(_guided != null);
            (ViewHost.Content as RenameView)?.GuideChanged();
            PreviewMouseDown -= Guide_MouseDown;
            GuideCard.Child = _pane;
            GuideCard.Visibility = _pane == null ? Visibility.Collapsed : Visibility.Visible;
            if (_pane != null)
            {
                PreviewMouseDown += Guide_MouseDown;
                _pane.KeyDown += Guide_KeyDown;
                PlaceGuide();
            }
            if (held) PageBox?.Focus();
            if (_pane != null && Settings.Current.Animations) SlideIn(_pane);
        }

        FrameworkElement GuideAnchor => _guided?.GuideButton ?? (ViewHost.Content as RenameView)?.RuleGuide;

        void Guide_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (GuideCard.IsMouseOver || GuideAnchor?.IsMouseOver == true || _guided?.IsMouseOver == true || e.OriginalSource == _guided) return;
            ShowGuide(null);
        }

        // Keep the trigger clear. On short panels the guide can open above it.
        void PlaceGuide()
        {
            if (_pane == null) return;
            var anchor = GuideAnchor;
            var at = anchor?.IsVisible == true && PageRoom.IsAncestorOf(anchor)
                ? anchor.TransformToVisual(PageRoom).TransformBounds(new Rect(anchor.RenderSize))
                : new Rect(PageRoom.ActualWidth, 0, 0, 0);
            double width = Math.Min(448, Math.Max(0, PageRoom.ActualWidth - 16));
            double below = PageRoom.ActualHeight - at.Bottom - 12, above = at.Top - 12;
            bool up = below < 300 && above > below;
            double height = Math.Max(0, Math.Min(540, up ? above : below));
            GuideCard.Width = width;
            GuideCard.MaxHeight = height;
            GuideCard.VerticalAlignment = up ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            double left = Math.Max(8, Math.Min(at.Right - width, PageRoom.ActualWidth - width - 8));
            GuideCard.Margin = up ? new Thickness(left, 0, 0, PageRoom.ActualHeight - at.Top + 4) : new Thickness(left, at.Bottom + 4, 0, 0);
        }

        // out of what it explains, not from nowhere
        static void SlideIn(GuidePane pane)
        {
            var slide = new TranslateTransform();
            pane.RenderTransform = slide;
            pane.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Settings.Current.Moves(140))) { FillBehavior = FillBehavior.Stop });
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-14, 0, TimeSpan.FromMilliseconds(Settings.Current.Moves(180)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop,
            });
        }

        /// <summary>An example clicked in the guide goes into the box beside it.</summary>
        void UseExample(string words)
        {
            if (InUse is CommanderView panels && !panels.Current.Searches) panels.Current.Search(true);
            var box = Searching;
            box.RegexEnabled = false;   // (a regular expression is written /between slashes/)
            box.Text = words;
            box.CaretIndex = words.Length;
            box.Now?.Invoke();
            box.Focus();
        }

        /// <summary>A filter clicked in the guide joins what is typed.</summary>
        void AddFilter(string filter) => UseExample(SearchGuide.Joined(Searching.RegexEnabled ? "" : Searching.Text.Trim(), filter));

        void Guide_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            ShowGuide(null);
            e.Handled = true;
        }
    }
}
