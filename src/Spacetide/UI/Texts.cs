using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Spacetide.UI
{
    /// <summary>
    /// The longer texts of the program people run. The build takes them out of the code and packs them (Build\Trim.cs): the texts
    /// the languages translate, in the order of the language files, then the others. A sign of one or two bytes stands for a
    /// letter or for two other signs, so each text can be read by itself, and one is made when it is first asked for.
    /// The code keeps saying what it says in the source: a step of the build puts these calls in.
    /// </summary>
    internal sealed unsafe class Texts
    {
        static Texts _all;
        readonly byte* _data;
        readonly int _shorts, _translated;       // the signs of one byte; the texts the languages have
        readonly ushort[] _first, _second;       // what a sign stands for: two signs, or a letter and 0
        readonly ushort[] _length;               // the letters a sign stands for
        readonly int[] _starts;
        readonly string[] _made;

        Texts(UnmanagedMemoryStream pack)
        {
            _data = pack.PositionPointer;
            int at = 7, signs = Number(1) + 1, texts = Number(3);
            _shorts = _data[0];
            _translated = Number(5);
            _first = new ushort[signs];
            _second = new ushort[signs];
            _length = new ushort[signs];
            for (int sign = 1; sign < signs; sign++)
            {
                int first = Sign(ref at);
                if (first == 0) { _first[sign] = (ushort)Number(at); at += 2; }
                else { _first[sign] = (ushort)first; _second[sign] = (ushort)Sign(ref at); }
            }
            _starts = new int[texts];
            _made = new string[texts];
            for (int text = 0; text < texts; text++)
            {
                _starts[text] = at;
                int length = _data[at++];
                if (length == 255) { length = Number(at); at += 2; }
                at += length;
            }
        }

        int Number(int at) => _data[at] | _data[at + 1] << 8;

        int Sign(ref int at)
        {
            int sign = _data[at++];
            return sign < _shorts ? sign : _shorts + (sign - _shorts << 8 | _data[at++]);
        }

        int Length(int sign)
        {
            if (_length[sign] == 0) _length[sign] = (ushort)(_second[sign] == 0 ? 1 : Length(_first[sign]) + Length(_second[sign]));
            return _length[sign];
        }

        char* Write(char* to, int sign)
        {
            for (; _second[sign] != 0; sign = _second[sign]) to = Write(to, _first[sign]);
            *to = (char)_first[sign];
            return to + 1;
        }

        string Make(int text)
        {
            int at = _starts[text], length = _data[at++], letters = 0;
            if (length == 255) { length = Number(at); at += 2; }
            for (int from = at; from < at + length;) letters += Length(Sign(ref from));
            string made = new string('\0', letters);
            fixed (char* start = made)
            {
                char* to = start;
                for (int from = at; from < at + length;) to = Write(to, Sign(ref from));
            }
            return _made[text] = made;
        }

        static Texts Open()
        {
            var pack = typeof(Texts).Assembly.GetManifestResourceStream("Texts") as UnmanagedMemoryStream;
            return pack == null ? null : _all = new Texts(pack);
        }

        /// <summary>A text by its place in the pack. (Two threads that ask at once may both make it; either will do.)</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]   // (thousands of places call it: compiled into each, it took the start of the program longer)
        internal static string Get(int text)
        {
            var all = _all ?? Open();
            return all._made[text] ?? all.Make(text);
        }

        /// <summary>The texts the languages translate, in their order; null in a build that keeps them in its code.</summary>
        internal static string[] Translated()
        {
            var all = _all ?? Open();
            if (all == null) return null;
            var texts = new string[all._translated];
            for (int i = 0; i < texts.Length; i++) texts[i] = all._made[i] ?? all.Make(i);
            return texts;
        }
    }
}
