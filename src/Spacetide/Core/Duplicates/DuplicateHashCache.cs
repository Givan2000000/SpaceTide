using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core.Scanning;

namespace Spacetide.Core.Duplicates
{
    // Only whole-file results from ordinary reads. Samples, the check before removal and copy
    // verification never consult this table. No names or contents survive the search here.
    internal sealed class DuplicateHashCache
    {
        const int Limit = 8192;
        internal const long Minimum = 4L << 20;
        // Resolve each drive letter once per search, even if many readers start together.
        readonly (bool Known, uint Serial, ulong Journal)[] _volumes = new (bool, uint, ulong)[26];
        // Four adjacent slots per bucket. A collision can cost a cache hit, never a comparison.
        const int Ways = 4;
        static readonly Entry[] Saved = new Entry[Limit];
        static readonly byte[] Next = new byte[Limit / Ways];

        internal struct Entry
        {
            internal ulong Journal, File;
            internal uint Volume;
            internal int Bucket => (int)((File ^ (File >> 32) ^ Volume) % (Limit / Ways)) * Ways;
            internal long Usn, Created, Modified, Changed, Size;
            internal ulong Hash;
            internal HashChoice Algorithm;
            internal bool SameVersion(Entry other) => Journal == other.Journal && Volume == other.Volume &&
                File == other.File && Usn == other.Usn &&
                Created == other.Created && Modified == other.Modified && Changed == other.Changed && Size == other.Size;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern SafeFileHandle ReOpenFile(IntPtr file, uint access, uint share, uint flags);

        // Ask on the file object being hashed. A writer can coalesce several changes under one USN.
        // Exclude writers just for the snapshot. If busy, read normally and don't cache the result.
        internal bool Snapshot(string path, IntPtr file, long size, out Entry entry)
        {
            entry = default;
            if (path.Length < 3 || path[1] != ':' || path.IndexOf(':', 2) >= 0) return false;
            int index = char.ToUpperInvariant(path[0]) - 'A';
            if ((uint)index >= _volumes.Length) return false;
            (bool Known, uint Serial, ulong Journal) volume;
            lock (_volumes)
            {
                if (!_volumes[index].Known)
                {
                    string root = path.Substring(0, 3);
                    ulong journal = Native.GetVolumeInformationW(root, null, 0, out uint serial, out _, out _, null, 0)
                        && serial != 0 ? UsnJournal.Query(root).JournalId : 0;
                    _volumes[index] = (true, serial, journal);
                }
                volume = _volumes[index];
            }
            if (volume.Journal == 0) return false;
            using var h = ReOpenFile(file, Native.FILE_READ_DATA | Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ | Native.FILE_SHARE_DELETE, 0);
            if (h.IsInvalid || !RawFiles.GetFileInformationByHandle(h, out var info) ||
                ((long)info.SizeHigh << 32 | info.SizeLow) != size || info.VolumeSerialNumber != volume.Serial ||
                (info.Attributes & (Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_OFFLINE |
                 Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_ENCRYPTED)) != 0) return false;
            ulong id = ((ulong)info.IndexHigh << 32) | info.IndexLow;
            long usn = Native.FileUsn(h, id);
            // A second write can share the first write's USN while a reader still has the file open.
            // Restoring the last-write date still changes the NTFS change time.
            if (usn == 0 || !Copy.CopyNative.Query(h.DangerousGetHandle(), out var now) || now.Changed <= 0) return false;
            entry = new Entry { Journal = volume.Journal, Volume = volume.Serial, File = id, Usn = usn,
                Created = info.CreationTime, Modified = info.LastWriteTime, Changed = now.Changed, Size = size };
            return true;
        }

        internal static bool TryGet(Entry version, out ulong hash)
        {
            lock (Saved)
            {
                int at = version.Bucket;
                for (int i = at; i < at + Ways; i++)
                {
                    if (Saved[i].Algorithm != version.Algorithm || !Saved[i].SameVersion(version)) continue;
                    hash = Saved[i].Hash;
                    return true;
                }
                hash = 0;
                return false;
            }
        }

        internal static void Remember(Entry version, ulong hash)
        {
            lock (Saved)
            {
                int at = version.Bucket;
                version.Hash = hash;
                for (int i = at; i < at + Ways; i++)
                {
                    if (Saved[i].File != version.File || Saved[i].Volume != version.Volume) continue;
                    Saved[i] = version;
                    return;
                }
                int slot = Next[at / Ways];
                Saved[at + slot] = version;
                Next[at / Ways] = (byte)((slot + 1) % Ways);
            }
        }
    }
}
