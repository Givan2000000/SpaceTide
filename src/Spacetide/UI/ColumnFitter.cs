using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Spacetide.Core;
using System.Windows.Threading;

namespace Spacetide.UI
{
    /// <summary>Remembered widths, stored as "key:width,key:width" per table.</summary>
    internal static class ColumnFit
    {
        internal const double MinimumWidth = 24, MaximumWidth = 65535;

        public static Dictionary<string, double> Load(string list) => Read(Settings.Current.ColumnWidths.TryGetValue(list, out string text) ? text : "");

        internal static Dictionary<string, double> Read(string text)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (text.Length == 0) return d;
            foreach (string part in text.Split(','))
            {
                int colon = part.IndexOf(':');
                if (colon > 0 && double.TryParse(part.Substring(colon + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) &&
                    v >= MinimumWidth && v <= MaximumWidth)
                    d[part.Substring(0, colon)] = v;
            }
            return d;
        }

        internal static string Write(IDictionary<string, double> widths)
        {
            var sb = new StringBuilder();
            foreach (var kv in widths)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(kv.Key).Append(':').Append(Math.Round(kv.Value).ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static void Save(string list, IDictionary<string, double> widths)
        {
            if (widths.Count == 0) Settings.Current.ColumnWidths.Remove(list);
            else Settings.Current.ColumnWidths[list] = Write(widths);
            Settings.Current.Save();
        }
    }

    /// <summary>Fits each table column to its content or remembered width. A table that still does not fit scrolls sideways.</summary>
    public sealed partial class GridColumns
    {
        /// <summary>The room a small button in a row needs besides its words.</summary>
        internal const double ButtonPad = 38;

        public static readonly DependencyProperty GripWidthProperty = DependencyProperty.RegisterAttached(
            "GripWidth", typeof(double), typeof(GridColumns), new PropertyMetadata(10d));
        public static double GetGripWidth(DependencyObject list) => (double)list.GetValue(GripWidthProperty);

        /// <summary>A column whose cells stand at its right side, as numbers do: its heading stands there too.</summary>
        /// <summary>A list whose items are not in columns now, and that shows no headings for them.</summary>
        public static readonly DependencyProperty NoHeadsProperty = DependencyProperty.RegisterAttached("NoHeads", typeof(bool), typeof(GridColumns), new PropertyMetadata(false));
        public static bool GetNoHeads(DependencyObject list) => (bool)list.GetValue(NoHeadsProperty);
        public static void SetNoHeads(DependencyObject list, bool value) => list.SetValue(NoHeadsProperty, value);

        public static readonly DependencyProperty RightProperty = DependencyProperty.RegisterAttached("Right", typeof(bool), typeof(GridColumns), new PropertyMetadata(false));
        public static bool GetRight(DependencyObject column) => (bool)column.GetValue(RightProperty);
        public static void SetRight(DependencyObject column, bool value) => column.SetValue(RightProperty, value);

        // A column the list can be sorted by keeps room for the arrow in its heading, so that sorting by another moves nothing.
        static readonly DependencyProperty SortsProperty = DependencyProperty.RegisterAttached("Sorts", typeof(bool), typeof(GridColumns), new PropertyMetadata(false));
        internal static void SetSorts(GridViewColumn column) => column.SetValue(SortsProperty, true);

        /// <summary>The list a click on a heading is sorting: its rows only come in another order, and its columns stay as wide as they are.</summary>
        internal static ListView Sorting;


        sealed class Column
        {
            public string Key;
            public double DefaultWidth, AutomaticWidth, Content, Min, Least, Max, Pad;
            public double Whole;   // up to this its texts have what they need before others get a place
            public double Needs => Math.Max(Min, Math.Min(Whole, Content));
            public double Arrow;   // what of the automatic width is there only for the arrow of the order
            public Func<IEnumerable<string>> Texts;
            public Func<string> Longest;
            public Func<double> ExtraPad;
            public bool SemiBold, LeavesEmpty, Empty;
        }

        readonly ListView _list;
        readonly GridViewColumnCollection _order;
        readonly string _name;
        readonly Dictionary<GridViewColumn, Column> _columns = new Dictionary<GridViewColumn, Column>();
        Dictionary<string, double> _user;
        GridViewColumn _dragged, _barsTo;
        readonly List<GridViewColumn> _fills = new List<GridViewColumn>(), _yields = new List<GridViewColumn>(), _away = new List<GridViewColumn>();
        List<GridViewColumn> _whole;   // every column of a table without a choice of them
        ScrollViewer _scroll;
        double _startWidth, _ahead;
        bool _fitting, _measured;

        public GridColumns(ListView list, string name)
        {
            _list = list;
            _order = ((GridView)list.View).Columns;
            _name = name;
            _user = ColumnFit.Load(name);
            list.SetResourceReference(GripWidthProperty, "Divider." + name);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            list.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(OnDragStarted), true);
            list.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnDragCompleted), true);
            list.Loaded += OnLoaded;
        }

