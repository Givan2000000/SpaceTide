using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Collections.Generic;

/// <summary>Build-time Deflate for the portable downloads. The program and its ZIP tools never load this code.</summary>
public sealed class PortableDeflate
{
    // The normal ZIP writer has already made the archive, including names, checksums,
    // timestamps and the directory. Try a denser Deflate stream for each eligible
    // entry. A different layout (e.g. a data descriptor or ZIP64) keeps the original.
    public static byte[] Shrink(byte[] zip)
    {
        int end = zip.Length - 22;
        if (end < 0 || I32(zip, end) != 0x06054b50 || I32(zip, end + 4) != 0 || U16(zip, end + 20) != 0) return zip;
        int count = U16(zip, end + 10), directory = I32(zip, end + 16);
        if (count == ushort.MaxValue || count != U16(zip, end + 8)) return zip;
        if (directory < 0 || directory > end || I32(zip, end + 12) != end - directory) return zip;
        var result = (byte[])zip.Clone();
        int entry = directory, read = 0, write = 0;
        PortableDeflate encoder = null;
        for (int i = 0; i < count; i++)
        {
            if (entry > end - 46 || I32(zip, entry) != 0x02014b50 || I32(zip, entry + 42) != read ||
                read > directory - 30 || I32(zip, read) != 0x04034b50 || (U16(zip, read + 6) & 9) != 0) return zip;
            int header = 30 + U16(zip, read + 26) + U16(zip, read + 28);
            int size = I32(zip, read + 22), packed = I32(zip, read + 18);
            if (packed < 0 || size < 0 || packed > directory - read - header ||
                I32(zip, entry + 20) != packed || I32(zip, entry + 24) != size) return zip;

            var smaller = default(ArraySegment<byte>);
            if (size >= 8 * 1024 && size <= 32 * 1024 * 1024 && U16(zip, read + 8) == 8)
            {
                var bytes = new byte[size];
                using (var input = new MemoryStream(zip, read + header, packed))
                using (var stream = new DeflateStream(input, CompressionMode.Decompress))
                {
                    for (int at = 0; at < size; )
                    {
                        int got = stream.Read(bytes, at, size - at);
                        if (got == 0) throw new InvalidDataException();
                        at += got;
                    }
                    if (stream.ReadByte() != -1) throw new InvalidDataException();
                }
                if (encoder == null) encoder = new PortableDeflate();
                smaller = encoder.Encode(bytes);
            }
            Set(result, entry + 42, write);
            if (smaller.Count > 0 && smaller.Count < packed)
            {
                Buffer.BlockCopy(zip, read, result, write, header);
                Set(result, write + 18, smaller.Count);
                Set(result, entry + 20, smaller.Count);
                Buffer.BlockCopy(smaller.Array, smaller.Offset, result, write + header, smaller.Count);
                write += header + smaller.Count;
            }
            else
            {
                Buffer.BlockCopy(zip, read, result, write, header + packed);
                write += header + packed;
            }
            read += header + packed;
            int record = 46 + U16(zip, entry + 28) + U16(zip, entry + 30) + U16(zip, entry + 32);
            if (record > end - entry) return zip;
            entry += record;
        }
        if (read != directory || entry != end || write == read) return zip;
        Set(result, end + 16, write);
        Buffer.BlockCopy(result, directory, result, write, zip.Length - directory);
        Array.Resize(ref result, zip.Length - (directory - write));
        return result;
    }

    static int U16(byte[] bytes, int at) { return BitConverter.ToUInt16(bytes, at); }
    static int I32(byte[] bytes, int at) { return BitConverter.ToInt32(bytes, at); }
    static void Set(byte[] bytes, int at, int value) { Buffer.BlockCopy(BitConverter.GetBytes(value), 0, bytes, at, 4); }

    // RFC 1951. Each block has a literal/length tree and a distance tree. Codes
    // are written in reverse, with the low bits of each byte sent first.
    MemoryStream packed;
    uint word;
    int bits;

    void Send(int value, int width)
    {
        word |= (uint)value << bits;
        for (bits += width; bits >= 8; bits -= 8) { packed.WriteByte((byte)word); word >>= 8; }
    }

    void Align() { Send(0, -bits & 7); }

