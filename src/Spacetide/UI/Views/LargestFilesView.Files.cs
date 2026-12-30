using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    // What the page lists: the files that pass the filters, put in order, and what the large numbers say of them.
    public partial class LargestFilesView
    {
        /// <summary>What a look through the scan found.</summary>
        sealed class Found
        {
            internal const int FirstFew = 100, FirstYear = 1980;

            /// <summary>The largest first.</summary>
            public IList<int> Files = new List<int>();
            public long Bytes, FirstBytes;
            public long[] YearBytes = new long[DateTime.Now.Year - FirstYear + 1];
            public int[] YearFiles = new int[DateTime.Now.Year - FirstYear + 1];

            /// <summary>The year most of the bytes were last changed in, 0 for none, and the ten years around it.</summary>
            internal int BestYear(out double[] bars, out int lit)
            {
                int best = 0;
                for (int i = 1; i < YearBytes.Length; i++)
                    if (YearBytes[i] > YearBytes[best]) best = i;
                int first = Math.Max(0, Math.Min(best, YearBytes.Length - 10));
                bars = YearBytes.Skip(first).Take(10).Select(bytes => (double)bytes).ToArray();
                lit = best - first;
                return YearBytes[best] == 0 ? 0 : FirstYear + best;
            }
        }

        static Found Look(FileTree t, int scope, NameSearch.Query query, CancellationToken stop)
        {
            var found = new Found { Files = Collect(t, scope, 0, (0, long.MaxValue), query, stop, out long bytes, out _, int.MaxValue) };
            var files = found.Files;
            found.Bytes = bytes;
            if (files.Count == 0) return found;
            for (int i = Math.Min(files.Count, Found.FirstFew) - 1; i >= 0; i--) found.FirstBytes += t.MetricOf(files[i]);
            CountYears(t, found, stop);
            return found;
        }

        static void CountYears(FileTree t, Found found, CancellationToken stop)
        {
            var starts = new long[found.YearBytes.Length + 1];
            for (int i = 0; i < starts.Length; i++) starts[i] = new DateTime(Found.FirstYear + i, 1, 1).ToFileTimeUtc();
            var files = found.Files;
            var changed = t.Modified;
            var sizes = t.MetricArray;
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, files.Count, MatchChunk), new ParallelOptions { CancellationToken = stop },
                () => (Bytes: new long[starts.Length - 1], Files: new int[starts.Length - 1]),
                (range, state, mine) =>
                {
                    int year = 0;
                    for (int i = range.Item1; i < range.Item2; i++)
                    {
                        long when = changed[files[i]];
                        if (when < starts[0] || when >= starts[starts.Length - 1]) continue;
                        if (when < starts[year] || when >= starts[year + 1])
                        {
                            year = Array.BinarySearch(starts, when);
                            if (year < 0) year = ~year - 1;
                        }
                        mine.Bytes[year] += sizes[files[i]];
                        mine.Files[year]++;
                    }
                    return mine;
                },
                mine =>
                {
                    lock (found)
                        for (int i = 0; i < mine.Files.Length; i++)
                        {
                            found.YearBytes[i] += mine.Bytes[i];
                            found.YearFiles[i] += mine.Files[i];
                        }
                });
        }

        /// <summary>The files, given largest first, in the order of a column.</summary>
        internal static IList<int> Arrange(FileTree t, IList<int> files, string key, bool descending, CancellationToken stop)
        {
            NameSearch.Order order;
            switch (key)
            {
                case "name": order = NameSearch.Order.Name; break;
                case "folder": order = NameSearch.Order.Folder; break;
                case "age": order = NameSearch.Order.Changed; break;
                case "kind": return Grouped(t, files, byKind: true, descending, stop);
                case "type": return Grouped(t, files, byKind: false, descending, stop);
                default:
                    if (descending) return files;
                    return SmallestFirst(files);
            }
            return NameSearch.InOrder(t, files, t.MetricArray, order, descending, stop);
        }

        static unsafe NodeList SmallestFirst(IList<int> files)
        {
            int count = files.Count;
            var turned = new NodeList(count);
            for (int i = 0; i < count; i++) turned.Ptr[i] = files[count - 1 - i];
            return turned;
        }

        /// <summary>By what a column says of many files alike, and those largest first.  Only its different words are compared.</summary>
        static NodeList Grouped(FileTree t, IList<int> files, bool byKind, bool descending, CancellationToken stop)
        {
            ulong Group(int file)
            {
                var kind = FileTypes.Of(t, file, out ulong ending);
                return byKind ? (ulong)kind : Math.Max(1, ending);
            }
            var samples = new Dictionary<ulong, int>();
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, files.Count, MatchChunk), new ParallelOptions { CancellationToken = stop },
                () => new Dictionary<ulong, int>(),
                (range, state, mine) =>
                {
                    ulong last = 0;
                    for (int i = range.Item1; i < range.Item2; i++)
                    {
                        ulong group = Group(files[i]);
                        if (group == last && i > range.Item1) continue;
                        last = group;
                        if (!mine.ContainsKey(group)) mine.Add(group, files[i]);
                    }
                    return mine;
                },
                mine =>
                {
                    lock (samples)
                        foreach (var group in mine) samples[group.Key] = group.Value;
                });
            string Word(int file) => byKind ? Words.Get(FileTypes.ShortName(FileTypes.Of(t, file))) : FileRow.TypeOf(t, file);
            var places = new Dictionary<ulong, ulong>();
            foreach (var group in samples.Select(g => (g.Key, Word: Word(g.Value))).OrderBy(g => g.Word, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Key))
                places.Add(group.Key, descending ? ulong.MaxValue - (ulong)places.Count : (ulong)places.Count);
            return NameSearch.InGroups(t, files, t.MetricArray, file => places[Group(file)], stop);
        }

        internal const int MaxRows = 1000;
        const int MatchChunk = 1 << 15;
        const int SortByDigit = 1024;

        /// <summary>One thread's share of <see cref="Collect"/>: its largest so far, and what it matched.</summary>
        sealed class Share
        {
            public readonly List<int> Top;
            public int[] Matches;
            public Share(int capacity) { Top = new List<int>(capacity); }
            public long Threshold = long.MinValue, Bytes;
            public long Any, Common = -1;
            public ulong Boundaries;
            public int Count, Last = int.MaxValue;
            public System.Text.RegularExpressions.Regex Regex;
        }

        /// <summary>
        /// The largest files below <paramref name="scope"/> that pass the filters, and how many pass in all.  On all
        /// cores: each takes a stretch of the entries and keeps the largest it saw, and those are put together at the
        /// end (one thread going through an iterator took 68-75 ms for 2.4 million entries, at every change of the
        /// scope or a filter).  Files of the same size come in the order of the scan, whichever thread saw them.
        /// </summary>
        /// <param name="sorted">False for all of them (without a limit) in no order, which is what takes longest.</param>
        /// <param name="system">With those of the file system itself, which are no files one could do something with.</param>
        internal static IList<int> Collect(FileTree t, int scope, int kinds, (long From, long Through) dates, NameSearch.Query query, CancellationToken ct,
            out long matchedBytes, out int matched, int limit = MaxRows, bool sorted = true, bool system = false)
        {
            if (t.Files[scope] == 0)
            {
                ct.ThrowIfCancellationRequested();
                matchedBytes = matched = 0;
                return new List<int>();
            }
            query = query.For(t);
            var metric = t.MetricArray;
            var flagsLo = t.Flags.LoBuf;
            var modified = t.Modified;
            var nameStart = t.NameStart;
            var nameLen = t.NameLen;
            ushort skip = (ushort)(NodeFlags.Directory | NodeFlags.LinkDuplicate | (system ? NodeFlags.None : NodeFlags.Metadata));
            var namesArr = t.Names;
            var wideArr = t.WideNames;
            var names = new ByteLetters(namesArr);
            var wide = new CharLetters(wideArr);
            bool hasQuery = !query.IsEmpty;
            var memo = hasQuery ? query.MemoFor(t) : null;
            var selection = NameSearch.FolderScope.ForFolder(t, scope);
            var reach = selection == null && !t.AllReachable ? t.Reachable() : null;
            var below = selection?.Nodes;
            var bits = selection?.Bits;
            int n0 = below?.Length ?? t.Count;
            if (n0 == 0)
            {
                matchedBytes = matched = 0;
                return new List<int>();
            }
            var text = NameSearch.InputForRegex(t, query, n0, out var repeated, out var fastRegex, below, reach, bits);
            var regexRanks = NameSearch.RegexRanks(t, query, text, n0, out bool fresh);
            bool filterAge = dates.From != 0 || dates.Through != long.MaxValue;
            if (query.Extra != null && query.Problem == null)
            {
                // A kind and a date written in the search are asked first too, as they cost the least.  Where nothing else is asked, that is all.
                bool more = query.IsRegex || query.Words.Length > 0 || query.Patterns.Length > 0;
                foreach (var group in query.Extra)
                    if (kinds == 0 && group.All(term => term.Kind == NameSearch.TermKind.Category && !term.Not && term.Text == null))
                        foreach (var term in group) kinds |= KindBit(term.Category);
                    else if (!filterAge && group.Length == 1 && group[0].Kind == NameSearch.TermKind.Date && !group[0].Not)
                    {
                        dates = (group[0].Min, group[0].Max);
                        filterAge = true;
                    }
                    else more = true;
                hasQuery = more;
            }
            // One unsigned interval check catches timestamps below From as well as those above Through.
            ulong dateSpan = (ulong)(dates.Through - dates.From);
            bool compile = text?.Text != null && fresh && kinds == 0 && !filterAge && NameSearch.CompileForScan(query, n0);
            Comparison<int> larger = (a, b) => { int c = metric[b].CompareTo(metric[a]); return c != 0 ? c : a.CompareTo(b); };
            var previousNames = NameSearch.PreviousRegexNames(t, text, regexRanks, compile);
            bool eagerRegex = query.Regex != null && fastRegex == null && repeated == null;
            string simpleWord = hasQuery && !query.IsRegex && query.Problem == null && query.Extra == null &&
                query.Patterns.Length == 0 && query.Words.Length == 1 && query.Shifts != null ? query.Words[0] : null;
            byte[] simpleShifts = simpleWord != null ? query.Shifts : null;
            // Keep selective date and kind checks ahead of complex name matches.
            var native = hasQuery && below == null && (simpleWord != null || !filterAge && kinds == 0)
                ? NameSearch.ForFiles(query, n0, reach, bits) : null;
            // The accelerated path returns matching node IDs. Both paths apply the
            // same size, date and file type filters to their candidates.
            if (native != null) { simpleWord = null; hasQuery = false; }
            var shares = new List<Share>();
            // Each range owns whole words, so readers can record matches without locks.
            // A compact folder list is already small and may be in traversal order.
            var hits = limit == int.MaxValue && below == null && n0 >= SortByDigit ? new uint[((n0 - 1) >> 5) + 1] : null;
            var offsets = hits == null ? null : new int[((n0 - 1) / MatchChunk) + 1];
            long trimAt = 4L * limit;
            int capacity = hits != null ? 0 : (int)Math.Min(Math.Min(n0, MaxRows * 4), trimAt);
            void ReadBatch(int start, int end, Share s)
            {
                var nodes = s.Matches ?? below;
                for (int k = start; k < end; k++)
                {
                    int n = nodes != null ? nodes[k] : k;
                    if (reach != null && !reach[n] || bits != null && (bits[n >> 5] & (1u << n)) == 0) continue;
                    if (n == scope) continue;
                    if ((flagsLo[n] & skip) != 0) continue;
                    if (filterAge && (ulong)(modified[n] - dates.From) > dateSpan) continue;
                    if (kinds != 0 && (kinds & KindBit(FileTypes.OfFile(namesArr, wideArr, nameStart[n], nameLen[n]))) == 0) continue;
                    if (simpleWord != null)
                    {
                        int ns = nameStart[n], nl = nameLen[n];
                        if ((ns >= 0 ? NameSearch.SkipIndexOf(names, ns, nl, simpleWord, simpleShifts)
                                     : NameSearch.SkipIndexOf(wide, ~ns, nl, simpleWord, simpleShifts)) < 0) continue;
                    }
                    else if (hasQuery && !NameSearch.MatchesFast(t, n, query, names, wide, metric, memo, text, compile, ref s.Regex, regexRanks, previousNames, repeated, fastRegex, k)) continue;
                    long m = metric[n];
                    s.Count++;
                    s.Bytes += m;
                    if (m < s.Threshold || (m == s.Threshold && n > s.Last) || limit == 0) continue;
                    if (hits != null)
                    {
                        s.Any |= m;
                        s.Common &= m;
                        s.Boundaries |= (ulong)m ^ ((ulong)m >> 1);
                        hits[n >> 5] |= 1u << n;
                        continue;
                    }
                    s.Top.Add(n);
                    if (s.Top.Count >= trimAt)
                    {
                        ParallelSort.KeepLargest(s.Top, limit, metric, larger);
                        s.Last = s.Top[s.Top.Count - 1];
                        s.Threshold = metric[s.Last];
                    }
                }
            }
            Share Read(int start, int end, Share s)
            {
                int before = s.Count;
                if (native == null) ReadBatch(start, end, s);
                else
                {
                    const int batch = 1024;
                    var ids = s.Matches ??= new int[batch];
                    for (int k = start; k < end;)
                    {
                        int stop = k + Math.Min(batch, end - k);
                        int count = native(t, scope, skip, query, reach, bits, k, stop, ids);
                        ReadBatch(0, count, s);
                        k = stop;
                    }
                }
                if (hits != null) offsets[start / MatchChunk] = s.Count - before;
                return s;
            }
            if (n0 <= MatchChunk && (!hasQuery || simpleWord != null))
            {
                ct.ThrowIfCancellationRequested();
                shares.Add(Read(0, n0, new Share(capacity)));
            }
            else
            {
                Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, n0, MatchChunk), new ParallelOptions { CancellationToken = ct },
                    () => new Share(capacity) { Regex = eagerRegex ? NameSearch.OwnRegex(query, compile) : null },
                    (range, state, s) => Read(range.Item1, range.Item2, s),
                    s =>
                    {
                        ParallelSort.KeepLargest(s.Top, limit, metric, larger);
                        lock (shares) shares.Add(s);
                    });
            }
            matchedBytes = 0;
            matched = 0;
            long any = 0, common = -1;
            ulong boundaries = 0;
            int kept = 0;
            foreach (var s in shares)
            {
                any |= s.Any;
                common &= s.Common;
                boundaries |= s.Boundaries;
                kept += s.Top.Count;
                matched += s.Count;
                matchedBytes += s.Bytes;
            }
            if (hits != null)
            {
                var all = ExpandMatches(hits, offsets, matched, ct);
                if (!sorted) return all;
                // If neighbouring bits are identical in every size, only the
                // higher one can decide the order. Keep it and skip the rest.
                if (matched >= SortByDigit)
                    return ParallelSort.LargestFirst(all, metric, (ulong)(any ^ common) & boundaries, ct);
                var few = new List<int>(all);
                few.Sort(larger);
                return few;
            }
            if (limit == int.MaxValue && (kept >= ParallelSort.Min || !sorted))
            {
                var all = new int[kept];
                int at = 0;
                foreach (var s in shares)
                {
                    s.Top.CopyTo(all, at);
                    at += s.Top.Count;
                }
                if (!sorted) return all;
                ParallelSort.Sort(all, larger);
                ct.ThrowIfCancellationRequested();
                return new List<int>(all);
            }
            var buf = shares.Count == 1 ? shares[0].Top : new List<int>(kept);
            if (shares.Count != 1)
                foreach (var s in shares) buf.AddRange(s.Top);
            ParallelSort.KeepLargest(buf, limit, metric, larger);
            buf.Sort(larger);
            ct.ThrowIfCancellationRequested();
            return buf;
        }

        // Rebuild IDs in scan order. Each worker writes just its part of the
        // final array, regardless of the order in which the filter tasks finished.
        static unsafe NodeList ExpandMatches(uint[] hits, int[] offsets, int matched, CancellationToken ct)
        {
            var all = new NodeList(matched);
            int* to = all.Ptr;
            int at = 0;
            for (int i = 0; i < offsets.Length; i++)
            {
                int count = offsets[i];
                offsets[i] = at;
                at += count;
            }
            Parallel.For(0, offsets.Length, new ParallelOptions { CancellationToken = ct }, i =>
            {
                int pos = offsets[i];
                int end = Math.Min(hits.Length, (i + 1) * (MatchChunk / 32));
                for (int j = i * (MatchChunk / 32); j < end; j++)
                    for (uint word = hits[j], n = (uint)j << 5; word != 0; n++, word >>= 1)
                        if ((word & 1) != 0) to[pos++] = (int)n;
            });
            return all;
        }
    }
}
