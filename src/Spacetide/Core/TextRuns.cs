using System;
using System.Collections.Generic;

namespace Spacetide.Core
{
    /// <summary>
    /// How a text runs on a page read from right to left.  Arabic letters run from the right by themselves.  Names, paths, sizes
    /// and times run from the left, among Arabic words too, and there one that begins or ends with a number or a sign comes
    /// apart (C:\, Program Files (x86), 1.2 GB, *.jpg) unless it is kept in one piece.
    /// </summary>
    internal static class TextRuns
    {
        /// <summary>A letter written from right to left, or the mark that stands for one.</summary>
        static bool IsRight(char c) =>
            c >= '\u0590' && (c <= '\u08FF' ? !IsFigure(c) : c == '\u200F' || c >= '\uFB1D' && c <= '\uFDFF' || c >= '\uFE70' && c <= '\uFEFC');

        // Arabic digits, their separators and signs, and the Arabic comma: they go with whatever they stand in.
        static bool IsFigure(char c) =>
            c == '\u060C' || c <= '\u060F' && c >= '\u0600' || c >= '\u0660' && c <= '\u066C' || c == '\u06DD' || c >= '\u06F0' && c <= '\u06F9';

        static bool IsRightLetter(char c) => IsRight(c) && char.IsLetter(c);
        static bool IsDigit(char c) => c >= '0' && c <= '9';
        static bool IsLeft(char c) => c < '\u0080' ? (c | 0x20) >= 'a' && (c | 0x20) <= 'z' : char.IsLetter(c) && !IsRight(c) || c == '\u200E';
        static bool IsCore(char c) => IsDigit(c) || IsLeft(c);

        /// <summary>Never inside a name, a path or a figure: quotes, line ends, arrows, and what separates one from the next.</summary>
        static bool IsBreak(char c) => IsRight(c) || c < ' ' || "\"\u00AB\u00BB\u201C\u201D\u201E|\u00B7\u2022\u060C\u2190\u2191\u2192\u2193".IndexOf(c) >= 0;

        /// <summary>
        /// Which way a text by itself runs: true from left to right (a name, a path, a size), false from right to left, and
        /// null for a plain number, which looks the same either way.
        /// </summary>
        internal static bool? FromLeft(string text)
        {
            bool signs = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (IsRight(c)) return IsPath(text, 0, text.Length);
                // From one thing to the next ("a.jpg  →  D:\Photos", or the arrow at the start of a line): along the page,
                // whatever its names are written in.
                if (c == '\u2192' && i > 0 && (text[i - 1] == '\n' || i > 1 && text[i - 1] == ' ' && text[i - 2] == ' ')) return false;
                signs |= c > ' ' && !IsDigit(c) && c != ',' && c != '.';
            }
            return signs ? true : (bool?)null;
        }

        /// <summary>An arrow from one thing to the next points along the line.  (One that a text begins with stands for a
        /// direction on the screen, and stays.)</summary>
        internal static string Arrows(string text) =>
            text.LastIndexOf('\u2192') <= 0 ? text : text[0] + text.Substring(1).Replace('\u2192', '\u2190');

        /// <summary>The same for a text being typed: its first letter says, so it does not turn over later.</summary>
        internal static bool? TypedFromLeft(string text)
        {
            bool signs = false;
            foreach (char c in text)
            {
                if (IsRight(c)) return false;
                if (IsLeft(c)) return true;
                signs |= c > ' ' && !IsDigit(c);
            }
            return signs ? true : (bool?)null;
        }

        /// <summary>The names, paths and figures in a text from right to left that have to be kept in one piece; null when there are none.</summary>
        internal static List<(int At, int Length)> Pieces(string text)
        {
            List<(int At, int Length)> pieces = null;
            for (int i = 0; i < text.Length;)
            {
                if (IsBreak(text[i])) { i++; continue; }
                int end = i;
                while (end < text.Length && !IsBreak(text[end])) end++;
                // a path runs on through its Arabic folders
                int path = i;
                while (path < end && !StartsPath(text, path)) path++;
                int last = path < end ? PathEnd(text, path) : 0;
                if (last > end)
                {
                    Parts(text, i, path, ref pieces);
                    (pieces ??= new List<(int, int)>()).Add((path, last - path));
                    i = last;
                    continue;
                }
                Parts(text, i, end, ref pieces);
                i = end;
            }
            return pieces;
        }

