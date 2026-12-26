using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Spacetide.UI.Controls
{
    /// <summary>A chart or map that takes the keyboard (<see cref="ChartKeys"/>).</summary>
    public interface IKeyChart { }

    /// <summary>
    /// The keyboard on a chart or map, the same on all of them: the arrow keys go to the box beside, Home to the largest, Enter does what
    /// a click does, + and - zoom, and the menu key opens the menu of the box.  The box is outlined and named as it is under the mouse.
    /// </summary>
    internal sealed class ChartKeys
    {
        readonly FrameworkElement _chart;
        readonly Action<Action<int, Rect>> _boxes;
        int _at = -1, _chosen = -1;   // the box the keys are on, and what was chosen as they came there

        /// <summary>What an item is in, drawn or not; -1 for nothing.</summary>
        internal Func<int, int> Within = _ => -1;
        /// <summary>What is chosen: the keys start from there.</summary>
        internal Func<int> Chosen = () => -1;
        /// <summary>Outlines and names an item, -1 for none; the middle of its box.</summary>
        internal Func<int, Point> Show;
        internal Action<int> Reach, Enter, In;
        internal Action Out;
        internal Action<int, Point> Menu;

        /// <param name="boxes">Tells of each item that is drawn, and where; one drawn in several pieces is told of several times.</param>
        internal ChartKeys(FrameworkElement chart, Action<Action<int, Rect>> boxes)
        {
            (_chart, _boxes) = (chart, boxes);
            chart.Focusable = true;
            chart.KeyDown += Pressed;
            chart.GotKeyboardFocus += (s, e) =>
            {
                if (Drawn() is not { Count: > 0 } boxes) return;   // (only the keyboard gets here: a click leaves it where it is)
                // (with nothing chosen there, the largest: the keyboard is seen where it is, and goes on from there)
                (_at, _chosen) = (Now(boxes) is >= 0 and int now ? now : Next(boxes, Within, -1, Key.Home), Chosen());
                Show(_at);
            };
            chart.LostKeyboardFocus += (s, e) => { if (e.NewFocus is not (ContextMenu or MenuItem)) Show(-1); };
            chart.ContextMenuOpening += (s, e) =>
            {
                if (e.CursorLeft >= 0) return;   // (the mouse has its own way there)
                e.Handled = true;
                if (At is int at && at >= 0) Menu?.Invoke(at, Show(at));
            };
        }

        internal ChartKeys(IFolderChart chart) : this((FrameworkElement)chart, chart.Boxes) => Show = node =>
        {
            chart.ShowHover(node);
            return chart.Pointed;
        };

        /// <summary>Puts a menu where the mouse is, or for the keyboard at a point of the chart.</summary>
        internal static void Place(ContextMenu menu, UIElement on, Point? at)
        {
            menu.PlacementTarget = on;
            menu.Placement = at == null ? PlacementMode.MousePoint : PlacementMode.RelativePoint;
            if (at is Point p) (menu.HorizontalOffset, menu.VerticalOffset) = (p.X, p.Y);
        }

        /// <summary>The keys mean the chart, whatever the page has them for.</summary>
        internal static bool Takes(Key key) => key is >= Key.End and <= Key.Down or Key.Enter or Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus;

        /// <summary>The item the keys are on; -1 for none.</summary>
        internal int At => Now(Drawn());

        Dictionary<int, Rect> Drawn()
        {
            var boxes = new Dictionary<int, Rect>();
            _boxes((id, box) =>
            {
                if (box.Width <= 0 || box.Height <= 0) return;
                boxes[id] = boxes.TryGetValue(id, out var other) ? Rect.Union(other, box) : box;
            });
            return boxes;
        }

        int Now(Dictionary<int, Rect> boxes)
        {
            int chosen = Chosen();
            return chosen == _chosen && boxes.ContainsKey(_at) ? _at : boxes.ContainsKey(chosen) ? chosen : -1;
        }

        void Pressed(object sender, KeyEventArgs e)
        {
            if (e.Handled || Keyboard.Modifiers != ModifierKeys.None || !Takes(e.Key)) return;
            e.Handled = true;
            if (e.Key == Key.Enter) On(Enter);
            else if (e.Key is Key.Add or Key.OemPlus) On(In);
            else if (e.Key is Key.Subtract or Key.OemMinus) Out?.Invoke();
            else if (Drawn() is { Count: > 0 } boxes)
            {
                int next = Next(boxes, Within, Now(boxes), e.Key);
                Reach?.Invoke(next);
                (_at, _chosen) = (next, Chosen());
                Show(next);
            }
        }

        void On(Action<int> act)
        {
            if (At is int at && at >= 0) act?.Invoke(at);
        }

        const double Least = 3;   // thinner boxes are passed over

        /// <summary>The item beside one, in the direction of an arrow key.  Where boxes lie in boxes, it is one of the same folder; at the edge of
        /// the folder, the one beside the folder.  With nothing there it is the item itself.</summary>
        internal static int Next(Dictionary<int, Rect> boxes, Func<int, int> within, int from, Key way)
        {
            // what each lies in on the chart; -1 for the outermost
            var around = new Dictionary<int, int>(boxes.Count);
            foreach (var box in boxes)
            {
                int folder = within(box.Key);
                while (folder >= 0 && !boxes.ContainsKey(folder)) folder = within(folder);
                around[box.Key] = folder >= 0 && Rect.Inflate(boxes[folder], 1, 1).Contains(box.Value) ? folder : -1;
            }
            if (!boxes.TryGetValue(from, out var start) || way is Key.Home or Key.End)
            {
                int side = around.TryGetValue(from, out int now) ? now : -1, found = from;
                double most = way == Key.End ? double.MaxValue : -1;
                foreach (var box in boxes)
                {
                    double area = box.Value.Width * box.Value.Height;
                    if (around[box.Key] != side || way == Key.End && Math.Min(box.Value.Width, box.Value.Height) < Least || (way == Key.End ? area >= most : area <= most)) continue;
                    (found, most) = (box.Key, area);
                }
                return found;
            }
            for (int at = from; at >= 0; at = around[at])
            {
                int found = Beside(boxes, around, at, start, way);
                if (found >= 0) return found;
            }
            return from;
        }

        static int Beside(Dictionary<int, Rect> boxes, Dictionary<int, int> around, int at, Rect start, Key way)
        {
            var edge = boxes[at];
            bool level = way is Key.Left or Key.Right;
            double sign = way is Key.Right or Key.Down ? 1 : -1;
            (double From, double To) Along(Rect r) => level ? (r.Left, r.Right) : (r.Top, r.Bottom);
            (double From, double To) Across(Rect r) => level ? (r.Top, r.Bottom) : (r.Left, r.Right);
            var (from, to) = Across(start);
            int found = -1, round = -1;
            double best = double.MaxValue, bestRound = double.MaxValue, middles = 0;   // (how far the middle of what is found lies away)
            foreach (var box in boxes)
            {
                if (box.Key == at || around[box.Key] != around[at] || Math.Min(box.Value.Width, box.Value.Height) < Least) continue;
                var (near, far) = Along(box.Value);
                var (low, high) = Across(box.Value);
                double off = Math.Abs(low + high - from - to) / 2;
                double ahead = sign > 0 ? near - Along(edge).To : Along(edge).From - far, on = sign * (near + far - Along(edge).From - Along(edge).To) / 2;
                if (ahead > -2)
                {
                    // beside it, the nearest of those that share some of its height (or width); else the one least out of line
                    double shared = Math.Min(high, to) - Math.Max(low, from), smaller = Math.Min(high - low, to - from);
                    double cost = Math.Max(0, ahead) + off * 0.01 + (shared >= smaller * 0.1 ? 0 : smaller + 20 - 2 * Math.Min(0, shared));
                    if (cost < best) (found, best, middles) = (box.Key, cost, on + off);
                    continue;
                }
                // circles and names that reach past each other: the one whose middle is that way
                if (on > 1 && on >= off && on + off < bestRound) (round, bestRound) = (box.Key, on + off);
            }
            return found >= 0 && (round < 0 || middles <= bestRound) ? found : round;
        }
    }
}
