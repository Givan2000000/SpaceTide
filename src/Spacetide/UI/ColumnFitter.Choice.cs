using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI
{
    // Which of its columns a table shows and in what order: ticked under the button Columns or after a right-click on the headers,
    // moved by dragging a header.  Remembered beside the widths.
    public sealed partial class GridColumns
    {
        List<GridViewColumn> _all;      // as the page has them
        GridViewColumn _needed;
        Func<GridViewColumn, bool> _usual;
        HeaderSort _sort;
        bool _arranging;

        /// <summary>For a list that can also be as its items were added: goes back to that.</summary>
        internal Action AsAdded;
        /// <summary>Other columns were chosen here, or they were put in another order: for a page with several lists of the same kind.</summary>
        internal Action ChoiceMade;

        string ChoiceName => _name + ".columns";

        // A file panel keeps both choices in the tab, which can move to another panel.
        // Null fields inherit the widths and order saved by earlier versions.
        internal sealed class Profile
        {
            internal string Order, Widths;
        }

        Profile _profile;
        internal void ShowProfile(Profile profile)
        {
            if (_profile == profile) return;
            _profile = profile;
            _user = profile.Widths == null ? ColumnFit.Load(_name) : ColumnFit.Read(profile.Widths);
            ApplyChoice();
            ContentChanged();
        }

        GridViewColumn _extra;
        /// <summary>A column that stands after the needed one while the list has something to say in it, whatever columns are chosen; null for none.
        /// It is in no menu, and where it was is not remembered.</summary>
        internal GridViewColumn Extra => _extra;

        /// <param name="last">Leaves a table too narrow for it as well, after all that do so anyway.</param>
        /// <param name="nameRoom">What the needed column has beside it.</param>
        internal void ShowExtra(GridViewColumn column, GridViewColumn last, double nameRoom)
        {
            if (_extra == column) return;
            (_extra, NameRoom) = (column, column == null ? 0 : nameRoom);
            _yields.Remove(last);
            if (column != null) _yields.Add(last);
            else _away.Remove(last);
            Arrange(WithExtra(Chosen()).Where(one => !_away.Contains(one)).ToList());   // (measured with the rows that come next)
        }

        IEnumerable<GridViewColumn> WithExtra(IEnumerable<GridViewColumn> chosen)
        {
            foreach (var column in chosen)
            {
                yield return column;
                if (_extra != null && column == _needed) yield return _extra;
            }
        }

        /// <param name="needed">Always shown, as the first column is: the one the list is about, and sorted by when another is taken away.</param>
        /// <param name="usual">Shown until the user chooses.</param>
        internal GridColumns Choose(HeaderSort sort, GridViewColumn needed, Func<GridViewColumn, bool> usual)
        {
            (_all, _needed, _usual, _sort) = (_order.ToList(), needed, usual, sort);
            _order.CollectionChanged += (s, e) =>
            {
                // after the header has settled in its new place
                if (!_arranging && e.Action == NotifyCollectionChangedAction.Move) _list.Dispatcher.BeginInvoke(new Action(() => Remember(_order.Concat(_away).Where(column => column != _extra))));
            };
            if (_list.ContextMenu == null) _list.ContextMenu = new ContextMenu();   // without one, the event does not come
            _list.ContextMenuOpening += (s, e) =>
            {
                if (!(e.OriginalSource is DependencyObject hit) || HeaderAt(hit) == null) return;
                e.Handled = true;
                var menu = new ContextMenu { PlacementTarget = _list };
                AddChoices(new PageMenu(menu.Items));
                menu.IsOpen = true;
            };
            ApplyChoice();
            return this;
        }

        static GridViewColumnHeader HeaderAt(DependencyObject hit)
        {
            // (the letters of a name in several colors are no visuals)
            while (hit != null && !(hit is GridViewColumnHeader)) hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
            return (GridViewColumnHeader)hit;
        }

        IEnumerable<GridViewColumn> Chosen()
        {
            var saved = _profile?.Order == null ? ColumnFit.Load(ChoiceName) : ColumnFit.Read(_profile.Order);
            if (saved.Count == 0) return _all.Where(c => c == _all[0] || c == _needed || _usual(c));
            return _all.Where(c => c == _all[0] || c == _needed || saved.ContainsKey(_columns[c].Key))
                .OrderBy(c => saved.TryGetValue(_columns[c].Key, out double at) ? at : 0);
        }

        /// <summary>The list is sorted by a column that is among the chosen ones, so that an arrow says so.</summary>
        internal bool ShowsOrder => Chosen().Any(_sort.IsSortedBy);

        /// <summary>Puts the chosen columns in the table (also after a setting changed which ones are usual).</summary>
        internal void ApplyChoice()
        {
            if (Arrange(WithExtra(Chosen()).ToList())) ContentChanged();
        }

        void Remember(IEnumerable<GridViewColumn> chosen)
        {
            int place = 100;
            var order = chosen.ToDictionary(c => _columns[c].Key, c => (double)place++);
            if (_profile == null) ColumnFit.Save(ChoiceName, order);
            else _profile.Order = ColumnFit.Write(order);
            ChoiceMade?.Invoke();
        }

        void Toggle(GridViewColumn column)
        {
            var chosen = Chosen().ToList();
            if (!chosen.Remove(column))
            {
                // after the nearest one that comes before it
                int at = _all.IndexOf(column) - 1;
                while (at > 0 && !chosen.Contains(_all[at])) at--;
                chosen.Insert(chosen.IndexOf(_all[Math.Max(0, at)]) + 1, column);
            }
            else if (_sort.IsSortedBy(column)) _sort.SortBy(_needed);
            Remember(chosen);
            ApplyChoice();
        }

        /// <summary>A tick for each column (the menu stays open, so several can be changed in one go), and what the list is sorted by.</summary>
        internal void AddChoices(PageMenu menu)
        {
            var chosen = Chosen().ToList();
            foreach (var column in _all)
            {
                string title = HeaderSort.Title(column);
                if (string.IsNullOrEmpty(title)) continue;   // (the check boxes: always there, and without a name)
                bool fixedHere = column == _all[0] || column == _needed;
                menu.Add(title, () => Toggle(column), on: chosen.Contains(column), enabled: !fixedHere).StaysOpenOnClick = true;
            }
            menu.Line();
            var sort = menu.Sub(Words.Get("Sort by"), "IcBars");
            if (AsAdded != null) sort.Choice(Words.Get("As added"), _sort.Key == null, AsAdded);
            _sort.AddChoices(sort, _order);
            menu.Add(Words.Get("Reset columns"), ResetChoice, "IcUndo", tip: Words.Get("Show the usual columns at their usual widths"));
        }

        /// <summary>The same menu under a button over the table.</summary>
        internal ContextMenu Menu()
        {
            var menu = new ContextMenu();
            AddChoices(new PageMenu(menu.Items));
            return menu;
        }

        void ResetChoice()
        {
            ForgetWidths();
            if (_profile == null)
            {
                Settings.Current.ColumnWidths.Remove(ChoiceName);
                Settings.Current.Save();
            }
            else _profile.Order = "";
            ApplyChoice();
            ContentChanged();
            ChoiceMade?.Invoke();
        }
    }
}
