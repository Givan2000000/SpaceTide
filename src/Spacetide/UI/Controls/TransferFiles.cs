using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The activity of a running transfer, shown when asked for (Show activity), as the Explorer paste helper's window shows
    /// it (NativePaste\FileList.h): at its top the full paths, what was picked, where from and where it goes; the speed so
    /// far as a graph and, under it, the files - those done, the ones being copied, the next ones, and those that failed or
    /// were skipped. Skip this file, which the window shows in line with the file being copied, is for the one picked in
    /// the list, or else for that one; the row under the mouse has a Skip of its own. Only the rows in view are drawn, each
    /// read from the plan's arrays (<see cref="TransferRows"/>): a million files cost it no more than ten do.
    /// </summary>
    internal sealed class TransferFiles : StackPanel
    {
        internal const int Rows = 6;
        const double RowHeight = 28, HeadHeight = 32, Side = 20;

        readonly SpeedGraph _graph;
        /// <summary>What was picked, where from and where it goes, in full.</summary>
        internal readonly TextBlock Paths = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(Side, 9, Side, 14) };
        readonly FileRows _list;
        readonly ScrollBar _scroll = new ScrollBar { Orientation = Orientation.Vertical, SmallChange = 1, Width = 12, Margin = new Thickness(0, 2, 1, 2) };
        internal readonly Button Skip = new Button { Visibility = Visibility.Collapsed, Height = 28, Margin = new Thickness(14, -6, -8, -6) };
        readonly float[] _points = new float[TransferSpeed.Values];
        TransferRows _rows;
        TransferSpeed _speed;
        string[] _said = new string[TransferRows.States];
        int _current = -1, _graphView = -1;
        /// <summary>False once the transfer is stopping: nothing is skipped then.</summary>
        internal bool Running = true;
        /// <summary>The transfer is done: its graph shows all of it, and nothing is left to skip.</summary>
        internal bool Done;

        public TransferFiles()
        {
            _list = new FileRows(this);
            Skip.Content = Words.Get("Skip this file");
            Skip.SetResourceReference(StyleProperty, "StatusCommand");
            IsVisibleChanged += (s, e) => ShowSkip();
            Skip.Click += (s, e) => SkipPicked();
            _scroll.ValueChanged += (s, e) =>
            {
                int top = (int)Math.Round(e.NewValue);
                if (top == _list.Top) return;
                _list.Top = top;
                _list.Touch();
                _list.InvalidateVisual();
            };
            var rows = new Grid { ClipToBounds = true };
            rows.Children.Add(_list);
            _scroll.HorizontalAlignment = Reading.FromRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            rows.Children.Add(_scroll);
            Paths.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            Children.Add(Paths);
            Children.Add(_graph = new SpeedGraph(this));
            Children.Add(rows);
            Skip.IsEnabled = false;
        }

#if TESTS
        internal Rect NameBoundsForTest(string name, double width)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open()) _list.DrawName(dc, name, Brushes.Black, false, 16, 0, RowHeight / 2, width);
            var box = group.Bounds;
            if (Reading.FromRight) box.X = _list.ActualWidth - box.Right;
            return box;
        }