        /// <summary>The same as marks in the text, for one that is drawn or handed on whole.</summary>
        internal static string Marked(string text)
        {
            var pieces = Pieces(text);
            if (pieces == null) return text;
            var marked = new System.Text.StringBuilder(text.Length + pieces.Count * 3);
            int at = 0;
            foreach (var piece in pieces)
            {
                marked.Append(text, at, piece.At - at).Append('\u200E').Append(text, piece.At, piece.Length).Append("\u200E\u200F");
                at = piece.At + piece.Length;
            }
            return marked.Append(text, at, text.Length - at).ToString();
        }

        // (the second mark on either side is for Windows, which else draws a sign at an end of the piece on its other side: "((3")
        const string Begin = "\u202A\u200E", End = "\u200E\u202C";
        static readonly char[] LineEnds = { '\n', '\t' };

        /// <summary>
        /// A text for a window that Windows itself draws, such as the one of a paste or a message box, in a language read from right
        /// to left: each name and figure in it, or a whole line that runs from left to right, between marks that also hold a path
        /// with Arabic folders together.  In every other language the text as it is.
        /// </summary>
        internal static string Embedded(string text)
        {
            if (!Region.TextsFromRight || string.IsNullOrEmpty(text)) return text;
            text = Arrows(text);
            var marked = new System.Text.StringBuilder(text.Length + 16);
            for (int from = 0, end; from <= text.Length; from = end + 1)
            {
                end = text.IndexOfAny(LineEnds, from);
                if (end < 0) end = text.Length;
                // (the marks end with their line, and with each of several texts sent as one, a tab between them; what a line
                // is set in by stays before it)
                int first = from, last = end > from && text[end - 1] == '\r' ? end - 1 : end;
                while (first < last && text[first] == ' ') first++;
                marked.Append(text, from, first - from);
                string line = text.Substring(first, last - first);
                bool? left = line.IndexOf('\u2190') >= 0 ? false : FromLeft(line);
                int at = 0;
                if (left == true)
                {
                    marked.Append(Begin).Append(Steps(line)).Append(End);
                    at = line.Length;
                }
                else if (left == false && Pieces(line) is List<(int At, int Length)> pieces)
                    foreach (var piece in pieces)
                    {
                        marked.Append(line, at, piece.At - at).Append(Begin).Append(Steps(line.Substring(piece.At, piece.Length))).Append(End).Append('\u200F');
                        at = piece.At + piece.Length;
                    }
                marked.Append(line, at, line.Length - at).Append(text, last, Math.Min(end + 1, text.Length) - last);
            }
            return marked.ToString();
        }

        /// <summary>The same for one of Windows' message boxes: two marks at its beginning lay the box out from right to left too.</summary>
        internal static string Boxed(string text) => Region.TextsFromRight ? "\u200F\u200F" + Embedded(text) : text;

        // ------------------------------------------------------------------ paths

        /// <summary>A path with a mark after each step where it has Arabic folders: two of them, or one before a number, would
        /// change places otherwise.</summary>
        internal static string Steps(string path)
        {
            foreach (char c in path)
                if (IsRight(c)) return path.Replace("\\", "\\\u200E");
            return path;
        }

        static bool StartsPath(string text, int at)
        {
            if (at + 2 >= text.Length || at > 0 && IsCore(text[at - 1])) return false;
            return text[at] == '\\' ? text[at + 1] == '\\' && text[at + 2] > ' ' && (at == 0 || text[at - 1] != '\\')
                : text[at + 1] == ':' && text[at + 2] == '\\' && text[at] < '\u0080' && IsLeft(text[at]);
        }

        static bool InPath(char c) => c >= ' ' && "*?\"<>|\u060C\u061B\u061F\u2192\u2190".IndexOf(c) < 0;

