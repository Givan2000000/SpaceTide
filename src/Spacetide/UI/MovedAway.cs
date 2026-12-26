using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Spacetide.UI
{
    /// <summary>
    /// What was cut or dragged here is moved by the program it was given to, and that can take its time.  Each time the window is
    /// used again, what is no longer where it was leaves the lists and the scan.
    /// </summary>
    static class MovedAway
    {
        const int Most = 20000, Looks = 30;   // (more than that is not asked for one by one: F5 reads it)
        static List<string> _given;
        static int _looks;
        static bool _looking;

        internal static void Expect(MainWindow main, string[] paths)
        {
            if (paths.Length is 0 or > Most) return;
            var all = new HashSet<string>(_given ?? new List<string>());   // (what was cut before may still be on its way)
            all.UnionWith(paths);
            _given = all.Count > Most ? paths.ToList() : all.ToList();
            _looks = 0;
            Look(main);
        }

        internal static async void Look(MainWindow main)
        {
            if (_given == null || _looking) return;
            _looking = true;
            try
            {
                var given = _given;
                var gone = await Task.Run(() => Gone(given));
                if (main.IsClosed) return;
                if (gone.Count > 0)
                {
                    var left = new HashSet<string>(given);
                    left.ExceptWith(gone);
                    if (_given == given) _given = left.Count == 0 ? null : left.ToList();
                    await AppState.I.TakeOff(gone);
                    main.RefreshIfQuick(gone);
                }
                if (_given == given && ++_looks == Looks) _given = null;
            }
            finally { _looking = false; }
        }

        /// <summary>Those that are not there any more, though their drive is: one that was pulled out has taken nothing away.</summary>
        internal static List<string> Gone(List<string> paths)
        {
            var clock = Stopwatch.StartNew();
            var folders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var gone = new List<string>();
            foreach (string path in paths)
            {
                if (clock.ElapsedMilliseconds > 5000) break;
                if (Core.ShellOps.There(path)) continue;
                string drive = Actions.DriveOf(path) ?? "";
                if (!folders.TryGetValue(drive, out bool there)) folders.Add(drive, there = Directory.Exists(drive));
                if (there) gone.Add(path);
            }
            return gone;
        }
    }
}
