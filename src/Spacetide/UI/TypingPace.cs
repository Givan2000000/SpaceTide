using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Spacetide.UI
{
    /// <summary>
    /// The pause after a key in a box whose every change starts work (a search, a filter, a plan): as long as that work
    /// took the last time, up to the box's own limit. Work that answers in a few milliseconds is done at every key, so
    /// the results follow the typing with no wait at all; slow work still waits for a pause in the typing rather than
    /// being started at every key and thrown away at the next. Keys already waiting are taken together either way: the
    /// work starts at Input priority, after the keys the window has yet to handle. (Not at Background: what the work waits
    /// for comes back at the priority it was started at, and on a slow PC the moving bar of a loading page can keep that
    /// from ever having its turn. WPF lets Input through between two pictures.)
    /// </summary>
    sealed class TypingPace
    {
        /// <summary>Work that took less than this is done at every key.</summary>
        internal const int AtOnceMs = 40;
        readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Input);
        readonly int _mostMs;
        long _tookMs;

        internal TypingPace(int mostMs, Action work = null)
        {
            _mostMs = mostMs;
            if (work != null)
                _timer.Tick += (s, e) =>
                {
                    _timer.Stop();
                    work();
                };
        }

        /// <summary>How long to wait after a key, as things stand.</summary>
        internal int WaitMs => _tookMs < AtOnceMs ? 0 : (int)Math.Min(_mostMs, _tookMs);

        /// <summary>A key: the work runs once <see cref="WaitMs"/> have gone by without another.</summary>
        internal void Start()
        {
            _timer.Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(WaitMs);
            _timer.Start();
        }

        internal void Stop() => _timer.Stop();

        internal bool IsEnabled => _timer.IsEnabled;

        /// <summary>How long the work took; stopped by another key, how long it had run by then (it takes at least that).</summary>
        internal void Took(long ms, bool finished = true) => _tookMs = finished ? ms : Math.Max(_tookMs, ms);

        /// <summary>The same wait for work started in an async method, ended early with the work.</summary>
        internal async Task Pause(CancellationToken token)
        {
            int wait = WaitMs;
            if (wait > 0) await Task.Delay(wait, token);
            else await Dispatcher.Yield(DispatcherPriority.Input);
            token.ThrowIfCancellationRequested();
        }
    }
}
