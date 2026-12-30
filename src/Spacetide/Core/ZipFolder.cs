using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Spacetide.Core.Organize;

namespace Spacetide.Core
{
    /// <summary>
    /// The inside of a ZIP file as folders.  Only its table of contents is read, in one go; the files are unpacked straight from where
    /// they lie in it, one on each core, and compared with the check number the ZIP file has for each.
    /// </summary>
    internal sealed partial class ZipFolder : PackedFolder
    {
        static FileStream Read(string file, int buffer) => new FileStream(Organizer.Long(file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, buffer);

        internal ZipFolder(FileInfo about, string file, CancellationToken token) : base(about, file)
        {
            long length = about.Length;
            using var zip = Read(file, 4096);
            // Keep the ZIP64 locator even when the comment fills all 65535 bytes.
            int tail = (int)Math.Min(length, 20 + 22 + ushort.MaxValue);
            var end = Bytes(zip, length - tail, tail);
            int at = EndRecord(end, length - tail);
            long count = BitConverter.ToUInt16(end, at + 10), size = BitConverter.ToUInt32(end, at + 12), start = BitConverter.ToUInt32(end, at + 16), last = length - end.Length + at;
            if ((count == ushort.MaxValue || size == uint.MaxValue || start == uint.MaxValue) && at >= 20 && BitConverter.ToUInt32(end, at - 20) == 0x07064b50)
            {
                last = BitConverter.ToInt64(end, at - 12);
                var large = Bytes(zip, last, 56);
                if (BitConverter.ToUInt32(large, 0) != 0x06064b50) throw Broken();
                (count, size, start) = (BitConverter.ToInt64(large, 32), BitConverter.ToInt64(large, 40), BitConverter.ToInt64(large, 48));
            }
            long before = last - size - start;     // (a program may stand before the ZIP file: one that unpacks itself)
            if (size < 0 || size > int.MaxValue || before < 0 || count < 0 || count > size / 46) throw Broken();
            var table = Bytes(zip, last - size, (int)size);
            var own = Scanning.FatVolume.OemEncoding();
            var entries = new List<Entry>((int)count);
            for (int i = 0, p = 0; i < count; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (p + 46 > table.Length || BitConverter.ToUInt32(table, p) != 0x02014b50) throw Broken();
                int flags = BitConverter.ToUInt16(table, p + 8), name = BitConverter.ToUInt16(table, p + 28), more = BitConverter.ToUInt16(table, p + 30), said = BitConverter.ToUInt16(table, p + 32);
                if (p + 46 + name + more + said > table.Length) throw Broken();
                uint attributes = BitConverter.ToUInt32(table, p + 38);
                var entry = new Entry
                {
                    Method = BitConverter.ToUInt16(table, p + 10), Check = BitConverter.ToUInt32(table, p + 16), Packed = BitConverter.ToUInt32(table, p + 20), Size = BitConverter.ToUInt32(table, p + 24),
                    At = BitConverter.ToUInt32(table, p + 42), Locked = (flags & 1) != 0, Modified = Time(BitConverter.ToUInt16(table, p + 14), BitConverter.ToUInt16(table, p + 12)),
                    Attributes = attributes & Native.FILE_ATTRIBUTE_HIDDEN
                };
                string text = ((flags & 0x800) != 0 ? Encoding.UTF8 : own).GetString(table, p + 46, name);
                for (int q = p + 46 + name, over = q + more; q + 4 <= over; q += 4 + BitConverter.ToUInt16(table, q + 2))
                {
                    if (BitConverter.ToUInt16(table, q) != 1) continue;
                    int w = q + 4;
                    long Large(long value) => value != uint.MaxValue || w + 8 > over ? value : BitConverter.ToInt64(table, (w += 8) - 8);
                    entry.Size = Large(entry.Size);
                    entry.Packed = Large(entry.Packed);
                    entry.At = Large(entry.At);
                    break;
                }
                entry.At += before;
                p += 46 + name + more + said;
                if (text.EndsWith("/", StringComparison.Ordinal) || text.EndsWith("\\", StringComparison.Ordinal) ||
                    entry.Size == 0 && (attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0)
                    entry.Attributes |= Native.FILE_ATTRIBUTE_DIRECTORY;
                if (entry.Size < 0 || entry.At < 0 || (entry.Name = Named(text)) == null) continue;
                entries.Add(entry);
            }
            _entries = entries.ToArray();
        }

        static IOException Broken() => new IOException("this archive is damaged or not complete");

        static int EndRecord(byte[] end, long offset)
        {
            // A comment can contain even a complete empty end record. Prefer the one directly after
            // its table, keeping a fallback for self-extracting archives and trailing data.
            int found = -1;
            for (int at = end.Length - 22; at >= 0; at--)
            {
                if (end[at] != 0x50 || BitConverter.ToUInt32(end, at) != 0x06054b50) continue;
                if (found < 0) found = at;
                if (BitConverter.ToUInt16(end, at + 20) != end.Length - at - 22) continue;
                found = at;
                if ((long)BitConverter.ToUInt32(end, at + 16) + BitConverter.ToUInt32(end, at + 12) == offset + at ||
                    at >= 20 && BitConverter.ToUInt32(end, at - 20) == 0x07064b50) break;
            }
            return found >= 0 ? found : throw Broken();
        }

        static byte[] Bytes(FileStream from, long at, int count)
        {
            var bytes = new byte[count];
            if (at < 0) throw Broken();
            from.Position = at;
            for (int got = 0, more; got < count; got += more)
                if ((more = from.Read(bytes, got, count - got)) == 0) throw Broken();
            return bytes;
        }

        static long Time(int day, int time)
        {
            try { return new DateTime(1980 + (day >> 9), day >> 5 & 15, day & 31, time >> 11, time >> 5 & 63, (time & 31) * 2, DateTimeKind.Local).ToFileTime(); }
            catch (ArgumentException) { return 0; }
        }
    }
}