        /// <summary>Nothing but a path: its Arabic letters are in folders on the way, or its last name begins with one.</summary>
        static bool IsPath(string text, int from, int to)
        {
            if (!StartsPath(text, from)) return false;
            int name = from;
            for (int i = from + 2; i < to; i++)
            {
                if (!InPath(text[i]) || text[i] == ':') return false;
                if (text[i] == '\\') name = i + 1;
            }
            if (name < to && IsRightLetter(text[name])) return true;
            for (int i = name; i < to; i++)
                if (IsRight(text[i])) return false;   // "C:\Users is empty"
            return true;
        }

        static int PathEnd(string text, int path)
        {
            int line = text.IndexOf('\n', path);
            if (line < 0) line = text.Length;
            while (line > path && text[line - 1] <= ' ') line--;
            int before = path;
            while (before > 0 && text[before - 1] == ' ') before--;
            if ((before == 0 || text[before - 1] == '\n') && IsPath(text, path, line)) return line;
            int name = path, end = path + 2;
            for (; end < line && InPath(text[end]) && text[end] != ':' && "\u00AB\u00BB\u201C\u201D".IndexOf(text[end]) < 0; end++)
                if (text[end] == '\\') name = end + 1;
            // in a sentence its last name ends with the word when it is an Arabic one, and before the next Arabic word when not
            bool right = name < end && IsRightLetter(text[name]);
            int stop = name;
            while (stop < end && (right ? text[stop] > ' ' : !IsRight(text[stop]) && (text[stop] != ' ' || stop + 1 >= end || text[stop + 1] != ' '))) stop++;
            for (int i = name; i < stop; i++)   // a bracket in it has both its halves there
            {
                int close = Opens(text[i]) ? Closing(text, i, stop) : ")]}".IndexOf(text[i]) >= 0 ? -1 : i;
                if (close < 0) { stop = i; break; }
                i = close;
            }
            while (stop > name && (text[stop - 1] <= ' ' || ".,!\u2026\u06D4".IndexOf(text[stop - 1]) >= 0)) stop--;
            return stop;
        }

        // ------------------------------------------------------------------ names and figures

        // The text between two Arabic words, divided where one name or figure ends and another thing begins.
        static void Parts(string text, int from, int to, ref List<(int At, int Length)> pieces)
        {
            int start = from;
            for (int i = from; i < to; i++)
            {
                char c = text[i];
                if (Opens(c))
                {
                    int close = Closing(text, i, to);
                    if (close > 0) { i = close; continue; }
                }
                else if (c != ')' && c != ']' && c != '}' && !Separates(text, start, i, to)) continue;
                Piece(text, start, i, ref pieces);
                start = i + 1;
            }
            Piece(text, start, to, ref pieces);
        }

        static bool Opens(char c) => c == '(' || c == '[' || c == '{';

        // the colon of "C:"
        static bool IsDrive(string text, int colon) =>
            text[colon] == ':' && colon > 0 && IsLeft(text[colon - 1]) && (colon == 1 || !IsCore(text[colon - 2]));

        static int Closing(string text, int open, int to)
        {
            char closer = text[open] == '(' ? ')' : text[open] == '[' ? ']' : '}';
            int depth = 0;
            for (int i = open; i < to; i++)
                if (text[i] == text[open]) depth++;
                else if (text[i] == closer && --depth == 0) return i;
            return -1;
        }

        /// <summary>The bracket at the end of this stretch was opened in it.</summary>
        static bool Closes(string text, int from, int at)
        {
            char closer = text[at], opener = closer == ')' ? '(' : closer == ']' ? '[' : closer == '}' ? '{' : '\0';
            if (opener == '\0') return false;
            int depth = 0;
            for (int i = from; i <= at; i++) depth += text[i] == opener ? 1 : text[i] == closer ? -1 : 0;
            return depth >= 0;
        }

        static bool Separates(string text, int start, int at, int to)
        {
            bool space = at + 1 >= to || text[at + 1] == ' ';
            switch (text[at])
            {
                case ' ': return space && at + 1 < to;   // two spaces stand between two things
                case ';': return space;
                case ':': return space && !(at > start && IsDrive(text, at));
                case ',':
                {
                    int next = at + 2;
                    return space && next < to && (IsDigit(text[next]) || text[next] == '-' || text[next] == '+' || StartsPath(text, next));
                }
                case '.':
                case '!':
                {
                    // the end of a sentence, but not of "Dr." or "01." in a name
                    int word = at;
                    while (word > start && IsCore(text[word - 1])) word--;
                    return space && at + 1 < to && (at - word > 2 || word > start && text[word - 1] != ' ');
                }
                default: return false;
            }
        }

