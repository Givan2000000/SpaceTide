using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core.Recover;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A file, or the free space of a drive, as squares from its first byte to its last: as many as have room, each the same
    /// number of bytes.  Of a damaged file the squares of what is lost stand out; of a drive that is read, how far that is
    /// and where files were found.
    /// </summary>
    public sealed class SquareMap : FrameworkElement
    {
        const double Pitch = 17, Side = 16;
        const int LeastUnit = 512;

        [Flags]
        enum Cell : byte { Lost = 1, Zeros = 2, Found = 4 }

        long _total;
        Brush _ink;
        Recovery.DamageRange[] _damage;
        int _range = -1, _across, _count;
        double _read = -1;                      // how much of the drive was read; less than 0: a file is shown
        readonly HashSet<int> _found = new HashSet<int>();
        readonly List<double> _foundAt = new List<double>();
        Cell[] _cells = Array.Empty<Cell>();

        /// <summary>A damaged range was clicked.</summary>
        public event Action<int> Chosen;
        /// <summary>A square stands for another number of bytes now (<see cref="Unit"/>).</summary>
        public event Action UnitChanged;

        internal long Unit { get; private set; }

        /// <summary>What stands around a byte of the file, for a tip where the pointer rests; null: no tips.</summary>
        internal Func<long, string> WordsAt;
        readonly PartTip _tip;

        public SquareMap()
        {
            _tip = new PartTip(this, i => i >= _count ? null : (_cells[i] & Cell.Lost) != 0 ? Words.Alone(Words.Get("missing")) : WordsAt?.Invoke(i * Unit));
            FlowDirection = FlowDirection.LeftToRight;
            SnapsToDevicePixels = true;
        }

        internal void ShowDamage(long bytes, Recovery.DamageRange[] damage, Brush ink)
        {
            (_total, _damage, _ink, _range, _read) = (bytes, damage, ink, -1, -1);
            _tip.PointAt(-1);   // (its words were of another file)
            Divide(ActualWidth, ActualHeight);
            InvalidateMeasure();
            InvalidateVisual();
        }

        internal void SelectRange(int range)
        {
            _range = range;
            InvalidateVisual();
        }

        internal void ShowSpace(long bytes)
        {
            (_total, _damage, _read) = (bytes, null, 0);
            _foundAt.Clear();
            Divide(ActualWidth, ActualHeight);
            InvalidateVisual();
        }

        /// <summary>How far the drive is read, as a share of it.</summary>
        internal void Read(double share)
        {
            _read = Math.Max(0, Math.Min(1, share));
            InvalidateVisual();
        }

        /// <summary>A file was found, at a share of the drive.</summary>
        internal void Mark(double at)
        {
            _foundAt.Add(Math.Max(0, Math.Min(0.999999, at)));
            if (_count > 0) _found.Add((int)(_foundAt[_foundAt.Count - 1] * _count));
        }

        protected override Size MeasureOverride(Size room)
        {
            double width = double.IsInfinity(room.Width) ? 37 * Pitch : room.Width;
            if (!double.IsInfinity(room.Height)) return new Size(width, room.Height);
            int across = Math.Max(1, (int)((width + 1) / Pitch));
            long most = (_total + LeastUnit - 1) / LeastUnit;
            return new Size(width, Math.Max(1, Math.Min(5, (most + across - 1) / across)) * Pitch);
        }

        protected override Size ArrangeOverride(Size size)
        {
            Divide(size.Width, size.Height);
            return size;
        }

        void Divide(double width, double height)
        {
            _across = Math.Max(1, (int)((width + 1) / Pitch));
            int places = _across * Math.Max(1, (int)((height + 1) / Pitch));
            long unit = _total <= 0 ? 0 : Math.Max(_read < 0 ? LeastUnit : 1, (_total + places - 1) / places);
            _count = unit == 0 ? 0 : (int)Math.Min(places, (_total + unit - 1) / unit);
            _cells = new Cell[_count];
            foreach (var part in _damage ?? Array.Empty<Recovery.DamageRange>())
                for (long i = Math.Max(0, part.Start / unit); i < _count && i * unit < part.End; i++) _cells[i] |= part.Unavailable ? Cell.Lost : Cell.Zeros;
            _found.Clear();
            foreach (double at in _foundAt) _found.Add((int)(at * _count));
            if (unit == Unit) return;
            Unit = unit;
            // (told once the layout is done: what it says stands beside the map)
            Dispatcher.BeginInvoke(new Action(() => UnitChanged?.Invoke()));
        }

        Rect Box(long i) => new Rect(i % _across * Pitch, i / _across * Pitch, Side, Side);

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            Brush lost = Theme.Live("RecoverLost"), track = Theme.Track, read = Theme.Live("AccentSoft"), now = Theme.Live("RecoverDone"), found = Theme.Live("Text");
            int at = _read < 0 ? 0 : (int)(_read * _count);
            for (int i = 0; i < _count; i++)
            {
                var box = Box(i);
                if (_read >= 0)
                {
                    dc.DrawRectangle(_found.Contains(i) ? found : i < at ? read : i == at && _read > 0 ? now : track, null, box);
                    continue;
                }
                bool whole = (_cells[i] & Cell.Lost) != 0;
                dc.DrawRectangle(whole ? lost : _ink ?? track, null, box);
                if (!whole && (_cells[i] & Cell.Zeros) != 0) dc.DrawRectangle(lost, null, new Rect(box.X, box.Y + Side / 2, Side, Side / 2));
            }
            if (_damage == null || _damage.Length < 2 || _range < 0 || _range >= _damage.Length || Unit == 0) return;
            // the chosen part, with a line around it in each row it goes through
            long first = Math.Min(_count - 1, _damage[_range].Start / Unit), last = Math.Min(_count - 1, (_damage[_range].End - 1) / Unit);
            var pen = new Pen(Theme.Live("PickEdge"), 2);
            for (long row = first / _across; row <= last / _across; row++)
            {
                double from = Math.Max(first, row * _across) % _across * Pitch, to = Math.Min(last, row * _across + _across - 1) % _across * Pitch + Side;
                dc.DrawRectangle(null, pen, new Rect(from - 1, row * Pitch - 1, to - from + 2, Side + 2));
            }
        }

        int SquareAt(Point point)
        {
            int column = (int)(point.X / Pitch), i = (int)(point.Y / Pitch) * _across + column;
            return _damage == null || column >= _across || i < 0 || i >= _count ? -1 : i;
        }

        int RangeAt(Point point)
        {
            int i = SquareAt(point);
            if (i < 0 || _cells[i] == 0) return -1;
            return Array.FindIndex(_damage, part => part.Start < (i + 1L) * Unit && part.End > i * Unit);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = _damage?.Length > 1 && RangeAt(e.GetPosition(this)) >= 0 ? Cursors.Hand : null;
            _tip.PointAt(WordsAt == null ? -1 : SquareAt(e.GetPosition(this)));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            int range = RangeAt(e.GetPosition(this));
            if (range >= 0) Chosen?.Invoke(range);
        }
    }
}
