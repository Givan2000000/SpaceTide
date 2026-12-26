using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Views
{
    public partial class ExploreView
    {
        readonly Stack<int> _reselectChildren = new Stack<int>();
        bool _steppingSelection;
        int _selectionDelta;
        ContextMenu _treemapMenu;

        void ResetTreemapInput()
        {
            _reselectChildren.Clear();
            _selectionDelta = 0;
            if (_treemapMenu != null) _treemapMenu.IsOpen = false;
        }

        int ZoomFolder(int node) => node < 0 || S.Tree.IsDir(node) ? node : S.Tree.Parent[node];

        bool CanSelectParent => S.Selected >= 0 && S.Selected != S.ExploreRoot &&
            S.Tree.IsAncestorOrSelf(S.ExploreRoot, S.Selected);

        bool CanReselectChild => _reselectChildren.Count > 0 && _reselectChildren.Peek() < S.Tree.Count &&
            S.Tree.IsAlive(_reselectChildren.Peek()) && S.Tree.Parent[_reselectChildren.Peek()] == S.Selected;

        void StepSelection(bool parent)
        {
            if (parent ? !CanSelectParent : !CanReselectChild) return;
            _steppingSelection = true;
            try
            {
                int next;
                if (parent)
                {
                    _reselectChildren.Push(S.Selected);
                    next = S.Tree.Parent[S.Selected];
                }
                else next = _reselectChildren.Pop();
                S.Select(next);
            }
            finally { _steppingSelection = false; }
        }

        void StepSelection(int delta)
        {
            int total = _selectionDelta + delta;   // (a fine wheel sends parts of a notch)
            int steps = total / 120;
            _selectionDelta = total % 120;
            for (int i = 0; i < Math.Abs(steps); i++)
            {
                int before = S.Selected;
                StepSelection(steps > 0);
                if (before == S.Selected) break;
            }
        }

        void ZoomOut_Click(object sender, RoutedEventArgs e) => WheelOut();

        internal ContextMenu TreemapMenu(int hit, Point at) => TreemapMenu(Treemap, hit, at);

        ContextMenu TreemapMenu(Controls.TreemapChart map, int hit, Point at)
        {
            // Ctrl+wheel can explicitly select an enclosing folder. Otherwise,
            // a right-click inside the current zoom is for the tile under the pointer.
            if (hit >= 0 && (S.Selected < 0 || (S.Selected == S.ExploreRoot || S.Selected == S.Folder) && _reselectChildren.Count == 0 ||
                !S.Tree.IsAncestorOrSelf(S.Selected, hit))) S.Select(hit);
            int target = hit >= 0 ? S.Selected : hit == -1 ? map.NodeAt(at) : -1;
            int zoom = ZoomFolder(target);
            void Zooming(PageMenu m)
            {
                if (target >= 0) m.Add(S.Tree.GetName(target).Replace("_", "__"), null, tip: S.Tree.GetPath(target), enabled: false);
                m.Add(Words.Get("Zoom in"), () => S.Navigate(zoom), "IcZoomIn", enabled: zoom >= 0 && zoom != S.Folder);
                m.Add(Words.Get("Zoom out"), S.GoUp, "IcZoomOut", enabled: S.CanGoUp);
                var more = m.Sub(Words.Get("Treemap options"), "IcTreemap");
                more.Add(Words.Get("Reset zoom"), () => S.Navigate(S.ExploreRoot), enabled: S.Folder != S.ExploreRoot);
                if (hit >= 0)
                {
                    more.Add(Words.Get("Select parent"), () => StepSelection(true), enabled: CanSelectParent);
                    more.Add(Words.Get("Reselect child"), () => StepSelection(false), enabled: CanReselectChild);
                }
                more.Line();
                more.Take(TreemapOptionsMenu(_panels.Find(panel => panel.Chart == map)));
                if (hit >= 0) m.Line();
            }
            ContextMenu menu;
            if (hit >= 0) menu = MenuOf(target, Zooming);
            else Zooming(new PageMenu((menu = new ContextMenu()).Items));
            _treemapMenu = menu;
            menu.Closed += (s, e) => { if (_treemapMenu == menu) _treemapMenu = null; };
            return menu;
        }
    }
}
