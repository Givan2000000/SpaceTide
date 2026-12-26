using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Spacetide.UI.Controls
{
    /// <summary>One row of related controls, or one menu when their full widths no longer fit.</summary>
    [ContentProperty(nameof(Items))]
    public sealed class OverflowGroup : Panel
    {
        readonly OneLine _row = new OneLine();
        internal readonly Button More = new Button { Visibility = Visibility.Collapsed };
        public UIElementCollection Items => _row.Children;
        public string Label { get => (string)More.Content; set => More.Content = value; }
        public string MenuTip { get => (string)More.ToolTip; set => More.ToolTip = value; }
        public double ReserveWidth { get; set; }

        /// <summary>Behind the menu whatever room there is; and how wide they are side by side, for the row that decides it.</summary>
        internal bool Folded
        {
            get => _folded;
            set
            {
                if (_folded == value) return;
                _folded = value;
                InvalidateMeasure();
            }
        }
        bool _folded;
        double _whole;
        internal double Whole
        {
            get
            {
                _row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return _whole = _row.DesiredSize.Width;
            }
        }
        internal Action<ItemCollection> FillMenu;

        /// <summary>They are the actions of the strip under a page: signs and words without a plate.</summary>
        public bool Strip
        {
            set
            {
                if (value) Look("StripButton");
            }
        }

        /// <summary>Folded, they are a word with an arrow like the other menus in the head of a pane, not a button with a plate.</summary>
        public bool Plain
        {
            set
            {
                if (value) Look("HeadMenu");
            }
        }

        void Look(string style)
        {
            More.SetResourceReference(StyleProperty, style);
            More.ClearValue(MinHeightProperty);
        }

        public OverflowGroup()
        {
            VerticalAlignment = VerticalAlignment.Center;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);
            More.SetResourceReference(Button.ContentTemplateProperty, "DropdownLabel");
            More.SetResourceReference(MinHeightProperty, "FieldHeight");
            More.Click += Open;
            Children.Add(_row);
            Children.Add(More);
        }

        protected override Size MeasureOverride(Size available)
        {
            // Hidden still measures, including when the choices, text or theme change while compact.
            _row.Measure(new Size(double.PositiveInfinity, available.Height));
            // (behind the menu nothing changes its size: the line asks again whether they have room side by side by now)
            if (_folded && _row.DesiredSize.Width != _whole) (VisualTreeHelper.GetParent(this) as UIElement)?.InvalidateMeasure();
            bool compact = _folded || _row.DesiredSize.Width + ReserveWidth > available.Width;
            if (compact != (More.Visibility == Visibility.Visible))
            {
                bool focused = IsKeyboardFocusWithin;
                _row.Visibility = compact ? Visibility.Hidden : Visibility.Visible;
                More.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
                if (!compact && More.ContextMenu?.IsOpen == true) More.ContextMenu.IsOpen = false;
                if (focused) Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!IsVisible || IsKeyboardFocusWithin) return;
                    if (More.IsVisible) More.Focus();
                    else _row.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                }), DispatcherPriority.Input);
            }
            if (!compact) return _row.DesiredSize;
            More.Measure(available);
            return More.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (More.Visibility == Visibility.Visible) More.Arrange(new Rect(More.DesiredSize));
            else _row.Arrange(new Rect(finalSize));
            return finalSize;
        }

        void Open(object sender, RoutedEventArgs e) => ButtonMenu.Toggle(More, () =>
        {
            var menu = new ContextMenu();
            if (FillMenu != null) FillMenu(menu.Items);
            else
                foreach (Control item in Items)
                {
                    if (item.Visibility != Visibility.Visible) continue;
                    if (item is Picker picker) menu.Items.Add(picker.AsMenu());
                    else AddAction(new PageMenu(menu.Items), (Button)item);
                }
            return menu;
        });

        /// <summary>What a click on the button does, as an entry with its words and its sign.</summary>
        static void AddAction(PageMenu menu, Button action)
        {
            var item = menu.Add((string)action.Content, () => action.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)), enabled: action.IsEnabled);
            if (action.Tag is Geometry sign) item.Icon = new Path { Data = sign, Width = 14, Height = 14, Stretch = Stretch.Uniform, Fill = Theme.Live("Text2") };
        }
    }
}
