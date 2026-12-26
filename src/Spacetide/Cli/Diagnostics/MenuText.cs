using System;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.UI;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>Writes the menus of a page as text, since a picture of a page has no open menus: its own, and that of its list.</summary>
    static class MenuText
    {
        internal static void Write(IPageMenu page, Selector list)
        {
            var own = new ContextMenu();
            page.FillMenu(new PageMenu(own.Items));
            Console.WriteLine("Options");
            Write(own.Items, 1);
            if (list?.ContextMenu == null) return;
            Console.WriteLine("Right-click");
            Write(list.ContextMenu.Items, 1);
        }

        static void Write(ItemCollection items, int depth)
        {
            foreach (object item in items)
            {
                string line = item is MenuItem entry
                    ? (entry.IsChecked ? "[x] " : "") + TextOf(entry.Header) + (string.IsNullOrEmpty(entry.InputGestureText) ? "" : "  " + entry.InputGestureText) + (entry.IsEnabled ? "" : "  (off)")
                    : item is Separator ? "--" : TextOf(item);
                Console.WriteLine(new string(' ', depth * 2) + line);
                if (item is MenuItem parent && parent.HasItems) Write(parent.Items, depth + 1);
            }
        }

        static string TextOf(object header) => header is TextBlock text ? text.Text : header is Panel panel && panel.Children.Count > 0 ? TextOf(panel.Children[panel.Children.Count - 1]) : header?.ToString() ?? "";
    }
}
