using System;
using System.IO;
using System.Threading;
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
        /// <summary>How much more than after the last collection is worth another pass.</summary>
        const long Leftovers = 16L << 20;
        const long LargeHeap = 128L << 20;
        /// <summary>How long after a click or a key what is no longer needed goes; and how long after it the scan does too, as far as
        /// it was read into memory: the next look at it is slower then, by the time Windows takes to hand it back.</summary>
        static readonly TimeSpan Quiet = TimeSpan.FromSeconds(3), Away = TimeSpan.FromSeconds(20);

        readonly DispatcherTimer _rest = new DispatcherTimer(DispatcherPriority.Background);
        static long _managedAtRest, _ownAtRest, _outsideHeap;
        int _restTurn;
        static volatile bool _away;
        static DateTime _packed;
        bool _heldByWindow;   // (what an open window held at the last time goes with it, and was no measure for the time after)

        void WatchForRest()
        {
            _rest.Tick += (s, e) => Rest();
            PreviewKeyDown += (s, e) => RestLater();
            PreviewMouseDown += (s, e) => RestLater();
            PreviewMouseWheel += (s, e) => RestLater();
            Activated += (s, e) => RestLater();
            Closed += (s, e) => { _restTurn++; _rest.Stop(); };
        }

        void RestLater()
        {
            _restTurn++;
            _away = false;
            _rest.Stop();
            _rest.Interval = Quiet;
            _rest.Start();
        }

        // Each shared character saves two bytes. Leave at least a quarter of that saving out of
        // the reuse budget, even with the map and list changing together. Read the live count on the UI thread.
        long IdleMargin()
        {
            long shared = _views.TryGetValue("delete", out var page) && page is Views.DeleteFilesView delete
                ? delete.Picked.SharedCharacters : 0;
            return Leftovers + Math.Min(LargeHeap, shared + shared / 2);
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
                if (Controls.MemoryReadout.Read(out _) - _ownAtRest > Leftovers) _ = TidyAfterSave(false, IdleMargin());
                PackRecords();
                return;
            }
            bool open = OwnedWindows.Count > 0, closed = !IsVisible;
            // (once more after the window closed, whatever .NET counts: most of a scan is memory it does not know of)
            if (closed || GC.GetTotalMemory(false) - _managedAtRest > Leftovers || _heldByWindow && !open)
            {
                _heldByWindow = open;
                if (closed) Task.Run(() => Collect(true));
                else
                {
                    int turn = _restTurn, seq = _tidySeq;
                    long margin = IdleMargin();
                    Task.Run(() => CollectAtRest(margin, () => turn != Volatile.Read(ref _restTurn) ||
                        seq != Volatile.Read(ref _tidySeq) || AppState.I.IsScanning));
                }
            }
            _rest.Interval = Away;
            _rest.Start();
        }

        /// <summary>What can still be undone takes less room once nobody is waiting: one record after the other, until
        /// somebody is back.</summary>
        static void PackRecords()
        {
            if (Settings.Disabled || DateTime.UtcNow - _packed < TimeSpan.FromMinutes(5)) return;
            _packed = DateTime.UtcNow;
            _away = true;
            var work = new Thread(() =>
            {
                try { Core.Organize.UndoPack.All(TimeSpan.FromSeconds(10), () => !_away || BackgroundTasks.Exiting); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (they stay as they are)
            }) { IsBackground = true, Name = "Undo records", Priority = ThreadPriority.Lowest };
            work.Start();
        }

        /// <summary>Moving millions of live entries stops every thread, even when the request comes from a worker.
        /// Let the collector trace them concurrently. Once the list has gone, compact the small remainder as usual.</summary>
        static async Task CollectAtRest(long margin, Func<bool> interrupted)
        {
            if (interrupted()) return;
            if (GC.GetTotalMemory(false) >= LargeHeap)
            {
                GC.Collect(2, GCCollectionMode.Forced, blocking: false, compacting: false);
                // The count still includes garbage when the call returns. Recheck it only if the window stayed quiet.
                await Task.Delay(500);
                if (interrupted()) return;
                long live = GC.GetTotalMemory(false);
                // Background collection can leave a large, mostly empty segment committed after changing lists.
                // Compare against the non-heap part of the last compacted process before deciding to leave it alone.
                long spare = Controls.MemoryReadout.ReadUsage().SetAside - _outsideHeap - live;
                // On very large lists moving the live rows costs more than another pass would return.
                margin = Math.Max(margin, (live - 2 * LargeHeap) / 3);
                if (live >= LargeHeap && spare <= margin)
                {
                    _managedAtRest = live;
                    return;
                }
            }
            Collect();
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
            _outsideHeap = Math.Max(0, Controls.MemoryReadout.ReadUsage().SetAside - _managedAtRest);
        }
    }
}
