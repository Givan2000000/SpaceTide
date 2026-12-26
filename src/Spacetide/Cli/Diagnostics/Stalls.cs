using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

namespace Spacetide.Cli
{
    /// <summary>
    /// --reopen-test with --stalls: what the window's thread was doing whenever it gave no answer for a while.  A thread
    /// beside it looks at its calls every few milliseconds then, so the times of such a run are longer than a person's.
    /// </summary>
    sealed class Stalls : IDisposable
    {
        const int After = 20, Every = 1;
        readonly Thread _window = Thread.CurrentThread;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly DispatcherTimer _beat = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(5) };
        readonly List<string> _lines = new List<string>();
        long _last;
        volatile bool _done;
        internal volatile string Doing = "";
        /// <summary>All that the thread does from now on, as one: not only while it gives no answer.</summary>
        internal volatile bool Always;

        internal Stalls()
        {
            _beat.Tick += (s, e) => Interlocked.Exchange(ref _last, _clock.ElapsedMilliseconds);
            _beat.Start();
            new Thread(Watch) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
        }

        void Watch()
        {
            // how often each method was on the thread's stack, however deep: its share of the pause
            var seen = new Dictionary<string, int>();
            int looks = 0;
            long since = 0;
            void Tell(long until)
            {
                if (looks > 0)
                    lock (_lines)
                    {
                        _lines.Add($"{until - since:N0} ms from {since:N0} ms, {Doing} ({looks} looks)");
                        _lines.AddRange(seen.Where(s => s.Value * 25 >= looks).OrderByDescending(s => s.Value).Take(40).Select(s => $"    {s.Value * 100 / looks,3} %  {s.Key}"));
                    }
                seen.Clear();
                looks = 0;
            }
            while (!_done)
            {
                for (long from = Stopwatch.GetTimestamp(); Stopwatch.GetTimestamp() - from < Stopwatch.Frequency / 1000 * Every;) Thread.SpinWait(50);   // (a wait lasts 15 ms at least)
                long last = Interlocked.Read(ref _last);
                if (last != since && !Always) { Tell(last); since = last; }
                if (!Always && _clock.ElapsedMilliseconds - last < After) continue;
                looks++;
                foreach (string call in Calls()) seen[call] = seen.TryGetValue(call, out int times) ? times + 1 : 1;
            }
        }

#pragma warning disable CS0618, CS0612   // (Suspend: the only way to see another thread's calls from inside the program)
        IEnumerable<string> Calls()
        {
            StackTrace trace = null;
            var let = new Timer(_ => { try { _window.Resume(); } catch { } }, null, 300, Timeout.Infinite);   // (it may hold what the look at it needs)
            try
            {
                _window.Suspend();
                trace = new StackTrace(_window, false);
            }
            catch { }
            finally { try { _window.Resume(); } catch { } let.Dispose(); }
            var frames = trace?.GetFrames()?.Select(f => f.GetMethod()).Where(m => m != null).ToArray() ?? new System.Reflection.MethodBase[0];
            bool Own(System.Reflection.MethodBase m) => m.DeclaringType?.Assembly == typeof(Stalls).Assembly;
            // of WPF the steps that say what kind of work it is, and always the call it is in
            return frames.Where((m, i) => i == 0 || Own(m) || Array.IndexOf(Telling, m.Name) >= 0 || m.DeclaringType?.Name == "WpfXamlLoader")
                .Select(m => m.DeclaringType?.Name + "." + m.Name).Distinct();
        }
#pragma warning restore CS0618, CS0612

        static readonly string[] Telling = { "MeasureCore", "ArrangeCore", "LoadComponent", "LoadBaml", "ApplyTemplate", "UpdateStyleCache", "GetShapeableText", "FormatLine",
            "CompleteRender", "SyncFlush", "OnRender", "RenderRecursive", "DoPrestub", "GenerateNext", "PrepareItemContainer", "FindResourceInternal", "OnAncestorChangedInternal", "FireLoadedOnDescendentsInternal" };

        internal string Report() { lock (_lines) return string.Join(Environment.NewLine, _lines); }

        public void Dispose() { _done = true; _beat.Stop(); }
    }
}
