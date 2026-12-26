#if !NATIVE_PASTE
using System;
using System.Runtime.InteropServices;

namespace Spacetide.Core
{
    public static unsafe partial class NameSearch
    {
        enum NativeMode { Word, Prefix, Suffix, Pattern, Contains }

        // Matches Range in NativeHash/Search.cpp. CompactLengths uses 255 for overflow.
        [StructLayout(LayoutKind.Sequential)]
        struct NativeRange
        {
            public int* Starts;
            public byte* Lengths;
            public ushort* Flags;
            public byte* Names;
            public bool* Reachable;
            public char* Pattern;
            public int Bytes, Root, Mask, Required, Length, Whole;
            public NativeMode Mode;
            public int RankShift;
        }

        internal delegate int FileFilter(FileTree tree, int root, int mask, Query q, bool[] reachable, uint[] bits,
            int begin, int end, int[] buffer);

        // Largest files keeps its own size, date and kind filters. The shared
        // scan can do just the name check for words and wildcard patterns.
        internal static FileFilter ForFiles(Query q, int count, bool[] reachable, uint[] bits)
        {
            var filter = count >= 8192 && !q.IsRegex && q.Problem == null && q.Extra == null &&
                (reachable == null || reachable.Length >= count) &&
                (bits == null || bits.Length > (count - 1) / 32 && NativeSearch.Scoped != null) ? NativeSearch.For(q) : null;
#if TESTS
            if (q.ManagedOnly) filter = null;
            q.UsedNative = filter != null;
#endif
            return filter == null ? null : new FileFilter(filter.FilterFiles);
        }

        sealed class NativeSearch
        {
            internal int FilterFiles(FileTree tree, int root, int mask, Query q, bool[] reachable, uint[] bits,
                int begin, int end, int[] buffer)
            {
                fixed (char* pattern = _pattern)
                fixed (bool* visible = reachable)
                fixed (uint* scope = bits)
                fixed (int* hits = buffer)
                {
                    var range = new NativeRange
                    {
                        Starts = tree.NameStart.Ptr, Lengths = tree.NameLen.Lo, Flags = tree.Flags.Lo,
                        Names = tree.Names.Ptr, Bytes = tree.Names.Length, Reachable = visible, Root = root,
                        Mask = mask, Pattern = pattern, Length = _pattern.Length, Mode = _mode
                    };
                    int count = ScanBatch(&range, begin, end, hits, scope);
                    var names = new ByteLetters(tree.Names);
                    var wide = new CharLetters(tree.WideNames);
                    int kept = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int node = hits[i];
                        if (node < 0 || _check)
                        {
                            if (node < 0) node = ~node;
                            int at = range.Starts[node], length = tree.NameLen[node];
                            if (!(at >= 0 ? NameHolds(names, at, length, q) : NameHolds(wide, ~at, length, q))) continue;
                        }
                        hits[kept++] = node;
                    }
                    return kept;
                }
            }

            internal delegate int Scan(NativeRange* input, int begin, int end, int* output);
            internal static readonly Scan Search = NativeAcceleration.Export<Scan>("SearchNames");
            internal delegate int ScopedScan(NativeRange* input, int begin, int end, int* output, uint* bits);
            internal static readonly ScopedScan Scoped = NativeAcceleration.Export<ScopedScan>("SearchScopedNames");
            // An older library supplied at build time only knows prefix and suffix wildcards.
            static readonly ScopedScan Patterns = NativeAcceleration.Export<ScopedScan>("SearchPatterns");
            readonly string _pattern;
            readonly NativeMode _mode;
            readonly bool _check;

            NativeSearch(string pattern, NativeMode mode, bool check)
            {
                _pattern = pattern;
                _mode = mode;
                _check = check;
            }

            int ScanBatch(NativeRange* range, int begin, int end, int* hits, uint* scope)
            {
                if (_mode == NativeMode.Pattern || _mode == NativeMode.Contains)
                    return Patterns(range, begin, end, hits, scope);
                return scope == null ? Search(range, begin, end, hits) : Scoped(range, begin, end, hits, scope);
            }

