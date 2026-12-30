using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The box at the top of the page's list (ListTop): in Explore the search for every file and folder, in Largest files and File
    // types the same for files alone, on the other pages the filter of their own list.  Each panel of Commander has a search like Explore's and the filter of its list, one at a time.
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
                Leads(_find);
                _find.FilterChanged += (s, e) => (ViewHost.Content as ExploreView)?.SearchChanged();
                _find.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key is Key.Down or Key.Enter && (ViewHost.Content as ExploreView)?.ShowFoundAgain() == true) e.Handled = true;
                };
                return _find;
            }
        }

        /// <summary>The search of the page in use: the one of the panel in use in Commander, else the one at its list, or the one of Explore.</summary>
        SearchBox Searching => InUse is CommanderView panels ? panels.Current.SearchField : PageBox is { HasGuide: true } box ? box : SearchField;

        /// <summary>What every search has: what a word can stand for, recent searches and filters.</summary>
        internal void Leads(SearchBox box)
        {
            box.TakeMeant = (rest, offer) =>
            {
                if (rest.Length > 0)
                {
                    box.Text = rest;
                    ChooseFilter(box, offer);
                }
                else box.Text = offer.Token;
                box.Text = box.Text.TrimEnd() + " ";   // (what is typed next is a word of its own)
                box.Select(box.Text.Length, 0);
            };
            System.Windows.Automation.AutomationProperties.SetName(box, Words.Get(box.FilesAlone ? "Search" : "Search file and folder names"));
            box.GuideOpen = Guides(MakeSearchGuide);
            box.FilterChanged += (s, e) => CloseStart();
            box.GotKeyboardFocus += (s, e) =>
            {
                // Returning from a menu or choosing an example must leave the results in view.
                if (e.NewFocus == box && Called(box, e.OldFocus) && (box.Text.Length == 0 || Keyboard.IsKeyDown(Key.Tab)))
                    OpenStart(box);
            };
            box.LostKeyboardFocus += Start_LostFocus;
            box.Emptied += () => OpenStart(box);
            box.PreviewMouseLeftButtonDown += (s, e) =>
            {
                // Clicking the text is an explicit request, even with a query or the caret already here.
                // Leave Guide, clear, the expression switch and inline suggestions to their own buttons.
                var hit = V.Seen(e.OriginalSource);
                while (hit != box)
                {
                    if (hit == null || hit is ButtonBase) return;
                    hit = VisualTreeHelper.GetParent(hit) as Visual;
                }
                if (box == _find) (ViewHost.Content as ExploreView)?.ShowFoundAgain();
                RequestStart(box);
            };
            box.PreviewKeyDown += (s, e) =>
            {
                if (_start?.Visibility != Visibility.Visible) return;
                if (e.Key == Key.Escape) CloseStart();
                else if (e.Key == Key.Down) _start.GoIn();
                else return;
                e.Handled = true;
            };
        }

        void ChooseFilter(SearchBox box, SearchView.Offer offer)
        {
            if (box == _find) GetView<ExploreView>("explore").Results.Choose(offer);
            else SearchView.Choose(box, offer);
        }

        internal void OpenSearch()
        {
            if (InUse is CommanderView panels)
            {
                // (what is in an archive or on a server is only listed: its names can be filtered)
                if (panels.Current.Searchable) panels.Current.Search(true);
                else panels.Current.Filter(true);
                return;
            }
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
            RequestStart(SearchField);
        }));

        /// <summary>The box of the page that is open; null where there is none.</summary>
        internal SearchBox PageBox => InUse is CommanderView panels ? panels.Current.Top.Box : (InUse as IPageBar)?.Bar.Top?.Box;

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

        /// <summary>Where the box with the panel under it stands on the page.</summary>
        Rect BoxPlace => _startOf == null || !_startOf.IsVisible || !PageRoom.IsAncestorOf(_startOf) ? default : _startOf.TransformToVisual(PageRoom).TransformBounds(new Rect(_startOf.RenderSize));

        /// <summary>The keyboard goes to the box on screen; false when it is there already.</summary>
        internal bool FocusPageBox()
        {
            if (InUse is CommanderView)
            {
                OpenSearch();
                return true;
            }
            if (PageBox is not SearchBox { IsVisible: true, IsEnabled: true } box || box.IsKeyboardFocusWithin && !box.HasGuide) return false;
            box.Focus();
            box.SelectAll();
            if (box.HasGuide) RequestStart(box);
            return true;
        }

        void NameFind()
        {
            var state = AppState.I;
            bool folder = state.Tree != null && state.ExploreRoot >= 0 && state.ExploreRoot != state.Tree.Root;
            string where = state.Tree == null ? null : folder ? state.Tree.GetName(state.ExploreRoot) : Words.Label(state.Tree.Target);
            SearchField.Tag = SearchBox.SearchOf(where);
            if (PageBox is { FilesAlone: true } box) box.Tag = SearchField.Tag;
        }

        // ------------------------------------------------------------------ suggestions under the search box

        // (where the keyboard only comes back, from a menu, another window or the panel itself, nobody asked for the panel)
        bool Called(SearchBox box, IInputElement from) => box.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed ||
            from is UIElement old && !(old is MenuItem) && !(old is ContextMenu) && _start?.IsAncestorOf(old) != true;

        SearchBox _startOf;     // the box it is under
        bool _startAsked;       // its cross has asked; without an answer it asks again only after the next start

        internal void RequestStart(SearchBox box)
        {
            if (Guides(MakeSearchGuide)) ShowGuide(null);
            OpenStart(box);
        }

        internal void OpenStart(SearchBox box = null)
        {
            box ??= Searching;
            if (!Settings.Current.SearchSuggestions || box == _find && AppState.I.Tree == null || _start?.Visibility == Visibility.Visible && _startOf == box || Guides(MakeSearchGuide)) return;
            _startOf = box;
            if (_start == null)
            {
                _start = new SearchStart(words =>
                {
                    CloseStart();
                    _startOf.RegexEnabled = false;
                    _startOf.Text = words;   // (a regular expression is kept /between slashes/, and found as one again)
                    _startOf.CaretIndex = words.Length;
                    if (_startOf == _find) GetView<ExploreView>("explore").Results.Ask();
                    else _startOf.Now?.Invoke();
                    _startOf.Focus();
                }, offer =>
                {
                    CloseStart();
                    ChooseFilter(_startOf, offer);
                    _startOf.Focus();
                }, Cross, Answer);
                _start.LostKeyboardFocus += Start_LostFocus;
                _start.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key != Key.Escape) return;
                    Leave();
                    e.Handled = true;
                };
                _start.Loaded += (s, e) => PlaceStart();   // (its words have their full width only now)
                PageRoom.Children.Add(_start);
                RecentSearches.Changed += () =>
                {
                    _start.ShowRecent();
                    PlaceStart();
                };
            }
            _start.Asks = false;
            _start.Visibility = Visibility.Visible;
            PlaceStart();

            void Leave()
            {
                _startOf.Focus();   // (first: coming to the box is what opens it)
                CloseStart();
            }
            // the first time it is closed with its cross, one question stands in its place; typing or a click elsewhere closes that too
            void Cross()
            {
                if (Settings.Current.SearchSuggestionsAsked || _startAsked) { Leave(); return; }
                _startAsked = true;
                _startOf.Focus();
                _start.Asks = true;
                PlaceStart();
            }
            void Answer(bool again)
            {
                Leave();
                Settings.Current.SearchSuggestions = again;
                Settings.Current.SearchSuggestionsAsked = true;
                Settings.Current.Save();
                if (_views.TryGetValue("settings", out var settingsPage)) (settingsPage as SettingsView)?.Refresh();
            }
        }

        /// <summary>The panel follows the box.</summary>
        internal void PlaceStart()
        {
            if (_start?.Visibility != Visibility.Visible) return;
            var box = BoxPlace;
            if (!box.IsEmpty && box.Width > 0) _start.Place(new Point(box.X, box.Bottom + 4), PageRoom.RenderSize);
        }

        void PageRoom_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            PlaceStart();
            PlaceGuide();
        }

        void CloseStart()
        {
            if (_start != null) _start.Visibility = Visibility.Collapsed;
        }

        // it stays while the keyboard is in the box, in it, or in a menu of it
        void Start_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (e.NewFocus is MenuItem || e.NewFocus is ContextMenu || ReferenceEquals(e.NewFocus, _startOf) || e.NewFocus is UIElement next && _start?.IsAncestorOf(next) == true) return;
            CloseStart();
        }
    }
}
