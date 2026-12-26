using System;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

namespace Spacetide.UI
{
    // What work leaves behind in memory is given back while the window has nothing to do.  .NET does it only when it needs
    // the room itself, and a program nobody touches never does: after a sort of millions of files it would keep hundreds of
    // megabytes until it is closed.
    public partial class MainWindow
    {
        /// <summary>So much more than after the last time is worth it: the window stands still for the time it takes.</summary>
        const long Leftovers = 16L << 20;
        /// <summary>How long after a click or a key what is no longer needed goes; and how long after it the scan does too, as far as
        /// it was read into memory: the next look at it is slower then, by the time Windows takes to hand it back.</summary>
        static readonly TimeSpan Quiet = TimeSpan.FromSeconds(3), Away = TimeSpan.FromSeconds(20);

        readonly DispatcherTimer _rest = new DispatcherTimer(DispatcherPriority.Background);
        static long _managedAtRest, _ownAtRest;
        bool _heldByWindow;   // (what an open window held at the last time goes with it, and was no measure for the time after)

        void WatchForRest()
        {
            _rest.Tick += (s, e) => Rest();
            PreviewKeyDown += (s, e) => RestLater();
            PreviewMouseDown += (s, e) => RestLater();
            PreviewMouseWheel += (s, e) => RestLater();
            Activated += (s, e) => RestLater();
            Closed += (s, e) => _rest.Stop();
        }

        void RestLater()
        {
            _rest.Stop();
            _rest.Interval = Quiet;
            _rest.Start();
        }

        void Rest()
        {
            if (_keptTrayWork && !_keptResults && !IsVisible && !Works)
            {
                _rest.Stop();
                _ = LetGo();   // (closed while it still worked)
                return;
            }
            if (HasActiveWork || Mouse.LeftButton == MouseButtonState.Pressed) return;   // (asked again in a moment)
            _rest.Stop();
            if (_rest.Interval == Away)
            {
                if (Controls.MemoryReadout.Read(out _) - _ownAtRest > Leftovers) _ = TidyAfterSave(false);
                return;
            }
            bool open = OwnedWindows.Count > 0, closed = !IsVisible;
            // (once more after the window closed, whatever .NET counts: most of a scan is memory it does not know of)
            if (closed || GC.GetTotalMemory(false) - _managedAtRest > Leftovers || _heldByWindow && !open)
            {
                _heldByWindow = open;
                Task.Run(() => Collect(closed));
            }
            _rest.Interval = Away;
            _rest.Start();
        }

        static void Collect(bool closed = false)
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            if (closed)
            {
                // a page that was still in use as the window closed goes with the second pass, and its scan with it (nobody waits for it now)
                GC.WaitForPendingFinalizers();
                GC.Collect();
                TrimWorkingSet();
            }
            _managedAtRest = GC.GetTotalMemory(false);
        }
    }
}