    // Canonical Huffman codes. Raise the floor on rare symbols only when a tree is too deep.
    // At most 286 symbols and fewer than twice that many tree nodes.
    readonly int[] symbols = new int[286], weights = new int[572], parents = new int[572], levels = new int[572];

    sealed class Tree
    {
        internal readonly int[] Size, Code;
        internal readonly int Count;

        internal Tree(PortableDeflate work, int[] freq, int limit)
        {
            // Frequencies fit in 16 bits per block. The low nine bits preserve
            // symbol order on ties, including spare leaves for a small alphabet.
            int n = 0;
            int[] order = work.symbols;
            for (int i = 0; i < freq.Length; i++)
                if (freq[i] != 0) order[n++] = (freq[i] << 9) | i;
            for (int i = 0; n < 2; i++) if (freq[i] == 0) order[n++] = i;
            Array.Sort(order, 0, n);
            for (int i = 0; i < n; i++)
            {
                order[i] &= 511;
                Count = Math.Max(Count, order[i] + 1);
            }
            int[] parent = work.parents, weight = work.weights, depth = work.levels;
            Size = new int[freq.Length];
            for (int floor = 1; ; floor *= 2)
            {
                for (int i = 0; i < n; i++) weight[i] = Math.Max(freq[order[i]], floor);
                int low = 0, next = n;
                for (int i = n; i < n * 2 - 1; i++)
                {
                    // The remaining leaves and the combined nodes are both
                    // in increasing order. Take the two least frequent.
                    int x = low < n && (next == i || weight[low] <= weight[next]) ? low++ : next++;
                    int y = low < n && (next == i || weight[low] <= weight[next]) ? low++ : next++;
                    weight[i] = weight[x] + weight[y];
                    parent[x] = parent[y] = i;
                }
                int longest = 0;
                depth[n * 2 - 2] = 0;
                for (int i = n * 2 - 3; i >= 0; i--)
                {
                    depth[i] = 1 + depth[parent[i]];
                    longest = Math.Max(longest, depth[i]);
                }
                if (longest <= limit) break;
            }
            for (int i = 0; i < n; i++) Size[order[i]] = depth[i];
            Code = new int[freq.Length];
            int c = 0;
            for (int w = 1; w <= limit; w++, c <<= 1)
                for (int i = 0; i < Count; i++)
                    if (Size[i] == w)
                    {
                        int v = 0;
                        for (int j = 0; j < w; j++) v = (v << 1) | ((c >> j) & 1);
                        Code[i] = v;
                        c++;
                    }
            if (c != 2 << limit) throw new InvalidDataException("Invalid code lengths.");
        }
    }

    void Write(Tree t, int k) { Send(t.Code[k], t.Size[k]); }

