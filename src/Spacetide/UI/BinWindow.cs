using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// "Empty with SpaceTide…" on the Recycle Bin in File Explorer: the question and then how far it is, each in a small window
    /// of its own.  The app's window is not opened for it, and stays where it is when it is open.
    /// </summary>
    internal static class BinWindow
    {
        /// <summary>What takes no longer than this shows no window.</summary>
#if TESTS
        internal static int Quick = 300;
#else
        const int Quick = 300;
#endif

        static Window _front;   // the window in front, for a second click on the command
        static bool _open;

#if TESTS
        /// <summary>A made-up bin in place of those of Windows.</summary>
        internal static Func<CleanupItem, RecycleBins> Sample;
#endif

        /// <param name="main">the app's window when there is one: the work is in its list, and its pages learn what changed</param>
        internal static async Task Run(MainWindow main)
        {
            if (_open) { _front?.Activate(); return; }
            _open = true;
            try { await Empty(main); }
            finally { _open = false; _front = null; }
        }

        static async Task Empty(MainWindow main)
        {
            var bin = CleanupCatalog.RecycleBin();
            MainWindow.WorkSlot turn = null;
            try
            {
                RecycleBins reviewed;
                do   // asked again if more went into the bin meanwhile
                {
                    reviewed = await Count(bin);
                    if (reviewed.Bytes < 0) { Say(Words.Get("Could not empty the Recycle Bin")); return; }
                    if (reviewed.Files <= 0) { Say(Words.Get("Nothing to clean right now")); return; }
                    if (!Dialogs.Alone(Words.Get("Empty the Recycle Bin?"), CleanupView.BinQuestion(reviewed.Files, reviewed.Bytes, reviewed.Silent == null ? null : bin.Note, reviewed.CanPause),
                        Words.Get("Empty Recycle Bin"), "Cancel", w => _front = w)) return;
                    if (main != null && turn == null)
                    {
                        turn = main.ScheduleWork("clean", string.Format(Words.Get("Clean {0}"), Words.Get(bin.Title)), operation: "clean-files", resource: MainWindow.WorkResource.FileChanges);
                        if (!await turn.Ready) return;
                    }
                    await Count(bin);
                }
                while (reviewed.Changed(bin));

                using var stop = new CancellationTokenSource();
                var pause = reviewed.CanPause ? new WorkPause() : null;
                bool emptied;
                CleanupRunner.Progress progress;
                using (var history = Actions.History("Cleanup"))
                {
                    history.Pause = pause;
                    var card = new BusyCard("clean", Words.Get("Emptying the Recycle Bin…"), pause != null ? stop.Cancel : (Action)null, Words.Get("Stop"), false, () => { },
                        pause, minimize: false, about: CleanupView.EmptyingAbout(reviewed.CanPause));
                    using (new Card(card))
                        (emptied, progress) = await CleanupView.EmptyWith(card, reviewed.Bytes, pause, stop, (p, s) => reviewed.Empty(IntPtr.Zero, p, s));
                    history.Stopped = !emptied && stop.IsCancellationRequested;
                    CleanupView.NoteEmptied(history, reviewed, emptied);
                }
                if (main?.IsClosed == false) main.RefreshAfterFileChanges(MainWindow.ChangedBins());
                if (!emptied) Say(CleanupView.NotEmptied(progress, stop.IsCancellationRequested));
            }
            finally { turn?.Dispose(); }
        }

        static void Say(string message) => Dialogs.Alone(Words.Get("Recycle Bin"), message, "OK", null, w => _front = w);

        static async Task<RecycleBins> Count(CleanupItem bin)
        {
#if TESTS
            if (Sample != null) { await Task.Yield(); return Sample(bin); }   // (counted elsewhere, as a real one)
#endif
            var count = Task.Run(() => CleanupView.Counted(bin, review: true));
            if (await Task.WhenAny(count, Task.Delay(Quick)) != count)
                using (new Card(new BusyCard("clean", Words.Get("Checking the Recycle Bin"), null, null, false, () => { }, minimize: false)))
                    await count;
            return await count;
        }

        /// <summary>The card of a task as a window by itself, until it is disposed.  Closing it is the card's Stop.</summary>
        sealed class Card : IDisposable
        {
            readonly BusyCard _card;
            readonly Window _window;
            readonly CancellationTokenSource _done = new CancellationTokenSource();

            internal Card(BusyCard card)
            {
                _card = card;
                card.Background = Brushes.Transparent;
                _window = Dialogs.NewWindow(null, Words.Get("Recycle Bin"));
                _window.ShowInTaskbar = true;
                _window.Content = new Border { Child = card, Width = 440, FlowDirection = Reading.Flow };
                _window.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) _window.DragMove(); };
                _window.Closing += (s, e) =>
                {
                    if (_done.IsCancellationRequested) return;
                    e.Cancel = true;
                    card.Stop?.Invoke();
                };
                Open();
            }

            async void Open()
            {
                await Task.WhenAny(Task.Delay(Quick, _done.Token));
                if (_done.IsCancellationRequested) return;
                _front = _window;
                _window.Show();
                _window.Activate();
            }

            public void Dispose()
            {
                _done.Cancel();
                _window.Close();
                _card.Dispose();
            }
        }
    }
}
