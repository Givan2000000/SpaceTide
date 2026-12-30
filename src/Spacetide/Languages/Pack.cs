using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

/// <summary>
/// A step of the build (Pack.targets): writes the translations as Core\Translation.cs reads them, and for the paste window as
/// Core\TextPack.cs does.  The English keys are stored once and each language by itself, so that a run opens its own only, and in
/// English none.
/// </summary>
public class PackSpaceTideLanguages : Microsoft.Build.Utilities.Task
{
    public Microsoft.Build.Framework.ITaskItem[] Sources { get; set; }
    public string Destination { get; set; }
    /// <summary>The texts of the program that asks, a line each; without it, all of them are packed.</summary>
    public string KeyFile { get; set; }
    /// <summary>Instead of translations, a text that is packed as it is.</summary>
    public string Text { get; set; }

    public override bool Execute()
    {
        Directory.CreateDirectory(Destination);
        if (!string.IsNullOrEmpty(Text))
        {
            Write(Path.GetFileNameWithoutExtension(Text), File.ReadLines(Text));
            return true;
        }
        var used = string.IsNullOrEmpty(KeyFile) ? null : new HashSet<string>(File.ReadLines(KeyFile), StringComparer.Ordinal);
        var codes = Sources.Select(source => Path.GetFileNameWithoutExtension(source.ItemSpec)).ToArray();
        var languages = Sources.Select(source => Read(source.ItemSpec)).ToArray();
        // The entire source is checked in every build, also when only the paste window's texts are needed.
        var keys = languages[Array.FindIndex(codes, code => Whole(code) == null)].Keys.ToArray();
        for (int i = 0; i < languages.Length; i++)
        {
            if (Whole(codes[i]) == null ? keys.SequenceEqual(languages[i].Keys) : !languages[i].Keys.Except(keys, StringComparer.Ordinal).Any()) continue;
            throw new InvalidDataException("Translation keys do not match in " + Sources[i].ItemSpec);
        }
        if (used != null) keys = keys.Where(used.Contains).ToArray();
        if (keys.Length == 0) throw new InvalidDataException("No matching language keys.");

        Write("en", keys);
        // Build\Trim.cs numbers the texts from this list, never from the sources: one saved during a build would move every translation by a line.
        if (used == null) File.WriteAllLines(Path.Combine(Destination, "en.txt"), keys);
        Parallel.For(0, languages.Length, i =>
        {
            int whole = Array.IndexOf(codes, Whole(codes[i]));
            var from = whole < 0 ? keys : keys.Select(key => languages[whole][key]).ToArray();
            // (an empty line stands for a text that stays as it is: in English, or for a region as in its language)
            var rows = keys.Select((key, row) =>
            {
                string text;
                return !languages[i].TryGetValue(key, out text) || text == from[row] ? "" : text;
            }).ToArray();
            if (used != null) Write(codes[i], rows);   // the paste window reads its few texts at every start
            else WriteTranslation(codes[i], from, rows);
        });
        return true;
    }

