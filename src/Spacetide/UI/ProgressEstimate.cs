using System;
using System.Diagnostics;

namespace Spacetide.UI
{
    // The oldest reading still in the time window is the reference for both
    // speed and time left. Readings with the same time expire together. Keep
    // only their first, even if the clock stays still for a long pause.
    internal sealed class RecentSamples<T> where T : struct
    {
        internal struct Point
        {
            internal double Seconds;
            internal T Value;
        }

        Point[] _points = new Point[8];
        int _first, _count;
        internal double LastTime { get; private set; }

        internal void Clear() => _first = _count = 0;

        internal ref readonly Point Add(double seconds, T value, double window)
        {
            if (_count == 0 || seconds != LastTime)
            {
                LastTime = seconds;
                while (_count != 0 && seconds - _points[_first].Seconds > window)
                {
                    _first = (_first + 1) & (_points.Length - 1);
                    _count--;
                }
                if (_count == _points.Length) Grow();
                ref var point = ref _points[(_first + _count++) & (_points.Length - 1)];
                point.Seconds = seconds;
                point.Value = value;
            }
            return ref _points[_first];
        }

        void Grow()
        {
            var more = new Point[2 * _count];
            Array.Copy(_points, _first, more, 0, _count - _first);
            Array.Copy(_points, 0, more, _count - _first, _first);
            _first = 0;
            _points = more;
        }
    }

    // UI samples only. A changed total, new phase or pause invalidates the previous rate.
    internal sealed class ProgressEstimate
    {
        double _start = -1, _last, _at, _advanced;
        string _phase;
        // With a window: the time left from the rate of those last seconds only, not of all the run so far, so that
        // it follows a change of speed (a transfer that has the drive to itself again) within moments.
        readonly double _window;
        readonly RecentSamples<double> _recent;

        internal ProgressEstimate(double window = 0)
        {
            _window = window;
            if (window > 0) _recent = new RecentSamples<double>();
        }

        internal void Reset() => _start = -1;

        /// <summary>Whether a line already says how long is left ("about 5 min left", in the shown language too).</summary>
        internal static bool SaysTimeLeft(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (text.Contains(" left")) return true;
            string said = Words.Get("about {0} left");
            int at = said.IndexOf("{0}", StringComparison.Ordinal);
            if (at < 0) return false;
            string head = said.Substring(0, at).Trim(), tail = said.Substring(at + 3).Trim();
            string mark = tail.Length >= head.Length ? tail : head;
            return mark.Length > 0 && text.IndexOf(mark, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        internal string Update(double fraction, bool held = false, string phase = null) =>
            Sample(fraction, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, held, phase);

        internal string Sample(double fraction, double seconds, bool held = false, string phase = null)
        {
            if (held || !(fraction >= 0 && fraction < 1))
            {
                Reset();
                return "";
            }
            if (_start < 0 || _phase != phase || fraction < _last || seconds - _advanced > 8)
            {
                _phase = phase;
                _start = _last = fraction;
                _at = _advanced = seconds;
                _recent?.Clear();
                _recent?.Add(seconds, fraction, _window);
                return "";
            }
            if (fraction > _last) _advanced = seconds;
            _last = fraction;
            double from = _at, start = _start;
            if (_recent != null)
            {
                ref readonly var first = ref _recent.Add(seconds, fraction, _window);
                if (seconds - _at > _window) { from = first.Seconds; start = first.Value; }
            }
            double elapsed = seconds - from;
            if (elapsed < 1.5 || fraction <= start || seconds - _advanced > 4) return "";
            double left = elapsed * (1 - fraction) / (fraction - start);
            if (left < 1 || left > 86400 * 30) return "";
            string time = left < 60 ? $"{Math.Ceiling(left):0} s" : left < 3600 ? $"{Math.Ceiling(left / 60):0} min" :
                left < 86400 ? $"{left / 3600:0.#} h" : string.Format(Words.Get("{0} days"), (left / 86400).ToString("0.#"));
            return Words.Alone(string.Format(Words.Get("about {0} left"), time));
        }
    }
}
