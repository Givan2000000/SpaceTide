using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The box at the top of the page's list (ListTop): in Explore the search for every file and folder, on the other pages the
    // filter of their own list.
    public partial class MainWindow
    {
        SearchBox _find;
        SearchStart _start;
        ListTop _top;

        /// <summary>The search for every scanned file and folder.</summary>
        internal SearchBox SearchField
        {
            get
            {
                if (_find != null) return _find;
                _find = new SearchBox { HasGuide = true, ToolTip = null };
                _find.TakeMeant = (rest, offer) =>
                {
                    if (rest.Length > 0)
                    {
                        _find.Text = rest;
                        GetView<ExploreView>("explore").Results.Choose(offer);
                    }
                    else _find.Text = offer.Token;
                    _find.Text = _find.Text.TrimEnd() + " ";   // (what is typed next is a word of its own)
                    _find.Select(_find.Text.Length, 0);
                };
                System.Windows.Automation.AutomationProperties.SetName(_find, Words.Get("Search file and folder names"));
                _find.FilterChanged += (s, e) =>
                {
                    CloseStart();
                    (ViewHost.Content as ExploreView)?.SearchChanged();
                };
                _find.GotKeyboardFocus += (s, e) => { if (Called(e.OldFocus)) OpenStart(); };
                _find.LostKeyboardFocus += Start_LostFocus;
                _find.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    if (_find.IsKeyboardFocusWithin) OpenStart();   // (else it opens with the focus)
                    (ViewHost.Content as ExploreView)?.ShowFoundAgain();
                };
                _find.PreviewKeyDown += Find_PreviewKeyDown;
                return _find;
            }
        }

        internal void OpenSearch()
        {
            GetView<ExploreView>("explore").LeaveFull();
            ShowView("explore");
            FocusSearch();
        }

        /// <summary>The keyboard goes to the search, with what was found last.</summary>
        void FocusSearch() => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            var explore = GetView<ExploreView>("explore");
            explore.ShowFoundAgain();
            explore.OpenList();   // (the box is at its top)
            SearchField.Focus();
            SearchField.SelectAll();
            OpenStart();
        }));

        /// <summary>The box of the page that is open; null where there is none.</summary>
        internal SearchBox PageBox => (InUse as IPageBar)?.Bar.Top?.Box;

        /// <summary>Another page is open: the box is the one at the top of its list.</summary>
        void FollowTop(ListTop top)
        {
            if (_top == top) return;
            if (_top != null)
            {
                _top.SizeChanged -= Top_SizeChanged;
                if (_top.Box == SearchField) _top.Box = null;
            }
            _top = top;
            if (top == null) return;
            if (ViewHost.Content is ExploreView) top.Box = SearchField;
            top.SizeChanged += Top_SizeChanged;
        }

        void Top_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceStart();

        /// <summary>Where the box stands on the page.</summary>
        Rect BoxPlace => PageBox == null || !PageBox.IsVisible ? default : PageBox.TransformToVisual(PageRoom).TransformBounds(new Rect(PageBox.RenderSize));

        /// <summary>The keyboard goes to the box on screen; false when it is there already.</summary>
        internal bool FocusPageBox()
        {
            if (!(PageBox is SearchBox { IsVisible: true, IsEnabled: true, IsKeyboardFocusWithin: false } box)) return false;
            box.Focus();
            box.SelectAll();
            return true;
        }

        void NameFind()
        {
            var state = AppState.I;
            bool folder = state.Tree != null && state.ExploreRoot >= 0 && state.ExploreRoot != state.Tree.Root;
            string where = state.Tree == null ? null : folder ? state.Tree.GetName(state.ExploreRoot) : Words.Label(state.Tree.Target);
            SearchField.Tag = (string.IsNullOrEmpty(where) ? "" : string.Format(Words.Get("Search {0}"), where) + "|") + Words.Get("Search");
        }

        void Find_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool start = _start?.Visibility == Visibility.Visible;
            if (start && e.Key == Key.Escape) CloseStart();
            else if (start && e.Key == Key.Down) _start.GoIn();
            else if (e.Key != Key.Down && e.Key != Key.Enter || (ViewHost.Content as ExploreView)?.ShowFoundAgain() != true) return;
            e.Handled = true;
        }

        // ------------------------------------------------------------------ what a search can start with, under the empty box

        // (where the keyboard only comes back, from a menu, another window or the panel itself, nobody asked for the panel)
        bool Called(IInputElement from) => _find.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed ||
            from is UIElement old && !(old is MenuItem) && !(old is ContextMenu) && _start?.IsAncestorOf(old) != true;

        void OpenStart()
        {
            if (SearchField.Text.Trim().Length > 0 || AppState.I.Tree == null || _start?.Visibility == Visibility.Visible || Guides(MakeSearchGuide)) return;
            if (_start == null)
            {
                _start = new SearchStart(words =>
                {
                    SearchField.RegexEnabled = false;
                    SearchField.Text = words;   // (a regular expression is kept /between slashes/, and found as one again)
                    SearchField.CaretIndex = words.Length;
                    GetView<ExploreView>("explore").Results.Ask();
                    SearchField.Focus();
                }, offer =>
                {
                    GetView<ExploreView>("explore").Results.Choose(offer);
                    SearchField.Focus();
                }, () =>
                {
                    CloseStart();
                    SortFolder(GetView<ExploreView>("explore").FolderPath);
                }, Leave);
                _start.LostKeyboardFocus += Start_LostFocus;
                _start.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key != Key.Escape) return;
                    Leave();
                    e.Handled = true;
                };
                _start.Loaded += (s, e) => PlaceStart();   // (its words have their full width only now)
                PageRoom.Children.Add(_start);
                RecentSearches.Changed += _start.ShowRecent;
            }
            _start.Visibility = Visibility.Visible;
            PlaceStart();

            void Leave()
            {
                SearchField.Focus();   // (first: coming to the box is what opens it)
                CloseStart();
            }
        }

        /// <summary>The panel follows the box.</summary>
        void PlaceStart()
        {
            if (_start?.Visibility != Visibility.Visible) return;
            var box = BoxPlace;
            if (!box.IsEmpty && box.Width > 0) _start.Place(new Point(box.X, box.Bottom + 4), PageRoom.RenderSize);
        }

        void PageRoom_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceStart();

        void CloseStart()
        {
            if (_start != null) _start.Visibility = Visibility.Collapsed;
        }

        // it stays while the keyboard is in the box, in it, or in a menu of it
        void Start_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (e.NewFocus is MenuItem || e.NewFocus is ContextMenu || ReferenceEquals(e.NewFocus, SearchField) || e.NewFocus is UIElement next && _start?.IsAncestorOf(next) == true) return;
            CloseStart();
        }
    }
}