        // A table whose columns do not follow its rows never reports them: its headings get their room here, in any language.
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_columns.Values.All(c => c.Texts == null)) ContentChanged();
        }

        /// <param name="pad">Room the cell needs besides its text, such as an icon before it.</param>
        /// <param name="longest">For a column that does not follow its rows: about the longest text it gets, which some languages
        /// and units (<see cref="LongSize"/>) need more room for than others.</param>
        /// <param name="least">For the first column of <see cref="Fill"/>: what it still gives, below its least width, once the
        /// others have given all they can.</param>
        public GridColumns Add(GridViewColumn column, string key, double min = 40, double max = 400,
            Func<IEnumerable<string>> texts = null, bool semiBold = false, double pad = 22, Func<double> extraPad = null, Func<string> longest = null,
            double? least = null)
        {
            double width = double.IsNaN(column.Width) ? min : Math.Max(min, column.Width);
            var c = new Column
            {
                Key = key, DefaultWidth = width, Min = min, Least = least ?? min, Max = max,
                Texts = texts, Longest = longest, SemiBold = semiBold, Pad = pad, ExtraPad = extraPad,
            };
            c.AutomaticWidth = Room(c, VisualTreeHelper.GetDpi(_list).PixelsPerDip);
            _columns.Add(column, c);
            column.Width = _user.TryGetValue(key, out double saved) ? saved : c.AutomaticWidth;
            ((INotifyPropertyChanged)column).PropertyChanged += OnColumnChanged;
            return this;
        }

        /// <summary>The column of the check boxes, the first one: as wide in every list, with no word over it, and the bars behind
        /// the rows begin beside it.  Where sections have a box too, those of their rows stand a <paramref name="step"/> further in.</summary>
        internal GridColumns Marks(GridViewColumn column, double step = 0)
        {
            double width = column.Width = BoxWidth + step;
            Controls.RowBar.SetPastBoxes(_list, width);
            return Add(column, "mark", min: width, max: width);
        }
        internal const double BoxWidth = 36;

        /// <summary>Where the first column of a row begins.</summary>
        internal static double RowStart(FrameworkElement list) => list.TryFindResource("RowPadding") is Thickness row ? row.Left : 4;

        static double Room(Column c, double ppd) =>
            c.Longest == null ? c.DefaultWidth : Math.Max(c.DefaultWidth, Math.Ceiling(TextWidth(c.Longest(), Reading.Plain, 13, ppd) + c.Pad));

        /// <summary>About the longest size there is, in the units chosen now.</summary>
        internal static string LongSize() => Format.Bytes(Format.DisplayUnit == 0 ? 1023L << 20 : 88L << 40);

        /// <summary>The room for <see cref="LongSize"/> in a table without fitted columns.</summary>
        internal static double SizeRoom(Visual list, double least) =>
            Math.Max(least, Math.Ceiling(TextWidth(LongSize(), Reading.Plain, 13, VisualTreeHelper.GetDpi(list).PixelsPerDip) + 22));

        internal void Least(GridViewColumn column, double width) => _columns[column].Least = width;
        /// <summary>A column that is to have this much also where the list has less: it scrolls sideways then.</summary>
        internal void Room(GridViewColumn column, double width)
        {
            var c = _columns[column];
            if (c.Min == width) return;
            c.Min = c.Least = width;
            FitFill();
        }

        /// <summary>
        /// The columns that give and take room, so the table fills its width and never scrolls sideways while it can
        /// help it: the first takes the room the others leave; when the list is narrow it gives up room first, down to
        /// its least width, then the next ones do, each down to its own least, so the other columns (buttons too) stay in
        /// view. A width the user dragged a column to is kept.
        /// </summary>
        public GridColumns Fill(params GridViewColumn[] columns)
        {
            bool watching = _fills.Count > 0;
            _fills.AddRange(columns);
            if (watching) return this;
            _list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
            {
                if (e.ViewportWidthChange != 0 || e.ExtentWidthChange != 0) FitFill();
            }));
            _list.SizeChanged += (s, e) => FitFill();
            return this;
        }

        /// <summary>The columns that leave the table, the first one first, while it is too narrow to show all of them at their least
        /// widths; they are back as soon as there is room.</summary>
        public GridColumns GiveWay(params GridViewColumn[] columns)
        {
            _whole = _order.ToList();
            _yields.AddRange(columns);
            return this;
        }

        /// <summary>For a page that chooses the columns itself: these, and those of them that leave a table too narrow for all.</summary>
        internal void Show(List<GridViewColumn> columns, IEnumerable<GridViewColumn> yields, bool refit)
        {
            var give = yields.ToList();
            if (!refit && _whole != null && _whole.SequenceEqual(columns) && _yields.SequenceEqual(give)) return;
            _whole = columns;
            _yields.Clear();
            _yields.AddRange(give);
            Arrange(columns);
            ContentChanged();
        }

        /// <summary>The columns the table shows where it is wide enough.</summary>
        IEnumerable<GridViewColumn> Wanted() => _all != null ? WithExtra(Chosen()) : _whole ?? (IEnumerable<GridViewColumn>)_order;

        /// <summary>A column of <see cref="GiveWay"/> that is not there while no row has anything to say in it.</summary>
        public GridColumns LeaveEmpty(GridViewColumn column)
        {
            _columns[column].LeavesEmpty = true;
            return this;
        }

        /// <summary>What the first column of <see cref="Fill"/> has before any of <see cref="GiveWay"/> gets a place, where that is
        /// more than its least width.</summary>
        internal double NameRoom { get; set; }

        /// <summary>This column of <see cref="Fill"/> measures its texts, and has what they need, up to this width, before any of
        /// <see cref="GiveWay"/> gets a place and before the headings have room for their arrows.</summary>
        internal GridColumns Whole(GridViewColumn column, double upTo)
        {
            _columns[column].Whole = upTo;
            return this;
        }

        void Shed(double room)
        {
            if (_yields.Count == 0) return;
            var wanted = Wanted().ToList();
            double Least(GridViewColumn column) => !_columns.TryGetValue(column, out var c) ? column.ActualWidth
                : _user.TryGetValue(c.Key, out double saved) ? saved : _fills.Contains(column) ? Math.Max(c.Needs, column == _fills[0] ? NameRoom : 0) : c.AutomaticWidth - c.Arrow;
            double need = wanted.Sum(Least) + Beside;
            _away.Clear();
            foreach (var column in _yields.OrderBy(column => _sort?.IsSortedBy(column) == true))   // (the one with the arrow last)
                if ((need > room || _columns[column].Empty) && wanted.Contains(column))
                {
                    _away.Add(column);
                    need -= Least(column);
                }
            Arrange(wanted.Where(column => !_away.Contains(column)).ToList());
        }

        /// <summary>Puts these columns in the table; false if they are the ones it has.</summary>
        bool Arrange(List<GridViewColumn> columns)
        {
            if (columns.SequenceEqual(_order)) return false;
            _arranging = true;
            _order.Clear();
            foreach (var column in columns) _order.Add(column);
            _arranging = false;
            return true;
        }

        /// <summary>For a list that is about to be shown for the first time in a room of this size: its columns take their places now, so
        /// that its rows are made and laid out once.</summary>
        internal void FitAhead(double width, double height)
        {
            double row = _list.FontSize * 1.6 + (_list.TryFindResource("RowPadding") is Thickness padding ? padding.Top + padding.Bottom : 0);
            _ahead = width - (_list.Items.Count * row > height - row ? 12 : 0);   // (12: the scroll bar; the first row is the headings')
            FitFill();
            _ahead = 0;
        }

        void FitFill()
        {
            FitColumns();
            ReachBars();
        }

        /// <summary>The column the bars of size behind the rows end with: that of the largest item reaches to its end, and the
        /// columns after it stay plain.</summary>
        public GridColumns BarsTo(GridViewColumn column)
        {
            _barsTo = column;
            return this;
        }

        void ReachBars()
        {
            if (_barsTo == null)
            {
                // (a row that is drawn while its list gets wider or narrower still sees the width from before)
                if (_scroll?.ViewportWidth > 0) Controls.RowBar.SetEnd(_list, Viewport(_scroll));
                return;
            }
            double end = _order.Contains(_barsTo) ? RowStart(_list) : 0;
            for (int i = 0; end > 0 && i <= _order.IndexOf(_barsTo); i++) end += double.IsNaN(_order[i].Width) ? _order[i].ActualWidth : _order[i].Width;
            Controls.RowBar.SetEnd(_list, end);
        }

        /// <summary>What the rows have beside the scroll bar, also when that comes with the next layout: found out only then, all
        /// rows would be laid out a second time.</summary>
        static double Viewport(ScrollViewer scroll)
        {
            bool comes = scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Visible && scroll.ComputedVerticalScrollBarVisibility != Visibility.Visible;
            return scroll.ViewportWidth - (comes ? (scroll.Template.FindName("PART_VerticalScrollBar", scroll) as FrameworkElement)?.Width ?? 0 : 0);
        }

        /// <summary>What a list's rows are wider than their columns: their padding before the first, and WPF's own 2 after the
        /// last one.</summary>
        double Beside => RowStart(_list) + 2;

        void FitColumns()
        {
            if (_fills.Count == 0 || _dragged != null) return;
            var scroll = _scroll ??= ScrollOf(_list);
            double viewport = scroll?.ViewportWidth > 0 ? Viewport(scroll) : _ahead;
            if (viewport <= 0) return;
            Shed(viewport);
            var giving = _fills.Where(f => _order.Contains(f) && _columns.TryGetValue(f, out var c) && !_user.ContainsKey(c.Key)).ToList();
            if (giving.Count == 0) return;
            double room = Math.Floor(viewport - _order.Where(column => !giving.Contains(column)).Sum(Own) - Beside);
            var widths = new double[giving.Count];
            double rest = 0;
            for (int i = 1; i < giving.Count; i++) rest += widths[i] = _columns[giving[i]].AutomaticWidth;
            widths[0] = room - rest;
            double least = _columns[giving[0]].Needs;
            if (_extra != null) least = Math.Max(least, Math.Min(NameRoom, room - giving.Skip(1).Sum(column => _columns[column].Needs)));
            double lacking = least - widths[0];
            if (lacking > 0)
            {
                widths[0] += lacking;
                for (int i = 1; i < giving.Count && lacking > 0; i++)
                {
                    double give = Math.Min(lacking, widths[i] - _columns[giving[i]].Needs);
                    if (give <= 0) continue;
                    widths[i] -= give;
                    lacking -= give;
                }
            }
            // Then what the headings alone need, if that keeps the list from scrolling sideways: first the room for their arrows (the
            // heading sorted by is cut to have its arrow), at last those longer than what stands under them.
            var others = _order.Where(column => !giving.Contains(column) && _columns.TryGetValue(column, out var c) && !_user.ContainsKey(c.Key)).Select(column => (Column: column, Fit: _columns[column])).ToList();
            double arrows = others.Sum(o => o.Fit.Arrow), heads = others.Sum(o => o.Fit.AutomaticWidth - o.Fit.Content) - arrows, spare = giving.Select((column, i) => _columns[column].Needs - Last(i)).Sum();
            bool saves = lacking > 0 && lacking <= arrows + spare + heads;
            arrows = saves ? Math.Min(lacking, arrows) : 0;
            lacking -= arrows;
            for (int i = 0; i < giving.Count && lacking > 0; i++)
            {
                double give = Math.Min(lacking, widths[i] - Last(i));
                widths[i] -= give;
                lacking -= give;
            }
            double Last(int i) => i == 0 ? _columns[giving[0]].Least : _columns[giving[i]].Min;
            heads = saves ? lacking : 0;
            lacking -= heads;
            _fitting = true;
            try
            {
                for (int i = 0; i < giving.Count; i++)
                    if (Math.Abs(giving[i].Width - widths[i]) > 0.5) giving[i].Width = widths[i];
                foreach (var (column, c) in others)
                {
                    double arrow = Math.Min(arrows, c.Arrow), head = Math.Min(heads, c.AutomaticWidth - c.Content - c.Arrow);
                    arrows -= arrow;
                    heads -= head;
                    double width = c.AutomaticWidth - arrow - head;
                    if (Math.Abs(column.Width - width) > 0.5) column.Width = width;
                }
            }
            finally { _fitting = false; }
            if (lacking <= 0 && scroll?.ScrollableWidth > 0) _list.Dispatcher.BeginInvoke(new Action(ForgetWiderRows), DispatcherPriority.ApplicationIdle);
        }

        double Own(GridViewColumn column) => _columns.TryGetValue(column, out var c) && !_user.ContainsKey(c.Key) ? c.AutomaticWidth
            : double.IsNaN(column.Width) ? column.ActualWidth : column.Width;

        // Rows that got narrower can leave WPF with the width they had: the list would scroll sideways to nothing. It lets go of
        // that width only when it is measured again after everything else is done.
        void ForgetWiderRows()
        {
            if (_scroll.ScrollableWidth > 0 && _scroll.Content is ItemsPresenter rows && VisualTreeHelper.GetChildrenCount(rows) > 0)
                (VisualTreeHelper.GetChild(rows, 0) as UIElement)?.InvalidateMeasure();
        }

        /// <summary>The scroll viewer a list's template puts its rows in.</summary>
        internal static ScrollViewer ScrollOf(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is ScrollViewer found || (found = ScrollOf(child)) != null) return found;
            }
            return null;
        }

        public void Detach()
        {
            _list.Loaded -= OnLoaded;
            _list.RemoveHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(OnDragStarted));
            _list.RemoveHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnDragCompleted));
            // (they stay known: a page that was let go of can still fill its list, once what it was reading is there)
            foreach (INotifyPropertyChanged column in _columns.Keys) column.PropertyChanged -= OnColumnChanged;
            _dragged = null;
        }

        /// <summary>Update automatic widths from the headings and a sample of up to 150 rows.</summary>
        /// <param name="sameList">The list is the one from before, but for rows that went or came: nothing in it gets narrower, so
        /// that what is clicked next stays where it is.</param>
        public void ContentChanged(bool sameList = false)
        {
            // (a list emptied by what is typed keeps its columns: the next letter may fill it again.  One that had no rows yet is
            // measured again, also while the page has its rows and the list is only about to get them)
            if ((Sorting == _list || _list.Items.Count == 0) && _measured) return;
            _measured = _list.Items.Count > 0;
            double ppd = VisualTreeHelper.GetDpi(_list).PixelsPerDip;
            var measured = new HashSet<string>(StringComparer.Ordinal);
            _fitting = true;
            try
            {
                foreach (var header in Wanted().ToList())
                {
                    if (!_columns.TryGetValue(header, out var c)) continue;
                    c.AutomaticWidth = Measure(header, c, ppd, measured, sameList ? c.Content : 0);
                    c.Empty = c.LeavesEmpty && !c.Texts().Any(text => !string.IsNullOrEmpty(text));
                    if (header == _dragged) continue;
                    double width = _user.TryGetValue(c.Key, out double saved) ? saved : c.AutomaticWidth;
                    if (Math.Abs(header.Width - width) > 0.5) header.Width = width;
                }
            }
            finally { _fitting = false; }
            FitFill();
        }

        static double Measure(GridViewColumn header, Column c, double ppd, HashSet<string> measured, double least = 0)
        {
            double heading = Heading(header, ppd), bare = Heading(header, ppd, arrow: false);
            if (c.Texts == null) return WithArrow(c, heading, bare, Math.Max(Room(c, ppd), Math.Ceiling(bare)));

            measured.Clear();
            double inset = c.Pad + (c.ExtraPad?.Invoke() ?? 0);
            // (a number is never cut: without its first digits it is another one)
            double max = GetRight(header) ? Math.Max(c.Max, 170) : c.Max;
            double widest = 0;
            int seen = 0;
            foreach (string text in c.Texts())
            {
                if (++seen > 160) break;
                if (string.IsNullOrEmpty(text) || !measured.Add(text)) continue;
                widest = Math.Max(widest, TextWidth(text, c.SemiBold ? Reading.Strong : Reading.Plain, 13, ppd));
                if (widest + inset >= max) break;
            }
            double content = widest > 0 ? Math.Min(max, widest + inset) : 0;
            return WithArrow(c, heading, bare, Math.Max(Math.Max(c.Min, least), Math.Ceiling(content)));
        }

        static double WithArrow(Column c, double heading, double bare, double content)
        {
            c.Content = content;
            double width = Math.Max(content, Math.Ceiling(heading));
            c.Arrow = width - Math.Max(content, Math.Ceiling(bare));
            return width;
        }

        static double Heading(GridViewColumn header, double ppd, bool arrow = true) => HeaderSort.Title(header) is string title && title.Length > 0
            ? TextWidth(arrow && (bool)header.GetValue(SortsProperty) ? title + HeaderSort.Down : title, Reading.Strong, 11.5, ppd) + 18 : 0;

        /// <summary>The rows to measure a column by, of so many: up to 150 from the first to the last, so that whatever a list is
        /// sorted by, what comes first in it has its room.</summary>
        internal static IEnumerable<int> Sample(int rows)
        {
            int taken = Math.Min(150, rows);
            return Enumerable.Range(0, taken).Select(i => taken < 2 ? i : (int)((long)i * (rows - 1) / (taken - 1)));
        }

        static double TextWidth(string text, Typeface face, double size, double ppd) =>
            new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, Brushes.White, null, Reading.Letters, ppd).Width;

        void SaveWidths()
        {
            if (_profile == null) ColumnFit.Save(_name, _user);
            else
            {
                _profile.Widths = ColumnFit.Write(_user);
                ChoiceMade?.Invoke();
            }
        }

        /// <summary>Forget all manual widths. The caller saves the settings and updates the content.</summary>
        public void ForgetWidths()
        {
            _user.Clear();
            if (_profile == null) Settings.Current.ColumnWidths.Remove(_name);
            else _profile.Widths = "";
        }

        static GridViewColumn DragColumn(RoutedEventArgs e) =>
            e.OriginalSource is Thumb thumb && thumb.TemplatedParent is GridViewColumnHeader header ? header.Column : null;

        void OnDragStarted(object sender, DragStartedEventArgs e)
        {
            var header = DragColumn(e);
            if (header == null || !_columns.ContainsKey(header)) return;
            _dragged = header;
            _startWidth = header.Width;
        }

        void OnDragCompleted(object sender, DragCompletedEventArgs e)
        {
            var header = DragColumn(e);
            if (header == null || header != _dragged) return;
            var c = _columns[header];
            if (e.Canceled)
            {
                _fitting = true;
                try { header.Width = _user.ContainsKey(c.Key) ? _startWidth : c.AutomaticWidth; }
                finally { _fitting = false; }
            }
            else if (header.Width != _startWidth) RememberWidth(c, header.Width);
            _dragged = null;
            FitFill();
        }

        void OnColumnChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_fitting || !(sender is GridViewColumn header) || !_columns.TryGetValue(header, out var c)) return;
            if (e.PropertyName == nameof(GridViewColumn.Header)) FitHeading(header, c);
            if (e.PropertyName != nameof(GridViewColumn.Width)) return;
            _fitting = true;
            try
            {
                if (double.IsNaN(header.Width))
                {
                    header.Width = c.AutomaticWidth;
                    if (_user.Remove(c.Key)) SaveWidths();
                }
                else
                {
                    header.Width = Math.Min(ColumnFit.MaximumWidth, Math.Max(ColumnFit.MinimumWidth, header.Width));
                    if (header != _dragged) RememberWidth(c, header.Width);
                }
            }
            finally { _fitting = false; }
            if (!_fills.Contains(header)) FitFill();
            else ReachBars();
        }

        /// <summary>A heading that says something else, longer, has its column grow with it.</summary>
        void FitHeading(GridViewColumn header, Column c) =>
            Widen(header, c, Math.Ceiling(Heading(header, VisualTreeHelper.GetDpi(_list).PixelsPerDip)));

        /// <summary>Rows were added that may need more room in this column. Nothing gets narrower: what is in view stays put.</summary>
        public void Widen(GridViewColumn header)
        {
            if (_columns.TryGetValue(header, out var c) && _order.Contains(header))
                Widen(header, c, Measure(header, c, VisualTreeHelper.GetDpi(_list).PixelsPerDip, new HashSet<string>(StringComparer.Ordinal)));
        }

        void Widen(GridViewColumn header, Column c, double width)
        {
            if (width <= c.AutomaticWidth) return;
            c.AutomaticWidth = width;
            if (header == _dragged || _user.ContainsKey(c.Key)) return;
            _fitting = true;
            try { header.Width = width; }
            finally { _fitting = false; }
            FitFill();
        }

        void RememberWidth(Column c, double width)
        {
            _user[c.Key] = width;
            SaveWidths();
        }
    }
}
