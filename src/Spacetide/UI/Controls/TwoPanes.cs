using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A page's list and what stands beside it, with a divider between them that is dragged to give one of them more room.  How
    /// the room is shared and whether the second is shown are remembered, each page its own.  Where the window is too narrow
    /// for both, the list has all of it.  Closed by hand it leaves an edge with its name, which brings it back.  In Arrange
    /// layout the two swap places.
    /// </summary>
    public sealed class TwoPanes : Grid
    {
        readonly GridSplitter _divider = new GridSplitter
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Width = DividerSizes.Whole(Pane.Line),
            ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            Cursor = System.Windows.Input.Cursors.SizeWE, Tag = "TwoPanes",
            ToolTip = Words.Get("Drag to resize. Double-click to restore the usual sizes."),
        };
        readonly Pane _list = new Pane(), _side = new Pane();
        PaneEdge _edge;
        double _share = 0.5, _room;
        bool _open = true, _fits = true, _arranging, _ready;
        SectionMoves _moves;

        public TwoPanes()
        {
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition());
            SetColumn(_divider, 1);
            SetColumn(_side, 2);
            _side.SetResourceReference(Border.BorderBrushProperty, "SectionLine");
            AutomationProperties.SetName(_divider, Words.Get("Resize panes horizontally"));
            Children.Add(_list);
            Children.Add(_divider);
            SetZIndex(_divider, 1);   // Keep the grip above both panes so either edge can start a drag.
            Children.Add(_side);
            _divider.PreviewMouseLeftButtonDown += BeginResize;
            _divider.PreviewMouseMove += Resize;
            _divider.PreviewMouseLeftButtonUp += EndResize;
            _divider.LostMouseCapture += (s, e) => CancelResize();
            // (a click on it, or passing it with Tab, chooses no size)
            _divider.DragCompleted += (s, e) => { if (e.HorizontalChange != 0) Moved(); };
            _divider.KeyUp += (s, e) => { if (e.Key is System.Windows.Input.Key.Left or System.Windows.Input.Key.Right) Moved(); };
            _divider.MouseDoubleClick += (s, e) => { _share = Usual; Place(); Remember(); };
        }

        // Track the pointer in the stationary grid. A live results page can measure its columns
        // again between mouse events, which can cancel GridSplitter's two-star resize.
        (double X, double Width, double Share)? _drag;

        void BeginResize(object sender, MouseButtonEventArgs e)
        {
            if (Aside || !SideShown || _arranging || e.ClickCount != 1 || !_divider.CaptureMouse()) return;
            _drag = (e.GetPosition(this).X, ListColumn.ActualWidth, _share);
            e.Handled = true;
        }

        void Resize(object sender, MouseEventArgs e)
        {
            if (_drag == null || e.LeftButton != MouseButtonState.Pressed) return;
            ResizeTo(e.GetPosition(this).X);
            e.Handled = true;
        }

        void ResizeTo(double x)
        {
            if (_drag is not { } start || !SideShown) return;
            var side = ColumnDefinitions[2 - GetColumn(_list)];
            double available = ListColumn.ActualWidth + side.ActualWidth;
            if (available <= LeastList + LeastSide) return;
            double width = start.Width + (SideLast ? x - start.X : start.X - x);
            width = Math.Max(LeastList, Math.Min(width, available - LeastSide));
            if (Math.Abs(width - ListColumn.ActualWidth) < 0.5) return;
            _share = width / available;
            ListColumn.Width = new GridLength(_share, GridUnitType.Star);
            side.Width = new GridLength(1 - _share, GridUnitType.Star);
        }

        void EndResize(object sender, MouseButtonEventArgs e)
        {
            if (_drag is not { } start) return;
            FinishResize(e.GetPosition(this).X, start.Share);
            e.Handled = true;
        }

        void FinishResize(double x, double before)
        {
            ResizeTo(x);
            _drag = null;
            _divider.ReleaseMouseCapture();
            if (_share != before)
            {
                Remember();
                Placed?.Invoke();
            }
        }

        internal bool CancelResize()
        {
            if (_drag is not { } start) return false;
            _drag = null;
            _share = start.Share;
            if (_divider.IsMouseCaptured) _divider.ReleaseMouseCapture();
            Place();
            return true;
        }

        // The width there is, not the own one: that never gets below what the two need at least, and they would both stay.
        protected override Size MeasureOverride(Size room)
        {
            if (room.Width != _room && !double.IsInfinity(room.Width))
            {
                _room = room.Width;
                bool shown = SideShown;
                Place();
                if (shown != SideShown) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => SideChanged?.Invoke()));
            }
            return base.MeasureOverride(room);
        }

        /// <summary>The page, under which the shares are remembered.  A page that serves for several says it once it is made.</summary>
        public string Key
        {
            get => _key;
            set
            {
                _key = value;
                if (_ready) Recall();
            }
        }
        string _key;
        /// <summary>What the two are called in Arrange layout ("Files|Charts"); without it they stay where they are.</summary>
        public string Labels { get; set; }
        /// <summary>What the second pane is called in the page's own menu and on its edge while it is closed; the second of
        /// <see cref="Labels"/> unless it is given here.</summary>
        public string SideName
        {
            get => _sideName ?? Labels?.Split('|')[1];
            set
            {
                _sideName = value;
                if (_edge != null) _edge.Pane = Words.Get(SideName);
            }
        }
        string _sideName;

        /// <summary>Opens and closes the second pane, in the page's own menu.</summary>
        internal void Offer(PageMenu menu, string tip = null) => menu.Add(Words.Get(SideName), () => SideOpen = !SideOpen, on: SideOpen, tip: tip, enabled: _useful);
        /// <summary>The list's share of the width until it is dragged.</summary>
        public double Usual { get; set; } = 0.5;
        /// <summary>What a list of many columns needs to show them all: until the divider is dragged, a smaller window gives it
        /// this much instead of its usual share, up to five eighths.</summary>
        public double WholeList { get; set; }
        /// <summary>As wide as the second pane gets by itself: in a large window the list has the rest.</summary>
        public double SideMost { get; set; }
        double Share => _share != Usual || Aside || _room <= 0 ? _share : SideMost > 0 ? Math.Max(_share, 1 - SideMost / _room)
            : WholeList <= 0 ? _share : Math.Max(_share, Math.Min(0.625, WholeList / _room));
        /// <summary>The narrowest each of them can be used at.</summary>
        public double LeastList { get; set; } = 420;
        public double LeastSide { get; set; } = 330;

        /// <summary>The second pane is there for a while, called and sent away by a button of its own: it keeps a width of its own
        /// (its share is then thousands of units), leaves no edge, and lies over the first where there is no room beside it.</summary>
        public bool Aside { get; set; }
        /// <summary>Where it lies over the first, it is at its start instead of its end.</summary>
        internal bool OverStart { get; set; }

        // (panes that are there for a while are guides: as wide on every page)
        string Saved => Aside ? "guide" : Key;
        /// <summary>The panes have another place or another width.</summary>
        internal event Action Placed;
        /// <summary>What the second pane and the divider take from the room, at their side of it.</summary>
        internal Thickness Taken
        {
            get
            {
                double wide = SideShown ? ColumnDefinitions[GetColumn(_side)].Width.Value + DividerSizes.Room(_divider.ActualWidth) : 0;
                return SideLast ? new Thickness(0, 0, wide, 0) : new Thickness(wide, 0, 0, 0);
            }
        }

        /// <summary>What is in one of them has several sections, each a <see cref="Pane"/> of its own.</summary>
        public bool ListPlain { get => _list.Plain; set => _list.Plain = value; }
        public bool SidePlain { get => _side.Plain; set => _side.Plain = value; }

        public UIElement List { get => _list.Child; set => _list.Child = value; }
        public UIElement Side { get => _side.Child; set => _side.Child = value; }

        /// <summary>Told when the second pane is opened or closed, also by the width of the window.</summary>
        internal event Action SideChanged;

        /// <summary>The second pane is wanted; it is out of sight all the same while there is no room for it.</summary>
        internal bool SideOpen
        {
            get => _open;
            set
            {
                if (_open == value) return;
                _open = value;
                if (value && Aside) ReadShare();
                Place();
                Remember();
                SideChanged?.Invoke();
            }
        }

        internal bool SideShown => _open && _fits && _useful;

        /// <summary>The second pane lies over the first, there being no room beside it.</summary>
        internal bool Over => Aside && _open && _useful && !_fits;

        /// <summary>There is something to show beside the list.  Until there is, the list has all the room.</summary>
        internal bool SideUseful
        {
            get => _useful;
            set
            {
                if (_useful == value) return;
                _useful = value;
                Place();
                SideChanged?.Invoke();
            }
        }
        bool _useful = true;

        public override void EndInit()
        {
            base.EndInit();
            _share = Usual;
            _ready = true;
            if (Key != null) Recall();
        }

        void Recall()
        {
            if (Application.Current?.TryFindResource("Divider." + Key) != null) _divider.SetResourceReference(WidthProperty, "Divider." + Key);   // (as wide as chosen in Arrange layout)
            _open = ReadShare() < 1000 && !Aside;
            if (Labels != null)
            {
                _moves = new SectionMoves(this, "panes." + Key, new FrameworkElement[] { _list, _side }, Labels.Split('|'), Place) { OnlyLast = Aside };
                // (a pane that is only there for a while is a part of the page only then)
                MainWindow.RegisterLayout(Aside ? _side : (FrameworkElement)this, on => _moves.Show((_arranging = on) && SideShown), ResetPlace, ResetAll);
            }
            Place();   // (so the first layout is the right one and the page is not laid out twice)
        }

        void ResetAll()
        {
            _moves?.Reset();
            _share = Usual;
            bool changed = _open == Aside;
            _open = !Aside;
            Place();
            if (changed) SideChanged?.Invoke();
        }

        /// <summary>Both back on their usual sides, as wide as at first.</summary>
        internal void ResetPlace()
        {
            _moves?.Reset();
            _share = Usual;
            Place();
            Remember();
        }

