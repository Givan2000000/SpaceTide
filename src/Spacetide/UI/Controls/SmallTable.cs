using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>A short table made in code: each column shows one property of its rows and sorts by its head.</summary>
    sealed class SmallTable<T> : ListView
    {
        readonly List<T> _rows;
        readonly GridView _view = new GridView();
        readonly HeaderSort _sort;
        readonly List<(GridViewColumn Column, double Width, bool Gives)> _widths = new List<(GridViewColumn, double, bool)>();
        readonly Dictionary<string, Func<IEnumerable<T>, IEnumerable<T>>> _orders = new Dictionary<string, Func<IEnumerable<T>, IEnumerable<T>>>();

        internal SmallTable(string name, List<T> rows)
        {
            _rows = rows;
            View = _view;
            SetResourceReference(StyleProperty, typeof(ListView));
            AutomationProperties.SetName(this, name);
            _sort = new HeaderSort(this, Sort);
            SizeChanged += (s, e) => { if (e.WidthChanged) Fit(); };
        }

        /// <summary>In a table that is too narrow for its columns those with words give up what is missing: it never scrolls sideways.</summary>
        void Fit()
        {
            double over = Math.Max(0, _widths.Sum(c => c.Width) + 6 + SystemParameters.VerticalScrollBarWidth - ActualWidth), words = _widths.Where(c => c.Gives).Sum(c => c.Width);
            foreach (var (column, width, gives) in _widths) column.Width = gives ? Math.Max(60, Math.Floor(width - over * width / words)) : width;
        }

        void Sort(string property, bool descending)
        {
            var chosen = SelectedItem;
            var order = _orders[property];   // (rows that are alike stay in the order they came, whichever way the table is sorted)
            ItemsSource = (descending ? order(Enumerable.Reverse(_rows)).Reverse() : order(_rows)).ToList();
            SelectedItem = chosen;
        }

        /// <summary>Adds a column; <paramref name="order"/> puts the rows in its order, smallest first, and <paramref name="ink"/>
        /// names the brush of a row that is not written like the others.</summary>
        internal SmallTable<T> Column(string title, double width, string property, Func<IEnumerable<T>, IEnumerable<T>> order, string icon = null, Func<T, string> ink = null, bool number = false)
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(property));
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            if (ink != null) text.AddHandler(LoadedEvent, new RoutedEventHandler((s, e) =>
            {
                var cell = (TextBlock)s;
                void Paint()
                {
                    if (cell.DataContext is T row && ink(row) is string brush) cell.SetResourceReference(TextBlock.ForegroundProperty, brush);
                    else cell.ClearValue(TextBlock.ForegroundProperty);
                }
                cell.DataContextChanged += (o, changed) => Paint();
                Paint();
            }));
            if (number)
            {
                text.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Right);
                text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            }
            var shown = text;
            if (icon != null)
            {
                shown = new FrameworkElementFactory(typeof(DockPanel));
                var symbol = new FrameworkElementFactory(typeof(ItemIcon));
                symbol.SetBinding(ItemIcon.SymbolProperty, new Binding(icon));
                symbol.SetValue(MarginProperty, V.Space(right: 8));
                shown.AppendChild(symbol);
                shown.AppendChild(text);
            }
            var column = new GridViewColumn { Header = title, Width = width, CellTemplate = new DataTemplate { VisualTree = shown } };
            GridColumns.SetRight(column, number);
            _view.Columns.Add(column);
            _widths.Add((column, width, !number));
            _orders[property] = order;
            _sort.Column(column, property, descendingFirst: number);
            return this;
        }

        internal SmallTable<T> SortedBy(string property, bool descending)
        {
            _sort.Set(property, descending);
            Sort(property, descending);
            return this;
        }
    }
}
