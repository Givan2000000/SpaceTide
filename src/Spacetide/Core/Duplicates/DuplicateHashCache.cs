using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core.Scanning;

namespace Spacetide.Core.Duplicates
{
    // Only the hashes of whole files. Samples, the check before removal and copy
    // verification never consult this table. No names or contents survive the search here: a file is
    // its number on the drive, and its version is what the drive itself notes of changes. Kept in SpaceTide's
    // folder, so that a hard disk's files are not read again in the next search, nor after a search that was stopped.
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal sealed class DuplicateHashCache
    {
        const int Limit = 32768;
        /// <summary>Smaller files are read again: on an SSD that takes no longer than asking. A hard disk's head would have to go to each.</summary>
        internal readonly long Minimum;
        internal DuplicateHashCache(bool spinning) { Minimum = spinning ? 128 << 10 : 4 << 20; }
        // Resolve each drive letter once per search, even if many readers start together.
        readonly (bool Known, uint Serial, ulong Journal, bool Keeps)[] _volumes = new (bool, uint, ulong, bool)[26];
        // Four adjacent slots per bucket. A collision can cost a cache hit, never a comparison.
        const int Ways = 4;
        static readonly Entry[] Saved = new Entry[Limit];
        static readonly byte[] Next = new byte[Limit / Ways];
        static string loaded;      // the file its entries came from: read once, before the first look
        static bool changed;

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
            (bool Known, uint Serial, ulong Journal, bool Keeps) volume;
            lock (_volumes)
            {
                if (!_volumes[index].Known)
                {
                    string root = path.Substring(0, 3);
                    var system = new System.Text.StringBuilder(16);
                    bool named = Native.GetVolumeInformationW(root, null, 0, out uint serial, out _, out _, system, system.Capacity) && serial != 0;
                    ulong journal = named ? UsnJournal.Query(root).JournalId : 0;
                    // Many a second drive keeps no record of changes. NTFS still notes when a file last changed in any way,
                    // whatever date a program gives it, and what a removal rests on is read from the files again.
                    _volumes[index] = (true, serial, journal, journal != 0 || named && system.ToString() == "NTFS");
                }
                volume = _volumes[index];
            }
            if (!volume.Keeps) return false;
            using var h = ReOpenFile(file, Native.FILE_READ_DATA | Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ | Native.FILE_SHARE_DELETE, 0);
            if (h.IsInvalid || !RawFiles.GetFileInformationByHandle(h, out var info) ||
                ((long)info.SizeHigh << 32 | info.SizeLow) != size || info.VolumeSerialNumber != volume.Serial ||
                (info.Attributes & (CloudFiles.OnlineOnly |
                 Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_ENCRYPTED)) != 0 ||
                // (a file that OneDrive, Dropbox or Box keeps is like any other while it is on this PC)
                (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && !CloudFiles.IsTagged(h)) return false;
            ulong id = ((ulong)info.IndexHigh << 32) | info.IndexLow;
            long usn = volume.Journal == 0 ? 0 : Native.FileUsn(h, id);
            // A second write can share the first write's USN while a reader still has the file open.
            // Restoring the last-write date still changes the NTFS change time.
            if (usn == 0 && volume.Journal != 0 || !Copy.CopyNative.Query(h.DangerousGetHandle(), out var now) || now.Changed <= 0) return false;
            entry = new Entry { Journal = volume.Journal, Volume = volume.Serial, File = id, Usn = usn,
                Created = info.CreationTime, Modified = info.LastWriteTime, Changed = now.Changed, Size = size };
            return true;
        }

        internal static bool TryGet(Entry version, out ulong hash)
        {
            lock (Saved)
            {
                Load();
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
                Load();
                changed = true;
                Put(version, hash);
            }
        }

        static void Put(Entry version, ulong hash)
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

        // ------------------------------------------------------------------ between two starts

        const int EntryBytes = 9 * 8, HeadBytes = 8 + 16 + 4;
        const long Sign = 0x3130534148535453;     // "STSHAS01"
        // A build can hash another way than the one before it: what it did not write itself it leaves alone.
        static readonly Guid Build = typeof(DuplicateHashCache).Module.ModuleVersionId;
        static string SavedFile => AppData.Sub("file-hashes.bin");

        static unsafe void Load()
        {
            string file = SavedFile;
            if (loaded == file) return;
            loaded = file;
            Array.Clear(Saved, 0, Saved.Length);
            Array.Clear(Next, 0, Next.Length);
            changed = false;
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists || info.Length > HeadBytes + 8 + (long)Limit * EntryBytes) return;
                var data = File.ReadAllBytes(file);
                int body = data.Length - 8;
                fixed (byte* p = data)
                    if (body < HeadBytes || XxHash64.Hash(p, body) != BitConverter.ToUInt64(data, body)) return;
                using var read = new BinaryReader(new MemoryStream(data, 0, body));
                if (read.ReadInt64() != Sign || new Guid(read.ReadBytes(16)) != Build) return;
                int count = read.ReadInt32();
                if (count < 0 || body != HeadBytes + (long)count * EntryBytes) return;
                while (count-- > 0)
                {
                    var entry = new Entry { Journal = read.ReadUInt64(), File = read.ReadUInt64(), Usn = read.ReadInt64(), Created = read.ReadInt64(), Modified = read.ReadInt64(),
                        Changed = read.ReadInt64(), Size = read.ReadInt64(), Volume = read.ReadUInt32(), Algorithm = (HashChoice)read.ReadInt32() };
                    Put(entry, read.ReadUInt64());
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (read the files again)
        }

        /// <summary>Keeps what was learned for the next search.  Nothing to say when that fails: the files are read again.</summary>
        internal unsafe void Save()
        {
            lock (Saved)
            {
                if (!changed || loaded == null || AppData.WritesHeld) return;
                changed = false;
                string file = loaded, part = file + ".part";
                try
                {
                    var data = new MemoryStream();
                    var write = new BinaryWriter(data);
                    write.Write(Sign);
                    write.Write(Build.ToByteArray());
                    write.Write(0);
                    int count = 0;
                    foreach (var e in Saved)
                    {
                        if (e.File == 0) continue;
                        count++;
                        write.Write(e.Journal);
                        write.Write(e.File);
                        write.Write(e.Usn);
                        write.Write(e.Created);
                        write.Write(e.Modified);
                        write.Write(e.Changed);
                        write.Write(e.Size);
                        write.Write(e.Volume);
                        write.Write((int)e.Algorithm);
                        write.Write(e.Hash);
                    }
                    int body = (int)data.Length;
                    data.Position = HeadBytes - 4;
                    write.Write(count);
                    fixed (byte* p = data.GetBuffer())
                    {
                        ulong check = XxHash64.Hash(p, body);
                        data.Position = body;
                        write.Write(check);
                    }
                    Directory.CreateDirectory(AppData.Dir);
                    using (var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None)) data.WriteTo(to);
                    if (File.Exists(file)) File.Replace(part, file, null);
                    else File.Move(part, file);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
        }

#if TESTS
        /// <summary>Tests: as after a start of SpaceTide.</summary>
        internal static void ForgetForTests()
        {
            lock (Saved) loaded = null;
        }
#endif
    }
}