            internal static NativeSearch For(Query q)
            {
                var mode = NativeMode.Word;
                string pattern;
                bool check = false;
                if (q.Words.Length > 0)
                {
                    pattern = q.Words[0];
                    // A required literal can eliminate misses before checking the remaining terms.
                    check = q.Words.Length > 1 || q.Patterns.Length > 0 || q.Extra != null ||
                        (q.Whole.Length != 0 && q.Whole != pattern);
                    if (check)
                    {
                        // All words are required. Use the longest eligible one as a filter,
                        // even if the first term is short or needs Unicode folding.
                        pattern = "";
                        foreach (string word in q.Words)
                            if (word.Length > pattern.Length && word.Length <= 254 && Ascii(word)) pattern = word;
                        if (pattern.Length < 3) return null;
                    }
                }
                else if (q.Patterns.Length == 1 && q.Extra == null)
                {
                    string glob = q.Patterns[0];
                    if (glob.Length < 2) return null;
                    int next = glob.IndexOf('*', 1);
                    if (glob[0] == '*' && next < 0) { pattern = glob.Substring(1); mode = NativeMode.Suffix; }
                    else if (glob[0] != '*' && next == glob.Length - 1)
                    {
                        pattern = glob.Substring(0, glob.Length - 1);
                        mode = NativeMode.Prefix;
                    }
                    else if (Patterns == null) return null;
                    else if (glob.Length > 2 && glob[0] == '*' && next == glob.Length - 1 && glob.IndexOf('?') < 0)
                    {
                        // *word* uses the vectorized substring search with wildcard rank.
                        pattern = glob.Substring(1, glob.Length - 2);
                        mode = NativeMode.Contains;
                    }
                    else { pattern = glob; mode = NativeMode.Pattern; }
                }
                else return null;
                if (pattern.Length == 0 || pattern.Length > 254 || !Ascii(pattern)) return null;
                return Search == null ? null : new NativeSearch(pattern, mode, check);
            }

            static bool Ascii(string word)
            {
                foreach (char c in word) if (c >= 128) return false;
                return true;
            }

            internal void Run(FileTree tree, Query q, Kind kind, bool[] reachable, uint[] bits, bool ranked, string rankedWord,
                int begin, int end, ref Entry entry, SearchWorker worker)
            {
                const int Batch = 4096;
                int* hits = stackalloc int[Batch];
                var names = new ByteLetters(tree.Names);
                var wide = new CharLetters(tree.WideNames);
                fixed (char* pattern = _pattern)
                fixed (bool* visible = reachable)
                fixed (uint* scope = bits)
                {
                    var range = new NativeRange
                    {
                        Starts = tree.NameStart.Ptr, Lengths = tree.NameLen.Lo, Flags = tree.Flags.Lo,
                        Names = tree.Names.Ptr, Bytes = tree.Names.Length, Reachable = visible, Root = tree.Root,
                        Mask = (int)(NodeFlags.Virtual | NodeFlags.LinkDuplicate | (kind == Kind.All ? 0 : NodeFlags.Directory)),
                        Required = kind == Kind.Folders ? (int)NodeFlags.Directory : 0,
                        Pattern = pattern, Length = _pattern.Length, Whole = q.Whole.Length, Mode = _mode,
                        RankShift = ranked && !_check ? RankShift : 0
                    };
                    while (begin < end)
                    {
                        int stop = begin + Math.Min(end - begin, Batch);
                        int count = ScanBatch(&range, begin, stop, hits, scope);
                        for (int k = 0; k < count; k++)
                        {
                            int id = hits[k];
                            if (id >= 0 && !_check) { worker.Add(id); continue; }
                            int node = id < 0 ? ~id : id;
                            int start = range.Starts[node], length = tree.NameLen[node];
                            entry.Node = node;
                            int rank = start >= 0 ? NameRank(names, start, length, q, q.Extra, ref entry, rankedWord, ranked)
                                : NameRank(wide, ~start, length, q, q.Extra, ref entry, rankedWord, ranked);
                            if (rank >= 0) worker.Add(ranked ? node | (rank << RankShift) : node);
                        }
                        begin = stop;
                    }
                }
            }
        }
    }
}
#endif
