using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>The locations of a running scan, a button each, on one line; those without room are in the menu at its end.</summary>
    public sealed class LocationStrip : OneLine
    {
        readonly Button _more = new Button { Style = V.StyleOf("HeadMenu"), VerticalAlignment = VerticalAlignment.Center };

        public LocationStrip()
        {
            _more.Click += (s, e) => ButtonMenu.Toggle(_more, LeftOut);
            Rest = _more;
        }

        internal void Show(IReadOnlyList<Button> locations)
        {
            Children.Clear();
            for (int i = 0; i < locations.Count; i++)
            {
                SetDrop(locations[i], i + 1);
                Children.Add(locations[i]);
            }
            _more.Content = Words.Get("More");
            Children.Add(_more);
        }

        internal Button this[int location] => (Button)Children[location];

        ContextMenu LeftOut()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            foreach (var location in Children.OfType<Button>().Where(button => button != _more && LeavesOut(button)))
                items.Add(AutomationProperties.GetName(location) + (AutomationProperties.GetHelpText(location) is { Length: > 0 } note ? ", " + note : ""),
                    () => location.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)), enabled: location.IsEnabled);
            return menu;
        }
    }
}
