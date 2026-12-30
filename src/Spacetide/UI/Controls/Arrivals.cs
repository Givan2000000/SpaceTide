using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The foot of a list while files are copied or moved into it: what runs comes up there with the paste or the drop, as a check of a drive
    /// has it.  Of several the one begun last is seen; the others are under Tasks.
    /// </summary>
    public sealed class Arrivals : Grid
    {
        WorkStrip _leaving;

        public Arrivals() => ClipToBounds = true;

        protected override Size MeasureOverride(Size room)
        {
            if (Children.Count > 0) ((WorkStrip)Children[Children.Count - 1]).Fit(room);
            return base.MeasureOverride(room);
        }

        internal void Add(WorkStrip strip)
        {
            Settle();
            foreach (UIElement other in Children) other.Visibility = Visibility.Collapsed;
            Children.Add(strip);
            if (Children.Count > 1) return;
            if (Settings.Current.GlideTime > 0 && IsVisible)
            {
                strip.Measure(new Size(ActualWidth, double.PositiveInfinity));
                Glide(0, strip.DesiredSize.Height, null);
            }
        }

        internal void Remove(WorkStrip strip)
        {
            if (Children.Count > 1)
            {
                strip.End();
                Children.Remove(strip);
                Children[Children.Count - 1].Visibility = Visibility.Visible;
                return;
            }
            _leaving = strip;
            Glide(ActualHeight, 0, () => { if (_leaving == strip) Settle(); });
        }

        // The one that glides away is gone: also when the next one comes before it is.
        void Settle()
        {
            if (_leaving == null) return;
            BeginAnimation(HeightProperty, null);
            _leaving.End();
            Children.Remove(_leaving);
            _leaving = null;
        }

        void Glide(double from, double to, Action then)
        {
            int time = Settings.Current.GlideTime;
            if (time == 0 || !IsVisible)
            {
                then?.Invoke();
                return;
            }
            var way = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(time)) { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = to > from ? EasingMode.EaseOut : EasingMode.EaseIn } };
            if (then != null) way.Completed += (s, e) => then();
            BeginAnimation(HeightProperty, way);
        }
    }

    /// <summary>One copy or move at the foot of the list it goes into, until it is disposed.</summary>
    internal sealed class Arrival : IDisposable
    {
        internal const int Least = 1600;   // (milliseconds: a copy that takes none is seen as well)

        readonly WorkStrip _strip = new WorkStrip();
        readonly Arrivals _at;
        readonly BusyCard _card;
        readonly int _since = Environment.TickCount;

        /// <summary>All of it is there.</summary>
        internal bool Whole;

        internal Arrival(Arrivals at, BusyCard card, string title)
        {
            (_at, _card) = (at, card);
            _strip.Begin(title, card.Stop, card.Pause, card.NoPause);
            at.Add(_strip);
            card.Changed += Report;
        }

        void Report()
        {
            if (_card.Stopping)
            {
                _strip.Stopping();
                return;
            }
            var (done, now) = _card.Detail;
            _strip.Report(now, _card.BusyPercent.Text.Length == 0 ? -1 : _card.BusyProgress.Value, done, _card.BusySpeed.Text);
        }

        public async void Dispose()
        {
            _card.Changed -= Report;
            int left = Least - unchecked(Environment.TickCount - _since);
            if (Whole && left > 0)
            {
                _strip.Finished();
                await Task.Delay(left);
            }
            _at.Remove(_strip);
        }
    }
}
