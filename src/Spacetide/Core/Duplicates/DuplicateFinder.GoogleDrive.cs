using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Duplicates
{
    public static partial class DuplicateFinder
    {
        /// <summary>
        /// The drive that Google Drive shows on this PC.  Its files can be in the cloud only, and nothing marks those:
        /// Windows takes them for local ones, and reading one downloads it.  Google Drive has the checksum (MD5) of every
        /// file it keeps, though, and hands out its record of a file as text, as a stream beside it.  Files there are
        /// compared by that, and their contents are never read whole.  Of one that is to be available offline a few samples
        /// are read, which downloads nothing: they tell most files of the same size on other drives from it.
        /// <para>Until a change made here is uploaded, the record goes on giving the checksum of what the file was, and marks it
        /// as waiting.  A record counts only without such a mark, and where the size and the date in it are the file's own:
        /// others are left out rather than taken for what they were.</para>
        /// <para>Nothing of this is documented by Google.  Without the stream, or with another text in it, there is
        /// no checksum, and the file is left out.</para>
        /// </summary>
        [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
        internal static unsafe class GoogleDrive
        {
            const string RecordStream = ":user.drive.itemprotostr";
            const uint FILE_NAMED_STREAMS = 0x00040000;
            [ThreadStatic] static byte[] _text;

            internal readonly struct Sum
            {
                internal readonly ulong First, Rest;
                internal Sum(ulong first, ulong rest) { First = first; Rest = rest; }
                internal bool Same(Sum other) => First == other.First && Rest == other.Rest;
            }

            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool GetVolumeInformationByHandleW(SafeFileHandle file, IntPtr name, uint nameSize, IntPtr serial, IntPtr longest, out uint flags, IntPtr system, uint systemSize);

            static SafeFileHandle Record(string path) => Native.CreateFileW(RawFiles.LongPath(path) + RecordStream, Native.FILE_READ_DATA | Native.FILE_READ_ATTRIBUTES | Native.SYNCHRONIZE,
                Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);

#if TESTS
            /// <summary>Tests: a folder on an ordinary drive stands for it, with real streams beside its files.</summary>
            internal static string FolderForTests;
#endif

            /// <summary>Whether a file or folder is there.  It hands out the record although it says that it keeps no streams;
            /// on a drive that does keep them, anybody could have written one.</summary>
            internal static bool Holds(string path)
            {
#if TESTS
                if (FolderForTests != null && path.StartsWith(FolderForTests, StringComparison.OrdinalIgnoreCase)) return true;
#endif
                using var h = Record(path);
                return !h.IsInvalid && GetVolumeInformationByHandleW(h, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, out uint flags, IntPtr.Zero, 0) &&
                    (flags & FILE_NAMED_STREAMS) == 0;
            }

            /// <summary>Links to what is written in Google Docs, Sheets and the like: a few letters each, and never two for one document.</summary>
            internal static bool IsLink(string name)
            {
                int dot = name.LastIndexOf('.');
                return dot >= 0 && Array.IndexOf(Links, name.Substring(dot + 1).ToLowerInvariant()) >= 0;
            }

            static readonly string[] Links = { "gdoc", "gsheet", "gslides", "gdraw", "gform", "gscript", "gsite", "gmap", "gjam", "gtable", "glink", "gvid" };

            /// <summary>The checksum of a file as it is now: of this size, last changed then.</summary>
            internal static bool TryRecord(string path, long size, long modified, out Sum sum) => TryRecord(path, size, modified, out sum, out _);

            /// <param name="kept">Its contents are on this PC, and stay there: it was made available offline.</param>
            internal static bool TryRecord(string path, long size, long modified, out Sum sum, out bool kept)
            {
                sum = default;
                kept = false;
                using var h = Record(path);
                if (h.IsInvalid) return false;
                var text = _text ??= new byte[64 << 10];
                fixed (byte* p = text)
                {
                    int length = ReadExactAt(h.DangerousGetHandle(), p, text.Length, 0);
                    return length > 0 && length < text.Length && TryParse(p, length, size, modified, out sum, out kept);
                }
            }

            // What a record has while the file is being written, and while its contents wait to be uploaded.
            // ("modified-date", a date that waits, says nothing of the contents, and with some files it stays for good.)
            static readonly string[] Waiting = { "\"dirty-handle\"", "\"local-content-size\"" };

            // One field in each line. Those of a part within the record are set in, so they do not begin a line.
            internal static bool TryParse(byte* text, int length, long size, long modified, out Sum sum, out bool kept)
            {
                sum = default;
                kept = false;
                bool known = false, sizeFits = false, dateFits = false, stored = false, offline = false;
                long millis = (modified - 116444736000000000L) / 10000, own = -1, confirmed = -1;
                int noted = 0;
                for (int at = 0; at < length;)
                {
                    int end = at;
                    while (end < length && text[end] != '\n') end++;
                    byte* line = text + at;
                    int count = end - at;
                    if (count > 0 && line[count - 1] == '\r') count--;
                    at = end + 1;
                    if (Is("md5_checksum: ", out byte* value, out int left)) known = left == 34 && value[0] == '"' && value[33] == '"' && Hex(value + 1, out sum);
                    else if (Is("file_size: ", out value, out left)) sizeFits = Number(value, left) == size;
                    else if (Is("modified_date_millis: ", out value, out left)) dateFits = Number(value, left) == millis;
                    else if (Is("trashed: ", out value, out left) && left == 4) return false;     // (true)
                    // notes of its own, each a name and then what it is
                    else if (Is("  key: ", out _, out _))
                    {
                        foreach (string mark in Waiting) if (Is("  key: " + mark, out _, out left) && left == 0) return false;
                        noted = Is("  key: \"local-content-modified-date\"", out _, out _) ? 1 : Is("  key: \"local-insertion-time\"", out _, out _) ? 2 :
                            Is("  key: \"local-cache-reason\"", out _, out _) ? 3 : 0;
                        stored |= Is("  key: \"content-entry\"", out _, out _);
                    }
                    else if (noted != 0 && Is("  int64_value: ", out value, out left))
                    {
                        long number = Number(value, left);
                        if (noted == 1) own = number;
                        else if (noted == 2) confirmed = number;
                        else offline = number == 1;
                        noted = 0;
                    }

                    bool Is(string name, out byte* rest, out int more)
                    {
                        rest = line + name.Length;
                        more = count - name.Length;
                        if (more < 0) return false;
                        for (int i = 0; i < name.Length; i++) if (line[i] != name[i]) return false;
                        return true;
                    }
                }
                kept = stored && offline;
                // Of a file written on this PC, Google's date is the one it was made at or uploaded at. Its own is noted beside
                // that, and Google Drive has heard of the file since.
                return known && sizeFits && (dateFits || own >= 0 && own == millis && confirmed >= own);
            }

            static long Number(byte* digits, int count)
            {
                if (count == 0 || count > 18) return -1;
                long n = 0;
                for (int i = 0; i < count; i++)
                {
                    int d = digits[i] - '0';
                    if ((uint)d > 9) return -1;
                    n = n * 10 + d;
                }
                return n;
            }

            static bool Hex(byte* letters, out Sum sum)
            {
                ulong first = 0, rest = 0;
                sum = default;
                for (int i = 0; i < 32; i++)
                {
                    int c = letters[i], d = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                    if (d < 0) return false;
                    if (i < 16) first = first << 4 | (uint)d;
                    else rest = rest << 4 | (uint)d;
                }
                sum = new Sum(first, rest);
                return true;
            }

            // ---------------------------------------------------------------- the same checksum of a local file

            [DllImport("bcrypt.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm, string id, string provider, uint flags);
            [DllImport("bcrypt.dll", ExactSpelling = true)]
            static extern int BCryptCreateHash(IntPtr algorithm, out IntPtr hash, IntPtr own, uint ownSize, IntPtr secret, uint secretSize, uint flags);
            [DllImport("bcrypt.dll", ExactSpelling = true)]
            static extern int BCryptHashData(IntPtr hash, byte* data, uint count, uint flags);
            [DllImport("bcrypt.dll", ExactSpelling = true)]
            static extern int BCryptFinishHash(IntPtr hash, byte* digest, uint count, uint flags);
            [DllImport("bcrypt.dll", ExactSpelling = true)]
            static extern int BCryptDestroyHash(IntPtr hash);

            static readonly IntPtr Md5 = BCryptOpenAlgorithmProvider(out var algorithm, "MD5", null, 0) == 0 ? algorithm : IntPtr.Zero;

            /// <summary>Of an ordinary file, read whole: what it has in common with one in Google Drive is found this way.</summary>
            internal static bool TryRead(IntPtr file, long size, byte[] buf, DupProgress progress, CancellationToken ct, out Sum sum)
            {
                sum = default;
                if (Md5 == IntPtr.Zero || !QueryFileSize(file, out long now) || now != size || BCryptCreateHash(Md5, out var hash, IntPtr.Zero, 0, IntPtr.Zero, 0, 0) != 0) return false;
                try
                {
                    fixed (byte* p = buf)
                    {
                        for (long at = 0; at < size;)
                        {
                            WorkPause.Point(ct);
                            ct.ThrowIfCancellationRequested();
                            int want = (int)Math.Min(buf.Length, size - at), got = ReadExactAt(file, p, want, at);
                            if (got > 0 && progress != null) Interlocked.Add(ref progress.BytesHashed, got);
                            if (got != want || BCryptHashData(hash, p, (uint)got, 0) != 0) return false;
                            at += got;
                        }
                        if (!QueryFileSize(file, out now) || now != size) return false;
                    }
                    byte* digest = stackalloc byte[16];
                    if (BCryptFinishHash(hash, digest, 16, 0) != 0) return false;
                    ulong first = 0, rest = 0;
                    for (int i = 0; i < 8; i++) { first = first << 8 | digest[i]; rest = rest << 8 | digest[i + 8]; }
                    sum = new Sum(first, rest);
                    return true;
                }
                finally { BCryptDestroyHash(hash); }
            }

            /// <summary>For the search: of a file there from its record, which has been read, of any other by reading it.</summary>
            internal static bool TryHash(DupFile file, byte[] buf, DuplicateHashCache cache, DupProgress progress, CancellationToken ct, out ulong hash)
            {
                hash = file.Sum;
                if (file.Online) return true;
                using var h = Open(file.Path);
                if (h.IsInvalid) return false;
                IntPtr open = h.DangerousGetHandle();
                if (OnlyInCloudNow(open, file)) return false;
                DuplicateHashCache.Entry before = default;
                bool keep = cache != null && file.Plain && file.Size >= cache.Minimum && cache.Snapshot(file.Path, open, file.Size, out before);
                before.Algorithm = KeptAs;
                if (keep && DuplicateHashCache.TryGet(before, out hash))
                {
                    Interlocked.Increment(ref progress.Reused);
                    return true;
                }
                if (!TryRead(open, file.Size, buf, progress, ct, out var read)) return false;
                hash = read.First;
                if (keep && cache.Snapshot(file.Path, open, file.Size, out var after) && before.SameVersion(after)) DuplicateHashCache.Remember(before, hash);
                return true;
            }

            const HashChoice KeptAs = (HashChoice)16;     // (a checksum of this kind is no choice in the settings)

            internal const string NoSum = "This file could not be compared through Google Drive. It may not be uploaded yet.";

            /// <summary>Whether two files hold the same, where at least one of them is there; null when none is, and they can be read.</summary>
            internal static bool? Compare(string a, string b, CancellationToken stop)
            {
                bool first = Holds(a), second = Holds(b);
                if (!first && !second) return null;
                using var left = Open(a);
                using var right = Open(b);
                if (!RawFiles.GetFileInformationByHandle(left, out var one) || !RawFiles.GetFileInformationByHandle(right, out var other)) throw new Win32Exception();
                long size = (long)one.SizeHigh << 32 | one.SizeLow;
                if (size != ((long)other.SizeHigh << 32 | other.SizeLow)) return false;
                return Same(a, left, one.LastWriteTime, first, b, right, other.LastWriteTime, second, size, stop, out string reason) || (reason == null ? false : throw new IOException(reason));
            }

            static SafeFileHandle Open(string path) => Native.CreateFileW(RawFiles.LongPath(path), Native.FILE_READ_DATA | Native.FILE_READ_ATTRIBUTES | Native.SYNCHRONIZE,
                Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero);

            /// <summary>Before a copy is removed: both files open and held, and at least one of them there.  The records are read
            /// again, all of the checksum is compared, and the size and the date with those of the open files.</summary>
            internal static bool Same(string a, SafeFileHandle left, long leftModified, bool leftThere, string b, SafeFileHandle right, long rightModified, bool rightThere,
                long size, CancellationToken stop, out string reason)
            {
                reason = null;
                if (!Of(a, left, leftModified, leftThere, out var one) || !Of(b, right, rightModified, rightThere, out var other)) { reason = NoSum; return false; }
                return one.Same(other);

                bool Of(string path, SafeFileHandle file, long modified, bool there, out Sum sum)
                {
                    if (there) return TryRecord(path, size, modified, out sum);
                    try { return TryRead(file.DangerousGetHandle(), size, new byte[1 << 20], null, stop, out sum); }
                    finally { GC.KeepAlive(file); }
                }
            }
        }

        /// <summary>The candidates that have a file in Google Drive among those of their size, one size after another.</summary>
        static List<DupFile> TakeOnline(FileTree t, SizeIndex bySize, HashSet<int> online, ref int groupCount, CancellationToken ct)
        {
            var sizes = new HashSet<long>();
            foreach (int node in online) sizes.Add(t.Size[node]);
            var files = new List<DupFile>();
            for (int j = 0, left = groupCount; left > 0; j++)
            {
                if ((j & 1023) == 0) ct.ThrowIfCancellationRequested();
                ref var job = ref bySize.Jobs[j];
                if (job.Count == 1) continue;
                left--;
                if (!sizes.Contains(job.Size)) continue;
                int link = job.First;
                for (int k = 0; k < job.Count; k++)
                {
                    int n = bySize.Members[link];
                    link = bySize.Next != null && bySize.Next[link] != 0 ? bySize.Next[link] : link + 1;
                    var file = NewFile(t, n, job.Size, bySize.Members[job.First]);
                    file.Online = online.Contains(n);
                    files.Add(file);
                }
                job.Count = 1;     // (done with: the batches skip it as they do a size of its own)
                groupCount--;
            }
            return files;
        }

        const string Checksums = "Comparing the files in Google Drive";

        /// <summary>The files from <see cref="TakeOnline"/>, by what it takes to compare them.</summary>
        sealed class WithOnline
        {
            const int Readers = 16;     // (each waits for the program of Google Drive, not for a drive)

            /// <summary>Only in Google Drive: the checksums say it all.</summary>
            internal readonly List<DupFile> Known = new List<DupFile>();
            /// <summary>Samples come first, as they do of all other files: those in Google Drive are on this PC as well, or the others are small enough to be read at once.</summary>
            internal readonly List<List<DupFile>> Sampled = new List<List<DupFile>>();
            /// <summary>Alike in size to one that is only in the cloud: nothing but the checksum of the whole file can tell.</summary>
            internal readonly List<DupFile> Whole = new List<DupFile>();

            /// <summary>What comparing them can take, as the progress counts it: each file, and samples of it.</summary>
            internal static long Bytes(List<DupFile> files, ProbeLimits limits)
            {
                long bytes = 0;
                ForEachSize(files, (from, count) => bytes = checked(bytes + (files[from].Size + Samples(files[from].Size, count, limits)) * count));
                return bytes;
            }

            static long Samples(long size, int count, ProbeLimits limits)
            {
                bool spread = limits.Spread(size, count);
                return (size > limits.Whole ? limits.First(size, spread) : 0) + (size >= limits.Middle && !spread ? limits.MiddleBytes(size) : 0);
            }

            static void ForEachSize(List<DupFile> files, Action<int, int> act)
            {
                for (int from = 0, to; from < files.Count; from = to)
                {
                    for (to = from + 1; to < files.Count && files[to].Bucket == files[from].Bucket;) to++;
                    act(from, to - from);
                }
            }

            /// <summary>Reads the records, all at once, and leaves out what has none that counts.</summary>
            internal WithOnline(List<DupFile> files, ProbeLimits limits, DupProgress progress, string[] places, StuckCalls calls, Stage stats, CancellationToken ct)
            {
                var online = files.FindAll(file => file.Online);
                stats.Clock.Start();
                progress.Stage = Checksums;
                int readers = Math.Min(Readers, online.Count), next = -1, failed = 0;
                var active = new DupFile[readers];
                progress.Reading = active;
                string gone = null;
                Parallel.For(0, readers, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = readers }, slot =>
                {
                    using var working = calls.Enter();
                    try
                    {
                        int at;
                        while (Volatile.Read(ref gone) == null && (at = Interlocked.Increment(ref next)) < online.Count)
                        {
                            WorkPause.Point(ct);
                            ct.ThrowIfCancellationRequested();
                            var file = online[at];
                            Volatile.Write(ref active[slot], file);
                            if (GoogleDrive.TryRecord(file.Path, file.Size, file.Modified, out var sum, out file.Stored)) file.Sum = sum.First;
                            else
                            {
                                file.Error = "unreadable";
                                Interlocked.Increment(ref progress.NoSum);
                                // Google Drive may have been closed, and its drive with it. Asked at the first, second, fourth...
                                int times = Interlocked.Increment(ref failed);
                                if ((times & (times - 1)) == 0 && Gone(file.Path, places) is string place) Volatile.Write(ref gone, place);
                            }
                            Interlocked.Add(ref progress.BytesSkipped, file.Size);     // (its contents are not read)
                        }
                    }
                    finally { Volatile.Write(ref active[slot], null); }
                });
                ct.ThrowIfCancellationRequested();
                if (gone != null) throw Scanning.ScanUnavailableException.ForPath(gone);
                stats.Files += online.Count;
                stats.Clock.Stop();
                ForEachSize(files, (from, count) => Take(files, from, count, limits, progress));
            }

            void Take(List<DupFile> files, int from, int count, ProbeLimits limits, DupProgress progress)
            {
                long size = files[from].Size, samples = Samples(size, count, limits), skipped = 0;
                int known = 0, others = 0;
                bool kept = true;
                for (int i = from; i < from + count; i++)
                    if (!files[i].Online) others++;
                    else if (files[i].Error == null) { known++; kept &= files[i].Stored; }
                bool alone = known + others < 2;
                // Without a checksum to go by, the others are compared as files of any other size are.
                var to = alone ? null : others == 0 ? Known : known == 0 || kept || size <= limits.Whole ? new List<DupFile>(known + others) : Whole;
                for (int i = from; i < from + count; i++)
                {
                    var file = files[i];
                    if (file.Error != null || alone)
                    {
                        skipped += samples + (file.Online ? 0 : size);
                        Interlocked.Increment(ref progress.Done);
                        continue;
                    }
                    if (to == Known || to == Whole) skipped += samples;
                    file.BySum = known > 0;
                    file.Spread = to != Known && to != Whole && limits.Spread(size, known + others);
                    to.Add(file);
                }
                if (to != null && to != Known && to != Whole) Sampled.Add(to);
                Interlocked.Add(ref progress.BytesSkipped, skipped);
            }
        }

        static DupFile NewFile(FileTree t, int n, long size, int bucket) => new DupFile
        {
            Node = n, Size = size, Bucket = bucket, Path = t.GetPath(n), Modified = t.Modified[n],
            Plain = (t.Flags[n] & (NodeFlags.Compressed | NodeFlags.Sparse | NodeFlags.Encrypted | NodeFlags.Reparse | NodeFlags.Offline)) == 0,
            Record = t.FileId != null ? t.FileId[n] & 0xFFFFFFFFFFFFL : -1,
        };
    }
}
