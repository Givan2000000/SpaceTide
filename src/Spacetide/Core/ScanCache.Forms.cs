using System;
using System.IO;
using System.IO.Compression;

namespace Spacetide.Core
{
    static unsafe partial class ScanCache
    {
        /// <summary>
        /// How the numbers of an array are laid out before a block of it is packed. Deflate looks for bytes that repeat:
        /// numbers whose upper bytes are nearly all alike pack better with those side by side, and numbers that go up in
        /// small steps pack better as the steps. The form is saved with each array. Which one is best depends on the order of the
        /// entries, that of the drive's own records or folder by folder, so <see cref="BestForm"/> tries it.
        /// </summary>
        internal enum Form : byte
        {
            /// <summary>As they are.</summary>
            Plain,
            /// <summary>All first bytes of two-byte numbers, then all second ones.</summary>
            Split2,
            /// <summary>The same for four-byte numbers.</summary>
            Split4,
            /// <summary>The step from the number before, its sign in the lowest bit, laid out as <see cref="Split4"/>.</summary>
            Steps4
        }

        const int SamplePiece = 8 << 10, SamplePieces = 12;

        /// <summary>The form that packs samples from all over an array smallest. <paramref name="size"/>: bytes of a number.</summary>
        internal static Form BestForm(byte* array, long bytes, int size)
        {
            if (size != 2 && size != 4 || bytes < SamplePiece) return Form.Plain;
            Form best = Form.Plain;
            long least = long.MaxValue;
            int pieces = (int)Math.Min(SamplePieces, bytes / SamplePiece);
            var laid = new byte[SamplePiece];
            var packed = new MemoryStream(SamplePiece * 2);
            for (Form form = Form.Plain; form <= Form.Steps4; form++)
            {
                if (form != Form.Plain && (form == Form.Split2) != (size == 2)) continue;
                long total = 0;
                for (int k = 0; k < pieces; k++)
                {
                    long at = pieces == 1 ? 0 : (bytes - SamplePiece) / (pieces - 1) * k & ~7L;
                    fixed (byte* to = laid) Lay(form, array + at, to, SamplePiece, at == 0);
                    packed.SetLength(0);
                    using (var z = new DeflateStream(packed, CompressionLevel.Fastest, leaveOpen: true)) z.Write(laid, 0, SamplePiece);
                    total += packed.Length;
                }
                if (total < least) (best, least) = (form, total);
            }
            return best;
        }

        /// <summary>Lays out one piece of a block. Every piece but the first (<paramref name="first"/>) follows another in memory.</summary>
        internal static void Lay(Form form, byte* from, byte* to, int length, bool first)
        {
            int n = form == Form.Plain ? 0 : form == Form.Split2 ? length >> 1 : length >> 2, done = 0;
            byte* a = to, b = to + n, c = b + n, d = c + n;
            if (form == Form.Split2)
            {
                var v = (ushort*)from;
                for (int i = 0; i < n; i++)
                {
                    uint x = v[i];
                    a[i] = (byte)x;
                    b[i] = (byte)(x >> 8);
                }
                done = n * 2;
            }
            else if (form == Form.Split4)
            {
                var v = (uint*)from;
                for (int i = 0; i < n; i++)
                {
                    uint x = v[i];
                    a[i] = (byte)x;
                    b[i] = (byte)(x >> 8);
                    c[i] = (byte)(x >> 16);
                    d[i] = (byte)(x >> 24);
                }
                done = n * 4;
            }
            else if (form == Form.Steps4)
            {
                var v = (uint*)from;
                uint last = first ? 0 : v[-1];
                for (int i = 0; i < n; i++)
                {
                    uint now = v[i], x = unchecked(now - last);
                    last = now;
                    x = x << 1 ^ (uint)((int)x >> 31);
                    a[i] = (byte)x;
                    b[i] = (byte)(x >> 8);
                    c[i] = (byte)(x >> 16);
                    d[i] = (byte)(x >> 24);
                }
                done = n * 4;
            }
            if (done < length) Buffer.MemoryCopy(from + done, to + done, length - done, length - done);
        }

        /// <summary>Puts a piece back as it was before <see cref="Lay"/>.</summary>
        internal static void Restore(Form form, byte* from, byte* to, int length, bool first)
        {
            int n = form == Form.Plain ? 0 : form == Form.Split2 ? length >> 1 : length >> 2, done = 0;
            byte* a = from, b = from + n, c = b + n, d = c + n;
            if (form == Form.Split2)
            {
                var v = (ushort*)to;
                for (int i = 0; i < n; i++) v[i] = (ushort)(a[i] | b[i] << 8);
                done = n * 2;
            }
            else if (form == Form.Split4)
            {
                var v = (uint*)to;
                for (int i = 0; i < n; i++) v[i] = (uint)(a[i] | b[i] << 8 | c[i] << 16 | d[i] << 24);
                done = n * 4;
            }
            else if (form == Form.Steps4)
            {
                var v = (uint*)to;
                uint last = first ? 0 : v[-1];
                for (int i = 0; i < n; i++)
                {
                    uint x = (uint)(a[i] | b[i] << 8 | c[i] << 16 | d[i] << 24);
                    v[i] = last = unchecked(last + (x >> 1 ^ (uint)-(int)(x & 1)));
                }
                done = n * 4;
            }
            if (done < length) Buffer.MemoryCopy(from + done, to + done, length - done, length - done);
        }
    }
}
