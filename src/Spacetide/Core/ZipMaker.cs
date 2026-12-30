using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.Core
{
    /// <summary>Makes a ZIP file.  Every core packs a file of its own; what does not get smaller (pictures, films) is put in as it is.</summary>
    internal sealed class ZipMaker
    {
        const int InMemory = 16 << 20;     // larger files are packed straight into the ZIP file, one at a time
        const uint More = uint.MaxValue;   // the number is in the part for large files

        sealed class Item
        {
            internal string Path;
            internal byte[] Name;
            internal long Size, Packed, At, Modified;
            internal uint Check, Attributes;
            internal bool Smaller, Large;
        }

        readonly List<Item> _items = new List<Item>(), _done = new List<Item>();
        internal readonly List<(string Name, string Why)> Failed = new List<(string, string)>();
        internal long Bytes { get; private set; }
        /// <summary>The files and folders found: a folder has no path, and a name that ends in a slash.</summary>
        internal IEnumerable<(string Path, string Name)> Found => _items.Select(item => (item.Path, Encoding.UTF8.GetString(item.Name)));

        /// <summary>Finds the files of these, numbering repeated names.  A link is not followed, but named as left out.</summary>
        internal ZipMaker(string[] paths, CancellationToken token, HashSet<string> taken = null)
        {
            var folders = new Stack<(string Path, string Name)>();
            void Add(string path, string name, bool folder, long size, long modified, uint attributes)
            {
                byte[] text = Encoding.UTF8.GetBytes(folder ? name + "/" : name);
                if (taken == null && text.Length > ushort.MaxValue)
                {
                    Failed.Add((FileTree.NameIn(path), new PathTooLongException().Message));
                    return;
                }
                _items.Add(new Item { Path = folder ? null : path, Name = text, Size = folder ? 0 : size, Modified = modified, Attributes = attributes & 0x37 });
                if (folder) folders.Push((path, name));
                else Bytes += size;
            }
            // (items of one folder have names of their own; those a search found in several can share one)
            var names = taken;
            if (names == null && paths.Select(FileTree.NameIn).Distinct(StringComparer.OrdinalIgnoreCase).Count() < paths.Length) names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                Check(token);
                if (!Copy.CopyNative.GetFileAttributesExW(Organizer.Long(path), 0, out var info))
                {
                    Failed.Add((FileTree.NameIn(path), "This file could not be read."));
                    continue;
                }
                bool folder = (info.Attributes & FileAttributes.Directory) != 0;
                if (folder && (info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    Failed.Add((FileTree.NameIn(path), "A link to a folder is not copied."));
                    continue;
                }
                string name = FileTree.NameIn(path);
                if (names != null)
                {
                    name = ServerFolder.NumberedName(name, names.Contains);
                    names.Add(name);
                }
                Add(path, name, folder, ((long)info.SizeHigh << 32) | info.SizeLow, info.Modified, (uint)info.Attributes);
            }
            while (folders.Count > 0)
            {
                Check(token);
                var (at, name) = folders.Pop();
                var inside = FolderListing.ListWithoutIds(at, token);
                if (inside == null) Failed.Add((FileTree.NameIn(at), "the folder could not be read"));
                else foreach (var one in inside)
                    if (one.IsLink) Failed.Add((one.Name, one.IsFolder ? "A link to a folder is not copied." : "This is a link or another special kind of file."));
                    else Add(FileTree.Join(at, one.Name), name + "/" + one.Name, one.IsFolder, one.Size, one.Modified, one.Attributes);
            }
        }

        static void Check(CancellationToken token)
        {
            WorkPause.Point(token);
            token.ThrowIfCancellationRequested();
        }

        /// <param name="read">Told how many bytes were read since it was told last, from many threads.</param>
        internal void Write(string to, Action<long> read, CancellationToken token)
        {
            Check(token);
            using var zip = new FileStream(Organizer.Long(to), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16);
            using var header = new BinaryWriter(zip, Encoding.UTF8, true);
            var order = ParallelSort.Order(_items.Count, (a, b) =>
                _items[b].Size.CompareTo(_items[a].Size) is int by && by != 0 ? by : a.CompareTo(b), token);
            int next = -1;
            void Work()
            {
                var bytes = new byte[1 << 17];
                using var sample = new MemoryStream();
                for (int i; (i = Interlocked.Increment(ref next)) < _items.Count;)
                {
                    Check(token);
                    var item = _items[order?[i] ?? i];
                    FileStream file = null;
                    try
                    {
                        file = item.Path == null ? null : new FileStream(Organizer.Long(item.Path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        lock (Failed) Failed.Add((FileTree.NameIn(item.Path), ex.Message));
                        continue;
                    }
                    using (file)
                    {
                        try
                        {
                            // Read the beginning once. For a file that fits, the size and checksum
                            // are then known before its header, even if it has changed since listing.
                            int got = 0;
                            if (file != null)
                                for (int more; got < bytes.Length && (more = file.Read(bytes, got, bytes.Length - got)) > 0;) got += more;
                            sample.SetLength(0);
                            bool whole = got < bytes.Length;
                            int test = whole ? got : 1 << 16;
                            if (test >= 64)
                                using (var by = new DeflateStream(sample, whole ? CompressionLevel.Optimal : CompressionLevel.Fastest, true))
                                    by.Write(bytes, 0, test);
                            item.Smaller = test >= 64 && sample.Length < test * .97;
                            if (whole)
                            {
                                item.Size = got;
                                item.Packed = item.Smaller ? sample.Length : got;
                                unsafe { fixed (byte* first = bytes) item.Check = ZipFolder.Check(0, first, got); }
                                if (got > 0) read(got);
                                lock (zip) Put(zip, header, item, null, item.Smaller ? sample.GetBuffer() : bytes, (int)item.Packed, read, token);
                            }
                            else if (!item.Smaller || item.Size > InMemory)
                                lock (zip) Put(zip, header, item, file, bytes, got, read, token);
                            else
                            {
                                using var packed = new MemoryStream();
                                Pack(item, file, packed, bytes, got, read, token);
                                lock (zip) Put(zip, header, item, null, packed.GetBuffer(), (int)packed.Length, read, token);
                            }
                        }
                        catch (IOException ex) when (item.Path != null && !ZipFolder.Full(ex))
                        {
                            lock (Failed) Failed.Add((FileTree.NameIn(item.Path), ex.Message));
                        }
                    }
                }
            }
            try { Parallel.For(0, Math.Max(1, Math.Min(_items.Count, Math.Min(8, Environment.ProcessorCount))), i => Work()); }
            catch (AggregateException all)
            {
                token.ThrowIfCancellationRequested();
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(all.Flatten().InnerExceptions[0]).Throw();
            }
            Check(token);
            End(zip, header, token);
            Check(token);
        }

        static unsafe void Pack(Item item, FileStream file, Stream to, byte[] bytes, int first, Action<long> read, CancellationToken token)
        {
            long before = to.Position, size = 0;
            uint check = 0;
            var pause = WorkPause.Current;
            using (var by = item.Smaller ? new DeflateStream(to, CompressionLevel.Optimal, true) : null)
                for (int got = first; got > 0; got = file.Read(bytes, 0, bytes.Length))
                {
                    // Only this job writes the archive. Its other writers wait here too during Pause.
                    pause?.Wait(token);
                    token.ThrowIfCancellationRequested();
                    size += got;
                    fixed (byte* at = bytes) check = ZipFolder.Check(check, at, got);
                    ((Stream)by ?? to).Write(bytes, 0, got);
                    read(got);
                }
            (item.Size, item.Packed, item.Check) = (size, to.Position - before, check);      // (it may have grown since it was listed)
        }

        void Put(FileStream zip, BinaryWriter header, Item item, FileStream file, byte[] bytes, int count, Action<long> read, CancellationToken token)
        {
            item.At = zip.Position;
            item.Large = item.Size > uint.MaxValue - (1 << 26);
            Head(header, item);
            if (file == null) zip.Write(bytes, 0, count);
            else
            {
                try
                {
                    Pack(item, file, zip, bytes, count, read, token);
                    if (!item.Large && Math.Max(item.Size, item.Packed) >= More) throw new IOException("this file changed while it was being read");
                }
                catch (IOException)
                {
                    zip.SetLength(item.At);     // (as if it had never been put in)
                    zip.Position = item.At;
                    throw;
                }
                long end = zip.Position;
                zip.Position = item.At;      // (its size and its check number are known now)
                Head(header, item);
                zip.Position = end;
            }
            _done.Add(item);
        }

        static void Common(BinaryWriter to, Item item, bool large, int extra)
        {
            to.Write((ushort)(large ? 45 : 20));
            to.Write((ushort)0x800);       // the name is UTF-8
            to.Write((ushort)(item.Smaller ? 8 : 0));
            var time = Format.FromFileTime(item.Modified);
            if (time.Year is < 1980 or > 2107) time = new DateTime(1980, 1, 1);
            to.Write((ushort)(time.Hour << 11 | time.Minute << 5 | time.Second / 2));
            to.Write((ushort)(time.Year - 1980 << 9 | time.Month << 5 | time.Day));
            to.Write(item.Check);
            to.Write(large ? More : (uint)item.Packed);
            to.Write(large ? More : (uint)item.Size);
            to.Write((ushort)item.Name.Length);
            to.Write((ushort)extra);
        }

        static void Head(BinaryWriter to, Item item)
        {
            to.Write(0x04034b50);
            Common(to, item, item.Large, item.Large ? 20 : 0);
            to.Write(item.Name);
            if (!item.Large) return;
            to.Write((ushort)1);
            to.Write((ushort)16);
            to.Write(item.Size);
            to.Write(item.Packed);
        }

        void End(FileStream zip, BinaryWriter to, CancellationToken token)
        {
            int n = 0;
            long start = zip.Position;
            foreach (var item in _done)
            {
                if ((++n & 1023) == 0) Check(token);
                bool large = item.Large || item.At >= More;
                to.Write(0x02014b50);
                to.Write((ushort)(large ? 45 : 20));
                Common(to, item, large, large ? 28 : 0);
                to.Write(0);               // no comment, the first part
                to.Write((ushort)0);
                to.Write(item.Attributes);
                to.Write(large ? More : (uint)item.At);
                to.Write(item.Name);
                if (!large) continue;
                to.Write((ushort)1);
                to.Write((ushort)24);
                to.Write(item.Size);
                to.Write(item.Packed);
                to.Write(item.At);
            }
            to.Flush();
            long end = zip.Position, count = _done.Count;
            bool many = count >= ushort.MaxValue || end >= More;
            if (many)
            {
                to.Write(0x06064b50);
                to.Write(44L);
                to.Write(0x002d002d);
                to.Write(0L);
                to.Write(count);
                to.Write(count);
                to.Write(end - start);
                to.Write(start);
                to.Write(0x07064b50);
                to.Write(0);
                to.Write(end);
                to.Write(1);
            }
            to.Write(0x06054b50);
            to.Write(0);
            to.Write((ushort)(many ? ushort.MaxValue : count));
            to.Write((ushort)(many ? ushort.MaxValue : count));
            to.Write(many ? More : (uint)(end - start));
            to.Write(many ? More : (uint)start);
            to.Write((ushort)0);
        }
    }
}
