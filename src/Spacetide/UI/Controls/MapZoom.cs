using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// How far a map beside a list is zoomed, the same in all of them: the wheel or a double click opens the folder under the
    /// pointer, and the wheel turned back, Esc, the button in the head or the menu of a right click shows the one above again.
    /// </summary>
    internal sealed class MapZoom
    {
        readonly Action _show;
        readonly PathText _where = new PathText { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), MaxWidth = 220, Ink = "Text2" };
        readonly Button _out;
        FileTree _tree;
        int _top = -1, _turned, _lastTurn;
        Window _window;   // while its keys are listened to

        /// <param name="show">Draws the map again, of the folder <see cref="At"/>.</param>
        internal MapZoom(Action show)
        {
            _show = show;
            _out = new Button { VerticalAlignment = VerticalAlignment.Center };
            ShowWords(_out, true);
            _out.Click += (s, e) => Up();
            Head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0), Visibility = Visibility.Collapsed, Children = { _where, _out } };
            Head.IsVisibleChanged += (s, e) =>
            {
                if (_window != null) _window.KeyDown -= Escape;
                _window = Head.IsVisible ? Window.GetWindow(Head) : null;
                if (_window != null) _window.KeyDown += Escape;
            };
        }

        // (the last to be asked: a menu, a search box or a list that has a use for the key takes it first)
        void Escape(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
            Up();
            e.Handled = true;
        }

        internal static string OutTip => Words.Get("Shows the folder above. The mouse wheel zooms in and out too.");

        /// <summary>Makes a button the way out: its sign and its words, or without room for them the sign alone.</summary>
        internal static void ShowWords(Button button, bool words)
        {
            var style = V.StyleOf(words ? "StripButton" : "IconButton");
            if (button.Style == style) return;
            button.Style = style;
            // (not by the style's template: its words come too late for the row that measures the button to fit)
            button.ContentTemplate = null;
            var sign = V.Icon("IcZoomOut", 14, V.Res("Text"));
            if (words) sign.Margin = new Thickness(0, 0, 7, 0);
            button.Content = words ? new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, new TextBlock { Text = Words.Get("Zoom out"), VerticalAlignment = VerticalAlignment.Center } } } : (object)sign;
            button.ToolTip = OutTip;
            System.Windows.Automation.AutomationProperties.SetName(button, Words.Get("Zoom out"));
        }

        /// <summary>For the head of the map while it is zoomed: the folder shown, and the way out.</summary>
        internal StackPanel Head { get; }

        /// <summary>The folder shown.</summary>
        internal int At { get; private set; } = -1;

        internal bool On => At != _top;

        /// <summary>The folder the page shows all of; another one, and the map starts from it.</summary>
        internal void Start(FileTree tree, int top)
        {
            if (_tree != tree || _top != top) (_tree, _top, At) = (tree, top, top);
            // (a folder that was deleted meanwhile gives way to the one it was in)
            for (int folder = At; folder != top && folder >= 0; folder = tree.Parent[folder])
                if (!tree.IsAlive(folder)) At = tree.Parent[folder];
            Say();
        }

        void Say()
        {
            Head.Visibility = On ? Visibility.Visible : Visibility.Collapsed;
            if (!On) return;
            _where.ToolTip = _where.Path = _tree.GetPath(At);
        }

        void Go(int folder)
        {
            if (folder == At || folder < 0) return;
            At = folder;
            Say();
            _show();
        }

        int FolderOf(int node) => _tree == null || node < 0 || node >= _tree.Count ? -1 : _tree.IsDir(node) ? node : _tree.Parent[node];

        bool Within(int folder) => folder >= 0 && _tree.IsAncestorOrSelf(_top, folder);

        /// <summary>Shows the folder under the pointer, or the one its file is in.</summary>
        internal void In(int node)
        {
            int folder = FolderOf(node);
            if (Within(folder) && _tree.ChildCount[folder] > 0) Go(folder);
        }

        /// <summary>After a deletion: the folder shown, or the nearest one around it that still has something in it.</summary>
        internal void StayAlive()
        {
            int was = At;
            while (On && (!_tree.IsAlive(At) || _tree.ChildCount[At] == 0)) At = _tree.Parent[At];
            if (At != was) Say();
        }

        internal void Up()
        {
            if (On) Go(_tree.Parent[At]);
        }

        internal void Reset() => Go(_top);

        /// <summary>One folder for each notch of the wheel; a touchpad sends smaller turns, which add up to one.</summary>
        internal void Turn(int delta, Func<int> under)
        {
            if (_tree == null || At < 0) return;
            int now = Environment.TickCount;
            if (unchecked(now - _lastTurn) > 300 || delta > 0 != _turned > 0) _turned = 0;
            _lastTurn = now;
            _turned += delta;
            int steps = _turned / 120;
            _turned %= 120;
            for (; steps < 0 && On; steps++) Up();
            if (steps <= 0) return;
            // (the way to what is under the pointer, a folder at a time)
            int node = FolderOf(under());
            if (!Within(node)) return;
            for (; steps > 0 && node != At; steps--)
            {
                int next = node;
                while (next >= 0 && _tree.Parent[next] != At) next = _tree.Parent[next];
                if (next < 0) return;
                In(next);
            }
        }

        /// <summary>What was chosen elsewhere has to be in what is shown.</summary>
        internal void See(int node)
        {
            if (!On || node < 0 || node >= _tree.Count) return;
            int folder = At;
            while (folder != _top && !_tree.IsAncestorOrSelf(folder, node)) folder = _tree.Parent[folder];
            Go(folder);
        }

        /// <summary>Opens the menu of what was right-clicked, zooming first in it.</summary>
        /// <param name="at">Where on the map, for the keyboard; else at the mouse.</param>
        internal void Offer(ContextMenu menu, int node, UIElement on, Point? at = null)
        {
            int folder = FolderOf(node);
            bool inside = Within(folder) && folder != At && _tree.ChildCount[folder] > 0;
            if (menu == null && !On && !inside) return;
            menu ??= new ContextMenu();
            Add(menu, inside ? () => In(folder) : (Action)null, On ? Up : (Action)null);
            ChartKeys.Place(menu, on, at);
            menu.IsOpen = true;
        }

        /// <summary>Puts "Zoom in" and "Zoom out" before what a menu offers; null for what cannot be done now.</summary>
        internal static void Add(ContextMenu menu, Action zoomIn, Action zoomOut)
        {
            var zoom = new ContextMenu();
            var m = new PageMenu(zoom.Items);
            m.Add(Words.Get("Zoom in"), zoomIn, "IcZoomIn", enabled: zoomIn != null);
            m.Add(Words.Get("Zoom out"), zoomOut, "IcZoomOut", enabled: zoomOut != null);
            if (menu.Items.Count > 0) m.Line();
            for (int at = 0; zoom.Items.Count > 0; at++)
            {
                var item = zoom.Items[0];
                zoom.Items.RemoveAt(0);
                menu.Items.Insert(at, item);
            }
        }
    }
}
