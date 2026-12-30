using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The panels: one more, one less, another place for one, a tab carried from one to the next.  They are the person's own, not
    // sections of the window: they are taken hold of by their heads at any time.
    internal partial class CommanderView
    {
        const int Most = 12;
        static readonly (string Name, string Layout)[] Layouts =
        {
            ("One panel", "1"), ("Two side by side", "h1(1,1)"), ("Two stacked", "v1(1,1)"), ("Three side by side", "h1(1,1,1)"), ("Three stacked", "v1(1,1,1)"),
            ("One large, two small", "h1(1,v1(1,1))"), ("Four", "h1(v1(1,1),v1(1,1))"), ("Six", "h1(v1(1,1),v1(1,1),v1(1,1))"),
        };
        // What was closed, to open it again: a panel by its tabs, or a tab with the panel it was in (none where that is gone too).
        readonly List<(string Panel, PanelTab Tab, FilePanel From)> _closed = new List<(string, PanelTab, FilePanel)>();
        const int MostClosed = 40;

        void Closed(string panel, PanelTab tab = null, FilePanel from = null)
        {
            if (_closed.Count == MostClosed) _closed.RemoveAt(0);
            _closed.Add((panel, tab, from));
        }

        /// <summary>A panel is no longer on show.</summary>
        void Gone(FilePanel panel, bool again = true)
        {
            for (int i = 0; i < _closed.Count; i++)
                if (_closed[i].From == panel) _closed[i] = (null, _closed[i].Tab, null);
            if (again) Closed(panel.Kept);
            panel.Detach();
        }

        /// <summary>Other panels are there than before, or in other places.</summary>
        void Laid()
        {
            _shown = Room.Order.Cast<FilePanel>().ToArray();
            if (!_shown.Contains(_active)) _active = _shown.Contains(_before) ? _before : _shown[0];
            if (!_shown.Contains(_before) || _before == _active) _before = _shown.FirstOrDefault(panel => panel != _active);
            foreach (var panel in _shown)
            {
                panel.Closes = _shown.Length > 1;
                panel.Active = panel == _active;
                panel.PanelChoice.Visibility = _shown.Length > 2 ? Visibility.Visible : Visibility.Collapsed;
            }
            if (IsVisible) _main.PagePurpose.Text = PanelHint;
            Live();
            Tell();
            ShowLook();
            Changed();
        }

        /// <summary>One more panel, with this PC's drives to choose from.</summary>
        /// <param name="side">Where beside that one; null for where there is the most room.</param>
        /// <param name="kept">The tabs it opens with.</param>
        internal void AddPanel(FilePanel beside, Dock? side = null, string kept = null)
        {
            kept ??= FilePanel.KeptOf(Settings.Current.CommanderSame ? beside.Folder : null);
            var place = side is { } wanted ? (beside, wanted) : _shown.Length < Most ? Room.RoomFor(beside) : null;
            if (place is not { } at || _shown.Length >= Most)
            {
                _main.Toast(Words.Get("There is no room for another panel."));
                return;
            }
            var panel = New(kept);
            Room.Put(panel, at.Beside, at.Side);
            Laid();
            Use(panel);
            panel.ToList();
        }

        internal void ClosePanel(FilePanel panel, bool again = true)
        {
            if (_shown.Length < 2) return;
            bool keys = panel.IsKeyboardFocusWithin;
            Room.Mark(default);
            Room.Take(panel);
            Gone(panel, again);
            Laid();
            _main.UpdateNavigation();
            if (keys) _active.ToList();
        }

        void CloseOthers(FilePanel panel)
        {
            foreach (var other in _shown.Where(one => one != panel)) ClosePanel(other);
            panel.ToList();
        }

        internal void Reopen()
        {
            if (_closed.Count == 0) return;
            var (kept, tab, from) = _closed[_closed.Count - 1];
            if (tab == null)
            {
                int open = _shown.Length;
                AddPanel(_active, kept: kept);
                if (_shown.Length == open) return;   // (no room)
            }
            _closed.RemoveAt(_closed.Count - 1);
            if (tab == null) return;
            var to = from ?? _active;
            to.Join(new[] { tab }, to.Tabs.Count, 0);
            Use(to);
            to.ToList();
        }

        /// <summary>The panels in this layout: one that is missing is the one closed last, or a new one.</summary>
        internal void Lay(string layout)
        {
            bool keys = _active.IsKeyboardFocusWithin;
            int count = PanelRoom.Count(layout);
            var panels = _shown.ToList();
            while (panels.Count > count)
            {
                var gone = panels.FindLast(panel => panel != _active);
                panels.Remove(gone);
                Gone(gone);
            }
            while (panels.Count < count)
            {
                int last = _closed.FindLastIndex(one => one.Panel != null);
                panels.Add(New(last < 0 ? FilePanel.KeptOf(Settings.Current.CommanderSame ? _active.Folder : null) : _closed[last].Panel));
                if (last >= 0) _closed.RemoveAt(last);
            }
            Room.Fill(layout, panels.ToArray());
            Laid();
            if (keys) _active.ToList();
        }

        void Swap(FilePanel one, FilePanel other)
        {
            Room.Swap(one, other);
            Laid();
        }

        ContextMenu LayoutMenu()
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            string shape = PanelRoom.Shape(Room.Layout);
            foreach (var (name, layout) in Layouts)
            {
                bool on = PanelRoom.Shape(layout) == shape;
                var item = m.Add(Words.Get(name), () => Lay(layout), on: on ? true : (bool?)null);
                if (!on) item.Icon = PanelRoom.Picture(layout);
            }
            m.Line();
            m.Add(Words.Get("Make all the same size"), () => { Room.Even(); Changed(); }, enabled: _shown.Length > 1);
            AddReopen(m);
            AddSets(m);
            m.Line();
            FillMenu(m);
            return menu;
        }

        // (left and right as they are seen: a page read from the right is laid out from there)
        static Dock Seen(Dock side) => !Reading.FromRight ? side : side == Dock.Left ? Dock.Right : side == Dock.Right ? Dock.Left : side;
        static readonly (string Side, string Way, Dock To)[] Sides = { ("Left", "Left", Dock.Left), ("Right", "Right", Dock.Right), ("Top", "Up", Dock.Top), ("Bottom", "Down", Dock.Bottom) };

        void AddReopen(PageMenu m) => m.Add(Words.Get("Reopen closed tab or panel"), Reopen, keys: "Ctrl+Shift+T", enabled: _closed.Count > 0);

        void PanelMenu(FilePanel panel, PageMenu m)
        {
            AddReopen(m);
            m.Line();
            var add = m.Sub(Words.Get("Add panel"), "IcAddChart");
            foreach (var (side, _, to) in Sides) add.Add(Words.Get(side), () => AddPanel(panel, Seen(to)), enabled: _shown.Length < Most);
            if (_shown.Length < 2) return;
            var move = m.Sub(Words.Get("Move panel"), "IcArrange");
            foreach (var (_, way, to) in Sides)
            {
                var next = Room.Beside(panel, Seen(to)) as FilePanel;
                move.Add(Words.Get(way), () => Swap(panel, next), enabled: next != null);
            }
            m.Add(Words.Get("Close panel"), () => ClosePanel(panel), "IcClose", keys: panel == _active ? "Ctrl+Shift+W" : null);
            m.Add(Words.Get("Close other panels"), () => CloseOthers(panel));
        }

        // ------------------------------------------------------------------ a panel or a tab carried elsewhere

        enum Fall { Nowhere, Beside, Along, Swap, Join }

        void Carry(FilePanel from, int tab, Point held)
        {
            bool one = tab >= 0;
            bool full = one && _shown.Length >= Most;    // (no room for a panel more)
            bool shown = one && tab == from.Current;     // (the panel it is pulled out of shows another one then)
            FrameworkElement carried = one ? new Border() : from;   // (stands for the panel the tab would get)
            var now = Room.AsItIs();
            var whole = new Rect(Room.RenderSize);
            held = from.TranslatePoint(held, Room);
            var way = new DragWay(held);

            // What each side of the room would make of it, and each side of the panel the pointer is over.  A side that changes nothing, or
            // that comes to the same as the panel itself (the two change places), is none: the others have its part.
            bool Moves(PanelRoom.Plan plan) => one || !plan.Like(now);
            var along = DragWay.Sides.ToDictionary(side => side, side => _shown.Length < 2 || full ? null : Room.With(carried, null, side));
            foreach (var side in DragWay.Sides) if (along[side] is { } plan && !Moves(plan)) along[side] = null;
            FilePanel over = null;
            PanelRoom.Plan swapped = null;
            var beside = new Dictionary<Dock, PanelRoom.Plan>();
            void Ask(FilePanel to)
            {
                if (to == over) return;
                over = to;
                swapped = one || to == from ? null : Room.Swapped(from, to);
                foreach (var side in DragWay.Sides)
                {
                    var plan = full ? null : one || to != from ? Room.With(carried, to, side) : AtEnd(to, side) ? along[side] : null;
                    beside[side] = plan != null && Moves(plan) && (swapped == null || !plan.Like(swapped)) ? plan : null;
                }
            }
            bool AtEnd(FilePanel panel, Dock side)
            {
                var place = Room.PlaceOf(panel);
                return Math.Abs(side switch { Dock.Left => place.Left, Dock.Top => place.Top, Dock.Right => whole.Right - place.Right, _ => whole.Bottom - place.Bottom }) < 1;
            }

            (Fall Fall, FilePanel To, Dock Side, int Before, Rect Place) Meant(Point at)
            {
                way.To(at);
                var inside = DragWay.Into(whole, at);
                if (!one && DragWay.Back(at - held) || Room.At(inside) is not FilePanel to) return default;
                Ask(to);
                // a head stands for its panel: with the heads on each other the two change places, only on its tabs one joins them
                bool head = to.OverHead(Room, inside, out bool on, out int before, out var line), own = to == from && !one;
                // Along a whole side of the room, over or beside all of them: all the way out from there, and at its very edge too where that
                // is not the same as the panel there.
                var end = DragWay.Side(whole, at, side => along[side] is not { } plan || !way.Towards(side, at) ? DragWay.Never :
                    head || swapped != null && plan.Like(swapped) ? DragWay.Beyond : 14 / (side is Dock.Left or Dock.Right ? whole.Width : whole.Height));
                if (end is { } wall) return (Fall.Along, to, wall, 0, default);
                if (head && !own) return one || on ? (Fall.Join, to, default, before, line) : (Fall.Swap, to, default, 0, default);
                // Beside this one.  What comes to the same as a whole side of the room asks to be gone to, as that does; and its own panel
                // is where it was taken hold of.
                var place = Room.PlaceOf(to);
                var next = DragWay.Side(place, inside, side => beside[side] is not { } plan || head && side == Dock.Top ? DragWay.Never :
                    (to == from || along[side] is { } same && plan.Like(same) ? way.Towards(side, at) : way.Along(side)) ? DragWay.Outer : DragWay.Never);
                if (next is { } edge) return (own ? Fall.Along : Fall.Beside, to, edge, 0, default);
                return to == from ? default : one ? (Fall.Join, to, default, to.Tabs.Count, place) : (Fall.Swap, to, default, 0, default);
            }

            (Fall Fall, FilePanel To, Dock Side, int Before, Rect Place) meant = default;
            var fall = Fall.Nowhere;
            PanelRoom.Landing landing = null;
            PanelRoom.Landing Over(Point at)
            {
                var next = Meant(at);
                if (next.Equals(meant)) return landing;
                meant = next;
                fall = meant.Fall;
                var to = meant.To;
                if (fall == Fall.Join)
                    return landing = new PanelRoom.Landing { Place = meant.Place, Says = to == from ? Words.Get("Move the tab here") : string.Format(Words.Get("Open as a tab beside {0}"), to.Tab.Name) };
                PanelRoom.Plan plan = fall == Fall.Along ? along[meant.Side] : fall == Fall.Beside ? beside[meant.Side] : null;
                // past the one it is beside: the two change places, and each place keeps its size
                if (swapped != null && plan != null && plan.Like(swapped)) fall = Fall.Swap;
                return landing = fall == Fall.Nowhere ? null : new PanelRoom.Landing { Room = fall == Fall.Swap ? swapped : plan };
            }

            Room.Carry(carried, held, panel =>
                one && panel == carried ? (from.Tabs[tab].Name, shown ? from : null) :
                shown && panel == from ? (from.Tabs[tab + 1 < from.Tabs.Count ? tab + 1 : tab - 1].Name, null) : (((FilePanel)panel).Tab.Name, panel), Over, at =>
            {
                if (at is not { } there || _main.IsClosed) return;
                Over(there);
                if (fall == Fall.Nowhere) return;
                var (_, to, side, before, _) = meant;
                if (fall == Fall.Join && to == from) { from.Reorder(tab, before); return; }
                var moved = from;
                if (fall == Fall.Swap) Room.Swap(from, to);
                else if (fall == Fall.Join)
                {
                    moved = to;
                    var tabs = one ? new[] { from.Release(tab) } : from.Tabs.ToArray();
                    int show = one ? 0 : from.Current;
                    if (!one) ClosePanel(from, again: false);
                    to.Join(tabs, before, show);
                }
                else
                {
                    if (one)
                    {
                        moved = New("0>");
                        moved.Tabs[0] = from.Release(tab);
                        moved.Begin();
                    }
                    else Room.Take(from, moves: true);
                    Room.Put(moved, fall == Fall.Along ? null : to, side);
                }
                Laid();
                Use(moved);
                moved.ToList();
            });
        }
    }
}
