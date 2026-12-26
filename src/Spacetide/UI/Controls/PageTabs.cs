using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The names of the pages in the title row.  Those there is no room for wait in the menu "More tools"; which ones depends on the
    /// width alone, so that no name moves, comes or goes when another page opens.  The place before the menu belongs to the tool that
    /// was opened last out of it, also after it is left.
    /// </summary>
    public sealed class PageTabs : Panel
    {
        /// <summary>When a name leaves a row that is too narrow: 1 first, 0 last.</summary>
        public static readonly DependencyProperty FoldProperty = DependencyProperty.RegisterAttached(
            "Fold", typeof(int), typeof(PageTabs), new PropertyMetadata(0));
        public static int GetFold(DependencyObject o) => (int)o.GetValue(FoldProperty);
        public static void SetFold(DependencyObject o, int value) => o.SetValue(FoldProperty, value);

        /// <summary>A page that does something with files or drives; the others look at the scans.  Lists of the pages tell the two apart.</summary>
        public static readonly DependencyProperty IsToolProperty = DependencyProperty.RegisterAttached(
            "IsTool", typeof(bool), typeof(PageTabs), new PropertyMetadata(false));
        public static bool GetIsTool(DependencyObject o) => (bool)o.GetValue(IsToolProperty);
        public static void SetIsTool(DependencyObject o, bool value) => o.SetValue(IsToolProperty, value);

        /// <summary>A tab in a smaller window shows its icon alone.</summary>
        public static readonly DependencyProperty IconOnlyProperty = DependencyProperty.RegisterAttached(
            "IconOnly", typeof(bool), typeof(PageTabs), new PropertyMetadata(false));
        public static bool GetIconOnly(DependencyObject o) => (bool)o.GetValue(IconOnlyProperty);
        public static void SetIconOnly(DependencyObject o, bool value) => o.SetValue(IconOnlyProperty, value);

        /// <summary>What stays empty after the names, to move the window by.</summary>
        internal const double Grip = 64;

        internal readonly Button More = new Button();
        /// <summary>What the menu says under the names (the switch between the short list of tools and all of them).</summary>
        internal Action<ItemCollection> FillMenu;
        /// <summary>The key that opens a page, for its entry in the menu.</summary>
        internal Func<FrameworkElement, string> KeyOf;
        readonly HashSet<FrameworkElement> _left = new HashSet<FrameworkElement>();   // the names without room
        RadioButton _tool;   // opened last out of the menu
        bool _waiting;   // a name waits in the menu

        public PageTabs()
        {
            More.Content = Words.Get("More tools");
            More.SetResourceReference(StyleProperty, "MoreTabs");
            More.Click += (s, e) => ButtonMenu.Toggle(More, Menu);
            AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler((s, e) => InvalidateMeasure()));
        }

        /// <summary>The menu comes after the names, for the keyboard too.</summary>
        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            Children.Add(More);
        }

        IEnumerable<FrameworkElement> Names => InternalChildren.Cast<FrameworkElement>().Where(c => c != More);

        bool Stays(FrameworkElement name) => name.Visibility != Visibility.Collapsed && !_left.Contains(name);

        bool Waits(FrameworkElement name) => name is RadioButton && !Stays(name);

        /// <summary>The names that stay, and what stands after them where names wait: a tool (room for the widest of these), and the menu.</summary>
        double Fill(double menu, double tool = 0)
        {
            double width = 0, widest = tool;
            foreach (var name in Names)
            {
                if (tool == 0 && _left.Contains(name)) widest = Math.Max(widest, name.DesiredSize.Width);
                if (Stays(name)) width += name.DesiredSize.Width;
            }
            _waiting = Names.Any(Waits);
            return _waiting ? width + widest + menu : width;
        }

        protected override Size MeasureOverride(Size available)
        {
            var room = new Size(double.PositiveInfinity, available.Height);
            double height = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(room);
                height = Math.Max(height, child.DesiredSize.Height);
            }
            _left.Clear();
            double most = available.Width - Grip, width = Fill(SmallMore);
            foreach (var name in Names.Reverse().Where(n => n.Visibility != Visibility.Collapsed)
                .OrderBy(n => GetFold(n) is int fold && fold > 0 ? fold : int.MaxValue).ToArray())
            {
                if (width <= most) break;
                _left.Add(name);
                width = Fill(SmallMore);
            }
            _tool = _left.OfType<RadioButton>().FirstOrDefault(name => name.IsChecked == true) ?? _tool;
            // (beside a tool the menu is its arrow alone where there is no room for its name.  Counted, not tried out: to change the button
            // and back in here asks for another layout each time, without an end)
            var letters = new Typeface(More.FontFamily, More.FontStyle, More.FontWeight, More.FontStretch);
            double named = SmallMore + 3 + Reading.Drawn((string)More.Content, letters, More.FontSize, null, VisualTreeHelper.GetDpi(this).PixelsPerDip).Width;
            SetIconOnly(More, Tool is { } tool && Fill(named, tool.DesiredSize.Width) > most);
            More.SetValue(Loading.PendingProperty, Names.Where(name => Waits(name) && name != Tool).Sum(name => Loading.GetPending(name)));
            return new Size(Math.Min(width, available.Width), height);
        }

        const double SmallMore = 50;

        RadioButton Tool => _tool != null && _left.Contains(_tool) ? _tool : null;

        protected override Size ArrangeOverride(Size size)
        {
            double x = 0;
            foreach (var name in Names)
            {
                if (name == Tool) continue;
                bool stays = Stays(name);
                double width = stays ? name.DesiredSize.Width : 0;
                name.Arrange(new Rect(x, 0, width, size.Height));
                x += width;
                // (Hidden, not Collapsed: that is the mark of a tool the short list leaves out)
                if (name.Visibility != Visibility.Collapsed) name.Visibility = stays ? Visibility.Visible : Visibility.Hidden;
            }
            if (Tool is { } tool)
            {
                tool.Arrange(new Rect(x, 0, tool.DesiredSize.Width, size.Height));
                tool.Visibility = Visibility.Visible;
                x += tool.DesiredSize.Width;
            }
            More.Visibility = _waiting ? Visibility.Visible : Visibility.Hidden;
            More.Arrange(new Rect(x, 0, _waiting ? More.DesiredSize.Width : 0, size.Height));
            return size;
        }

        ContextMenu Menu()
        {
            var menu = new ContextMenu();
            bool tools = false, browse = false;
            foreach (var name in Names)
            {
                if (!Waits(name) || name == Tool) continue;
                var page = (RadioButton)name;
                bool tool = GetIsTool(page);
                if (tool ? !tools : !browse)
                {
                    if (tool && browse) menu.Items.Add(new Separator());
                    menu.Items.Add(new MenuItem { Header = Words.Get(tool ? "Tools" : "Browse scans"), Style = V.StyleOf("MenuHeading") });
                    if (tool) tools = true;
                    else browse = true;
                }
                var item = new MenuItem { Header = page.Content, HeaderTemplate = (DataTemplate)FindResource("ExplainedEntry"), ToolTip = page.ToolTip, InputGestureText = AutomationProperties.GetItemStatus(page) is { Length: > 0 } status ? status : KeyOf?.Invoke(page), Icon = new System.Windows.Shapes.Path { Data = page.Tag as Geometry, Width = 15, Height = 15, Stretch = Stretch.Uniform, Fill = V.Res("Text2") } };
                ToolTipService.SetIsEnabled(item, false);   // (it stands under the name)
                item.Click += (s, e) => page.IsChecked = true;
                menu.Items.Add(item);
            }
            FillMenu?.Invoke(menu.Items);
            return menu;
        }
    }
}
