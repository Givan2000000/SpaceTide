using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>Keep menus in their owning window, and one too long for it on the screen: a menu scrolls only where
    /// the whole screen is too low for it. WPF can still use the second choice when the window itself crosses the edge
    /// of a monitor.</summary>
    public sealed class MenuPopup : Popup
    {
        public bool Submenu { get; set; }

        /// <summary>The clear room around a card that floats, inside its popup: its shadow's, and over it the gap to its button.</summary>
        internal static readonly Thickness Afloat = new Thickness(12, ButtonMenu.Gap, 12, 14);

        /// <summary>From an entry to the submenu it opens: the menu's own padding and edge, so that the two cards touch and the
        /// pointer never leaves them on its way.</summary>
        internal const double Aside = 6;

        /// <summary>A card with that room around it.</summary>
        internal static Border Floating(FrameworkElement card) => new Border { Padding = Afloat, Child = card };

        public MenuPopup()
        {
            Placement = PlacementMode.Custom;
            FlowDirection = Reading.Flow;
            CustomPopupPlacementCallback = (size, target, offset) =>
                Positions(PlacementTarget, Around(PlacementTarget), size, target, Submenu, Child is Border room && !(room is Plate) ? room.Padding : default);
        }

        protected override void OnOpened(EventArgs e)
        {
            if (Submenu && Child is FrameworkElement body)
            {
                var room = Around(PlacementTarget);
                if (!room.Window.IsEmpty)
                    body.MaxHeight = Math.Floor(room.Tallest / VisualTreeHelper.GetDpi(PlacementTarget).DpiScaleY);
            }
            base.OnOpened(e);
            if (PlacementTarget is ButtonBase button) ButtonMenu.SetIsOpen(button, true);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            if (PlacementTarget is ButtonBase button) ButtonMenu.SetIsOpen(button, false);
        }

        /// <summary>The window, and the top and the bottom of its screen, in pixels from the corner of what a menu belongs to.</summary>
        struct Room
        {
            internal Rect Window;
            internal double Top, Bottom;

            internal double Tallest => Math.Max(Window.Height, Bottom - Top);

            /// <summary>The window, or as high as the screen where the window has no more than <paramref name="most"/> for this height.</summary>
            internal Rect For(double height, double most) =>
                Window.IsEmpty || height <= most ? Window : new Rect(Window.X, Top, Window.Width, Math.Max(0, Bottom - Top));

            internal void Move(double x, double y)
            {
                Window.Offset(x, y);
                Top += y;
                Bottom += y;
            }
        }

        /// <summary>A press on the button of an open card closes the card, and no more than that.</summary>
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            bool open = IsOpen;
            base.OnPreviewMouseLeftButtonDown(e);
            if (open && !IsOpen && PlacementTarget != null) ButtonMenu.ClosedBy(e, PlacementTarget);
        }

        // Popup placement uses screen pixels, including the scale of the target's ancestors.
        // Submenu rows live in a different HWND, so follow their owning menu back to the page.
        static Room Around(UIElement target)
        {
            var none = new Room { Window = Rect.Empty };
            if (target == null || PresentationSource.FromVisual(target) == null) return none;
            DependencyObject owner = target;
            while (owner is MenuItem item) owner = ItemsControl.ItemsControlFromItemContainer(item);
            if (owner is ContextMenu menu) owner = menu.PlacementTarget;
            if (owner == null || Window.GetWindow(owner) is not Window window || !window.IsVisible) return none;
            var origin = target.PointToScreen(new Point());
            var bounds = new Rect(window.PointToScreen(new Point()), window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight)));
            var screen = MainWindow.ScreenOf(window);
            var room = new Room { Window = bounds, Top = screen.Top, Bottom = screen.Bottom };
            room.Move(-origin.X, -origin.Y);
            return room;
        }

        /// <summary>A menu's place beside or under what it belongs to, as WPF counts it.  On a page from right to left it is
        /// given from the right edge towards the left.</summary>
        internal static Point From(UIElement owner, Point at, Size menu, Size target) =>
            Reading.FromRight ? new Point(Start(owner, target) - at.X - menu.Width, at.Y) : at;

        // The right edge there, from the corner WPF starts at: the owner's own first one, so the right one unless the owner
        // itself runs from left to right, as a chart does.
        static double Start(UIElement owner, Size target) =>
            owner != null && (FlowDirection)owner.GetValue(FlowDirectionProperty) == FlowDirection.RightToLeft ? 0 : target.Width;

        /// <param name="clear">The room around the card inside what is placed: it may lie outside the window, and over the button.</param>
        static CustomPopupPlacement[] Positions(UIElement owner, Room around, Size whole, Size target, bool sideways, Thickness clear)
        {
            var size = new Size(Math.Max(0, whole.Width - clear.Left - clear.Right), Math.Max(0, whole.Height - clear.Top - clear.Bottom));
            double along = 0;
            bool after = true;
            bool pointer = !sideways && target.Height == 0;
            var room = around.Window;
            if (!room.IsEmpty) room = around.For(size.Height, sideways || pointer ? room.Height : Math.Max(-room.Top, room.Bottom - target.Height));
            if (!room.IsEmpty && Reading.FromRight) room.X = Start(owner, target) - room.Right;
            if (!room.IsEmpty)
            {
                double start = sideways ? room.Top : room.Left;
                double end = sideways ? room.Bottom - size.Height : room.Right - size.Width;
                along = Math.Max(start, Math.Min(0, end));
                // Open down (right for a submenu) if it fits, otherwise use the larger side.
                after = sideways ? room.Right - target.Width >= Math.Min(size.Width, -room.Left)
                    : room.Bottom - target.Height >= Math.Min(size.Height, -room.Top);
            }
            // at the pointer, with too little room under it and over it: beside it, as low as it goes
            if (pointer && !room.IsEmpty && size.Height > Math.Max(-room.Top, room.Bottom))
                return new[] { new CustomPopupPlacement(Of(new Point(along, Math.Max(room.Top, room.Bottom - size.Height))), PopupPrimaryAxis.None) };
            var axis = sideways ? PopupPrimaryAxis.Vertical : PopupPrimaryAxis.Horizontal;
            double gap = sideways || pointer ? 0 : clear.Top;
            double aside = sideways && owner != null ? Aside * VisualTreeHelper.GetDpi(owner).DpiScaleX : 0;
            var first = sideways ? new Point(target.Width + aside, along) : new Point(along, target.Height + gap);
            var second = sideways ? new Point(-size.Width - aside, along) : new Point(along, -size.Height - gap);
            if (sideways && !room.IsEmpty)
            {
                first.X = Math.Min(first.X, room.Right - size.Width);
                second.X = Math.Max(second.X, room.Left);
            }
            return new[] { new CustomPopupPlacement(Of(after ? first : second), axis), new CustomPopupPlacement(Of(after ? second : first), axis) };

            Point Of(Point card) => From(owner, new Point(card.X - clear.Left, card.Y - clear.Top), whole, target);
        }

        /// <summary>How high something may be that opens over or under a button, to stay in its window; in the button's own units.</summary>
        internal static double RoomFrom(FrameworkElement button)
        {
            var window = Around(button).Window;
            if (window.IsEmpty || button.ActualHeight <= 0) return double.PositiveInfinity;
            double height = button.PointToScreen(new Point(0, button.ActualHeight)).Y - button.PointToScreen(new Point()).Y;
            return Math.Max(-window.Top, window.Bottom - height) * button.ActualHeight / height;
        }

        internal static void FromButton(ContextMenu menu)
        {
            var target = menu.PlacementTarget;
            var room = Around(target);
            if (room.Window.IsEmpty) return;
            double height = target.PointToScreen(new Point(0, target.RenderSize.Height)).Y - target.PointToScreen(new Point()).Y;
            Place(menu, room, height);
        }

        static void Place(ContextMenu menu, Room room, double height, Point? pointer = null)
        {
            var dpi = VisualTreeHelper.GetDpi(menu.PlacementTarget);
            var window = room.Window;
            double available = pointer.HasValue ? room.Tallest
                : Math.Max(Math.Max(-window.Top, window.Bottom - height), Math.Max(-room.Top, room.Bottom - height));
            var placement = menu.Placement;
            var clear = menu.Padding;
            var rectangle = menu.PlacementRectangle;
            var callback = menu.CustomPopupPlacementCallback;
            double maxHeight = menu.MaxHeight, maxWidth = menu.MaxWidth;
            if (pointer.HasValue) menu.PlacementRectangle = new Rect(pointer.Value, new Size());
            menu.MaxHeight = Math.Min(menu.MaxHeight, Math.Floor(available / dpi.DpiScaleY));
            menu.MaxWidth = Math.Min(menu.MaxWidth, Math.Floor(window.Width / dpi.DpiScaleX) + clear.Left + clear.Right);
            var owner = menu.PlacementTarget;
            menu.CustomPopupPlacementCallback = (size, button, offset) => Positions(owner, room, size, button, false, clear);
            menu.Placement = PlacementMode.Custom;
            menu.Closed += Restore;
            void Restore(object source, RoutedEventArgs args)
            {
                menu.Closed -= Restore;
                menu.Placement = placement;
                menu.CustomPopupPlacementCallback = callback;
                menu.MaxHeight = maxHeight;
                menu.MaxWidth = maxWidth;
                if (pointer.HasValue) menu.PlacementRectangle = rectangle;
            }
        }

        // Keep right-click menus at the click, including lists whose menus are rebuilt on opening.
        // The tray has no window target and keyboard invocation keeps its native focus placement.
        internal static void PointerMenu(object sender, RoutedEventArgs e)
        {
            var menu = (ContextMenu)sender;
            if (menu.Placement != PlacementMode.MousePoint && menu.Placement != PlacementMode.Mouse) return;
            if (menu.PlacementTarget != null) FromPointer(menu, Mouse.GetPosition(menu.PlacementTarget));
        }

        internal static void FromPointer(ContextMenu menu, Point point)
        {
            var target = menu.PlacementTarget;
            var room = Around(target);
            if (room.Window.IsEmpty) return;
            var delta = target.PointToScreen(point) - target.PointToScreen(new Point());
            if (!room.Window.Contains((Point)delta)) return;
            room.Move(-delta.X, -delta.Y);
            Place(menu, room, 0, point);
        }
    }
}
