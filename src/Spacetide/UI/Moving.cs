using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace Spacetide.UI
{
    /// <summary>
    /// Something drawn by hand that moves while a task works.  All of them share one clock of fifteen pictures a second; it
    /// stands still while none is in sight, and nothing is drawn while the window is minimized.
    /// </summary>
    public abstract class Moving : FrameworkElement
    {
        static readonly List<Moving> Seen = new List<Moving>();
        static readonly Stopwatch Since = Stopwatch.StartNew();
        static DispatcherTimer _clock;

        /// <summary>Seconds, for the pictures of a movement.</summary>
        protected static double Now => Since.Elapsed.TotalSeconds;

        /// <summary>Whether it moves as things are now.</summary>
        protected virtual bool Moves => true;

#if TESTS
        internal static int InSight => Seen.Count;
#endif

        protected Moving()
        {
            IsHitTestVisible = false;
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible) Seen.Add(this); else Seen.Remove(this);
                if (_clock == null)
                {
                    _clock = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(66) };
                    _clock.Tick += (sender, args) =>
                    {
                        foreach (var part in Seen)
                            if (part.Moves && Window.GetWindow(part)?.WindowState != WindowState.Minimized) part.InvalidateVisual();
                    };
                }
                _clock.IsEnabled = Seen.Count > 0;
            };
        }
    }
}
