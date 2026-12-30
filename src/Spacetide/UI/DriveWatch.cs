using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// The drives of this PC for a list on screen.  None is left out without a word: those that answer are there at once, one that is
    /// slow to wake in its USB case is there as it was last seen, or by its letter alone, until it answers, and one that is plugged in or
    /// taken out comes and goes while the list is open.
    /// </summary>
    sealed class DriveWatch
    {
        static readonly List<WeakReference<DriveWatch>> Open = new List<WeakReference<DriveWatch>>();   // (whose list is gone hears no more)
        static int _told;
        int _reads;

        /// <summary>Those something is known of, by letter.</summary>
        internal List<VolumeInfo> Ready { get; private set; } = new List<VolumeInfo>();

        /// <summary>The roots of the others: they are still to answer for the first time.</summary>
        internal List<string> Slow { get; private set; } = new List<string>();

        /// <summary>Both, by letter (<see cref="VolumeInfo.Waits"/>).</summary>
        internal List<VolumeInfo> All => Ready.Concat(Slow.Select(VolumeInfo.Waiting)).OrderBy(drive => drive.Letter).ToList();

        /// <summary>There are others than before, or a slow one answered.  On the thread of the window.</summary>
        internal event Action Changed;

        /// <summary>The first reading, which waits a quarter of a second for a drive at the most.</summary>
        internal Task Began { get; }

#if TESTS
        readonly Task<List<VolumeInfo>> _first;

        /// <param name="first">in place of the first answer</param>
        internal DriveWatch(Task<List<VolumeInfo>> first = null)
        {
            _first = first;
#else
        internal DriveWatch()
        {
#endif
            Open.Add(new WeakReference<DriveWatch>(this));
            Began = Read();
        }

        // Some virtual drives appear without a volume arrival message. While a picker shows the
        // drives, check just the letter mask. Ask the drives themselves only when it changes.
        DispatcherTimer _poll;
        uint _letters;

        static uint Letters()
        {
#if TESTS
            if (HomeView.FakeDrives is { } drives)
            {
                uint mask = 0;
                foreach (var drive in drives) mask |= 1u << (drive.Letter - 'A');
                return mask;
            }
#endif
            return VolumeInfo.Letters();
        }

        internal void FollowLetters()
        {
            _letters = Letters();
            _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            _poll.Tick += (s, e) =>
            {
                uint now = Letters();
                if (now != 0 && now != _letters) Tell();
            };
            _poll.Start();
        }

        internal void Close()
        {
            _poll?.Stop();
            _reads++;   // (what is still to come has no list to go to)
            Open.RemoveAll(one => !one.TryGetTarget(out var watch) || watch == this);
        }

        /// <summary>Asks them all again.</summary>
        internal async Task Read(bool refresh = false)
        {
            if (_poll != null) _letters = Letters();
            int read = ++_reads;
            var late = new List<string>();
            var ready = await Drives(late);
            if (read != _reads) return;
            var slow = new List<string>();
            foreach (string root in late)
            {
                if (ready.Exists(drive => drive.Root == root)) continue;   // (the disk behind it is all that is missing)
                var last = Ready.Find(known => known.Root == root) ?? Last(root);
                if (last == null) slow.Add(root);
                else if (last.IsReady) ready.Add(last);
            }
            ready.Sort((a, b) => a.Letter.CompareTo(b.Letter));
            // (one that is as it was stays the same object, and with it its row in the list)
            ready = ready.ConvertAll(drive => Ready.Find(known => (!refresh || known.FreeBytes == drive.FreeBytes) && Facts(known).Equals(Facts(drive))) ?? drive);
            bool others = !slow.SequenceEqual(Slow) || !ready.SequenceEqual(Ready);
            (Ready, Slow) = (ready, slow);
            foreach (string root in late) Await(root, read);
            if (others) Changed?.Invoke();
        }

        static (string, uint, string, long) Facts(VolumeInfo drive) => (drive.Root, drive.Serial, drive.Label, drive.TotalBytes);

        async void Await(string root, int read)
        {
            VolumeInfo drive = null;
            try { drive = await Answer(root); }
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { }   // (what cannot be read has nothing to show)
            if (read != _reads) return;
            Slow.Remove(root);
            Ready.RemoveAll(known => known.Root == root);
            if (drive?.IsReady == true) Ready.Insert(Ready.FindLastIndex(known => known.Letter < drive.Letter) + 1, drive);
#if TESTS
            Late.Add(root);
#endif
            Changed?.Invoke();
        }

        /// <summary>Windows told that a drive came or went.  It may do so a moment before the drive is ready: every open list looks twice.</summary>
        internal static async void Tell()
        {
            int told = ++_told;
            for (int look = 0; look < 2 && told == _told; look++)
            {
                if (look > 0) await Task.Delay(1500);
                VolumeInfo.ForgetGone();
                foreach (var one in Open.ToArray())
                    if (one.TryGetTarget(out var watch)) _ = watch.Read();
            }
        }

        const int Fresh = 10_000;   // ms
        static readonly HashSet<string> Awaited = new HashSet<string>();

        /// <summary>For a list that is read as a whole, off the thread of the window: all of them by letter.  Once a slow one has answered,
        /// the lists with the drives in File manager are read again.</summary>
        internal static List<VolumeInfo> List()
        {
#if TESTS
            if (HomeView.FakeDrives is { } made) return made.Concat((SlowForTest?.Keys.AsEnumerable() ?? new string[0]).Where(root => !made.Exists(drive => drive.Root == root)).Select(VolumeInfo.Waiting)).OrderBy(drive => drive.Letter).ToList();
#endif
            var late = new List<string>();
            var drives = ScanSet.LocalDrives(late);
            foreach (string root in late)
            {
                if (drives.Exists(drive => drive.Root == root)) continue;
                var last = VolumeInfo.LastAnswer(root, out int ago);
                if (last == null) drives.Add(VolumeInfo.Waiting(root));
                else if (last.IsReady) drives.Add(last);
                // (one that takes its time whenever it is asked is not waited for again as soon as it was heard)
                if (last == null || ago > Fresh) Hear(root);
            }
            drives.Sort((a, b) => a.Letter.CompareTo(b.Letter));
            return drives;
        }

        static void Hear(string root)
        {
            lock (Awaited) if (!Awaited.Add(root)) return;
            VolumeInfo.Ask(root, journal: false).ContinueWith(done =>
            {
                lock (Awaited) Awaited.Remove(root);
#if TESTS
                if (!done.IsFaulted && HeardForTest is { } heard) System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => heard.Add(root)));
#endif
                if (!done.IsFaulted) System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(Pins.DriveAnswered));
            }, TaskScheduler.Default);
        }