    /// <summary>The mark of the whole text, then the pack.  It is read here once, so that no build has one that cannot be read.</summary>
    void WriteTranslation(string code, string[] from, string[] rows)
    {
        byte[] pack = Spacetide.Core.TranslationPack.Pack(from, rows), mark;
        if (!Spacetide.Core.TranslationPack.Read(from, pack, 0).SequenceEqual(rows))
            throw new InvalidDataException("The pack does not give its texts back: " + code);
        string text = string.Join("\n", rows.Select((row, i) => row.Length == 0 ? from[i] : row));
        using (var sha = System.Security.Cryptography.SHA256.Create())
            mark = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text));
        File.WriteAllBytes(Path.Combine(Destination, code + ".pack"), mark.Take(16).Concat(pack).ToArray());
    }

    /// <summary>A file for a region ("fr-CA") has only the texts that differ from its language ("fr").  As in UI\Words.cs.</summary>
    static string Whole(string code) { return code.Length == 5 && code[2] == '-' ? code.Substring(0, 2) : null; }

    static SortedDictionary<string, string> Read(string file)
    {
        var labels = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(file))
        {
            string[] pair = line.Split('\t');
            if (pair.Length != 2 || pair[0].Length == 0 || pair[1].Length == 0)
                throw new InvalidDataException("Expected a key and translation in " + file);
            labels.Add(pair[0], pair[1]);
        }
        return labels;
    }

    void Write(string code, IEnumerable<string> rows)
    {
        File.WriteAllBytes(Path.Combine(Destination, code + ".pack"), new Packer().Pack(string.Join("\n", rows)));
    }

    /// <summary>The other half of Core\TextPack.cs, which says how a text is packed: each step here is one of its steps turned round.</summary>
    sealed class Packer
    {
        // Model the length of a run at the front separately from the position
        // of the next letter. A position takes up to 16 bits, a run up to 31.
        const int Kinds = 3, Sizes = 16, Prefixes = 256;
        // Only the chance of a run depends on what came before. Pool the samples for the next position.
        const int Runs = 2 * Kinds, RunSize = Runs + Sizes, PlaceBits = RunSize + 31, RunBits = PlaceBits + Prefixes;
        readonly MemoryStream _data = new MemoryStream();
        readonly ushort[] _quick = Enumerable.Repeat((ushort)(1 << 15), RunBits + Prefixes).ToArray(), _slow;
        ulong _low;
        uint _range = uint.MaxValue;
        int _held = -1, _full;   // the byte a carry can still reach, and how many 0xff behind it

        internal Packer() { _slow = (ushort[])_quick.Clone(); }

        void Number(int value)
        {
            for (; value > 127; value >>= 7) _data.WriteByte((byte)(value & 127 | 128));
            _data.WriteByte((byte)value);
        }

        void Shift()
        {
            if (_low < 0xff000000 || _low > uint.MaxValue)
            {
                int carry = (int)(_low >> 32);
                if (_held >= 0) _data.WriteByte((byte)(_held + carry));
                for (; _full > 0; _full--) _data.WriteByte((byte)(0xff + carry));
                _held = (int)(_low >> 24 & 0xff);
            }
            else _full++;
            _low = (_low & 0xffffff) << 8;
        }

        void Bit(int about, int bit)
        {
            int quick = _quick[about], slow = _slow[about];
            uint zero = (_range >> 16) * (uint)(quick + 3 * slow >> 2);
            if (bit == 0)
            {
                _range = zero;
                _quick[about] = (ushort)(quick + (65280 - quick >> 2));
                _slow[about] = (ushort)(slow + (65280 - slow >> 7));
            }
            else
            {
                _low += zero;
                _range -= zero;
                _quick[about] = (ushort)(quick - (quick - 256 >> 2));
                _slow[about] = (ushort)(slow - (slow - 256 >> 7));
            }
            for (; _range < 1 << 24; _range <<= 8) Shift();
        }

        void WriteRun(int before, int count)
        {
            Bit(before, count == 0 ? 0 : 1);
            if (count > 0) Positive(count, RunSize, RunBits);
        }

        void Positive(int n, int size, int prefix)
        {
            int bits = 0;
            for (; n >> bits > 1; bits++) Bit(size + bits, 1);
            Bit(size + bits, 0);
            for (int k = bits - 1; k >= 0; k--) Bit(prefix + (((1 << bits) + (n >> k + 1)) & (Prefixes - 1)), n >> k & 1);
        }

        internal byte[] Pack(string text)
        {
            int length = text.Length;
            // Group similar beginnings of words, with upper and lower case beside
            // one another. Each code unit keeps its own place in the alphabet.
            var alphabet = text.Distinct().OrderBy(c => char.ToUpperInvariant(c)).ThenBy(c => c).ToArray();
            var rank = new char[char.MaxValue + 1];
            for (int i = 0; i < alphabet.Length; i++) rank[alphabet[i]] = (char)i;
            var reversed = new char[length];
            for (int i = 0; i < length; i++) reversed[i] = rank[text[length - 1 - i]];
            string sequence = new string(reversed);
            string round = sequence + sequence;
            var places = Enumerable.Range(0, length).ToArray();
            Array.Sort(places, (a, b) => string.CompareOrdinal(round, a, round, b, length));
            var latest = (char[])alphabet.Clone();
            Number(length);
            Number(length == 0 ? 0 : Array.IndexOf(places, 0));   // An empty text has no first place. Number cannot write -1.
            Number(latest.Length);
            for (int i = 0; i < latest.Length; i++)
            {
                int step = latest[i] - (i == 0 ? 0 : latest[i - 1]);
                Number((step << 1) ^ (step >> 31));   // small steps in either direction
            }

            int run = 0, context = 0;
            foreach (int at in places)
            {
                char letter = alphabet[round[at + length - 1]];
                if (letter == latest[0]) { run++; continue; }
                WriteRun(context, run);
                int place = Array.IndexOf(latest, letter);
                Positive(place, Runs, PlaceBits);
                // Only the second letter can displace the first, and only
                // when the previous letter was not at the front either.
                int to = place == 1 && context != 0 && run == 0 ? 0 : 1;
                for (int k = place; k > to; k--) latest[k] = latest[k - 1];
                latest[to] = letter;
                context = Math.Min(place, Kinds - 1) + (run == 0 ? 0 : Kinds);
                run = 0;
            }
            if (run > 0) WriteRun(context, run);
            for (int i = 0; i < 5; i++) Shift();
            return _data.ToArray();
        }
    }
}