#endif
        internal int Count => _rows?.Count ?? 0;
        internal bool Shows(TransferRows rows) => _rows == rows;
        internal int Current => _current;
        internal int Picked => _list.Selected;
        internal int Top => _list.Top;
        internal string State(int row) => _rows == null || row < 0 || row >= _rows.Count ? "" : _said[_rows.State(row)];

        /// <summary>The transfer whose files these are, its speed so far, and whether it moves them.</summary>
        internal void Show(TransferRows rows, TransferSpeed speed, bool move)
        {
            _rows = rows;
            _speed = speed;
            _graphView = -1;
            _said = new[] { Words.Get("Waiting"), Words.Get(move ? "Moving" : "Copying"), Words.Get("Done"), Words.Get("Failed"), Words.Get("Skipped"),
                Words.Get("Verifying"), Words.Get("Verified") };
            _stateWidth = 0;
            _current = -1;
            Running = true;
            Done = false;
            ShowSkip();
            _list.InvalidateMeasure();
            _list.Reset();
            int range = Math.Max(0, Count - Rows);
            _scroll.Minimum = 0;
            _scroll.Maximum = range;
            _scroll.ViewportSize = Rows;
            _scroll.LargeChange = Rows;
            _scroll.Value = 0;
            _scroll.Visibility = range > 0 ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
        }

        /// <summary>One sample for the file under the heading and, if visible, the list and graph.</summary>
        internal string Refresh()
        {
            if (_rows == null) return null;
            bool visible = IsVisible;
            _rows.Look(visible);
            _current = _rows.Current();
            if (!visible) return _rows.CurrentName;
            int n = _speed?.ReadChanges(_points, Done, ref _graphView) ?? 0;
            if (n >= 0) _graph.Show(_points, n, _speed);
            _list.Refresh(_current);
            Enable();
            return _rows.CurrentName;
        }

        /// <summary>The transfer is done: the list stays as it ended, the graph shows all of it, and nothing is skipped.</summary>
        internal void Finish()
        {
            Done = true;
            Running = false;
            ShowSkip();
            Refresh();
        }

        void ShowSkip() => Skip.Visibility = IsVisible && !Done ? Visibility.Visible : Visibility.Collapsed;

        internal void ScrollTo(int top)
        {
            top = Math.Max(0, Math.Min(Count - Rows, top));
            if (top < 0) top = 0;
            _list.Top = top;
            if (_scroll.Value != top) _scroll.Value = top;
            _list.InvalidateVisual();
        }

        bool Skippable(int row)
        {
            if (_rows == null || row < 0 || row >= _rows.Count) return false;
            int state = _rows.State(row);
            return state == TransferRows.Waiting || state == TransferRows.Copying;
        }

        // The button skips the row picked in the list, or else the file being copied: it is there when one of them can be.
        internal void Enable()
        {
            int row = _list.Selected;
            Skip.IsEnabled = Running && (row >= 0 ? Skippable(row) : _current >= 0 && Skippable(_current));
        }

        internal void Pick(int row) => _list.Pick(row);

        /// <summary>No row picked: the list follows the copy again, and Skip this file is for the file being copied.</summary>
        internal void Unpick()
        {
            _list.Reset(keepPlace: true);
            _list.InvalidateVisual();
            Enable();
        }

        /// <summary>Skip this file: the one picked in the list, or else the one being copied.</summary>
        internal bool SkipPicked()
        {
            if (_rows == null || !Running) return false;
            int row = _list.Selected;
            return SkipRow(row >= 0 ? row : _current);
        }

        bool SkipRow(int row)
        {
            bool skipped = _rows.Skip(row);
            if (skipped && _list.Selected >= 0) _list.Reset(keepPlace: true);
            _list.InvalidateVisual();
            Enable();
            return skipped;
        }

        // A row's text for a screen reader: its name, where it goes, its size and what became of it.
        internal string Describe(int row)
        {
            if (_rows == null || !_rows.Describe(row, out string name, out string where, out long size)) return "";
            return name + (where.Length > 0 ? ", " + where : "") + ", " + Format.Bytes(size) + ", " + State(row);
        }

        /// <summary>The most room the states' column takes from the names, for the languages whose words are longer.</summary>
        internal const double WidestState = 150;
        const double UsualState = 106;
        double _stateWidth, _skipWidth;
        (double Size, double Dpi, Typeface Face, TextFormattingMode Letters) _measured;

        /// <summary>How wide a state's word is in the list.</summary>
        internal static double WidthOf(Visual on, string word, double size) => Text(on, word, Brushes.Black, false, size).Width;

        // As wide as its longest word, as in the helper's list.
        double StateWidth(Visual on, double size)
        {
            if (_said == null) return UsualState;
            var font = (size, VisualTreeHelper.GetDpi(on).PixelsPerDip, Reading.Plain, Reading.Letters);
            if (_stateWidth == 0 || _measured != font)
            {
                _measured = font;
                _stateWidth = Math.Min(WidestState, Math.Max(UsualState, Math.Ceiling(_said.Max(word => WidthOf(on, word, size)))));
                _skipWidth = 0;
            }
            return _stateWidth;
        }


        static FormattedText Text(Visual on, string s, Brush brush, bool semi, double size, double width = 0, bool path = false)
        {
            var text = Reading.Drawn(s ?? "", semi ? Reading.Strong : Reading.Plain, size, brush, VisualTreeHelper.GetDpi(on).PixelsPerDip, path: path);
            text.MaxLineCount = 1;
            text.Trimming = TextTrimming.CharacterEllipsis;
            if (width > 0) text.MaxTextWidth = Math.Max(1, width);
            return text;
        }

        static Brush Res(FrameworkElement on, string key) => on.TryFindResource(key) as Brush ?? Brushes.Gray;

        /// <summary>The rows in view, drawn from the plan as they are needed.</summary>
        sealed class FileRows : FrameworkElement
        {
            readonly TransferFiles _owner;
            internal int Top, Selected = -1;
            // the row under the mouse, and whether the mouse is on its Skip
            int _over = -1;
            bool _onSkip;
            readonly int[] _states = new int[Rows];
            int _lastTop = -1, _touched, _followed;
            bool _running;

            internal FileRows(TransferFiles owner)
            {
                _owner = owner;
                Focusable = true;
                FocusVisualStyle = null;
                FlowDirection = FlowDirection.LeftToRight;
                AutomationProperties.SetName(this, Words.Get("Files"));
                AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
            }

            internal void Touch() => _touched = Environment.TickCount;

            internal void Reset(bool keepPlace = false)
            {
                Selected = -1;
                _touched = _followed = 0;
                _lastTop = -1;
                if (!keepPlace) Top = 0;
                AutomationProperties.SetName(this, Words.Get("Files"));
            }

            // Only move when the active file leaves the page. Give the user time to read it, even when different
            // workers take the lead on successive ticks (as in NativePaste\FileList.h).
            void Follow(int current)
            {
                if (current < 0 || (current >= Top && current - Top < Rows) || Selected >= 0 || IsMouseOver ||
                    _owner._scroll.IsMouseOver || _owner._scroll.IsMouseCaptureWithin) return;
                int now = Environment.TickCount;
                if ((_touched != 0 && unchecked((uint)(now - _touched)) < 4000) ||
                    (_followed != 0 && unchecked((uint)(now - _followed)) < 600)) return;
                _followed = now;
                _owner.ScrollTo(current - 2);
            }

            internal void Refresh(int current)
            {
                Follow(current);
                bool changed = _lastTop != Top || _running != _owner.Running;
                _lastTop = Top;
                _running = _owner.Running;
                for (int k = 0; k < Rows && k < _owner.Count - Top; k++)
                {
                    int state = _owner._rows.State(Top + k);
                    if (_states[k] != state) changed = true;
                    _states[k] = state;
                }
                if (!changed) return;
                if (IsMouseOver) Point(Mouse.GetPosition(this));
                InvalidateVisual();
            }

            internal void Pick(int row)
            {
                int count = _owner.Count;
                if (count == 0) return;
                row = Math.Max(0, Math.Min(count - 1, row));
                Selected = row;
                if (row < Top) _owner.ScrollTo(row);
                else if (row >= Top + Rows) _owner.ScrollTo(row - Rows + 1);
                // (a screen reader says the picked file: its name, where it goes, its size and what became of it)
                AutomationProperties.SetName(this, _owner.Describe(row));
                UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                InvalidateVisual();
                _owner.Enable();
            }

            protected override Size MeasureOverride(Size available) =>
                new Size(double.IsInfinity(available.Width) ? 400 : available.Width,
                    Math.Max(1, Math.Min(_owner.Count, Rows)) * RowHeight);

            // Where a row's size ends and its state begins: the last is as wide as the longest of the words, in every language.
            double StateLeft => ActualWidth - Side - StateRoom;
            double StateRoom => _owner.StateWidth(this, (double)GetValue(TextElement.FontSizeProperty));
            double SizeRight => StateLeft - 16;

            FormattedText SkipWord(Brush brush) =>
                Text(this, Words.Get("Skip"), brush, false, (double)GetValue(TextElement.FontSizeProperty), StateRoom);

            void Point(Point at)
            {
                int row = at.Y >= 0 ? Top + (int)(at.Y / RowHeight) : -1;
                if (row >= _owner.Count) row = -1;
                bool skip = false;
                if (row >= 0 && _owner.Running)
                {
                    double start = StateLeft;
                    if (_owner._skipWidth == 0) _owner._skipWidth = SkipWord(Brushes.Black).Width;
                    double width = _owner._skipWidth, left = Left(start, width);
                    skip = at.X >= left - 8 && at.X < left + width + 8 && _owner.Skippable(row);
                }
                if (row == _over && skip == _onSkip) return;
                _over = row;
                _onSkip = skip;
                Cursor = skip ? Cursors.Hand : null;
                InvalidateVisual();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                Point(e.GetPosition(this));
            }

            protected override void OnMouseLeave(MouseEventArgs e)
            {
                base.OnMouseLeave(e);
                Point(new Point(-1, -1));
            }

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                Point(e.GetPosition(this));
                e.Handled = true;
                if (_onSkip)
                {
                    _owner.SkipRow(_over);
                    Point(e.GetPosition(this));
                    return;
                }
                Focus();
                Touch();
                if (_over >= 0) Pick(_over);
            }

            protected override void OnMouseWheel(MouseWheelEventArgs e)
            {
                Touch();
                _owner.ScrollTo(Top - e.Delta / 40);
                Point(e.GetPosition(this));
                e.Handled = true;
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                int from = Selected >= 0 ? Selected : _owner.Current >= Top && _owner.Current - Top < Rows ? _owner.Current : Top;
                int to = e.Key switch
                {
                    Key.Up => from - 1, Key.Down => Selected < 0 ? from : from + 1,
                    Key.PageUp => from - Rows, Key.PageDown => from + Rows,
                    Key.Home => 0, Key.End => _owner.Count - 1, _ => int.MinValue
                };
                if (to != int.MinValue)
                {
                    Touch();
                    Pick(to);
                    e.Handled = true;
                }
                else if (e.Key == Key.Delete)
                {
                    _owner.SkipPicked();
                    e.Handled = true;
                }
            }

            protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
            protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

            protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

            sealed class Peer : FrameworkElementAutomationPeer
            {
                internal Peer(FileRows owner) : base(owner) { }
                protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
                protected override string GetClassNameCore() => "TransferFiles";
            }

            // A row begins at the right on a page read from there: its places are then counted from the right.
            double Left(double x, double width) => Reading.FromRight ? ActualWidth - x - width : x;

            protected override void OnRender(DrawingContext dc)
            {
                double w = ActualWidth;
                var rows = _owner._rows;
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));   // takes the mouse everywhere
                if (rows == null || w <= 0) return;
                Brush ink = Res(this, "Text"), soft = Res(this, "Text2"), muted = Res(this, "Muted"), accent = Res(this, "Accent"),
                      warning = Res(this, "Warning"), success = Res(this, "Success"), field = Res(this, "CardBg"),
                      picked = Res(this, "SelectionBg"), onPick = Res(this, "OnPick"), onPickSoft = Res(this, "OnPickSoft");
                double size = (double)GetValue(TextElement.FontSizeProperty);
                for (int k = 0; k < Rows; k++)
                {
                    int row = Top + k;
                    if (row >= rows.Count) break;
                    if (!rows.Describe(row, out string name, out string where, out long bytes)) continue;
                    int state = rows.State(row);
                    var box = new Rect(0, k * RowHeight, w, RowHeight);
                    bool chosen = row == Selected, over = row == _over, busy = state == TransferRows.Copying || state == TransferRows.Verifying;
                    Brush In(Brush own, Brush onChosen) => chosen ? onChosen : own;
                    if (chosen) dc.DrawRectangle(picked, null, box);
                    else if (over) dc.DrawRectangle(Res(this, "HoverOverlay"), null, box);
                    if (chosen && IsKeyboardFocused)
                        dc.DrawRectangle(null, new Pen(accent, 1), new Rect(box.X + 0.5, box.Y + 0.5, box.Width - 1, box.Height - 1));
                    Brush tone = In(busy ? accent : state == TransferRows.Failed ? warning :
                        state == TransferRows.Done || state == TransferRows.Verified ? success : muted, onPick);
                    double middle = box.Y + RowHeight / 2;
                    // (waiting files have no sign: the list stays quiet below the file being copied)
                    if (state != TransferRows.Waiting) Sign(dc, state, tone, chosen ? picked : field, new Point(Left(Side + 7, 0), middle));
                    if (over && _owner.Running && _owner.Skippable(row))
                    {
                        // (a word that can be clicked: a plate under it once the mouse is on it, as under the app's commands)
                        var skip = SkipWord(In(ink, onPick));
                        double from = Left(StateLeft, skip.Width);
                        if (_onSkip) dc.DrawRoundedRectangle(Res(this, "PressOverlay"), null, new Rect(from - 8, box.Y + 2, skip.Width + 16, RowHeight - 4), 7, 7);
                        dc.Write(skip, new Point(from, middle - skip.Height / 2));
                    }
                    else
                    {
                        var word = Text(this, _owner._said[state], busy || state == TransferRows.Failed ? In(ink, onPick) : tone, false, size, StateRoom);
                        dc.Write(word, new Point(Left(StateLeft, word.Width), middle - word.Height / 2));
                    }
                    var amount = Text(this, Format.Bytes(bytes), In(busy ? ink : soft, onPick), false, size, 76);
                    dc.Write(amount, new Point(Left(SizeRight - amount.Width, amount.Width), middle - amount.Height / 2));
                    double left = Side + 22, end = SizeRight - 76 - 12;
                    bool folder = where.Length > 0;
                    double split = folder ? left + (end - left) * 0.62 : end;
                    if (folder) DrawWhere(dc, where, In(muted, onPickSoft), size, split + 12, middle, end - split - 12);
                    DrawName(dc, name, In(state == TransferRows.Waiting ? soft : ink, onPick),
                        busy, size, left, middle, split - left);
                }
            }

            // A file name cut in its middle, its ending kept (as the helper's list cuts it).
            internal void DrawName(DrawingContext dc, string name, Brush brush, bool semi, double size, double x, double middle, double width)
            {
                if (width < 1) return;
                int dot = name.LastIndexOf('.');
                bool keepEnding = dot > 0 && name.Length - dot <= 12;
                var whole = Text(this, name, brush, semi, size, keepEnding ? 0 : width);
                var ending = keepEnding && whole.Width > width ? Text(this, name.Substring(dot), brush, semi, size) : null;
                // A nonpositive text width means unbounded. Leave room for at least the stem's ellipsis.
                if (ending == null || ending.Width + size > width)
                {
                    if (ending != null)
                    {
                        whole.MaxTextWidth = width;
                        dc.PushClip(new RectangleGeometry(new Rect(Left(x, width), middle - RowHeight / 2, width, RowHeight)));
                    }
                    dc.Write(whole, new Point(Left(x, whole.Width), middle - whole.Height / 2));
                    if (ending != null) dc.Pop();
                    return;
                }
                var stem = Text(this, name.Substring(0, dot), brush, semi, size, width - ending.Width);
                double left = Left(x, stem.Width + ending.Width);
                bool turned = stem.FlowDirection == FlowDirection.RightToLeft;   // an Arabic name ends at the left
                if (turned) ending = Text(this, "\u200F" + name.Substring(dot), brush, semi, size);
                dc.Write(stem, new Point(turned ? left + ending.Width : left, middle - stem.Height / 2));
                dc.Write(ending, new Point(turned ? left : left + stem.Width, middle - ending.Height / 2));
            }

            // The folder under the destination, its last part kept when the whole does not fit.
            void DrawWhere(DrawingContext dc, string where, Brush brush, double size, double x, double middle, double width)
            {
                if (width < 1) return;
                int slash = where.LastIndexOf('\\');
                var text = Text(this, where, brush, false, size, slash > 0 ? 0 : width, path: true);
                if (slash > 0 && text.Width > width) text = Text(this, "…\\" + where.Substring(slash + 1), brush, false, size, width, path: true);
                dc.Write(text, new Point(Left(x, text.Width), middle - text.Height / 2));
            }

            // The sign of a row, as the helper draws it: a start mark for the file being copied or checked, a tick when
            // done, a tick cut out of a disc once checked, a cross when it failed, a dash when skipped. under: the row's
            // ground, which the checked tick is cut in.
            static void Sign(DrawingContext dc, int state, Brush brush, Brush under, Point c)
            {
                if (state == TransferRows.Verified)
                {
                    dc.DrawEllipse(brush, null, c, 6.5, 6.5);
                    var tick = new StreamGeometry();
                    using (var t = tick.Open())
                    {
                        t.BeginFigure(new Point(c.X - 3, c.Y), false, false);
                        t.LineTo(new Point(c.X - 1, c.Y + 2), true, true);
                        t.LineTo(new Point(c.X + 3, c.Y - 2.5), true, true);
                    }
                    tick.Freeze();
                    dc.DrawGeometry(null, new Pen(under, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, tick);
                    return;
                }
                bool busy = state == TransferRows.Copying || state == TransferRows.Verifying;
                var geometry = new StreamGeometry();
                using (var g = geometry.Open())
                {
                    if (busy)
                    {
                        g.BeginFigure(new Point(c.X - 3, c.Y - 4.5), true, true);
                        g.LineTo(new Point(c.X + 4.5, c.Y), true, true);
                        g.LineTo(new Point(c.X - 3, c.Y + 4.5), true, true);
                    }
                    else if (state == TransferRows.Done)
                    {
                        g.BeginFigure(new Point(c.X - 4.5, c.Y), false, false);
                        g.LineTo(new Point(c.X - 1.5, c.Y + 3), true, true);
                        g.LineTo(new Point(c.X + 4, c.Y - 3), true, true);
                    }
                    else if (state == TransferRows.Failed)
                    {
                        g.BeginFigure(new Point(c.X - 4, c.Y - 4), false, false);
                        g.LineTo(new Point(c.X + 4, c.Y + 4), true, true);
                        g.BeginFigure(new Point(c.X + 4, c.Y - 4), false, false);
                        g.LineTo(new Point(c.X - 4, c.Y + 4), true, true);
                    }
                    else
                    {
                        g.BeginFigure(new Point(c.X - 4, c.Y), false, false);
                        g.LineTo(new Point(c.X + 4, c.Y), true, true);
                    }
                }
                geometry.Freeze();
                var pen = new Pen(brush, busy || state == TransferRows.Failed ? 1.5 : 2)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(busy ? brush : null, pen, geometry);
            }
        }

        /// <summary>The speed while it copies over its last minute, now at the right edge, and once it is done over all of
        /// it (see <see cref="TransferSpeed"/>): lines at a round speed above the highest in view and at its half, with their
        /// speeds beside them, as the helper draws it; under it the heads of the list's columns.</summary>
        sealed class SpeedGraph : FrameworkElement
        {
            float[] _points = new float[0];
            int _count, _lines, _marks;
            readonly string[] _speeds = new string[9];
            readonly float[] _markAt = new float[8];
            readonly string[] _times = new string[8];

            readonly TransferFiles _owner;

            internal SpeedGraph(TransferFiles owner)
            {
                _owner = owner;
                Height = 114 + HeadHeight;
                FlowDirection = FlowDirection.LeftToRight;
            }

            /// <summary>The points read last, and the scale they were read with (see TransferSpeed).</summary>
            internal void Show(float[] points, int count, TransferSpeed speed)
            {
                _points = points;
                _count = Math.Max(0, Math.Min(count, points.Length / 2));
                _lines = speed == null ? 0 : Math.Min(speed.Lines, _speeds.Length - 1);
                for (int i = 0; i <= _lines; i++) _speeds[i] = speed?.LineText(i) ?? "";
                _marks = speed?.Marks(_markAt, _times) ?? 0;
                InvalidateVisual();
            }

            // A chart, as the helper's window draws it: lines across at round speeds, said at the left, the base at 0, and
            // round times of copying marked along the bottom, with quiet lines up from them.
            protected override void OnRender(DrawingContext dc)
            {
                double w = ActualWidth, h = ActualHeight;
                if (w <= 0 || h <= 0) return;
                Brush line = Res(this, "Line"), accent = Res(this, "Accent"), muted = Res(this, "Muted");
                double foot = h - HeadHeight, normal = (double)GetValue(TextElement.FontSizeProperty);
                dc.DrawRectangle(Res(this, "Bg"), null, new Rect(0, 0, w, foot));
                Brush section = Res(this, "SectionLine"), soft = Res(this, "Text2");
                foreach (double y in new[] { 0, foot, h - Pane.Line }) dc.DrawRectangle(section, null, new Rect(0, y, w, Pane.Line));
                void Head(string word, double x, bool ends = false)
                {
                    var text = Text(this, Words.Get(word), soft, false, normal, 106);
                    if (ends) x -= text.Width;
                    if (Reading.FromRight) x = w - x - text.Width;
                    dc.Write(text, new Point(x, foot + (HeadHeight - text.Height) / 2));
                }
                Head("Name", Side + 22);
                double state = w - Side - _owner.StateWidth(this, normal);
                Head("Size", state - 16, ends: true);
                Head("Status", state);
                // (the scale a little smaller than the text around it, as in the helper's window)
                double size = normal - 2;
                var speeds = new FormattedText[_lines + 1];
                double labels = 0;
                for (int i = 0; i <= _lines; i++)
                {
                    speeds[i] = Text(this, _speeds[i], muted, false, size, w / 3);
                    labels = Math.Max(labels, speeds[i].Width);
                }
                double text = Text(this, "0:00", muted, false, size).Height;
                var plot = new Rect(Side + (labels > 0 ? Math.Ceiling(labels) + 8 : 0), Math.Round(10 + text / 2), 0, 0);
                plot.Width = Math.Max(0, w - Side - plot.Left);
                plot.Height = Math.Max(0, Math.Round(foot - 8 - text - 4 - plot.Top));
                if (plot.Width <= 0 || plot.Height <= 1) return;
                double Across(int i) => plot.Bottom - 1 - Math.Round((plot.Height - 1) * i / Math.Max(1, _lines));
                double Up(int k) => plot.Left + Math.Round(Math.Max(0, Math.Min(plot.Width - 1, plot.Width * _markAt[k])));
                var grid = line.CloneCurrentValue();
                grid.Opacity = 0.55;
                for (int i = 1; i <= _lines; i++) dc.DrawRectangle(grid, null, new Rect(plot.Left, Across(i), plot.Width, 1));
                for (int k = 0; k < _marks; k++) dc.DrawRectangle(grid, null, new Rect(Up(k), plot.Top, 1, plot.Height));
                dc.DrawRectangle(line, null, new Rect(plot.Left, plot.Bottom - 1, plot.Width, 1));
                for (int i = 0; i <= _lines; i++)
                    dc.Write(speeds[i], new Point(plot.Left - 8 - speeds[i].Width, Across(i) + 0.5 - speeds[i].Height / 2));
                for (int k = 0; k < _marks; k++)
                {
                    var time = Text(this, _times[k], muted, false, size);
                    double left = Math.Max(plot.Left, Math.Min(plot.Right - time.Width, Up(k) + 0.5 - time.Width / 2));
                    dc.Write(time, new Point(left, plot.Bottom + 4));
                }
                if (_count == 0 || _lines == 0) return;
                double X(int i) => i >= _count ? plot.Right : plot.Left + plot.Width * Math.Max(0, Math.Min(1, _points[2 * i]));
                double Y(int i) => plot.Bottom - 1 - (plot.Height - 1) * Math.Max(0, Math.Min(1, _points[2 * i + 1]));
                var area = new StreamGeometry();
                var edge = new StreamGeometry();
                using (var a = area.Open())
                using (var e = edge.Open())
                {
                    a.BeginFigure(new Point(plot.Left, plot.Bottom), true, true);
                    e.BeginFigure(new Point(X(0), Y(0)), false, false);
                    for (int i = 0; i < _count; i++)
                    {
                        a.LineTo(new Point(X(i), Y(i)), false, false);
                        a.LineTo(new Point(X(i + 1), Y(i)), false, false);
                        if (i > 0) e.LineTo(new Point(X(i), Y(i)), true, true);
                        e.LineTo(new Point(X(i + 1), Y(i)), true, true);
                    }
                    a.LineTo(new Point(plot.Right, plot.Bottom), false, false);
                }
                area.Freeze();
                edge.Freeze();
                var fill = new SolidColorBrush(accent is SolidColorBrush s ? s.Color : Colors.Teal) { Opacity = 0.27 };
                dc.PushClip(new RectangleGeometry(plot));
                dc.DrawGeometry(fill, null, area);
                dc.DrawGeometry(null, new Pen(accent, 1.5) { LineJoin = PenLineJoin.Round }, edge);
                dc.Pop();
            }
        }
    }
}
