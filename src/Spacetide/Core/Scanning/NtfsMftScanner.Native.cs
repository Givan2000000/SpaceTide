#if !NATIVE_PASTE
using System.Runtime.InteropServices;

namespace Spacetide.Core.Scanning
{
    public sealed unsafe partial class NtfsMftScanner
    {
        // Matches Batch in NativeHash/Mft.cpp. Only the scanner owns the read and its buffers.
        [StructLayout(LayoutKind.Sequential)]
        struct NativeBatch
        {
            public int* Parent;
            public ushort* ParentSeq;
            public ushort* Seq;
            public int* NameStart;
            public ushort* NameLen;
            public long* Size;
            public long* Alloc;
            public long* Modified;
            public NodeFlags* Flags;
            public byte* Names;
            public int* Other;
            public long Bytes;
            public int Capacity, Used, Files, Directories;
        }

        static class BatchReader
        {
            internal delegate int Parse(byte* records, int first, int count, byte* bitmap, NativeBatch* output);
            internal static readonly Parse Files = NativeAcceleration.Export<Parse>("ParseMftFiles");
        }

        // One transition for a whole read. Complex records are left untouched, including
        // their fixups. Their relative order matters for extra names and extension records.
        bool TryBatch(Worker w, Chunk c, byte* buffer)
        {
            int first = c.FirstRecord, count = c.Records;
#if TESTS
            if (_managedParser) return false;
#endif
            if (count < 128 || _recSize != 1024 || w.NameRecs != null || first < 0 ||
                count > _records - first || count > c.Bytes / 1024 ||
                (_bitmap != null && first + count > 8L * _bitmap.Length) || BatchReader.Files == null)
                return false;
            if (w.Other == null || w.Other.Length < count) w.Other = new int[count];
            int other;
            fixed (int* pending = w.Other)
            fixed (byte* bitmap = _bitmap, names = w.NameBuf)
            {
                var output = new NativeBatch
                {
                    Parent = _b.Parent.Ptr, ParentSeq = _parentSeq.Ptr, Seq = _seq.Ptr,
                    NameStart = _b.NameStart.Ptr, NameLen = _b.NameLen.Ptr,
                    Size = _b.Size.Ptr, Alloc = _b.Alloc.Ptr, Modified = _b.Modified.Ptr, Flags = _b.Flags.Ptr,
                    Names = names, Capacity = w.NameBuf.Length, Other = pending
                };
                other = BatchReader.Files(buffer, first, count, bitmap, &output);
                w.NameLen = output.Used;
                w.Bytes += output.Bytes;
                w.Files += output.Files;
                w.Dirs += output.Directories;
#if TESTS
                w.NativeFiles += output.Files + output.Directories;
#endif
            }
            for (int k = 0; k < other; k++)
            {
                int i = w.Other[k];
                ParseRecord(w, buffer + i * 1024, first + i);
            }
            return true;
        }
    }
}
#endif
