using System;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.UI
{
    /// <summary>
    /// A list gone through again at every key in its box: a long one off the window's thread, so that typing never waits for it.
    /// Only the last thing asked is shown; what was at work before it is dropped.
    /// </summary>
    sealed class LastAsked
    {
        /// <summary>From so many rows on they are gone through off the window's thread.</summary>
        const int Many = 100000;
        CancellationTokenSource _stop;

        /// <summary>What is shown is still the answer to what was asked before.</summary>
        internal bool Working => _stop != null;

        internal void Drop()
        {
            _stop?.Cancel();
            _stop = null;
        }

        /// <param name="rows">How many are gone through; a row that takes ten times what a name takes counts for ten.</param>
        internal async void Ask<T>(long rows, Func<CancellationToken, T> work, Action<T> show)
        {
            Drop();
            if (rows < Many) { show(work(default)); return; }
            var stop = _stop = new CancellationTokenSource();
            T found;
            try { found = await Task.Run(() => work(stop.Token)); }
            catch (Exception) when (stop.IsCancellationRequested) { return; }   // (the list itself may have changed under it)
            if (stop != _stop) return;
            _stop = null;
            show(found);
        }
    }
}
