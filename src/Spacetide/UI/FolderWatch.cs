using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>
    /// Tells when something directly in a folder on show changed, so that its list follows by itself.  Only that something did: the
    /// folder is read again, which is quick and never misses one of many changes.  A drive that can be unplugged gets none, as an
    /// open folder would keep Windows from ejecting it.
    /// </summary>
    internal sealed class FolderWatch : IDisposable
    {
        static readonly List<FolderWatch> Going = new List<FolderWatch>();
        readonly FileSystemWatcher _watcher;
        readonly Action _changed;
        internal readonly string Folder;
        int _told;
        volatile bool _over;

        /// <summary>False once the folder went away, or was let go of.</summary>
        internal bool Works => !_over;

        FolderWatch(string folder, Action changed)
        {
            (Folder, _changed) = (folder, changed);
            _watcher = new FileSystemWatcher(folder)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes,
            };
            _watcher.Created += Tell;
            _watcher.Deleted += Tell;
            _watcher.Changed += Tell;
            _watcher.Renamed += Tell;
            _watcher.Error += (s, e) =>
            {
                if (e.GetException() is not InternalBufferOverflowException) _over = true;   // (too many changes to name them all are changes)
                Tell(s, e);
            };
            _watcher.EnableRaisingEvents = true;
        }

        /// <summary>Asks the drive: not for the thread of the window.  Null where the folder cannot be watched.</summary>
        /// <param name="changed">Called on another thread, once until <see cref="Heard"/>.</param>
        internal static FolderWatch Of(string folder, Action changed)
        {
            try
            {
                var drive = VolumeInfo.ForPath(folder);
                if (drive.Kind == DriveKind.Removable || drive.BusType == "USB") return null;
                var watch = new FolderWatch(folder, changed);
                lock (Going) Going.Add(watch);
                return watch;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or Win32Exception or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
        }

        void Tell(object sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref _told, 1) == 0) _changed();
        }

        /// <summary>The folder is read again: what changes from here on is told anew.</summary>
        internal void Heard() => Volatile.Write(ref _told, 0);

        /// <summary>These are about to be renamed, moved or deleted, which Windows refuses while a folder in them is watched.  A list whose folder is
        /// still there a little later follows it again.</summary>
        internal static void LetGo(IEnumerable<string> paths)
        {
            FolderWatch[] going;
            lock (Going) going = Going.ToArray();
            if (going.Length == 0) return;
            foreach (string path in paths)
                foreach (var watch in going)
                    if (watch.Works && PathScope.IsUnder(watch.Folder, path))
                    {
                        watch.Dispose();
                        _ = Task.Delay(5000).ContinueWith(_ => watch._changed(), TaskScheduler.Default);
                    }
        }

        public void Dispose()
        {
            _over = true;
            lock (Going) Going.Remove(this);
            _watcher.Dispose();
        }
    }
}