#if TESTS
        internal bool DragForTest(double delta, bool release)
        {
            if (_drag is not { } start || !_divider.IsMouseCaptured) return false;
            if (release) FinishResize(start.X + delta, start.Share);
            else ResizeTo(start.X + delta);
            return true;
        }

        internal void SwapForTest() => _moves.Swap(0, 1);
#endif

        double ReadShare()
        {
            if (ColumnFit.Load("panes").TryGetValue(Saved, out double parts) && parts != 1000) _share = parts % 1000 / 1000;
            return parts;
        }

        internal ColumnDefinition ListColumn => ColumnDefinitions[GetColumn(_list)];
        internal bool SideLast => GetColumn(_side) > GetColumn(_list);

        void Remember()
        {
            if (Key == null) return;
            var saved = ColumnFit.Load("panes");
            // (thousandths of the width; a closed pane keeps them, with 1000 more.  The usual share is not written down: opening or
            // closing a pane is no choice of a size)
            double parts = (_share == Usual ? 0 : Math.Max(50, Math.Min(950, Math.Round(_share * 1000)))) + (_open || Aside ? 0 : 1000);
            if (parts == 0) saved.Remove(Saved);
            else saved[Saved] = parts;
            ColumnFit.Save("panes", saved);
        }

        // Only the divider says a new share: while a pane opens or closes, the widths are still those of before.
        void Moved()
        {
            if (!SideShown || _list.ActualWidth + _side.ActualWidth <= 0) return;
            _share = Aside ? _side.ActualWidth / 1000 : _list.ActualWidth / (_list.ActualWidth + _side.ActualWidth);
            Remember();
            Placed?.Invoke();
        }

        void Place()
        {
            _fits = _room <= 0 || _room >= LeastList + LeastSide + DividerSizes.Room(_divider.Width);
            bool both = SideShown, over = Over;
            _divider.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
            _side.Visibility = both || over ? Visibility.Visible : Visibility.Collapsed;
            int list = _moves?.Position(0) == 1 ? 2 : 0;
            SetColumn(_list, list);
            SetColumn(_side, over ? list : 2 - list);
            // (no strip of the first beside it that is too narrow to be of use: it then lies over all of it)
            bool strip = over && _room - _share * 1000 >= LeastSide;
            _side.HorizontalAlignment = !strip ? HorizontalAlignment.Stretch : OverStart ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            _side.Width = strip ? _share * 1000 + Pane.Line : double.NaN;
            _side.BorderThickness = !strip ? default : OverStart ? new Thickness(0, 0, Pane.Line, 0) : new Thickness(Pane.Line, 0, 0, 0);   // (the line the divider draws between them)
            SetZIndex(_side, over ? 1 : 0);
            var side = ColumnDefinitions[2 - list];
            bool edge = !_open && !Aside && _fits && _useful && SideName != null;
            if (edge && _edge == null)
            {
                _edge = new PaneEdge { Pane = Words.Get(SideName) };
                _edge.Click += (s, e) => SideOpen = true;
                Children.Add(_edge);
            }
            if (_edge != null)
            {
                _edge.Visibility = edge ? Visibility.Visible : Visibility.Collapsed;
                SetColumn(_edge, 2 - list);
                _edge.AtStart = list == 2;
            }
            ListColumn.MinWidth = both ? LeastList : 0;
            side.MinWidth = both ? LeastSide : 0;
            ListColumn.Width = new GridLength(both && !Aside ? Share : 1, GridUnitType.Star);
            side.Width = both ? Aside ? new GridLength(Math.Max(LeastSide, Math.Min(_share * 1000, _room - LeastList - DividerSizes.Room(_divider.Width)))) : new GridLength(1 - Share, GridUnitType.Star)
                : edge ? GridLength.Auto : new GridLength(0);
            _moves?.Show(_arranging && both);
            Placed?.Invoke();
        }
    }
}
