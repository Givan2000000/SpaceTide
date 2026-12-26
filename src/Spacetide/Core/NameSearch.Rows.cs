using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// The same words for every list: what a row of it knows of a file, or only a text, asked with a <see cref="Query"/>.
    /// </summary>
    public static partial class NameSearch
    {
        /// <summary>What the rows of a list can say of themselves, and so which filters its box takes.</summary>
        [Flags]
        internal enum RowFacts : byte
        {
            /// <summary>A text that is no file: words, quotes, |, !, wildcards and expressions; a colon or a \ is a letter of it.</summary>
            Text = 0,
            Name = 1, Size = 2, Date = 4,
            /// <summary>Whether it is a folder.</summary>
            Folder = 8,
            Path = 16, Attributes = 32,
            File = Name | Size | Date | Folder | Path,
            All = File | Attributes
        }

        /// <summary>One row of a list.  What it does not know stays as it is, a size at -1.</summary>
        internal struct Row
        {
            /// <summary>The file's name, for wildcards and extensions; null: the end of the path in <see cref="Text"/>.</summary>
            public string Name;
            /// <summary>Where a word is looked for: the whole path, or lines of which a pattern may fit any; null: the name alone.</summary>
            public string Text;
            /// <summary>The folder it is in; null: what comes before the name in <see cref="Text"/>.</summary>
            public string Folder;
            public long Size, Modified;
            public bool IsFolder;
        }

        /// <summary>Fills in one row, on any thread.</summary>
        internal delegate void RowReader(int index, ref Row row);

        static readonly (string Filter, RowFacts Asks)[] KnownFilters =
        {
            ("size:", RowFacts.Size), ("date:", RowFacts.Date), ("is:", RowFacts.Attributes), ("ext:", RowFacts.Name), ("path:", RowFacts.Path),
            ("file:", RowFacts.Folder), ("folder:", RowFacts.Folder), ("video:", RowFacts.Name), ("audio:", RowFacts.Name), ("pic:", RowFacts.Name),
            ("doc:", RowFacts.Name), ("zip:", RowFacts.Name), ("exe:", RowFacts.Name), ("code:", RowFacts.Name)
        };

        static RowFacts Asks(TermKind kind) => kind switch
        {
            TermKind.Size => RowFacts.Size,
            TermKind.Date => RowFacts.Date,
            TermKind.Files or TermKind.Folders => RowFacts.Folder,
            TermKind.Attribute => RowFacts.Attributes,
            TermKind.NoExtension or TermKind.Ext or TermKind.Category => RowFacts.Name,
            TermKind.Path => RowFacts.Path,
            _ => RowFacts.Text
        };

        /// <summary>A filter there is not, or not in this list, and those there are.</summary>
        static string NoFilter(string name, RowFacts known, Func<string, string> say)
        {
            const string english = "There is no \"{0}:\" filter here. You can use {1}.";
            return string.Format(say == null ? english : say(english), name, string.Join(", ", KnownFilters.Where(f => (f.Asks & known) != 0).Select(f => f.Filter)));
        }

        /// <summary>Whether a row matches.  Once an expression has taken too long the query says so (<see cref="Query.Problem"/>) and nothing matches it.</summary>
        internal static bool Matches(in Row row, Query q) => Matches(row, q, q.Regex);

        internal static bool Matches(in Row row, Query q, Regex regex)
        {
            if (q.Problem != null) return false;
            q = q.EveryForm;
            string name = row.Name, text = row.Text ?? name ?? "";
            bool path = name == null && (q.Known & RowFacts.Path) != 0, lines = row.Text != null && !path;
            int at = 0;
            if (name == null)
            {
                name = text;
                at = path ? text.LastIndexOf('\\') + 1 : 0;
                if (at == text.Length) at = 0;   // (a drive is its own name)
            }
            int length = name.Length - at;
            var letters = new StringLetters(text);
            for (int i = 0; i < q.Words.Length; i++)
                if ((i == 0 && q.Shifts != null ? SkipIndexOf(letters, 0, text.Length, q.Words[0], q.Shifts) : IndexOf(letters, 0, text.Length, q.Words[i])) < 0) return false;
            var own = new StringLetters(name);
            foreach (string pattern in q.Patterns)
                if (!Glob(own, at, length, pattern) && !(lines && OnALine(text, pattern, null))) return false;
            if (q.Extra != null)
            {
                var entry = new Entry { Known = true, Size = row.Size, Modified = row.Modified, IsFolder = row.IsFolder,
                    In = (q.Asked & RowFacts.Path) == 0 ? null : row.Folder ?? (at == 0 ? text : text.Substring(0, at)) };
                foreach (var group in q.Extra)
                {
                    bool any = false;
                    foreach (var term in group)
                    {
                        bool holds = term.Kind == TermKind.Word ? IndexOf(letters, 0, text.Length, term.Text) >= 0
                            : Holds(term, ref entry, own, at, length) || lines && term.Kind == TermKind.Pattern && OnALine(text, term.Text, null);
                        if (any = holds != term.Not) break;
                    }
                    if (!any) return false;
                }
            }
            if (!q.IsRegex) return true;
            try { return regex.Match(name, at, length).Success || at > 0 && regex.IsMatch(text) || lines && OnALine(text, null, regex); }
            catch (RegexMatchTimeoutException)
            {
                q.TookTooLong();
                return false;
            }
        }

        /// <summary>A line of a row's text, such as an app's publisher under its name, is what the pattern or the expression asks for.</summary>
        static bool OnALine(string text, string pattern, Regex regex)
        {
            for (int from = 0; from <= text.Length;)
            {
                int end = text.IndexOf('\n', from);
                if (end < 0) end = text.Length;
                if (pattern != null ? Glob(new StringLetters(text), from, end - from, pattern) : regex.Match(text, from, end - from).Success) return true;
                from = end + 1;
            }
            return false;
        }

        const int RowBlock = 16384;

        /// <summary>Which of a list's rows match, in the list's order: on all cores, each with an expression of its own.</summary>
        internal static int[] Matching(Query q, int count, RowReader read, CancellationToken stop) => Matching(q, count, (i, regex) =>
        {
            var row = new Row { Size = -1 };
            read(i, ref row);
            return Matches(row, q, regex);
        }, stop);

        /// <summary>The same for rows that stand for several files.</summary>
        internal static int[] Matching(Query q, int count, Func<int, Regex, bool> matches, CancellationToken stop)
        {
            if (count == 0 || q.Problem != null) return Array.Empty<int>();
            // Each block writes where its rows begin, and the blocks are moved together at the end.
            var found = new int[count];
            var counts = new int[(count - 1) / RowBlock + 1];
            Regex Look(int block, Regex regex)
            {
                int from = block * RowBlock, end = Math.Min(count, from + RowBlock), at = from;
                for (int i = from; i < end; i++)
                {
                    if ((i & 255) == 0)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (q.Problem != null) return regex;
                    }
                    if (matches(i, regex)) found[at++] = i;
                }
                counts[block] = at - from;
                return regex;
            }
            if (counts.Length == 1 || Environment.ProcessorCount == 1)
                for (int block = 0; block < counts.Length; block++) Look(block, q.Regex);
            else
                Parallel.For(0, counts.Length, new ParallelOptions { CancellationToken = stop }, () => OwnRegex(q, CompileForScan(q, count)),
                    (block, state, regex) => Look(block, regex), regex => { });
            if (q.Problem != null) return Array.Empty<int>();
            int total = counts[0];
            for (int block = 1; block < counts.Length; block++)
            {
                Array.Copy(found, block * RowBlock, found, total, counts[block]);
                total += counts[block];
            }
            if (total < count) Array.Resize(ref found, total);
            return found;
        }
    }
}
