using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The way to the folder shown, each folder of it a button that opens it.  Where the row is too short its middle is left out
    /// and stands in the menu of "…": where it begins, the first folder there and the folder shown stay the longest.
    /// </summary>
    public sealed class PathTrail : OneLine
    {
        const int Most = 24;   // (deeper than any window has room for: the rest is in the menu)
        readonly Button _more;
        List<(string Text, string Tip, Action Go)> _way = new List<(string, string, Action)>();

        public PathTrail()
        {
            VerticalAlignment = VerticalAlignment.Center;
            ClipToBounds = true;
            _more = Folder("…", Words.Get("Folders above"), false);
            _more.Click += (s, e) => ButtonMenu.Toggle(_more, LeftOut);
        }

        /// <summary>What "…" needs where not all of it has room.</summary>
        internal double ForMore => Whole > Least ? Rest.DesiredSize.Width : 0;

        // from the third folder on, one after the other; then the second, and the first one last
        int LeavesAt(int at) => at == 0 ? 0 : at >= _way.Count - 2 ? _way.Count - at : at + 2;

        bool Made(int at) => at < Most - 2 || at >= _way.Count - 2;

        /// <param name="way">From the folder shown upwards.</param>
        /// <param name="after">The place above them stands before the trail.</param>
        /// <param name="menu">The menu of a folder of the way, for a right click on it.</param>
        internal void Show(List<(string Text, string Tip, Action Go)> way, bool after = false, Func<int, ContextMenu> menu = null)
        {
            _folders.Clear();
            _way = way;
            Children.Clear();
            (_more.Parent as Panel)?.Children.Clear();
            var more = Step(_more, after || way.Count > 1);
            Rest = way.Count > Most ? null : more;
            for (int i = way.Count - 1; i >= 0; i--)
            {
                if (i == Math.Max(0, way.Count - 3)) Children.Add(more);
                if (!Made(i)) continue;
                var (text, tip, go) = way[i];
                var folder = Folder(text, tip, i == 0);
                _folders[folder] = i;
                folder.Click += (s, e) => go();
                if (menu != null)
                {
                    int at = i;
                    folder.ContextMenu = new ContextMenu();
                    folder.ContextMenuOpening += (s, e) => folder.ContextMenu = menu(at);
                }
                var step = Step(folder, after || i < way.Count - 1);
                SetDrop(step, LeavesAt(i));
                Children.Add(step);
            }
        }

        readonly Dictionary<Button, int> _folders = new Dictionary<Button, int>();

        /// <summary>The folder this part of the trail opens, and its place in the way; null for none.</summary>
        internal Button FolderAt(DependencyObject part, out int at)
        {
            at = -1;
            while (part != null && part != this && part is not Button) part = FileDrag.Above(part);
            return part is Button folder && _folders.TryGetValue(folder, out at) ? folder : null;
        }

        // (with the arrow before it: that one stays when what is above it is left out)
        static DockPanel Step(Button folder, bool arrow)
        {
            var step = new DockPanel();
            if (arrow)
            {
                var icon = V.Icon("IcChevronRight", 9, V.Res("Muted"));
                icon.Margin = V.Space(left: 2, right: 2);
                step.Children.Add(icon);
            }
            step.Children.Add(folder);
            return step;
        }

        static Button Folder(string text, string tip, bool shown) => new Button
        {
            Style = V.StyleOf("Bare"), MinHeight = 28, Padding = V.Space(6, 4, 6, 5), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center,
            Content = text.TrimEnd('\\').Contains("\\")   // (a folder scanned by itself stands with its whole path)
                ? new PathText { Path = text, MaxWidth = 460, Ink = shown ? "Text" : "Text2", NameWeight = shown ? FontWeights.SemiBold : FontWeights.Normal, IsHitTestVisible = false }
                : (UIElement)new TextBlock { Text = text, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = V.Res(shown ? "Text" : "Text2"),
                    FontWeight = shown ? FontWeights.SemiBold : FontWeights.Normal },
        };

        ContextMenu LeftOut()
        {
            var menu = new ContextMenu { MaxWidth = 420 };
            var m = new PageMenu(menu.Items);
            for (int i = _way.Count - 1; i > 0 && menu.Items.Count < 40; i--)
                if (!Made(i) || LeavesAt(i) >= FirstLeft) m.Add(_way[i].Text.Replace("_", "__"), _way[i].Go, "IcFolder", tip: _way[i].Tip);
            return menu;
        }
    }
}
