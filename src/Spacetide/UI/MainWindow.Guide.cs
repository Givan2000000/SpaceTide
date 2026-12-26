using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The guides, one kind of pane on every page: beside what they explain, opened and closed by the button Guide there, which
    // stays pressed meanwhile, closed by Esc and with the page, and moved in Arrange layout.
    public partial class MainWindow
    {
        Func<GuidePane> _guide;
        GuidePane _pane;
        TwoPanes _guideRoom;    // where it stands

        /// <summary>Whether this guide is the open one.</summary>
        internal bool Guides(Func<GuidePane> guide) => _guide == guide;

        /// <summary>Opens a guide, or closes it when it is the open one.</summary>
        internal void ToggleGuide(Func<GuidePane> guide) => ShowGuide(Guides(guide) ? null : guide);

        internal void ToggleSearchGuide()
        {
            CloseStart();
            ToggleGuide(MakeSearchGuide);
        }

        GuidePane MakeSearchGuide() => SearchGuide.Make(UseExample, AddFilter);

        internal void ShowGuide(Func<GuidePane> guide)
        {
            if (_guide == guide) return;
            bool held = _pane?.IsKeyboardFocusWithin == true;
            _guide = guide;
            _pane = guide?.Invoke();
            if (_pane != null) _pane.KeyDown += Guide_KeyDown;
            StandGuide();
            SearchField.GuideOpen = Guides(MakeSearchGuide);
            (ViewHost.Content as RenameView)?.GuideChanged();
            if (held) PageBox?.Focus();
            if (_pane != null && Settings.Current.Animations) SlideIn(_pane);
        }

        /// <summary>Beside the search's list, also where the charts stand there; else beside the page.</summary>
        internal void StandGuide()
        {
            var explore = ViewHost.Content as ExploreView;
            var room = _pane == null ? null : explore?.BesideList ?? PageArea;
            if (_guideRoom != null && _guideRoom.Side != null && (_guideRoom != room || _guideRoom.Side != _pane))
            {
                _guideRoom.SideOpen = false;
                _guideRoom.Side = null;
            }
            _guideRoom = room;
            if (room == null) return;
            // Beside Rename there have to be both its panes; where that is too much the guide lies over the names: what is
            // chosen in it goes into the rules.
            PageArea.LeastList = explore == null ? 920 : 300;
            PageArea.OverStart = (ViewHost.Content as RenameView)?.RulesLast == true;
            room.Side = _pane;
            room.SideOpen = true;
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
            var box = SearchField;
            box.RegexEnabled = false;   // (a regular expression is written /between slashes/)
            box.Text = words;
            box.CaretIndex = words.Length;
            box.Focus();
        }

        /// <summary>A filter clicked in the guide joins what is typed.</summary>
        void AddFilter(string filter) => UseExample(SearchGuide.Joined(SearchField.RegexEnabled ? "" : SearchField.Text.Trim(), filter));

        void Guide_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            ShowGuide(null);
            e.Handled = true;
        }
    }
}