#if TESTS
        /// <summary>The drives that answer late in a check, and when they do.</summary>
        internal static Dictionary<string, TaskCompletionSource<VolumeInfo>> SlowForTest;

        /// <summary>In a check: each drive that answered after a list was read as a whole, right before the lists are told.</summary>
        internal static List<string> HeardForTest;

        /// <summary>Those that answered after this list was there.</summary>
        internal readonly List<string> Late = new List<string>();

        async Task<List<VolumeInfo>> Drives(List<string> late)
        {
            if (SlowForTest != null) late.AddRange(SlowForTest.Keys);
            if (_first != null && _reads == 1) return await _first;
            return HomeView.FakeDrives?.OrderBy(drive => drive.Letter).ToList() ?? await Task.Run(() => ScanSet.LocalDrives(late));
        }

        static Task<VolumeInfo> Answer(string root) => SlowForTest != null && SlowForTest.TryGetValue(root, out var later) ? later.Task : VolumeInfo.Ask(root, journal: false);

        static VolumeInfo Last(string root) => HomeView.FakeDrives != null ? null : VolumeInfo.LastAnswer(root, out _);
#else
        static Task<List<VolumeInfo>> Drives(List<string> late) => Task.Run(() => ScanSet.LocalDrives(late));

        static Task<VolumeInfo> Answer(string root) => VolumeInfo.Ask(root, journal: false);

        static VolumeInfo Last(string root) => VolumeInfo.LastAnswer(root, out _);
#endif
    }
}
