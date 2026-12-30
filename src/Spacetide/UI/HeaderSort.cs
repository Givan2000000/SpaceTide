using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI
{
    /// <summary>
    /// Click a list's column header to sort by it, click it again to reverse; the header in use carries an arrow.
    /// The page does the sorting itself (it knows its rows); this only keeps track of which column and which way.
    /// </summary>
    public sealed class HeaderSort
    {
        internal const string Down = "  ▼", Up = "  ▲";
        /// <summary>The sorting of a list, for whoever has the list.</summary>
        internal static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Of", typeof(HeaderSort), typeof(HeaderSort));
        internal static HeaderSort GetOf(DependencyObject list) => (HeaderSort)list.GetValue(OfProperty);

        readonly ListView _list;
        readonly Action<string, bool> _apply;
        readonly Dictionary<GridViewColumn, (string Key, bool DescendingFirst)> _columns = new Dictionary<GridViewColumn, (string, bool)>();

        /// <summary>The column sorted by; null while the page's own order applies.</summary>
        public string Key { get; private set; }
        public bool Descending { get; private set; }

        /// <summary>False while the rows stand in no order yet, or in one of their own (drives by their letters): no header carries the arrow then.</summary>
        internal bool Applies
        {
            get => _applies;
            set
            {
                if (_applies == value) return;
                _applies = value;
                UpdateHeaders();
            }
        }
        bool _applies = true;

        /// <param name="apply">Called with the column's key and the direction after each click.</param>
        public HeaderSort(ListView list, Action<string, bool> apply)
        {
            _list = list;
            _apply = apply;
            list.SetValue(OfProperty, this);
            list.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(OnClick));
        }

        /// <param name="descendingFirst">Sizes, counts and dates start with the largest or newest; names start with A.</param>
        public HeaderSort Column(GridViewColumn column, string key, bool descendingFirst)
        {
            _columns[column] = (key, descendingFirst);
            GridColumns.SetSorts(column);
            return this;
        }

        internal bool IsSortedBy(GridViewColumn column) => _columns.TryGetValue(column, out var c) && c.Key == Key;

        /// <summary>The header sorted by, with its arrow.</summary>
        internal string Header
        {
            get
            {
                foreach (var kv in _columns)
                    if (kv.Value.Key == Key) return kv.Key.Header as string ?? "";
                return "";
            }
        }

        internal bool HasKey(string key)
        {
            foreach (var c in _columns.Values)
                if (c.Key == key) return true;
            return false;
        }

        /// <summary>Sets the order without a click (a page's own sort switch, or the order it starts in).</summary>
        public void Set(string key, bool descending)
        {
            Key = key;
            Descending = descending;
            UpdateHeaders();
        }

        void OnClick(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is GridViewColumnHeader h) || h.Column == null || !_columns.TryGetValue(h.Column, out var c)) return;
            Press(c.Key);
            e.Handled = true;
        }

        /// <summary>Sorts by this column, or turns its order round.</summary>
        internal void Press(string key)
        {
            foreach (var c in _columns.Values)
                if (c.Key == key)
                {
                    Choose(key, Key == key ? !Descending : c.DescendingFirst);
                    return;
                }
        }

        /// <summary>Puts the arrow on the header in use (also after the page renamed a header).</summary>
        public void UpdateHeaders()
        {
            foreach (var kv in _columns)
            {
                string title = Title(kv.Key);
                kv.Key.Header = _applies && kv.Value.Key == Key && title.Length > 0 ? title + (Descending ? Down : Up) : title;
            }
        }

        /// <summary>The orders as a menu: each of these columns, and which way round.</summary>
        internal void AddChoices(PageMenu menu, IEnumerable<GridViewColumn> shown)
        {
            foreach (var column in shown)
                if (_columns.TryGetValue(column, out var c)) menu.Choice(Title(column), c.Key == Key, () => Choose(c.Key, c.DescendingFirst));
            if (Key == null) return;   // (the page's own order has one way)
            menu.Line();
            menu.Choice(Words.Get("Largest, newest or Z first"), Descending, () => Choose(Key, true));
            menu.Choice(Words.Get("Smallest, oldest or A first"), !Descending, () => Choose(Key, false));
        }

        /// <summary>As the first click on this column's header.</summary>
        internal void SortBy(GridViewColumn column) => Choose(_columns[column].Key, _columns[column].DescendingFirst);

        internal void Choose(string key, bool descending)
        {
            if (key == null) return;
            Set(key, descending);
            Apply();
        }

        // what comes first in the new order is seen first; what was chosen stays chosen
        void Apply()
        {
            GridColumns.ScrollOf(_list)?.ScrollToTop();
            GridColumns.Sorting = _list;
            try { _apply(Key, Descending); }
            finally { GridColumns.Sorting = null; }
        }

        /// <summary>A column's header without the arrow.</summary>
        public static string Title(GridViewColumn column) => Title(column.Header as string);

        internal static string Title(string heading) => (heading ?? "").Replace(Down, "").Replace(Up, "");
    }

    /// <summary>The words of a heading and its arrow: where the column has no room for both, the words are cut and the arrow stays.</summary>
    public sealed class SortHeading : DockPanel
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            "Text", typeof(string), typeof(SortHeading), new PropertyMetadata("", (d, e) => ((SortHeading)d).Show()));
        public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }

        readonly TextBlock _title = new TextBlock(), _arrow = new TextBlock { ToolTip = null, IsHitTestVisible = false };

        public SortHeading()
        {
            SetDock(_arrow, Dock.Right);
            Children.Add(_arrow);
            Children.Add(_title);
        }

        void Show()
        {
            // (measured before it is set: a heading written from right to left gets a mark at its end, see Reading.Fill)
            string text = Text ?? "", title = HeaderSort.Title(text), arrow = text.Substring(title.Length);
            _title.Text = title;
            _arrow.Text = Reading.FromRight && arrow.Length > 0 ? "\u200F" + arrow + "\u200F" : arrow;   // (its room stays on the side of the words)
        }
    }
}