    // The header itself is compressed. Runs of repeated lengths take code 16
    // and runs of zeroes take code 17 or 18.
    static readonly int[] widths = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };
    void Header(Tree symbols, Tree offsets)
    {
        var runs = new List<int>();
        var a = symbols.Size.Take(symbols.Count).Concat(offsets.Size.Take(offsets.Count)).ToArray();
        int[] freq = new int[19];
        for (int i = 0; i < a.Length;)
        {
            int value = a[i], repeat = 1;
            while (i + repeat < a.Length && a[i + repeat] == value) repeat++;
            i += repeat;
            if (value != 0) { runs.Add(value); repeat--; }
            while (repeat >= 3)
            {
                int take = Math.Min(value == 0 ? 138 : 6, repeat);
                if (value != 0) runs.Add(16 | ((take - 3) << 5));
                else runs.Add(take >= 11 ? 18 | ((take - 11) << 5) : 17 | ((take - 3) << 5));
                repeat -= take;
            }
            while (repeat-- > 0) runs.Add(value);
        }
        foreach (int x in runs) freq[x & 31]++;
        var tree = new Tree(this, freq, 7);
        int used = 19;
        while (used > 4 && tree.Size[widths[used - 1]] == 0) used--;
        Send(symbols.Count - 257, 5); Send(offsets.Count - 1, 5); Send(used - 4, 4);
        for (int i = 0; i < used; i++) Send(tree.Size[widths[i]], 3);
        foreach (int x in runs)
        {
            int c = x & 31;
            Write(tree, c);
            if (c >= 16) Send(x >> 5, c == 16 ? 2 : c == 17 ? 3 : 7);
        }
    }

    static readonly int[] lengths = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27,
        31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
    static readonly int[] offsets = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129,
        193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
    static readonly int[] lengthCode = Codes(258, lengths), distanceCode = Codes(32768, offsets);

    static int[] Codes(int max, int[] starts)
    {
        var a = new int[max + 1]; int k = 0;
        for (int i = starts[0]; i <= max; i++)
        {
            if (k + 1 < starts.Length && i == starts[k + 1]) k++;
            a[i] = k;
        }
        return a;
    }

    static int LengthBits(int x) { return x == 28 ? 0 : Math.Max(0, (x >> 2) - 1); }
    static int OffsetBits(int x) { return Math.Max(0, (x >> 1) - 1); }

    // A chain per three-byte prefix, covering the last 32 KiB. Each longer
    // match supplies the nearest distance for the lengths it adds. Pack its
    // distance and length into one int (the longest match is 258 bytes).
    readonly int[] head = new int[131072], prev = new int[32768];
    readonly List<int> matches = new List<int>();
    const int BlockBytes = 60 * 1024;   // a stored block must fit in 16 bits
    readonly int[] from = new int[BlockBytes + 1], path = new int[BlockBytes + 1];
    int[] step = new int[BlockBytes], bestSteps = new int[BlockBytes];
    byte[] data;

    void Find(int start, int count)
    {
        matches.Clear();
        for (int i = 0; i < count; i++)
        {
            int p = start + i;
            from[i] = matches.Count;
            if (p + 2 >= data.Length) continue;
            uint prefix = (uint)(data[p] | data[p + 1] << 8 | data[p + 2] << 16);
            int h = (int)(unchecked(prefix * 2654435761u) >> 15);
            int at = head[h] - 1;
            prev[p & 32767] = at; head[h] = p + 1;
            int limit = Math.Min(count - i, 258), best = 2;
            for (int tries = 0; best < limit && at >= 0 && p - at <= 32768 && tries < 512; tries++)
            {
                if (data[at + best] == data[p + best] && data[p] == data[at] && data[p + 1] == data[at + 1])
                {
                    int k = 2;
                    while (k < limit && data[p + k] == data[at + k]) k++;
                    if (k > best)
                    {
                        best = k;
                        matches.Add(((p - at) << 9) | k);
                    }
                }
                if (p - at == 32768) break;
                at = prev[at & 32767];
            }
        }
        from[count] = matches.Count;
    }

    // Estimate costs in 64ths of a bit. Start with fixed prices, then use
    // frequencies. Refine the final parse with the actual Huffman lengths.
    static int[] Cost(int[] freq, int symbols, int initial, Tree exact)
    {
        int total = freq == null ? 0 : freq.Sum();
        if (total == 0) return Enumerable.Repeat(initial * 64, symbols).ToArray();
        return freq.Select((k, i) => exact != null && exact.Size[i] > 0 ? 64 * exact.Size[i] :
            (int)(Math.Log(total / Math.Max(0.5, k), 2) * 64 + 0.5)).ToArray();
    }

    readonly int[] frequencies = new int[286], jumpsUsed = new int[30], sizeCost = new int[259];

    void Block(int start, int count, int last)
    {
        int[] literals = null, distances = null;
        int size = int.MaxValue;
        Tree main = null, dist = null;
        const int passes = 5;
        for (int pass = 0; pass < passes; pass++)
        {
            var literal = Cost(literals, 286, 8, pass == passes - 1 ? main : null);
            var away = Cost(distances, 30, 5, pass == passes - 1 ? dist : null);
            for (int k = 3; k <= 258; k++)
                sizeCost[k] = literal[257 + lengthCode[k]] + 64 * LengthBits(lengthCode[k]);
            for (int k = 0; k < 30; k++) away[k] += 64 * OffsetBits(k);

            // For every suffix choose a literal or a back reference including
            // the cost of everything after it. A shorter match can cost less.
            path[count] = 0;
            for (int i = count - 1; i >= 0; i--)
            {
                int cost = literal[data[start + i]] + path[i + 1], action = 1, k = 3;
                for (int j = from[i]; j < from[i + 1]; j++)
                {
                    int v = matches[j], d = v >> 9, stop = v & 511;
                    int extra = away[distanceCode[d]];
                    for (; k <= stop; k++)
                    {
                        int bitsHere = sizeCost[k] + extra + path[i + k];
                        if (bitsHere < cost) { cost = bitsHere; action = d << 9 | k; }
                    }
                }
                path[i] = cost; step[i] = action;
            }
            literals = frequencies;
            distances = jumpsUsed;
            Array.Clear(literals, 0, literals.Length);
            Array.Clear(distances, 0, distances.Length);
            literals[256]++;
            for (int i = 0; i < count; i += step[i] & 511)
            {
                if (step[i] == 1) literals[data[start + i]]++;
                else { literals[257 + lengthCode[step[i] & 511]]++; distances[distanceCode[step[i] >> 9]]++; }
            }
            var values = new Tree(this, literals, 15);
            var jumps = new Tree(this, distances, 15);
            int score = 0;
            for (int i = 0; i < literals.Length; i++)
                score += literals[i] * (values.Size[i] + (i < 257 ? 0 : LengthBits(i - 257)));
            for (int i = 0; i < distances.Length; i++) score += distances[i] * (jumps.Size[i] + OffsetBits(i));
            if (score < size)
            {
                int[] previous = bestSteps;
                bestSteps = step;
                step = previous;
                size = score; main = values; dist = jumps;
            }
            else if (pass > 1) break;
        }
        // The language packs in particular can already be dense enough to store.
        if (size >= count * 8 - 160)
        {
            Send(last, 3); Align(); Send(count,16); Send(count ^ 65535,16);
            packed.Write(data, start, count);
            return;
        }
        Send(last | 4, 3); Header(main, dist);
        for (int i = 0; i < count; i += bestSteps[i] & 511)
        {
            if (bestSteps[i] == 1) Write(main, data[start + i]);
            else
            {
                int length = bestSteps[i] & 511, delta = bestSteps[i] >> 9;
                int x = lengthCode[length], y = distanceCode[delta];
                Write(main, 257 + x); Send(length - lengths[x], LengthBits(x));
                Write(dist, y); Send(delta - offsets[y], OffsetBits(y));
            }
        }
        Write(main, 256);
    }

    // Split at large changes in byte frequencies (e.g. code to metadata).
    static readonly double[] weightsByCount = Enumerable.Range(0, 1024).Select(Weight).ToArray();
    static double Weight(int n) { return n == 0 ? 0 : n * Math.Log(n, 2); }

    static double Weight(int[] counts)
    {
        double sum = 0;
        foreach (int n in counts)
            sum += n < weightsByCount.Length ? weightsByCount[n] : Weight(n);
        return sum;
    }

    int Cut(int start, int limit)
    {
        const int sample = 256;
        if (limit < 8 * sample) return limit;
        int[] left = new int[256], right = new int[256];
        for (int i = 0; i < limit; i++) right[data[start + i]]++;
        double total = Weight(limit) - Weight(right);
        double best = 3072;
        int cut = limit;
        for (int i = sample; i <= limit - sample; i += sample)
        {
            for (int k = i - sample; k < i; k++)
            {
                int value = data[start + k];
                left[value]++;
                right[value]--;
            }
            double saved = total - Weight(i) - Weight(limit - i)
                + Weight(left) + Weight(right);
            if (saved > best) { best = saved; cut = i; }
        }
        return cut;
    }

    ArraySegment<byte> Encode(byte[] source)
    {
        data = source;
        if (packed == null) packed = new MemoryStream(source.Length);
        else
        {
            // Start a new stream. Clearing the chain heads makes every
            // previous match unreachable. Align already emptied the bit buffer.
            Array.Clear(head, 0, head.Length);
            packed.SetLength(0);
            if (source.Length > packed.Capacity) packed.Capacity = source.Length;
        }
        int start = 0;
        do
        {
            int take = Cut(start, Math.Min(BlockBytes, data.Length - start));
            Find(start, take);
            Block(start, take, start + take == data.Length ? 1 : 0);
            start += take;
        } while (start < data.Length);
        Align();
        data = null;
        // Shrink copies the winning bytes before the next entry reuses this buffer.
        return new ArraySegment<byte>(packed.GetBuffer(), 0, (int)packed.Length);
    }
}
