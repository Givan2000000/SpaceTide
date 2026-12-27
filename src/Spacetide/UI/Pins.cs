using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// The pinned folders and drives: shortcuts, one click or Ctrl+1 to Ctrl+9 away.  They are only a list of paths in the settings:
    /// nothing of them is read before one is opened.
    /// </summary>
    internal static class Pins
    {
        internal const int Most = 50;

        internal static List<string> All => Settings.Current.Pinned;

        internal static event Action Changed;

        static int IndexOf(string path) => All.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

        internal static bool Has(string path) => IndexOf(path) >= 0;

        /// <summary>The keys that open the pin at this place; null from the tenth on.</summary>
        internal static string KeysOf(int place) => place < 9 ? "Ctrl+" + (place + 1) : null;

        /// <summary>A short name: that of the folder, or the drive's as elsewhere.</summary>
        internal static string NameOf(string path) => ScanSet.IsDriveRoot(path) ? Controls.LocationButton.Label(path) : ExploreView.ShortName(path);

        /// <summary>The entry that pins a folder or a drive, or takes its pin off, for every menu of one.</summary>
        internal static void AddTo(PageMenu m, MainWindow main, string path, string keys = null)
        {
            m.Add(Offer(path), () => Toggle(main, path), "IcPin", keys: keys);
        }

        /// <summary>What a click would do, in words.</summary>
        internal static string Offer(string path)
        {
            bool drive = ScanSet.IsDriveRoot(path);
            return Has(path) ? drive ? Words.Get("Unpin drive") : Words.Get("Unpin folder") : drive ? Words.Get("Pin drive") : Words.Get("Pin folder");
        }

        internal static void Toggle(MainWindow main, string path)
        {
            int at = IndexOf(path);
            if (at < 0 && All.Count >= Most) { main.Toast(string.Format(Words.Get("{0} folders are pinned already. Unpin one first."), Most)); return; }
            if (at < 0) Insert(All.Count, path);
            else Remove(at);
            string keys = at < 0 ? KeysOf(All.Count - 1) : null;
            main.Toast(at >= 0 ? string.Format(Words.Get("Unpinned {0}."), NameOf(path))
                : keys == null ? string.Format(Words.Get("Pinned {0}."), NameOf(path))
                : string.Format(Words.Get("Pinned {0}. {1} opens it."), NameOf(path), keys), Words.Get("Undo"), () =>
            {
                int now = IndexOf(path);
                if (at < 0 && now >= 0) Remove(now);
                else if (at >= 0 && now < 0) Insert(Math.Min(at, All.Count), path);
            }, kind: NoteKind.Done);
        }

        internal static void Move(string path, int by)
        {
            int at = IndexOf(path), to = at + by;
            if (at < 0 || to < 0 || to >= All.Count) return;
            All.RemoveAt(at);
            All.Insert(to, path);
            Save();
        }

        static void Insert(int at, string path)
        {
            All.Insert(at, path);
            Save();
        }

        static void Remove(int at)
        {
            All.RemoveAt(at);
            Save();
        }

        static void Save()
        {
            Settings.Current.Save();
            Changed?.Invoke();
        }

        /// <summary>Its drive is connected now.  (Windows knows without waking one; a share or a Linux folder is asked when it is opened.)</summary>
        internal static bool Connected(string path) => path.Length < 2 || path[1] != ':' ||
            Directory.GetLogicalDrives().Any(drive => char.ToUpperInvariant(drive[0]) == char.ToUpperInvariant(path[0]));

        static int _asked;

        /// <summary>The folder in the scan that is open; -1 where it is not part of it.</summary>
        internal static int InScan(string path) => AppState.I.Tree is { } tree && tree.FindByPath(path) is var node && node >= 0 && tree.IsAlive(node) ? node : -1;

        /// <summary>Shows the folder in Explore, or on the page given: from the scan that is open, else from one kept, else it is scanned.</summary>
        internal static async void Open(MainWindow main, string path, string view = "explore", bool only = false)
        {
            int asked = ++_asked;
            int node = view == "explore" ? InScan(path) : -1;
            if (node >= 0)
            {
                if (only) { main.ShowOnlyFolder(node); return; }
                Actions.ShowInExplore(node);
                main.GetView<ExploreView>("explore").ExpandCurrentFolder();
                return;
            }
            // (a drive that sleeps takes its time to answer: the window does not wait for it)
            bool there = MainWindow.AvailableTree(view, path) != null || await Task.Run(() => Directory.Exists(path));
            if (asked != _asked || main.IsClosed) return;
            if (there) await main.OpenLocations(view, path);
            else if (Connected(path)) main.Toast(string.Format(Words.Get("{0} no longer exists."), path), Words.Get("Unpin"), () => { if (Has(path)) Toggle(main, path); }, kind: NoteKind.Problem);
            else main.Toast(string.Format(Words.Get("The drive of {0} is not connected."), path), kind: NoteKind.Problem);
        }
    }
}
