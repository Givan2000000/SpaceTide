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
            /// <summary>The heading it stands under, from <see cref="Asked"/>: a word or a pattern may fit that as well. An expression is asked of the row alone.</summary>
            public string Heading;
            public long Size, Modified;
            public bool IsFolder;
        }

        /// <summary>Fills in one row, on any thread.</summary>
        internal delegate void RowReader(int index, ref Row row);

        static readonly (string Filter, RowFacts Asks)[] KnownFilters =
        {
            ("size:", RowFacts.Size), ("date:", RowFacts.Date), ("is:", RowFacts.Attributes), ("is:noext", RowFacts.Name), ("ext:", RowFacts.Name), ("path:", RowFacts.Path),
            ("file:", RowFacts.Folder), ("folder:", RowFacts.Folder), ("video:", RowFacts.Name), ("audio:", RowFacts.Name), ("pic:", RowFacts.Name),
            ("doc:", RowFacts.Name), ("zip:", RowFacts.Name), ("exe:", RowFacts.Name), ("code:", RowFacts.Name),
            ("data:", RowFacts.Name), ("system:", RowFacts.Name), ("other:", RowFacts.Name)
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

        /// <summary>A heading for its rows, or null when nothing that is typed is in it: they cost no more than without one then.
        /// Not for an expression: one that says what is not to be in a name would find every heading, and all that is under it.</summary>
        internal static string Asked(Query q, string heading)
        {
            if (q.IsRegex || q.Problem != null) return null;
            q = q.EveryForm;
            var letters = new StringLetters(heading);
            bool Has(string word) => IndexOf(letters, 0, heading.Length, word) >= 0;
            bool Fits(string pattern) => Glob(letters, 0, heading.Length, pattern);
            bool Term(Term term)
            {
                for (; term != null; term = term.Other)
                    if (term.Kind == TermKind.Word ? Has(term.Text) : term.Kind == TermKind.Pattern && Fits(term.Text)) return true;
                return false;
            }
            return q.Words.Any(Has) || q.Patterns.Any(Fits) || q.Extra?.Any(group => group.Any(Term)) == true ? heading : null;
        }

        /// <summary>Whether a row matches.  Once an expression has taken too long the query says so (<see cref="Query.Problem"/>) and nothing matches it.</summary>
        internal static bool Matches(in Row row, Query q) => Matches(row, q, q.Regex);

        internal static bool Matches(in Row row, Query q, Regex regex)
        {
            if (q.Problem != null) return false;
            q = q.EveryForm;
            string name = row.Name, text = row.Text ?? name ?? "", heading = row.Heading;
            if (heading == null && q.Extra == null && !q.IsRegex && (row.Text == null || q.Patterns.Length == 0))
                return NameHolds(new StringLetters(text), 0, text.Length, q);
            bool path = name == null && (q.Known & RowFacts.Path) != 0;
            bool lines = row.Text != null && !path && (!ReferenceEquals(name, text) || text.IndexOf('\n') >= 0);
            bool haveName = name != null || !lines;
            int at = 0;
            if (name == null)
            {
                name = text;
                at = path ? text.LastIndexOf('\\') + 1 : 0;
                if (at == text.Length) at = 0;   // (a drive is its own name)
            }
            int length = name.Length - at;
            var letters = new StringLetters(text);
            bool Above(string word) => heading != null && IndexOf(new StringLetters(heading), 0, heading.Length, word) >= 0;
            for (int i = 0; i < q.Words.Length; i++)
                if ((i == 0 && q.Shifts != null ? SkipIndexOf(letters, 0, text.Length, q.Words[0], q.Shifts) : IndexOf(letters, 0, text.Length, q.Words[i])) < 0 && !Above(q.Words[i])) return false;
            var own = new StringLetters(name);
            bool Pattern(string pattern) => haveName && Glob(own, at, length, pattern) || lines && OnALine(text, pattern, null) ||
                heading != null && Glob(new StringLetters(heading), 0, heading.Length, pattern);
            foreach (string pattern in q.Patterns)
                if (!Pattern(pattern)) return false;
            if (q.Extra != null)
            {
                var entry = new Entry { Known = true, Size = row.Size, Modified = row.Modified, IsFolder = row.IsFolder,
                    In = (q.Asked & RowFacts.Path) == 0 ? null : row.Folder ?? (at == 0 ? text : text.Substring(0, at)) };
                foreach (var group in q.Extra)
                {
                    bool any = false;
                    foreach (var term in group)
                    {
                        bool holds = false;
                        for (var form = term; form != null && !holds; form = form.Other)
                            holds = form.Kind == TermKind.Word ? IndexOf(letters, 0, text.Length, form.Text) >= 0 || Above(form.Text)
                                : form.Kind == TermKind.Pattern ? Pattern(form.Text) : Holds(form, ref entry, own, at, length);
                        if (any = holds != term.Not) break;
                    }
                    if (!any) return false;
                }
            }
            if (!q.IsRegex) return true;
            try
            {
                // A name at the end of a path needs its own anchors. A whole string needs no Match object.
                if (at > 0) return regex.Match(name, at, length).Success || regex.IsMatch(text);
                return haveName && regex.IsMatch(name) || lines && OnALine(text, null, regex);
            }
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
                int length = end - from;
                if (end < text.Length && length > 0 && text[end - 1] == '\r') length--;
                if (pattern != null ? Glob(new StringLetters(text), from, length, pattern) :
                    length == text.Length ? regex.IsMatch(text) : regex.Match(text, from, length).Success) return true;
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
            stop.ThrowIfCancellationRequested();
            // Each block writes where its rows begin, and the blocks are moved together at the end.
            // A long list used to leave a drive-sized scratch array on the managed heap for every key.
            // Hand those pages back as soon as the result is known, including when the next key cancels it.
            using var scratch = count > RowBlock ? NativeArena.Create((long)count * sizeof(int), preferFileBacked: false, trackGcPressure: false) : null;
            var slots = scratch?.Slice<int>(0, count);
            var found = slots == null ? new int[count] : null;
            var counts = new int[(count - 1) / RowBlock + 1];
            Regex Look(int block, Regex regex)
            {
                int from = block * RowBlock, end = from + Math.Min(count - from, RowBlock), at = from;
                for (int i = from; i < end; i++)
                {
                    if ((i & 255) == 0)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (q.Problem != null) return regex;
                    }
                    if (!matches(i, regex)) continue;
                    if (slots == null) found[at++] = i;
                    else slots[at++] = i;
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
            int total = 0;
            foreach (int n in counts) total += n;
            if (total == 0) return Array.Empty<int>();
            if (total == count)
            {
                if (found != null) return found;
                scratch.Dispose();
                return ParallelSort.Positions(count);
            }
            // Compact directly into the result. Resizing an already compacted array copies nearly every match twice.
            var result = new int[total];
            for (int block = 0, at = 0; block < counts.Length; block++)
            {
                if (counts[block] == 0) continue;
                if (slots == null) Array.Copy(found, block * RowBlock, result, at, counts[block]);
                else slots.CopyTo(block * RowBlock, result, at, counts[block]);
                at += counts[block];
            }
            return result;
        }
    }
}
