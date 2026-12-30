using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// How much room the drives have, for a page that fills or empties one.  A drive that sleeps or a share that is gone can take
    /// seconds to answer, so it is asked in the background, once, and the page told when it is known.
    /// </summary>
    internal sealed class DriveRoom
    {
        readonly Dictionary<string, VolumeInfo> _known = new Dictionary<string, VolumeInfo>(StringComparer.OrdinalIgnoreCase);
        readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        int _asked;

        internal DriveRoom() => DriveLabel.Follow(this, (root, label) =>
        {
            if (_known.TryGetValue(root, out var drive) && drive != null) drive.Label = label;
            foreach (var one in _others.Concat(_drives?.Ready ?? new List<VolumeInfo>()))
                if (one.Root == root) one.Label = label;
            Known?.Invoke();
        });

        /// <summary>"C: 464 GB free now, 484 GB after", once so much of it is gone; null while the drive has not answered.</summary>
        internal static string After(VolumeInfo drive, long bytes, bool bin) => drive == null || drive.TotalBytes <= 0 ||
            Format.Bytes(drive.FreeBytes) == Format.Bytes(Math.Min(drive.TotalBytes, drive.FreeBytes + bytes)) ? null   // (too little to show)
            : string.Format(Words.Get(bin ? "{0} {1} free now, {2} when you empty the Recycle Bin" : "{0} {1} free now, {2} after"),
                Short(drive), Format.Bytes(drive.FreeBytes), Format.Bytes(Math.Min(drive.TotalBytes, drive.FreeBytes + bytes)));

        /// <summary>A drive asked for has answered.</summary>
        internal event Action Known;

        /// <summary>The drive a path is on; null while it is not known.</summary>
        internal VolumeInfo Of(string path)
        {
            if (Wsl.ReadOnly(path)) return null;
            string root;
            try { root = path?.Length > 2 && path[1] == ':' ? path.Substring(0, 1).ToUpperInvariant() + @":\" : Path.GetPathRoot(path); }
            catch (ArgumentException) { return null; }
            if (string.IsNullOrEmpty(root)) return null;
            if (_known.TryGetValue(root, out var drive)) return drive?.TotalBytes > 0 ? drive : null;
#if TESTS
            if (Views.HomeView.FakeDrives?.Find(fake => fake.Root == root) is VolumeInfo sample) return _known[root] = sample;
#endif
            _known[root] = null;
            Ask(() => VolumeInfo.ForPath(root), answer => _known[root] = answer);
            return null;
        }

        /// <summary>Every drive, for one to be chosen: this PC's own, and each share or disc as it answers.</summary>
        internal IReadOnlyList<VolumeInfo> All
        {
            get
            {
                if (_drives == null)
                {
                    _drives = new DriveWatch();
                    _drives.Changed += () => Known?.Invoke();
#if TESTS
                    if (Views.HomeView.FakeDrives == null)
#endif
                    Ask(VolumeInfo.OtherRoots, roots =>
                    {
                        foreach (string root in roots)
                            Ask(() => VolumeInfo.Query(root), drive =>
                            {
                                if (drive.IsReady) _others.Add(drive);
                            });
                    });
                }
                return _drives.All.Concat(_others).Where(drive => drive.TotalBytes > 0 || drive.Waits).OrderBy(drive => drive.Letter).ToList();
            }
        }
        DriveWatch _drives;
        readonly List<VolumeInfo> _others = new List<VolumeInfo>();

        void Ask<T>(Func<T> read, Action<T> keep)
        {
            int asked = _asked;
            Task.Run(() =>
            {
                var answer = read();
                _dispatcher.BeginInvoke(new Action(() =>
                {
                    if (asked != _asked) return;
                    keep(answer);
                    Known?.Invoke();
                }));
            });
        }

        /// <summary>Files came or went: every drive is asked again.</summary>
        internal void Forget()
        {
            _asked++;
            _known.Clear();
            _drives?.Close();
            _drives = null;
            _others.Clear();
        }

        /// <summary>"C:" for a drive with a letter, else what it is called.</summary>
        internal static string Short(VolumeInfo drive) => drive.Letter != '\0' ? drive.Letter + ":" : drive.Root.TrimEnd('\\');
    }
}
