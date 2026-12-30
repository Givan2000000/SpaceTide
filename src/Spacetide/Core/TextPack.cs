using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Spacetide.Core
{
    /// <summary>
    /// The packed texts of a language.  Sorting every place of the text by what follows it brings equal letters together
    /// (Burrows and Wheeler), and each letter is then told by how lately it was seen last, bit by bit, with the chance of
    /// each bit learned on the way.  That takes a quarter less room than Deflate, and only this file is needed to read it.
    /// Languages\Pack.targets writes the packs.
    /// </summary>
    internal sealed class TextPack
    {
        // Model the length of a run at the front separately from the position
        // of the next letter. A position takes up to 16 bits, a run up to 31.
        const int Kinds = 3, Sizes = 16, Prefixes = 256;
        const int Runs = 2 * Kinds, RunSize = Runs + Sizes, PlaceBits = RunSize + 31, RunBits = PlaceBits + Prefixes;
        readonly byte[] _data;
        int _at;
        uint _code, _range = uint.MaxValue;
        // two chances of each bit being 0, one learning quickly and one slowly
        struct Chances { internal ushort Quick, Slow; }
        readonly Chances[] _chances = new Chances[RunBits + Prefixes];

        TextPack(byte[] data)
        {
            _data = data;
            for (int i = 0; i < _chances.Length; i++) _chances[i].Quick = _chances[i].Slow = 1 << 15;
        }

        int Number()
        {
            int value = 0, shift = 0, next;
            do
            {
                next = _data[_at++];
                value |= (next & 127) << shift;
                shift += 7;
            }
            while (next > 127);
            return value;
        }

#if !NATIVE_PASTE
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        int Bit(int about)
        {
            ref var chance = ref _chances[about];
            int quick = chance.Quick, slow = chance.Slow;
            uint zero = (_range >> 16) * (uint)(quick + 3 * slow >> 2);
            int bit;
            if (_code < zero)
            {
                _range = zero;
                chance.Quick = (ushort)(quick + (65280 - quick >> 2));
                chance.Slow = (ushort)(slow + (65280 - slow >> 7));
                bit = 0;
            }
            else
            {
                _code -= zero;
                _range -= zero;
                chance.Quick = (ushort)(quick - (quick - 256 >> 2));
                chance.Slow = (ushort)(slow - (slow - 256 >> 7));
                bit = 1;
            }
            while (_range < 1 << 24)
            {
                _range <<= 8;
                _code = _code << 8 | (_at < _data.Length ? _data[_at] : 0u);
                _at++;
            }
            return bit;
        }

        int Positive(int size, int prefix)
        {
            int bits = 0;
            while (Bit(size + bits) != 0)
                if (++bits > 30) throw new InvalidDataException();
            int n = 1;
            for (int k = 0; k < bits; k++) n = n << 1 | Bit(prefix + (((1 << bits) + n) & (Prefixes - 1)));
            return n;
        }

        internal static string[] Rows(string name)
        {
#if NATIVE_PASTE
            var data = PastePacks.Get(name);
#else
            using var pack = typeof(TextPack).Assembly.GetManifestResourceStream(name);
            var data = new byte[pack.Length];
            for (int read = 0; read < data.Length;)
            {
                int more = pack.Read(data, read, data.Length - read);
                if (more == 0) throw new EndOfStreamException();
                read += more;
            }
#endif
            return new TextPack(data).Rows();
        }

        string[] Rows()
        {
            int length = Number(), start = Number(), letters = Number();
            // Use a dense alphabet: a single wide character need not make a table of 65,536 counts.
            var alphabet = new char[letters];
            var latest = new ushort[letters];
            int newline = -1;
            for (int i = 0, code = 0; i < letters; i++)
            {
                int step = Number();
                alphabet[i] = (char)(code += (step >> 1) ^ -(step & 1));
                if (code == '\n') newline = i;
                latest[i] = (ushort)i;
            }
            for (int i = 0; i < 4; i++) _code = _code << 8 | _data[_at++];

            var sorted = new int[length];
            var from = new int[letters + 1];   // where the places that begin with a letter start
            int context = 0;
            for (int i = 0; i < length;)
            {
                bool run = Bit(context) != 0;
                if (run)
                {
                    int count = Positive(RunSize, RunBits);
                    if (count > length - i) throw new InvalidDataException();
                    ushort first = latest[0];
                    from[first + 1] += count;
                    for (int end = i + count; i < end; i++) sorted[i] = first;
                    if (i == length) break;
                }
                int place = Positive(Runs, PlaceBits);
                ushort letter = latest[place];
                int to = place == 1 && context != 0 && !run ? 0 : 1;
                if (place > 32) Array.Copy(latest, to, latest, to + 1, place - to);
                else for (int k = place; k > to; k--) latest[k] = latest[k - 1];
                latest[to] = letter;
                sorted[i++] = letter;
                from[letter + 1]++;
                context = Math.Min(place, Kinds - 1) + (run ? Kinds : 0);
            }
            // The frequency table already tells us exactly how many lines there are.
            // Decode one line at a time so neither a whole string nor Split's index of
            // every possible separator has to live alongside the two sorting arrays.
            var rows = new string[1 + (newline < 0 ? 0 : from[newline + 1])];
            for (int i = 1; i < from.Length; i++) from[i] += from[i - 1];
            // Keep a letter and the next place in the same word. Only an unusually
            // large text with a wide alphabet needs a separate array of letters.
            int bits = 0;
            while (1L << bits < length) bits++;
            int mask = (int)((1L << bits) - 1);
            var wide = (long)letters << bits > 1L << 32 ? new ushort[length] : null;
            for (int i = 0; i < length; i++)
            {
                int letter = sorted[i];
                if (wide != null) wide[i] = (ushort)letter;
                sorted[i] = letter << bits | from[letter]++;
            }
            // The packer sorted the text backwards, so reconstruction starts at the beginning.
            // Leave room for long translated instructions without growing the buffer at startup.
            var line = new char[1024];
            int row = 0, used = 0;
            for (int i = 0; i < length; i++)
            {
                int entry = sorted[start];
                int letter = wide == null ? (int)((uint)entry >> bits) : wide[start];
                start = entry & mask;
                if (letter == newline)
                {
                    rows[row++] = new string(line, 0, used);
                    used = 0;
                    continue;
                }
                if (used == line.Length) Array.Resize(ref line, used * 2);
                line[used++] = alphabet[letter];
            }
            rows[row] = new string(line, 0, used);
            return rows;
        }
    }
}