        static void Piece(string text, int from, int to, ref List<(int At, int Length)> pieces)
        {
            int first = from, last = to - 1;
            while (first < to && !IsCore(text[first])) first++;
            if (first == to) { Signs(text, from, to, ref pieces); return; }
            while (!IsCore(text[last])) last--;

            // "SpaceTide - 5 files": the number goes with the Arabic word behind it
            int next = to;
            while (next < text.Length && text[next] == ' ') next++;
            if (next < text.Length && IsRightLetter(text[next]) && next > last + 1)
            {
                int number = last;
                while (number > first && (IsDigit(text[number]) || (text[number] == ',' || text[number] == '.') && IsDigit(text[number + 1]))) number--;
                if (number > first && text[number] == ' ' && !IsCore(text[number - 1]) && ")]}%\\\u00D7".IndexOf(text[number - 1]) < 0)
                {
                    Piece(text, from, number, ref pieces);
                    Piece(text, number + 1, to, ref pieces);
                    return;
                }
            }

            // The signs right before and behind it are its own (*.jpg, C:\, 46%), but not one that joins it to an Arabic word.
            while (first > from && text[first - 1] > ' ') first--;
            if (first == from && from > 0 && IsRight(text[from - 1]))
                while (!IsCore(text[first]) && text[first] != '(') first++;
            int behind = last + 1, own = behind;
            // (a bracket opened in it closes in it: "Data (D:)")
            for (int open = last; open >= first; open--)
                if (Opens(text[open])) own = behind = Math.Max(behind, Closing(text, open, to) + 1);
            while (behind < to && ("%\u00B0\\/*+#)]}_'$&".IndexOf(text[behind]) >= 0 || IsDrive(text, behind))) behind++;
            last = (behind == own || text[behind - 1] == '%' || behind >= text.Length || !IsRightLetter(text[behind]) ? behind : own) - 1;
            // and one whose other half is among the words around it stays with them: "(2 of 5)"
            while (Opens(text[first]) && Closing(text, first, last + 1) < 0) first++;
            while (")]}".IndexOf(text[last]) >= 0 && !Closes(text, first, last)) last--;

            if (!NeedsPiece(text, first, last)) return;
            (pieces ??= new List<(int, int)>()).Add((first, last - first + 1));
        }

        // $& and .* have neither letter nor digit, and would show their signs the other way round.
        static void Signs(string text, int from, int to, ref List<(int At, int Length)> pieces)
        {
            for (int i = from; i < to; i++)
            {
                if (text[i] == ' ' || i > from && text[i - 1] != ' ' || i == from && i > 0 && IsRight(text[i - 1])) continue;
                int end = i;
                while (end < to && text[end] != ' ' && "$&*.^\\/+?=<>~#@_".IndexOf(text[end]) >= 0) end++;
                while (end > i && text[end - 1] == '.') end--;
                bool same = true;
                for (int k = i + 1; k < end; k++) same &= text[k] == text[i];
                if (!same) (pieces ??= new List<(int, int)>()).Add((i, end - i));
            }
        }

        // A plain word with a letter at each end stays whole by itself, unless a number or another such word follows: that and
        // what stands between them would be drawn into the first.
        static bool NeedsPiece(string text, int first, int last)
        {
            if (!IsLeft(text[first]))
            {
                for (int i = first; i <= last; i++)
                    if (!IsDigit(text[i]) && (",.:/-".IndexOf(text[i]) < 0 || i == first || i == last || !IsDigit(text[i - 1]) || !IsDigit(text[i + 1]))) return true;
                return false;   // a number, a date or a time
            }
            if (!IsCore(text[last])) return true;
            for (int i = last + 1; i < text.Length; i++)
            {
                if (IsCore(text[i])) return true;
                if (IsRight(text[i])) break;
            }
            return false;
        }
    }
}
