using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// Searches the names already in a scan. Each worker checks a range of entries against the shared name buffer.
    /// <para>Plain words must all occur in the name, ignoring case. Wildcards such as *.mp4 match the whole
    /// name. A regular expression such as /report/ can match anywhere within one name.</para>
    /// <para>Best-match order ranks a whole-name match first, followed by a prefix, a word boundary and then
    /// a match elsewhere. Larger entries come first within each rank. <see cref="Marks"/> supplies the
    /// character ranges highlighted in the results.</para>
    /// </summary>
    public static unsafe partial class NameSearch
    {
        public enum Kind { All, Files, Folders }

        /// <summary>What comes first: the best match (then the largest), or the order of a column.</summary>
        public enum Order { Best, Size, Changed, Name, Folder }

        public sealed class Query
        {
            internal readonly string[] Words;      // upper case, plain
            internal readonly string[] Patterns;   // upper case, with * or ?
            internal readonly string Whole;        // the whole query, upper case: an exact match ranks first
            internal readonly Regex Regex;         // the query as a regular expression, when it is one
            internal readonly string Before = "";  // the filters written before it
            internal readonly Term[][] Extra;      // what is asked beyond words alone (size:, date:, !, |, path ...), or null
            internal readonly byte[] Shifts;
#if TESTS && !NATIVE_PASTE
            internal bool ManagedOnly, UsedNative;
#endif
            readonly int _pathTerms;
            PathMemo _memo;

            /// <summary>Explains an invalid filter or regular expression, or one that took too long. Null for a valid query.</summary>
            public string Problem { get; private set; }
            /// <summary>What the rows it is asked of can say, and which of it this query asks.</summary>
            internal readonly RowFacts Known, Asked;
            // A plain word can also match other columns as displayed. A size or date alone
            // needs neither the formatted columns nor a file name read from the scan.
            internal readonly bool ReadsText, ReadsName, ReadsSize, ReadsDate, ReadsKind;
            readonly Func<string, string> _say;

            internal const string TooSlow = "This pattern took too long. Try a simpler expression.";
            /// <summary>An expression ran into its time limit while names were matched: nothing is matched with it any more.</summary>
            internal void TookTooLong() => Problem = _say == null ? TooSlow : _say(TooSlow);

            /// <summary>True when the input is a nonempty regular expression, even if it is invalid.</summary>
            public readonly bool IsRegex;

            /// <param name="regex">The text is a regular expression.  One written between slashes is anyway: a
            /// name cannot hold a slash, so nothing else can be meant.</param>
            /// <param name="say">Puts <see cref="Problem"/> into the reader's language (the UI passes its word list in).</param>
            public Query(string text, bool regex = false, Func<string, string> say = null) : this(text, regex, say, RowFacts.All) { }

            /// <param name="known">What the rows can answer: a filter they cannot is a <see cref="Problem"/>.</param>
            internal Query(string text, bool regex, Func<string, string> say, RowFacts known) : this(text, regex, say, known, null) { }

            Query(string text, bool regex, Func<string, string> say, RowFacts known, Query typed)
            {
                (_say, Known, _typed) = (say, known, typed);
                string input = (text ?? "").Trim();
                int at = regex || known == RowFacts.Text ? 0 : ExpressionAt(input);
                if (at > 0) (Before, input) = (input.Substring(0, at), input.Substring(at));
                regex |= Spacetide.Core.Patterns.Unwrap(ref input);
                IsRegex = regex && input.Length > 0;
                if (!IsRegex && typed == null && Forms(input).Count > 1) _accented = input;
                Read(IsRegex ? Before : input, out Words, out Patterns, out Whole, out Extra, out _pathTerms, out string problem, say, known, typed != null || IsRegex);
                Problem = problem;
                if (IsRegex)
                {
                    Whole = "";
                    // a time limit: a pattern that tries every way to split a long name must not hang the search
                    Regex = Spacetide.Core.Patterns.Make(input, false, Spacetide.Core.Patterns.MatchMilliseconds, out string error, say);
                    Problem ??= error;
                }
                ReadsText = IsRegex || Words.Length != 0 || Patterns.Length != 0;
                if (Extra != null)
                    foreach (var group in Extra)
                        foreach (var term in group)
                        {
                            Asked |= Asks(term.Kind);
                            if (term.Kind is TermKind.Word or TermKind.Pattern) ReadsText = true;
                        }
                ReadsName = ReadsText || (Asked & ~(RowFacts.Size | RowFacts.Date)) != 0;
                ReadsSize = (Asked & RowFacts.Size) != 0;
                ReadsDate = (Asked & RowFacts.Date) != 0;
                ReadsKind = (Asked & (RowFacts.Folder | RowFacts.Name)) != 0;
                if (Words.Length >= 1 && Words[0].Length >= 4)
                {
                    // Case-folded 256-byte Horspool shift table (no per-byte case folding needed on misses).
                    // Latin-1 bytes >= 128 use shift 1 so Unicode case folding can never skip a match.
                    string word = Words[0];
                    Shifts = new byte[256];
                    byte missing = (byte)Math.Min(255, word.Length);
                    for (int i = 0; i < 128; i++) Shifts[i] = missing;
                    for (int i = 128; i < 256; i++) Shifts[i] = 1;
                    for (int i = 0; i < word.Length - 1; i++)
                    {
                        char ch = word[i];
                        byte shift = (byte)Math.Min(255, word.Length - 1 - i);
                        if (ch < 128)
                        {
                            Shifts[ch] = shift;
                            if ((uint)(ch - 'A') <= 25) Shifts[ch + 32] = shift;
                        }
                    }
                }
            }

            // ---- é is one character, or an e and an accent after it, as in names from a Mac

            readonly string _accented;   // the text, when it can be written another way
            readonly Query _typed;
            Query _everyForm;

            /// <summary>The query that finds its letters however a name has them stored.</summary>
            internal Query EveryForm => _accented == null ? this : _everyForm ??= new Query(_accented, false, _say, Known, this);

            /// <summary>The same for a scan: the query itself, which is faster, when no name there has them another way.</summary>
            internal Query For(FileTree t)
            {
                if (_accented == null) return this;
                bool Has(char c) => t.HasLetter(c) || t.HasLetter(char.ToUpperInvariant(c)) || t.HasLetter(char.ToLowerInvariant(c));
                return _accented.Normalize() != _accented ||
                    _accented.Any(c => c >= 0x80 && !char.IsSurrogate(c) && c.ToString().Normalize(System.Text.NormalizationForm.FormD) is { Length: > 1 } apart && apart.All(Has))
                    ? EveryForm : this;
            }

            /// <summary>What a name is held against to say how well it matches: the words as typed.</summary>
            internal Query Typed => _typed ?? this;

            /// <summary>True for an empty query. Invalid input is reported through <see cref="Problem"/>.</summary>
            public bool IsEmpty => Words.Length == 0 && Patterns.Length == 0 && !IsRegex && Extra == null && Problem == null;

            /// <summary>True when the query includes filters, negation or alternatives.</summary>
            public bool HasFilters => Extra != null;

            // Later pages and bulk actions need the original date cutoffs, without keeping a
            // scan's path cache alive in the result rows. All other query fields are read-only.
            internal Query WithoutPathCache()
            {
                if (_pathTerms == 0) return this;
                var copy = (Query)MemberwiseClone();
                copy._memo = null;
                copy._everyForm = null;
                return copy;
            }

            /// <summary>It has path filters, and with them such a cache: it is not to be kept.</summary>
            internal bool LooksAtPaths => _pathTerms > 0;

            /// <summary>Caches folder results for path filters across the entries checked by this query.</summary>
            internal PathMemo MemoFor(FileTree t)
            {
                if (_pathTerms == 0) return null;
                var memo = _memo;
                if (memo == null || !memo.IsFor(t)) _memo = memo = new PathMemo(t, _pathTerms);
                return memo;
            }
        }

        /// <summary>The name buffer and scan version a regex search uses. Text holds a packed string when the regex engine needs one.</summary>
        public sealed class NameText
        {
            internal FileTree Tree;
            internal NativeArray<byte> Names;
            internal NativeArray<char> WideNames;
            internal int Version;
            /// <summary>The one-byte pool followed by the others, or just the names of Nodes at Offsets.</summary>
            internal string Text;
            internal int[] Nodes, Offsets;

            internal bool IsFor(FileTree tree, int version) => Version == version && Tree == tree &&
                Names == tree.Names && WideNames == tree.WideNames;

            internal bool SameNodes(int[] nodes)
            {
                if (Nodes == nodes) return true;
                if (Nodes.Length != nodes.Length) return false;
                for (int i = 0; i < nodes.Length; i++) if (Nodes[i] != nodes[i]) return false;
                return true;
            }
        }

        static WeakReference<NameText> _text, _selection;

        internal sealed class FolderScope
        {
            internal int[] Nodes;
            internal bool[] Mask;
            internal uint[] Bits;
            internal bool Small => Nodes != null && Nodes.Length <= 1024;

            // Keep the last substantial folders for the next letter, filter or page: each of the panels side by side can
            // search another one. Scans in progress can gain children between reads and must always use the current listing.
            internal const int MostKept = 12;

            static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FileTree, List<(int Version, int[] Folders, FolderScope Scope)>> Kept =
                new System.Runtime.CompilerServices.ConditionalWeakTable<FileTree, List<(int Version, int[] Folders, FolderScope Scope)>>();

            /// <summary>What is below these folders, none of which is in another; null for all of the scan.</summary>
            internal static FolderScope ForFolder(FileTree tree, params int[] folders)
            {
                if (folders.Length == 1 && folders[0] == tree.Root) return null;
                long files = 0;
                foreach (int folder in folders) files += tree.Files[folder];
                if (tree.LiveSession != null || files < 32768) return Below(tree, folders);
                var kept = Kept.GetOrCreateValue(tree);
                int version = tree.Version;
                lock (kept)
                {
                    int at = kept.FindIndex(one => one.Version == version && one.Folders.SequenceEqual(folders));
                    if (at >= 0)
                    {
                        var one = kept[at];
                        kept.RemoveAt(at);
                        kept.Add(one);
                        return one.Scope;
                    }
                }
                var scope = Below(tree, folders);
                lock (kept)
                {
                    kept.RemoveAll(one => one.Version != version || one.Folders.SequenceEqual(folders));
                    if (kept.Count == MostKept) kept.RemoveAt(0);
                    kept.Add((version, folders, scope));
                }
                return scope;
            }

            internal static FolderScope Below(FileTree tree, int folder)
                => folder == tree.Root ? null : Gather(tree, new[] { folder });

            // The location chooser returns disjoint folders, so each descendant belongs to one root.
            internal static FolderScope Below(FileTree tree, int[] folders)
                => folders.Length == 1 ? Below(tree, folders[0]) : Gather(tree, folders);

            // Four bytes per entry or one bit per scan slot, whichever is smaller. Read child lists
            // directly into their final storage. File counts can exclude metadata and extra links.
            static FolderScope Gather(FileTree tree, int[] folders)
            {
                long size = 0;
                foreach (int folder in folders) size += (long)tree.Files[folder] + tree.Dirs[folder];
                int[] nodes = size <= tree.Count / 32 ? new int[(int)Math.Max(0, size)] : null;
                var bits = nodes == null ? new uint[((tree.Count - 1) >> 5) + 1] : null;
                int used = 0;
                var stack = new Stack<int>();
                foreach (int folder in folders)
                {
                    if (tree.Has(folder, NodeFlags.Deleted)) continue;
                    stack.Push(folder);
                    while (stack.Count != 0)
                    {
                        int dir = stack.Pop(), start = tree.ChildStart[dir], end = start + tree.ChildCount[dir];
                        for (int k = start; k < end; k++)
                        {
                            int child = tree.ChildList[k];
                            var flags = tree.Flags[child];
                            if ((flags & NodeFlags.Deleted) != 0) continue;
                            if (bits != null) bits[child >> 5] |= 1u << child;
                            else
                            {
                                if (used == nodes.Length) Array.Resize(ref nodes, Math.Max(16, used * 2));
                                nodes[used++] = child;
                            }
                            if ((flags & NodeFlags.Directory) != 0 && tree.ChildCount[child] > 0) stack.Push(child);
                        }
                    }
                }
                if (nodes != null && used != nodes.Length) Array.Resize(ref nodes, used);
                return new FolderScope { Nodes = nodes, Bits = bits };
            }
        }

        internal static NameText InputForRegex(FileTree tree, Query query, int count, out RepeatedCapture repeated, int[] nodes, bool[] within)
            => InputForRegex(tree, query, count, out repeated, out _, nodes, within);

        internal static NameText InputForRegex(FileTree tree, Query query, int count, out RepeatedCapture repeated, out FastRegex fastRegex, int[] nodes, bool[] within, uint[] bits = null)
        {
            repeated = null;
            fastRegex = null;
            if (query.Regex == null) return null;
            if (count >= 1024) fastRegex = FastRegex.Create(query.Regex);
            if (fastRegex == null && count >= 32768) repeated = RepeatedCapture.Create(query.Regex);
            if (fastRegex == null && repeated == null) return TextOf(tree, nodes);

            // Avoid copying the entire name array for an ASCII workload. Where many names require
            // .NET, a shared string also lets those names use the compiled matcher and duplicate-name cache.
            try { if (NeedsRegexText(tree, count, nodes, within, fastRegex != null, bits)) return TextOf(tree, nodes); }
            catch (OutOfMemoryException) { } // Matching one exceptional name at a time still works.
            return new NameText { Tree = tree, Names = tree.Names, WideNames = tree.WideNames, Version = tree.Version };
        }

        static bool NeedsRegexText(FileTree tree, int count, int[] nodes, bool[] within, bool forFastRegex, uint[] bits)
        {
            var names = tree.Names;
            var random = new Random(12345);
            int sampled = 0, exceptions = 0;
            for (int i = 0; i < 2048 && sampled < 512; i++)
            {
                int at = random.Next(count), node = nodes == null ? at : nodes[at];
                if (within != null && !within[node] || bits != null && (bits[node >> 5] & (1u << node)) == 0) continue;
                int len = tree.NameLen[node], start = tree.NameStart[node];
                if (len == 0 || (start >= 0 ? start > names.Length - len : ~start > tree.WideNames.Length - len)) continue;
                sampled++;
                // a name beyond Latin-1 always needs the regular expression engine
                if (start < 0 || !(forFastRegex ? FastRegex.CanRead(names, start, len) : RepeatedCapture.CanRead(new ByteLetters(names), start, len)))
                    exceptions++;
            }
            return sampled != 0 && exceptions * 20 >= sampled;
        }

        /// <summary>
        /// Regex.Match requires a string. Copy the whole name buffer once so each match can use its offset and
        /// length. The weak reference lets the copy be collected when the last caller releases it.
        /// </summary>
        public static NameText TextOf(FileTree t) => TextOf(t, null);

        static NameText TextOf(FileTree t, int[] nodes)
        {
            var cache = _text;
            int version = t.Version;
            if (cache != null && cache.TryGetTarget(out var cached) && cached.IsFor(t, version)) return cached;
            // A folder's node list can be a tiny part of a scan. Widen its names
            // together, in list order, without disturbing a whole-scan search.
            bool selected = nodes != null && nodes.Length <= t.Count / 32;
            if (selected)
            {
                cache = _selection;
                if (cache != null && cache.TryGetTarget(out cached) && cached.IsFor(t, version) && cached.SameNodes(nodes)) return cached;
            }
            var nameText = new NameText { Tree = t, Names = t.Names, WideNames = t.WideNames, Version = version };
            if (selected)
            {
                var offsets = new int[nodes.Length];
                int length = 0;
                for (int i = 0; i < nodes.Length; i++)
                {
                    offsets[i] = length;
                    length = checked(length + t.NameLen[nodes[i]]);
                }
                var letters = new char[length];
                for (int i = 0; i < nodes.Length; i++)
                    Letters.CopyTo(t.Names, t.WideNames, t.NameStart[nodes[i]], t.NameLen[nodes[i]], letters, offsets[i]);
                nameText.Nodes = nodes;
                nameText.Offsets = offsets;
                nameText.Text = new string(letters);
                _selection = new WeakReference<NameText>(nameText);
                return nameText;
            }
            nameText.Text = Letters.Text(t.Names, t.WideNames);
            _text = new WeakReference<NameText>(nameText);
            return nameText;
        }

        /// <summary>
        /// Returns up to <paramref name="limit"/> matching node IDs in the requested order.
        /// <paramref name="total"/> counts every match, including those beyond the limit.
        /// Throws <see cref="TimeoutException"/> if a regular expression times out on any name.
        /// </summary>
        public static List<int> Find(FileTree t, Query q, Kind kind, int limit, out int total, CancellationToken ct = default(CancellationToken),
                                     Order order = Order.Best, bool descending = true, bool[] within = null)
            => FindIn(t, within == null ? null : new FolderScope { Mask = within }, q, kind, limit, out total, ct, order, descending);

        internal static List<int> FindIn(FileTree t, FolderScope scope, Query q, Kind kind, int limit, out int total,
            CancellationToken ct = default, Order order = Order.Best, bool descending = true)
            => FindIn(t, scope, q, kind, limit, out total, out _, ct, order, descending);

        internal static List<int> FindIn(FileTree t, FolderScope scope, Query q, Kind kind, int limit, out int total,
            out NameText nameBuffer, CancellationToken ct, Order order, bool descending)
        {
            total = 0;
            nameBuffer = null;
            if (t == null || q.IsEmpty || q.Problem != null) return new List<int>();
            q = q.For(t);
            ct.ThrowIfCancellationRequested();
            limit = Math.Max(0, limit);
            int version = t.Version;
            bool canReuseResult = q.Regex != null && scope == null && t.LiveSession == null;
            var resultKey = canReuseResult ? new RegexResultKey(q, kind, order, descending, t.Metric) : default;
            if (canReuseResult)
            {
                var cached = ReuseRegexResult(t, version, q, resultKey, limit, out total, out nameBuffer);
                if (cached != null) return cached;
            }
            var index = scope == null && q.Words.Length > 0 && t.Count >= 32768
                ? _wordIndexes.GetOrCreateValue(t) : null;
            var candidates = index?.Candidates(q.Words, version);
            var nodes = scope?.Nodes ?? candidates;
            int count = nodes?.Length ?? t.Count;
            if (count == 0) return new List<int>();
            var bits = scope?.Bits;
            var reachable = scope == null ? (t.AllReachable ? null : t.Reachable()) : scope.Mask;
            var names = new ByteLetters(t.Names);
            var wide = new CharLetters(t.WideNames);
            RepeatedCapture repeated = null;
            FastRegex fastRegex = null;
            var nameText = nameBuffer = scope?.Small != true ? InputForRegex(t, q, count, out repeated, out fastRegex, nodes, reachable, bits) : null;
            var regexRanks = RegexRanks(t, q, nameText, count, out bool fresh);
            bool compile = nameText?.Text != null && fresh && bits == null && scope?.Mask == null && CompileForScan(q, kind == Kind.Folders ? Math.Min(count, t.Dirs[t.Root]) : count);
            string text = nameText?.Text;
            var offsets = nameText?.Offsets;
            var extra = q.Extra;
            var memo = q.MemoFor(t);
            var metric = t.MetricArray;
            // Compute relevance while the worker has the name in hand. A common query can match millions of names.
            bool ranked = order == Order.Best;
            string rankedWord = ranked && q.Words.Length == 1 && q.Patterns.Length == 0 && (q.Whole == q.Words[0] || q.Whole.Length == 0)
                ? q.Words[0] : null;
            var previousNames = PreviousRegexNames(t, nameText, regexRanks, compile);
            // A single literal suffix needs only the last characters. Test it directly
            // before entering the general wildcard matcher or doing relevance work.
            string suffix = q.Words.Length == 0 && q.Patterns.Length == 1 && extra == null &&
                q.Patterns[0].Length > 1 && q.Patterns[0][0] == '*' &&
                q.Patterns[0].IndexOf('*', 1) < 0 && q.Patterns[0].IndexOf('?') < 0
                ? q.Patterns[0].Substring(1) : null;
            bool isRegex = q.Regex != null;
#if !NATIVE_PASTE
            var native = !isRegex && nodes == null && count >= 8192 && count <= NodeMask &&
                (bits == null || bits.Length > (count - 1) / 32 && NativeSearch.Scoped != null) &&
                (reachable == null || reachable.Length >= count)
                ? NativeSearch.For(q) : null;
#if TESTS
            if (q.ManagedOnly) native = null;
            q.UsedNative = native != null;
#endif
#endif
            bool eagerRegex = isRegex && fastRegex == null && repeated == null;
            var pause = WorkPause.Current;
            var workers = new ConcurrentBag<SearchWorker>();
            try
            {
                Parallel.ForEach(Partitioner.Create(0, count, candidates == null ? 1 << 15 : 1024), new ParallelOptions { CancellationToken = ct },
                    // Only instantiate a per-worker .NET Regex eagerly when the fast ASCII matchers cannot handle the query.
                    () => new SearchWorker(t, metric, order, descending, limit) { Regex = eagerRegex ? OwnRegex(q, compile) : null },
                    SearchRange,
                    worker =>
                    {
                        if (worker.Total == 0) return;
                        worker.Finish(ct);
                        workers.Add(worker);
                    });
            }
            catch (AggregateException ex) when (ex.Flatten().InnerExceptions.Any(e => e is RegexMatchTimeoutException))
            {
                throw new TimeoutException("The pattern takes too long on some names.");
            }
            var completedWorkers = workers.ToArray();
            total = completedWorkers.Sum(worker => worker.Total);
            int kept = completedWorkers.Sum(worker => worker.Count);
            // Trimmed worker lists cannot seed a later query: the index must contain every match.
            bool cacheWord = index != null && kind == Kind.All && extra == null && q.Patterns.Length == 0 &&
                q.Words.Length == 1 && q.Words[0].Length <= 256 && (candidates == null || total < candidates.Length) &&
                total == kept && total <= Math.Min(t.Count / 8, WordIndex.MaxNodes);
            // Feed broad folder searches directly to one shared path cache.
            bool streamFolders = order == Order.Folder && limit > 0 && kept > 4L * limit && !cacheWord;
            int[] ids = null;
            if (!streamFolders)
            {
                ids = new int[kept];
                int offset = 0;
                foreach (var worker in completedWorkers)
                {
                    worker.CopyTo(ids, offset);
                    offset += worker.Count;
                }
                if (cacheWord) index.Add(q.Words[0], ids, ranked, t, version);
            }
            pause?.Wait(ct);
            ct.ThrowIfCancellationRequested();
            var result = streamFolders
                ? FirstByFolder(t, null, limit, descending, ct, completedWorkers, kept)
                : OrderMatches(t, ids, metric, order, descending, limit, ct);
            if (canReuseResult && regexRanks != null && !ct.IsCancellationRequested)
                RememberRegexResult(t, version, resultKey, regexRanks, nameText, result, total);
            return result;

            SearchWorker SearchRange(Tuple<int, int> range, ParallelLoopState state, SearchWorker worker)
            {
                pause?.Wait(ct);
                ct.ThrowIfCancellationRequested();
                var tree = t;
                var query = q;
                ushort* flagsLo = tree.Flags.Lo;
                int* nameStart = tree.NameStart.Ptr;
                var nameLen = tree.NameLen;
                const ushort SkipMask = (ushort)NodeFlags.Virtual;   // (a file is found under each of its names)
                const ushort DirBit = (ushort)NodeFlags.Directory;
                var entry = new Entry { Tree = tree, Metric = metric, Memo = memo };
#if !NATIVE_PASTE
                if (native != null)
                {
                    native.Run(tree, query, kind, reachable, bits, ranked, rankedWord, range.Item1, range.Item2, ref entry, worker);
                    return worker;
                }
#endif
                for (int i = range.Item1; i < range.Item2; i++)
                {
                    int node = nodes == null ? i : nodes[i];
                    if (bits != null && (bits[node >> 5] & (1u << node)) == 0) continue;
                    if ((reachable != null && !reachable[node]) || node == tree.Root) continue;
                    ushort flags = flagsLo[node];
                    if ((flags & SkipMask) != 0) continue;
                    bool isDirectory = (flags & DirBit) != 0;
                    if ((kind == Kind.Files && isDirectory) || (kind == Kind.Folders && !isDirectory)) continue;

                    if (isRegex)
                    {
                        // a slow pattern: a stop, or another worker's time-out, is seen within a thousand names and not
                        // only at the end of this worker's 32,768
                        if ((i & 1023) == 0 && state.ShouldExitCurrentIteration) break;
                        if (extra != null)
                        {
                            entry.Node = node;
                            int from = nameStart[node];
                            if (!(from >= 0 ? Passes(extra, ref entry, names, from, nameLen[node]) : Passes(extra, ref entry, wide, ~from, nameLen[node]))) continue;
                        }
                        int rank = MatchRank(tree, node, text, query, compile, ref worker.Regex, regexRanks, previousNames, repeated, fastRegex, offsets?[i] ?? -1);
                        if (rank >= 0) worker.Add(ranked ? node | (rank << RankShift) : node);
                        continue;
                    }

                    int start = nameStart[node], length = nameLen[node];
                    if (suffix != null && start >= 0)
                    {
                        if (length < suffix.Length) continue;
                        int pos = start + length;
                        int k = suffix.Length;
                        while (k > 0 && Rename.NameComparer.Fold(names[pos - 1]) == suffix[k - 1]) { pos--; k--; }
                        if (k == 0) worker.Add(ranked ? node | (3 << RankShift) : node);
                        continue;
                    }
                    entry.Node = node;
                    int found = start >= 0 ? NameRank(names, start, length, query, extra, ref entry, rankedWord, ranked)
                        : NameRank(wide, ~start, length, query, extra, ref entry, rankedWord, ranked);
                    if (found >= 0) worker.Add(ranked ? node | (found << RankShift) : node);
                }
                return worker;
            }
        }

        /// <summary>How well a name matches a query of words and patterns (<see cref="Rank"/>; 0 when the order is not
        /// by match), or -1 when it does not.  Inlined into the loop over the names, where it was written before there
        /// were two kinds of names: a call for every name made a search of a whole drive a fifth slower.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        static int NameRank<T>(T names, int start, int length, Query query, Term[][] extra, ref Entry entry, string rankedWord, bool ranked)
            where T : struct, ILetters
        {
            // A cheap filter such as size can rule out a file before we read its name.
            if (extra != null && !Passes(extra, ref entry, names, start, length)) return -1;
            if (rankedWord != null)
            {
                int at = query.Shifts == null ? IndexOf(names, start, length, rankedWord)
                    : SkipIndexOf(names, start, length, rankedWord, query.Shifts);
                if (at < 0) return -1;
                if (at == 0) return length == query.Whole.Length ? 0 : 1;
                return WordStart(names, start, start + at) || StartsAWord(names, start, length, rankedWord, at + 1) ? 2 : 3;
            }
            if (!NameHolds(names, start, length, query)) return -1;
            return ranked ? Rank(names, start, length, query) : 0;
        }

        // A common search can match millions of entries. Keep numeric top results in a heap once
        // a worker fills its first block. Longer result lists grow in blocks without copying earlier hits.
        sealed class SearchWorker
        {
            const int BlockSize = 4096;
            readonly FileTree _tree;
            readonly CompactLongs _sizes;
            readonly Order _order;
            readonly bool _descending;
            readonly int _limit;
            int[] _hits = Array.Empty<int>();
            int _used;
            List<int[]> _blocks;
            long[] _keys;
            public Regex Regex;
            public int Total;
            public int Count => (_blocks?.Count ?? 0) * BlockSize + _used;

            public SearchWorker(FileTree tree, CompactLongs sizes, Order order, bool descending, int limit)
            {
                _tree = tree;
                _sizes = sizes;
                _order = order;
                _descending = descending;
                _limit = limit;
            }

            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            public void Add(int id)
            {
                Total++;
                if (_limit == 0) return;
                if (_used == _hits.Length) Grow();
                _hits[_used++] = id;
            }

            void Grow()
            {
                if (_used < BlockSize)
                    Array.Resize(ref _hits, Math.Max(64, _used * 2));
                else if (_limit <= BlockSize / 2 && _order != Order.Name && _order != Order.Folder)
                    Reduce();
                else
                {
                    (_blocks ??= new List<int[]>()).Add(_hits);
                    _hits = new int[BlockSize];
                    _used = 0;
                }
            }

            void Reduce()
            {
                int start = _keys == null ? 0 : _limit;
                _keys ??= new long[_limit];
                SelectBest(_tree, _sizes, _order, _descending, _hits, start, _used, _hits, _keys);
                _used = _limit;
            }

            public void Finish(CancellationToken ct)
            {
                if (_keys != null)
                {
                    Reduce();
                    return;
                }
                if (_limit == 0 || _order == Order.Folder || Total <= Math.Max(BlockSize, 16L * _limit)) return;
                List<int> first;
                if (_order == Order.Name)
                    first = FirstByName(_tree, null, _limit, _descending, ct, this);
                else
                {
                    var ids = new int[Total];
                    CopyTo(ids, 0);
                    first = OrderMatches(_tree, ids, _sizes, _order, _descending, _limit, ct, keepRanks: true);
                }
                _blocks = null;
                _used = first.Count;
                if (_used > _hits.Length) _hits = first.ToArray();
                else first.CopyTo(_hits, 0);
            }

            public IEnumerable<ArraySegment<int>> Blocks()
            {
                if (_blocks != null)
                    foreach (var block in _blocks) yield return new ArraySegment<int>(block);
                yield return new ArraySegment<int>(_hits, 0, _used);
            }

            public void CopyTo(int[] dest, int at)
            {
                if (_blocks != null)
                    foreach (var block in _blocks)
                    {
                        Array.Copy(block, 0, dest, at, BlockSize);
                        at += BlockSize;
                    }
                Array.Copy(_hits, 0, dest, at, _used);
            }
        }

        /// <summary>Where a rank (0 to 3) is kept in a found entry's number: a scan has far fewer than 2^29 entries.</summary>
        const int RankShift = 29;
    }
}
