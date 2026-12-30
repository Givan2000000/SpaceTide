using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What stands beside a page's list, in two parts one over the other: a divider gives one of them more room, and the lower one
    /// can be closed.  Both are remembered, each page its own.  Where the window is too low for both, the upper one has all of it.
    /// </summary>
    public sealed class SideStack : Grid
    {
        readonly GridSplitter _divider = new GridSplitter
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Height = DividerSizes.Whole(Pane.Line),
            ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            ToolTip = Words.Get("Drag to resize. Double-click to restore the usual sizes."),
        };
        readonly Pane _upper = new Pane(), _lower = new Pane();
        double _share = 0.5, _leastUpper = 150, _needs;
        bool _open = true, _fits = true;

        public SideStack()
        {
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            SetRow(_divider, 1);
            SetRow(_lower, 2);
            AutomationProperties.SetName(_divider, Words.Get("Resize panes vertically"));
            Children.Add(_upper);
            Children.Add(_divider);
            Children.Add(_lower);
            _divider.DragCompleted += (s, e) => { if (e.VerticalChange != 0) Moved(); };
            _divider.KeyUp += (s, e) => { if (e.Key is System.Windows.Input.Key.Up or System.Windows.Input.Key.Down) Moved(); };
            _divider.MouseDoubleClick += (s, e) => { _share = Usual; Place(); Remember(); };
            SizeChanged += (s, e) => { if (e.HeightChanged) Place(); };
        }

        /// <summary>The page, under which the shares are remembered.</summary>
        public string Key { get; set; }
        /// <summary>The upper part's share of the height until it is dragged.</summary>
        public double Usual { get; set; } = 0.5;
        /// <summary>The least height each of them can be used at.</summary>
        public double LeastUpper
        {
            get => _leastUpper;
            set
            {
                if (_leastUpper == value) return;
                _leastUpper = value;
                Place();
            }
        }
        public double LeastLower { get; set; } = 110;

        /// <summary>The height the upper part needs for now, such as with the details of a row in it; 0, no more than usual.  Where
        /// that leaves too little for the lower one, the upper one covers it until it needs less: for the page the lower one is
        /// still there (<see cref="LowerShown"/>), so nothing moves elsewhere.</summary>
        internal double Needs
        {
            set
            {
                if (_needs == value) return;
                _needs = value;
                Place();
            }
        }

        public UIElement Upper { get => _upper.Child; set => _upper.Child = value; }
        public UIElement Lower { get => _lower.Child; set => _lower.Child = value; }

        /// <summary>Told when the lower part is opened or closed, also by the height of the window.</summary>
        internal event Action LowerChanged;

        /// <summary>The lower part is wanted; it is out of sight all the same while there is no room for it.</summary>
        internal bool LowerOpen
        {
            get => _open;
            set
            {
                if (_open == value) return;
                _open = value;
                Place();
                Remember();
                LowerChanged?.Invoke();
            }
        }

        internal bool LowerShown => _open && _fits;

        public override void EndInit()
        {
            base.EndInit();
            _share = Usual;
            if (Key == null) return;
            MainWindow.OnResetLayouts(this, () =>
            {
                _share = Usual;
                _open = true;
                Place();
                LowerChanged?.Invoke();
            });
            var saved = ColumnFit.Load("panes");
            if (saved.TryGetValue(Key, out double parts) && parts != 1000) _share = parts % 1000 / 1000;
            _open = parts < 1000;
        }

        // Only the divider says a new share: while the lower part opens or closes, the heights are still those of before.
        void Moved()
        {
            if (_lower.Visibility != Visibility.Visible || _upper.ActualHeight + _lower.ActualHeight <= 0) return;
            _share = _upper.ActualHeight / (_upper.ActualHeight + _lower.ActualHeight);
            Remember();
        }

        void Remember()
        {
            if (Key == null) return;
            var saved = ColumnFit.Load("panes");
            // (thousandths of the height; closed, with 1000 more; the usual share is not written down: as TwoPanes keeps its own)
            double parts = (_share == Usual ? 0 : Math.Max(50, Math.Min(950, Math.Round(_share * 1000)))) + (_open ? 0 : 1000);
            if (parts == 0) saved.Remove(Key);
            else saved[Key] = parts;
            ColumnFit.Save("panes", saved);
        }

        void Place()
        {
            bool fitted = _fits;
            _fits = ActualHeight <= 0 || ActualHeight >= LeastUpper + LeastLower + DividerSizes.Room(_divider.Height);
            bool both = LowerShown && (ActualHeight <= 0 || ActualHeight >= _needs + LeastLower + DividerSizes.Room(_divider.Height));
            _divider.Visibility = _lower.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
            RowDefinitions[0].MinHeight = both ? Math.Max(LeastUpper, _needs) : 0;
            RowDefinitions[2].MinHeight = both ? LeastLower : 0;
            RowDefinitions[0].Height = new GridLength(both ? _share : 1, GridUnitType.Star);
            RowDefinitions[2].Height = both ? new GridLength(1 - _share, GridUnitType.Star) : new GridLength(0);
            if (fitted != _fits && _open) LowerChanged?.Invoke();
        }
    }
}
