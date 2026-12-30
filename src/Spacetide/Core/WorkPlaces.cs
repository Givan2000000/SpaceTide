using System;
using System.Collections.Generic;
using System.IO;
using Spacetide.Core.Organize;

namespace Spacetide.Core
{
    /// <summary>
    /// The files and folders that a job which changes files works on, each with all that is in it: two such jobs wait for each
    /// other only where these meet.  They go by the names the drive itself gives them, so that a link, a second drive letter or
    /// a short name hides nothing.  Made in the background, and only when there are two jobs.
    /// </summary>
    internal sealed class WorkPlaces
    {
        /// <summary>Where two jobs meet.</summary>
        internal sealed class Meeting
        {
            /// <summary>The file, folder or drive both work on; null when one of them does not say where it works.</summary>
            internal string At;
            /// <summary>They share only the drive: side by side they are slower, or the second finds no room yet, but nothing comes to harm.</summary>
            internal bool DriveOnly;
        }

        // (a job in more folders than this is taken to be everywhere: asking for every name would take longer than waiting)
        const int MostFolders = 50_000;

        readonly HashSet<string> _writes = new HashSet<string>(StringComparer.OrdinalIgnoreCase), _reads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _drives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> _folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly bool _frees;
        internal IEnumerable<string> Drives => _drives;
        string _fills;

        /// <param name="frees">What it takes away leaves room on the drive.</param>
        internal WorkPlaces(bool frees = false) => _frees = frees;

        /// <param name="through">When it is a link, the job goes on to where it leads; else it only does something with the link.</param>
        internal void Writes(string path, bool through = false) => Add(_writes, path, through);
        internal void Reads(string path, bool through = false) => Add(_reads, path, through);

        /// <summary>The folder whose drive needs room for what the job writes.</summary>
        internal void Fills(string folder) => _fills = Drive(Folder(folder.TrimEnd('\\')));

        void Add(HashSet<string> places, string path, bool through)
        {
            path = path.TrimEnd('\\');
            int cut = path.LastIndexOf('\\');
            if (cut <= 0 || through || path.IndexOf('~', cut) >= 0) places.Add(Folder(path));
            if (cut <= 0) return;
            string folder = path.Substring(0, cut), real = Folder(folder);
            places.Add(ReferenceEquals(real, folder) ? path : real + path.Substring(cut));
        }

        /// <summary>The drive's own name for a folder; of one that is not there yet, that of the nearest above it that is.</summary>
        string Folder(string path)
        {
            if (_folders.TryGetValue(path, out string real)) return real;
            if (_folders.Count >= MostFolders) throw new IOException("Too many folders to compare.");
            int cut = path.LastIndexOf('\\');
            using (var h = Native.CreateFileW(Organizer.Long(cut < 0 ? path + "\\" : path), 0, Native.FILE_SHARE_ALL, IntPtr.Zero, 3, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                if (!h.IsInvalid)
                {
                    real = Native.FinalPath(h) ?? throw new IOException("The drive does not say where this is.");
                    real = (real.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + real.Substring(8) : real.StartsWith(@"\\?\", StringComparison.Ordinal) ? real.Substring(4) : real).TrimEnd('\\');
                }
            // (the root of a drive or share that does not answer goes by the name it was given)
            real ??= cut <= 0 || Drive(path).Length == path.Length ? path : Folder(path.Substring(0, cut)) + path.Substring(cut);
            if (string.Equals(real, path, StringComparison.OrdinalIgnoreCase)) real = path;
            string drive = Drive(real);
            if (drive.StartsWith(@"\\", StringComparison.Ordinal) && ThisPc(drive.Substring(2, drive.IndexOf('\\', 2) is int end && end > 0 ? end - 2 : drive.Length - 2)))
                throw new IOException("A share of this PC can be any of its folders.");
            _drives.Add(drive);
            return _folders[path] = real;
        }

        static bool ThisPc(string server)
        {
            int dot = server.IndexOf('.');
            return server.Equals("localhost", StringComparison.OrdinalIgnoreCase) || server.StartsWith("127.", StringComparison.Ordinal) || server == "." ||
                Environment.MachineName.Equals(dot > 0 ? server.Substring(0, dot) : server, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>"F:" or "\\server\share".</summary>
        static string Drive(string path)
        {
            if (!path.StartsWith(@"\\", StringComparison.Ordinal)) return path.Length > 2 ? path.Substring(0, 2) : path;
            int server = path.IndexOf('\\', 2), share = server < 0 ? -1 : path.IndexOf('\\', server + 1);
            return share < 0 ? path : path.Substring(0, share);
        }

        /// <summary>Where a job meets the one ahead of it; null when they can work side by side.</summary>
        internal static Meeting Meet(WorkPlaces ahead, WorkPlaces next)
        {
            if (ahead == null || next == null) return new Meeting();
            string at = Common(ahead._writes, next._writes) ?? Common(ahead._writes, next._reads) ?? Common(ahead._reads, next._writes);
            if (at != null) return new Meeting { At = at };
            foreach (string drive in ahead._drives)
                if (next._drives.Contains(drive) && (ahead._frees && drive.Equals(next._fills, StringComparison.OrdinalIgnoreCase) || VolumeInfo.Query(drive + "\\").SeekPenalty == true))
                    return new Meeting { At = drive + "\\", DriveOnly = true };
            return null;
        }

        /// <summary>A place that is in both, by itself or inside one of the other's; null when there is none.</summary>
        internal static string Common(HashSet<string> left, HashSet<string> right)
        {
            if (left.Count == 0 || right.Count == 0) return null;
            return Under(left, right) ?? Under(right, left);
        }

        static string Under(HashSet<string> paths, HashSet<string> roots)
        {
            string clear = null;   // the folder of the one before, which is in none of them: files mostly come folder by folder
            foreach (string path in paths)
            {
                if (roots.Contains(path)) return path;
                int cut = path.LastIndexOf('\\');
                if (cut <= 0 || clear != null && clear.Length == cut && string.CompareOrdinal(path, 0, clear, 0, cut) == 0) continue;
                string folder = path.Substring(0, cut);
                for (int i = cut; i > 0; i = path.LastIndexOf('\\', i - 1))
                    if (roots.Contains(i == cut ? folder : path.Substring(0, i))) return path;
                clear = folder;
            }
            return null;
        }
    }
}
