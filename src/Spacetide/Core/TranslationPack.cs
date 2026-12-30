namespace Spacetide.Core
{
    // (in here, because the build reads this file behind Pack.cs, as one)
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    /// <summary>
    /// A translation, packed a fifth tighter than <see cref="TextPack"/> packs it, but slower to read: Core\Translation.cs keeps
    /// what was read.  Each letter is told bit by bit, and how likely each bit is gets guessed from the letters before it and from
    /// the row it translates: the same English word mostly becomes the same word again.  The better the guess, the less has to be
    /// written.  Packing and reading take exactly the same steps, in whole numbers only, so that every PC guesses alike.
    /// Languages\Pack.cs packs with this file too, which is why it keeps to the C# the build's own compiler knows.
    /// </summary>
    internal sealed class TranslationPack
    {
        // What the next letter is guessed from (Clue), and what is weighed for each bit: two numbers for each clue, the letter
        // that came next the last time, the letter that comes next in the other language, and one that is always the same.
        const int Clues = 8, Inputs = 2 * Clues + 3, Again = 2 * Clues, Copied = Again + 1, Always = Again + 2;
        const int PlaceBits = 18, RepeatBits = 16, Even = 1 << 15;

        internal static byte[] Pack(string[] from, string[] rows)
        {
            var pack = new TranslationPack(new Bits(null));
            pack.Alphabet(rows);
            pack.Rows(from, rows, null);
            return pack._bits.Written();
        }

        /// <summary>The rows, given the texts they translate.  <paramref name="start"/> is where they begin in the data.</summary>
        internal static string[] Read(string[] from, byte[] data, int start)
        {
            var pack = new TranslationPack(new Bits(new MemoryStream(data, start, data.Length - start)));
            pack.Alphabet(null);
            var rows = new string[from.Length];
            pack.Rows(from, null, rows);
            return rows;
        }

        readonly Bits _bits;
        readonly List<int> _told = new List<int>(1 << 18);   // every letter so far, by its place in the alphabet

        // the letters as the leaves of a tree, those used most near its root: a branch is a number, a leaf ~letter
        char[] _letters;
        int[] _zero, _one, _depth;
        ulong[] _path;

        // For each clue, how likely a bit is a 1 at a branch, how often that was seen, and a mark that tells two clues in one place apart.
        readonly ushort[] _chance = new ushort[Clues << PlaceBits];
        readonly byte[] _seen = new byte[Clues << PlaceBits], _mark = new byte[Clues << PlaceBits];
        readonly uint[] _clue = new uint[Clues];
        readonly int[] _place = new int[Clues], _input = new int[Inputs];
        // Two sets of weights, picked by different things, and what a guess turned out to be worth after each letter.
        readonly int[] _byRepeat = new int[8 * 3 * 32 * Inputs], _byBranch = new int[9 * 256 * Inputs];
        readonly ushort[] _worth = new ushort[1024 * 33];

        TranslationPack(Bits bits)
        {
            _bits = bits;
            for (int i = 0; i < _chance.Length; i++) _chance[i] = Even;
            for (int i = 0; i < _byRepeat.Length; i++) _byRepeat[i] = 10000;
            for (int i = 0; i < _byBranch.Length; i++) _byBranch[i] = 10000;
            for (int i = 0; i < _worth.Length; i++) _worth[i] = (ushort)(Chance((i % 33 - 16) * 128) * 16);
        }

        /// <summary>The letters in use, and roughly how often each is.</summary>
        void Alphabet(string[] rows)
        {
            var uses = new SortedDictionary<char, int>();
            if (rows != null)
            {
                uses['\n'] = rows.Length;
                foreach (string row in rows)
                    foreach (char letter in row)
                    {
                        int count;
                        uses.TryGetValue(letter, out count);
                        uses[letter] = count + 1;
                    }
            }
            _letters = new char[_bits.Number(uses.Count)];
            uses.Keys.CopyTo(_letters, 0);
            var often = new long[_letters.Length];
            for (int i = 0, before = 0; i < _letters.Length; i++)
            {
                before += _bits.Number(_letters[i] - before);
                _letters[i] = (char)before;
                int size = 0;
                if (rows != null)
                    while (uses[_letters[i]] >> size + 1 != 0) size++;
                often[i] = 1L << _bits.Plain(size, 5);
            }
            Tree(often);
        }

        void Tree(long[] often)
        {
            int letters = often.Length;
            _zero = new int[letters];
            _one = new int[letters];
            _depth = new int[letters];
            _path = new ulong[letters];
            var open = new SortedSet<KeyValuePair<long, int>>(new ByUse());
            for (int i = 0; i < letters; i++) open.Add(new KeyValuePair<long, int>(often[i], ~i));
            for (int branch = 0; open.Count > 1; branch++)
            {
                var zero = open.Min;
                open.Remove(zero);
                var one = open.Min;
                open.Remove(one);
                _zero[branch] = zero.Value;
                _one[branch] = one.Value;
                open.Add(new KeyValuePair<long, int>(zero.Key + one.Key, branch));
            }
            Walk(open.Min.Value, 0, 0);
        }

        sealed class ByUse : IComparer<KeyValuePair<long, int>>
        {
            public int Compare(KeyValuePair<long, int> a, KeyValuePair<long, int> b)
            {
                return a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Value.CompareTo(b.Value);
            }
        }

        void Walk(int at, ulong path, int depth)
        {
            if (at < 0)
            {
                _path[~at] = path;
                _depth[~at] = depth;
                return;
            }
            Walk(_zero[at], path << 1, depth + 1);
            Walk(_one[at], path << 1 | 1, depth + 1);
        }

        /// <summary>Which way a letter goes at a branch it reaches: 1 or -1, or 0 for no letter, or one that is told already.</summary>
        int Way(int letter, int depth)
        {
            if (letter < 0 || depth >= _depth[letter]) return 0;
            return (_path[letter] >> _depth[letter] - 1 - depth & 1) != 0 ? 1 : -1;
        }

        void Rows(string[] from, string[] rows, string[] read)
        {
            var places = new Dictionary<char, int>();
            for (int i = 0; i < _letters.Length; i++) places.Add(_letters[i], i);
            var latest = new int[1 << RepeatBits];   // where the last four letters were seen before
            int repeat = 0, same = 0;                // the letter that followed there, and for how long both were the same
            var words = new List<uint>();
            var line = new StringBuilder();
            for (int row = 0; row < from.Length; row++)
            {
                string source = from[row], text = rows == null ? null : rows[row];
                uint whole = Words(source, words), word = 0, wordBefore = 0;
                int done = 0, next = -1;             // the words told in this row, and the letter after those just copied from the source
                char before = '\0', letter;
                line.Clear();
                for (int i = 0; ; i++)
                {
                    if (i > ushort.MaxValue) throw new InvalidDataException("A translation cannot be read.");
                    int about = Math.Min(done, words.Count - 1);
                    char copy = next < 0 ? '\0' : next < source.Length ? source[next] : '\n';
                    uint a = Told(1), b = Told(2), c = Told(3);
                    _clue[0] = Mix(Mix(1, a), Mix(b, c));
                    _clue[1] = Mix(Mix(Mix(2, a), Mix(b, c)), Mix(Mix(Told(4), Told(5)), Told(6)));
                    _clue[2] = Mix(Mix(3, word), a);
                    _clue[3] = Mix(Mix(4, word), words[about]);
                    _clue[4] = Mix(Mix(5, word), words[Math.Min(about + 1, words.Count - 1)]);
                    _clue[5] = Mix(Mix(6, copy), a);
                    _clue[6] = Mix(Mix(Mix(7, (uint)Math.Max(-3, Math.Min(source.Length - i, 12))), a), i == 0 ? whole : 0);
                    _clue[7] = Mix(Mix(8, word), wordBefore);
                    int expected;
                    if (copy == '\0' || !places.TryGetValue(copy, out expected)) expected = -1;
                    int told = text == null ? -1 : places[i < text.Length ? text[i] : '\n'];
                    told = Letter(told, same > 0 ? _told[repeat] : -1, same, expected, done == 0 ? 0 : word != 0 ? 1 : 2);
                    letter = _letters[told];

                    if (same > 0 && _told[repeat] == told) { same++; repeat++; }
                    else same = 0;
                    _told.Add(told);
                    int count = _told.Count;
                    if (count >= 4)
                    {
                        uint key = Mix(Mix(Mix(Told(1), Told(2)), Told(3)), Told(4)) >> 32 - RepeatBits;
                        if (same == 0 && latest[key] > 0)
                        {
                            repeat = latest[key];
                            while (same < 20 && same < repeat && _told[repeat - 1 - same] == _told[count - 1 - same]) same++;
                        }
                        latest[key] = count;
                    }
                    if (letter == '\n') break;
                    line.Append(letter);
                    if (InWord(letter)) word = Mix(word + 1, Small(letter));
                    else
                    {
                        if (word != 0) { wordBefore = word; done++; }
                        if (letter != ' ') wordBefore = letter;
                        word = 0;
                    }
                    next = next >= 0 && next < source.Length && source[next] == letter ? next + 1 : After(source, before, letter, i);
                    before = letter;
                }
                if (read != null) read[row] = line.ToString();
            }
        }

        /// <summary>The letter told so many letters ago.</summary>
        uint Told(int ago) { return _told.Count < ago ? 0 : (uint)_told[_told.Count - ago] + 1; }

        /// <summary>Where the source goes on after the last two letters told; from its first placeholder at a "{".</summary>
        static int After(string source, char before, char letter, int told)
        {
            if (told > 0)
                for (int i = source.Length - 1; i > 0; i--)
                    if (source[i] == letter && source[i - 1] == before) return i + 1;
            int first = letter == '{' ? source.IndexOf('{') : -1;
            return first < 0 ? -1 : first + 1;
        }

        /// <summary>The words and signs of a row, each as a number, and one number for them all.</summary>
        static uint Words(string row, List<uint> words)
        {
            words.Clear();
            uint word = 0, whole = 0;
            for (int i = 0; i <= row.Length; i++)
            {
                if (i < row.Length && InWord(row[i])) { word = Mix(word + 1, Small(row[i])); continue; }
                if (word != 0) words.Add(word);
                word = 0;
                if (i < row.Length && row[i] != ' ') words.Add(row[i]);
            }
            if (words.Count == 0) words.Add(0);
            foreach (uint one in words) whole = Mix(whole, one);
            return whole;
        }

        // (Not what Windows calls a letter, or its capital: that differs between its versions, and both sides have to agree.)
        static bool InWord(char c)
        {
            if (c > 127) return !(c >= 0x2010 && c <= 0x206F) && !(c >= 0x3000 && c <= 0x3002);
            return c >= '0' && c <= '9' || (c | 32) >= 'a' && (c | 32) <= 'z' || c == '{' || c == '}';
        }

        static uint Small(char c)
        {
            bool capital = c >= 'A' && c <= 'Z' || c >= 0xC0 && c <= 0xDE || c >= 0x391 && c <= 0x3A9 || c >= 0x410 && c <= 0x42F;
            return capital ? c + 32u : c;
        }

        static uint Mix(uint a, uint b)
        {
            uint mixed = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u) * 0x85EBCA6Bu;
            mixed = (mixed ^ mixed >> 15) * 0x2545F491u;
            return mixed ^ mixed >> 13;
        }

        /// <summary>One letter: the one given, or without one (-1) the one that is read.</summary>
        int Letter(int told, int again, int same, int expected, int part)
        {
            int at = _zero.Length - 2, repeated = Math.Min(same, 7);
            uint after = Told(1);
            for (int depth = 0; at >= 0; depth++)
            {
                int againWay = Way(again, depth), copiedWay = Way(expected, depth);
                int first = ((repeated * 3 + part) * 32 + Math.Min(depth, 31)) * Inputs;
                int second = (((copiedWay + 1) * 3 + againWay + 1) * 256 + (at & 255)) * Inputs;
                long firstSum = 0, secondSum = 0;
                for (int clue = 0; clue < Clues; clue++)
                {
                    int place = _place[clue] = Place(clue, (_clue[clue] + (uint)at * 0x9E3779B1u) * 0x2545F491u);
                    int seen = _seen[place], chance = _chance[place];
                    _input[2 * clue] = seen == 0 ? 0 : Logit[chance >> 4];
                    _input[2 * clue + 1] = (chance - Even) * Math.Min(seen, 6) >> 7;
                }
                _input[Again] = againWay * Math.Min(same, 20) * 64;
                _input[Copied] = copiedWay * 256;
                _input[Always] = 256;
                for (int i = 0; i < Inputs; i++)
                {
                    firstSum += (long)_byRepeat[first + i] * _input[i];
                    secondSum += (long)_byBranch[second + i] * _input[i];
                }
                int firstGuess = (int)(firstSum >> 16), secondGuess = (int)(secondSum >> 16);
                int both = Math.Max(-2047, Math.Min(2047, firstGuess + secondGuess >> 1));
                int worth = (int)(after * 2 + (depth == 0 ? 1u : 0) & 1023) * 33 + (both + 2048 >> 7), between = both + 2048 & 127;
                int learned = _worth[worth] * (128 - between) + _worth[worth + 1] * between >> 7;
                int guess = Math.Max(24, Math.Min(65511, Chance(both) * 48 + learned >> 2));

                int bit = _bits.Bit(told < 0 ? 0 : Way(told, depth) > 0 ? 1 : 0, guess);

                int firstMiss = ((bit << 12) - Chance(firstGuess)) * 14, secondMiss = ((bit << 12) - Chance(secondGuess)) * 7;
                for (int i = 0; i < Inputs; i++)
                {
                    _byRepeat[first + i] += _input[i] * firstMiss + 8192 >> 14;
                    _byBranch[second + i] += _input[i] * secondMiss + 8192 >> 14;
                }
                if (between >= 64) worth++;
                _worth[worth] = (ushort)(_worth[worth] + (bit * 65535 - _worth[worth] >> 6));
                foreach (int place in _place)
                {
                    int seen = _seen[place], chance = _chance[place];
                    chance += (int)((long)(bit * 65535 - chance) * Step[seen] >> 16);
                    _chance[place] = (ushort)Math.Max(16, Math.Min(65519, chance));
                    if (seen < 255) _seen[place]++;
                }
                at = bit != 0 ? _one[at] : _zero[at];
            }
            return ~at;
        }

        /// <summary>The place of a clue at a branch.  One of two that has its mark, else the one used less, which is then its own.</summary>
        int Place(int clue, uint key)
        {
            int place = clue << PlaceBits | (int)(key >> 32 - PlaceBits), other = place ^ 1;
            byte mark = (byte)(key >> 4);
            if (_mark[place] == mark) return place;
            if (_mark[other] == mark) return other;
            if (_seen[other] < _seen[place]) place = other;
            _mark[place] = mark;
            _seen[place] = 0;
            _chance[place] = Even;
            return place;
        }

        // A chance of 0 to 4095, and the same as a number that can be added up: ln(chance / (1 - chance)), 256 for each whole.
        static readonly int[] Curve = { 2048, 2550, 2994, 3349, 3608, 3785, 3902, 3976, 4022, 4051, 4069, 4079, 4086, 4090, 4092, 4094, 4095 };
        static readonly short[] Logit = new short[4096];
        // how far a chance moves towards what came, by how often it was seen
        static readonly int[] Step = new int[256];

        static TranslationPack()
        {
            for (int number = -2047, chance = 0; number <= 2047; number++)
                for (; chance <= Chance(number); chance++) Logit[chance] = (short)number;
            for (int seen = 0; seen < Step.Length; seen++) Step[seen] = Math.Max(131072 / (2 * seen + 3), 1638);
        }

        static int Chance(int number)
        {
            int size = Math.Min(Math.Abs(number), 2047), at = size >> 7, between = size & 127;
            int chance = Curve[at] * (128 - between) + Curve[at + 1] * between + 64 >> 7;
            return number < 0 ? 4096 - chance : Math.Min(chance, 4095);
        }

        /// <summary>Bits, each written with the less room the likelier it was (arithmetic coding); or read again.</summary>
        sealed class Bits
        {
            readonly Stream _data;
            readonly bool _reads;
            uint _low, _high = uint.MaxValue, _value;

            internal Bits(Stream data)
            {
                _reads = data != null;
                _data = data ?? new MemoryStream();
                for (int i = 0; _reads && i < 4; i++) Next();
            }

            void Next() { _value = _value << 8 | (uint)Math.Max(_data.ReadByte(), 0); }

            /// <summary>A bit, and how likely it is a 1, of 65536.  Reading gives the bit that was written.</summary>
            internal int Bit(int bit, int chance)
            {
                uint middle = _low + (uint)((ulong)(_high - _low) * (uint)chance >> 16);
                if (_reads) bit = _value <= middle ? 1 : 0;
                if (bit != 0) _high = middle;
                else _low = middle + 1;
                for (; ((_low ^ _high) & 0xFF000000) == 0; _low <<= 8, _high = _high << 8 | 255)
                    if (_reads) Next();
                    else _data.WriteByte((byte)(_high >> 24));
                return bit;
            }

            internal int Plain(int value, int bits)
            {
                int read = 0;
                while (--bits >= 0) read = read << 1 | Bit(value >> bits & 1, Even);
                return read;
            }

            internal int Number(int value)
            {
                int bits = 0;
                while (!_reads && value >> bits != 0) bits++;
                return Plain(value, Plain(bits, 5));
            }

            internal byte[] Written()
            {
                _data.WriteByte((byte)(_high >> 24));
                _data.WriteByte((byte)(_high >> 16));
                return ((MemoryStream)_data).ToArray();
            }
        }
    }
}
