using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Organize;

namespace Spacetide.Core.Rename
{
    public enum FileState : byte
    {
        /// <summary>The rules leave its name as it is.</summary>
        Unchanged,
        /// <summary>It gets the new name.</summary>
        Ready,
        /// <summary>The new name was taken, so " (2)" or the like was added; it gets that.</summary>
        Numbered,
        /// <summary>The new name is taken (by a file that stays, or by another file of the list), and no number was added.</summary>
        Taken,
        /// <summary>Files that would take each other's names in a ring.</summary>
        Ring,
        /// <summary>The new name is not one Windows allows, or a rule failed on this name.</summary>
        Invalid,
        /// <summary>In a protected place, or a hidden file Windows uses.</summary>
        Protected,
        /// <summary>Not in its folder any more.</summary>
        Gone,
        /// <summary>After a run: it has its new name.</summary>
        Renamed,
        /// <summary>After a run: it could not be renamed.</summary>
        Failed,
        /// <summary>Preview only. The file hasn't been opened for its embedded details yet.</summary>
        Pending,
    }

    /// <summary>
    /// What the rules would do to every file of a list, worked out before anything is done - and without touching the
    /// disk: which names are taken comes from the list itself (each folder was read once when its files were added).
    /// <list type="bullet">
    /// <item>The rules run over the files on all cores.</item>
    /// <item>Then, folder by folder, names that are taken are settled - a number is added, or the file is left out -
    /// and the order is worked out: a file whose new name is another file's present name goes after it.  A file that
    /// is left out keeps its name, so whoever wanted that name is settled again.</item>
    /// </list>
    /// Carrying it out is <see cref="RenameRun"/>.
    /// </summary>
    public sealed class RenamePlan
    {
        public RenameList List;
        /// <summary>The list as it was when this was worked out (<see cref="RenameList.Edits"/>).</summary>
        internal int Edits;
        /// <summary>What each file would be called; null when it stays as it is.</summary>
        public string[] NewName;
        public FileState[] State;
        /// <summary>Why not, where the state alone does not say (a name Windows refuses, a run that failed); else null.</summary>
        public RareArray<string> Note;
        /// <summary>For each folder, its files to rename in an order that works (null: none).</summary>
        public int[][] Order;
        /// <summary>A rule that cannot work as written: nothing is renamed until it is put right.</summary>
        public string Problem;
        public int ProblemRule = -1;
        /// <summary>The rules as the plan used them: the preview asks them where the parts of a new name came from.</summary>
        public RuleSet Rules;
        /// <summary>Some rule numbers the files, so the order of the list matters.</summary>
        public bool Numbers;
        /// <summary>No rule is switched on and filled in.</summary>
        public bool IsEmpty;
        public int Ready, Numbered, Unchanged, Taken, Invalid, Protected, Gone;
        public int DirectoriesShown, DirectoriesReady;
        /// <summary>Of <see cref="Invalid"/>: files that do not say what a rule asks of them (no date taken, no artist ...), or are only in the cloud.</summary>
        public int Unsaid;
        public int Pending, Sampled;
        public bool CanApply => Pending == 0 && Problem == null && Ready > 0;

        public static bool WillRename(FileState s) => s == FileState.Ready || s == FileState.Numbered;

        const int ParallelMinimum = 4096;

        /// <summary>The rules make new strings, and making them is what limits the speed: measured, 8 threads are as
        /// fast as 32, and 2 half as fast.</summary>
        static readonly int Threads = Math.Min(8, Environment.ProcessorCount);

        // Build only the final string, even if thousands of files need the same suffix.
        // The original name has already passed BadName (at most 255 characters).
        static unsafe string NumberedName(string name, int dot, int number)
        {
            char* text = stackalloc char[name.Length + 13];
            int end = dot;
            text[end++] = ' ';
            text[end++] = '(';
            int start = end;
            do
            {
                text[end++] = (char)('0' + number % 10);
                number /= 10;
            } while (number != 0);
            for (int lo = start, hi = end - 1; lo < hi; lo++, hi--)
            {
                char c = text[lo];
                text[lo] = text[hi];
                text[hi] = c;
            }
            text[end++] = ')';
            for (int i = 0; i < dot; i++) text[i] = name[i];
            for (int i = dot; i < name.Length; i++) text[end++] = name[i];
            return new string(text, 0, end);
        }

#if TESTS
        /// <summary>The developer copy's benchmark: where the time of the last plan went.</summary>
        internal static string LastPhases = "";
#endif

        internal sealed class TagPreview
        {
            public int First, Read, Pending, Sampled;
            /// <summary>What is counted are folders, read for when their files were made; else files, opened for their details.</summary>
            public volatile bool Folders;
            public int SampleSize, PageStart;
            // Null for samples and non-interactive plans. A rotating disk benefits at a smaller batch size.
            public int? PhotoCacheMinimum;
            public RuleSet Rules;
            public volatile int Total;
            public FileTags.Sources Sources;
            public Action<int> FirstRead;
            public Action<int, RuleSet.Example> Show;
        }

        /// <summary>For a list of one item: exactly the name that was typed, without rules, as far as the item can have it.</summary>
        internal static RenamePlan One(RenameList list, string to)
        {
            var plan = new RenamePlan { List = list, Edits = list.Edits, NewName = new[] { to }, State = new FileState[1], Note = new RareArray<string>(1), Order = new int[list.Folders.Length][] };
            var folder = list.Folders[list.Folder[0]];
            string bad = Organizer.BadName(to);
            if ((list.Flags[0] & FileFlags.Gone) != 0) plan.State[0] = FileState.Gone;
            else if ((list.Flags[0] & FileFlags.Protected) != 0 || folder.Why != null)
            {
                plan.State[0] = FileState.Protected;
                plan.Note[0] = folder.Why;
            }
            else if (bad != null)
            {
                plan.State[0] = FileState.Invalid;
                plan.Note[0] = bad;
            }
            else if (!NameComparer.Instance.Equals(to, list.Name[0]) && folder.Others.Contains(new NameKey(to)))
            {
                plan.State[0] = FileState.Taken;
                plan.Note[0] = "the new name is taken";
            }
            else if (to != list.Name[0])
            {
                plan.State[0] = FileState.Ready;
                plan.Ready = 1;
                plan.DirectoriesReady = list.IsDirectory(0) ? 1 : 0;
                plan.Order[list.Folder[0]] = new[] { 0 };
            }
            return plan;
        }

        /// <summary><paramref name="say"/> puts <see cref="Problem"/> into the reader's language (the UI passes its word
        /// list in); without it the problem is in English.  The notes of single items stay in English: they are compared.</summary>
        public static RenamePlan Make(RenameList list, IList<Rule> rules, ClashMode clash, CancellationToken ct = default(CancellationToken), int[] included = null,
            Func<string, string> say = null) =>
            Make(list, rules, clash, ct, included, (TagPreview)null, say);

        internal static RenamePlan Make(RenameList list, IList<Rule> rules, ClashMode clash, CancellationToken ct, int[] included, TagPreview preview,
            Func<string, string> say = null, bool previewOnly = false)
        {
            ct.ThrowIfCancellationRequested();
#if TESTS
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int gc0 = GC.CollectionCount(0), gc2 = GC.CollectionCount(2);
            double tRules = 0, tSettle = 0;
#endif
            int n = list.Count;
            var plan = new RenamePlan { List = list, Edits = list.Edits, State = new FileState[n], Note = new RareArray<string>(n), Order = new int[list.Folders.Length][] };
            var set = plan.Rules = RuleSet.Compile(rules, say);
            plan.Problem = set.Problem;
            plan.ProblemRule = set.ProblemRule;
            plan.Numbers = set.Numbers || set.NumbersPerFolder;
            plan.IsEmpty = set.IsEmpty && set.Problem == null;
            // Filtering a long list with no rules has no proposed names. Only the read-only preview can
            // omit this array. A plan returned to a caller or used for renaming always has all its slots.
            if (!previewOnly || !plan.IsEmpty) plan.NewName = new string[n];

            // which files can be renamed at all, and each one's place in the numbering (those that cannot leave no gap)
            var state = plan.State;
            int[] place = null, placeInFolder = null, perFolder = null;
            if (set.Numbers) place = new int[n];
            if (set.NumbersPerFolder)
            {
                placeInFolder = new int[n];
                perFolder = new int[list.Folders.Length];
            }
            int numbered = 0, visible = included?.Length ?? n;
            bool unchanged = set.Problem != null || set.IsEmpty;
            for (int row = 0; row < visible; row++)
            {
                if ((row & 4095) == 0) ct.ThrowIfCancellationRequested();
                int i = included == null ? row : included[row];
                if (included != null && ((uint)i >= (uint)n || row > 0 && included[row - 1] >= i))
                    throw new ArgumentException("Filtered rows must be unique and in list order.", nameof(included));
                var flags = list.Flags[i];
                if ((flags & FileFlags.Directory) != 0) plan.DirectoriesShown++;
                if ((flags & FileFlags.Gone) != 0) { state[i] = FileState.Gone; plan.Gone++; }
                else if ((flags & FileFlags.Protected) != 0 || list.Folders[list.Folder[i]].Why != null)
                {
                    state[i] = FileState.Protected;
                    plan.Protected++;
                }
                else if (unchanged) plan.Unchanged++;
                else
                {
                    state[i] = FileState.Ready;
                    if (place != null) place[i] = numbered++;
                    if (placeInFolder != null) placeInFolder[i] = perFolder[list.Folder[i]]++;
                }
            }
            // Unchanged is the zero state, including rows outside the filter. With no
            // applicable rules the counts are final and there are no conflicts to settle.
            if (unchanged || visible == 0) return plan;

            if (set.Problem == null)
            {
                list.ReadMissing(set, state, preview, ct);
                plan.Pending = preview?.Pending ?? 0;
                plan.Sampled = preview?.Sampled ?? 0;
            }
            // The example can use the final numbering as soon as one file has been read.
            // Keep the editable plan private until every conflict has been checked.
            if (set.NeedsTags && set.Problem == null)
            {
                if (preview != null)
                {
                    preview.Sources = set.Sources;
                    preview.Rules = set;
                    preview.FirstRead = i =>
                    {
                        if (preview.Show == null) return;
                        var example = new RuleSet.Example(rules.Count);
                        plan.ShowSteps(i, included, example);
                        preview.Show(i, example);
                    };
                }
                list.ReadTags(ct, state, preview);
                plan.Pending = preview?.Pending ?? 0;
                plan.Sampled = preview?.Sampled ?? 0;
            }

            // the rules, on all cores
            {
                // After a row's rules have run, its numbering slot can hold its new name's hash.
                // Hash on whichever pass can use the folder or rule workers.
                var hashNew = n >= ParallelMinimum && plan.Pending == 0 ? place ?? placeInFolder ?? new int[n] : null;
                int timedOut = 0;
                void Range(int from, int to)
                {
                    for (int row = from; row < to; row++)
                    {
                        if (Volatile.Read(ref timedOut) != 0) break;
                        if ((row & 31) == 0) ct.ThrowIfCancellationRequested();
                        int i = included == null ? row : included[row];
                        if (state[i] != FileState.Ready) continue;
                        int f = list.Folder[i];
                        string name = list.Name[i];
                        string made = set.Apply(name, list.Modified[i], list.Created[i], list.Tags[i], list.Folders[f].Name, place != null ? place[i] : 0, numbered,
                            placeInFolder != null ? placeInFolder[i] : 0, perFolder != null ? perFolder[f] : 0, out string error, list.IsDirectory(i), null, list.Size[i]);
                        if (made == null)
                        {
                            state[i] = FileState.Invalid;
                            plan.Note[i] = error;
                            if (error == RuleSet.PatternTimedOut) Interlocked.Exchange(ref timedOut, 1);
                        }
                        else if (ReferenceEquals(made, name) || string.Equals(made, name, StringComparison.Ordinal))
                        {
                            state[i] = FileState.Unchanged;
                            // (a rule did not match it: the file does not say what the rule asks - the list says so)
                            plan.Note[i] = error;
                        }
                        else
                        {
                            plan.NewName[i] = made;
                            string bad = Organizer.BadName(made);
                            if (bad == null)
                            {
                                if (hashNew != null) hashNew[i] = NameComparer.Hash(made);
                                continue;
                            }
                            state[i] = FileState.Invalid;
                            plan.Note[i] = bad;
                        }
                    }
                }
                if (visible < ParallelMinimum) Range(0, visible);
                else Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, visible, 2048), new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Threads }, r => Range(r.Item1, r.Item2));
                ct.ThrowIfCancellationRequested();
                if (timedOut != 0)
                {
                    const string timedOutProblem = "A regular expression took too long on a file name. Simplify the pattern and preview again.";
                    plan.Problem = say == null ? timedOutProblem : say(timedOutProblem);
                    for (int i = 0; i < n; i++)
                    {
                        if (state[i] == FileState.Ready) state[i] = FileState.Unchanged;
                        plan.NewName[i] = null;
                    }
                    return plan;
                }
#if TESTS
                tRules = clock.Elapsed.TotalMilliseconds;
#endif

                // A sample can show how the rules work, but cannot resolve clashes or supply a run order.
                if (plan.Pending > 0) return plan;

                // Skip the name index entirely when no rule made a valid change.
                for (int row = 0; row < visible; row++)
                {
                    if ((row & 4095) == 0) ct.ThrowIfCancellationRequested();
                    int i = included == null ? row : included[row];
                    if (state[i] != FileState.Ready) continue;
                    plan.ResolveFolders(clash, hashNew ?? place ?? placeInFolder ?? new int[n], included, ct);
                    break;
                }
#if TESTS
                tSettle = clock.Elapsed.TotalMilliseconds - tRules;
#endif
            }

            for (int row = 0; row < visible; row++)
            {
                if ((row & 4095) == 0) ct.ThrowIfCancellationRequested();
                int i = included == null ? row : included[row];
                var s = state[i];
                if (WillRename(s) && list.IsDirectory(i)) plan.DirectoriesReady++;
                switch (s)
                {
                    case FileState.Ready: plan.Ready++; break;
                    case FileState.Numbered: plan.Ready++; plan.Numbered++; break;
                    case FileState.Unchanged:
                        plan.Unchanged++;
                        if (Organizer.IsNotSaid(plan.Note[i])) plan.Unsaid++;
                        break;
                    case FileState.Taken: case FileState.Ring: plan.Taken++; break;
                    case FileState.Invalid: plan.Invalid++; break;
                }
            }
#if TESTS
            LastPhases = $"rules {tRules:N1} ms, names taken and order {tSettle:N1} ms, all {clock.Elapsed.TotalMilliseconds:N1} ms; collections {GC.CollectionCount(0) - gc0} young, {GC.CollectionCount(2) - gc2} full";
#endif
            return plan;
        }

        // Reuse the compiled plan and the file's cached details. Recover just this item's position when
        // numbering is in use, so the editor never has to keep the batch's numbering arrays alive.
        internal void ShowSteps(int index, int[] included, RuleSet.Example example)
        {
            int folder = List.Folder[index];
            int count = (included?.Length ?? List.Count) - Protected - Gone;
            int place = 0, inFolder = 0, folderCount = 0;
            if (Numbers)
            {
                int position = included == null ? index : Array.BinarySearch(included, index);
                if (!Rules.NumbersPerFolder && Protected + Gone == 0) place = position;
                else
                {
                    int end = Rules.NumbersPerFolder ? included?.Length ?? List.Count : position;
                    for (int j = 0; j < end; j++)
                    {
                        int i = included?[j] ?? j;
                        if (State[i] == FileState.Gone || State[i] == FileState.Protected) continue;
                        if (i < index) place++;
                        if (List.Folder[i] != folder) continue;
                        folderCount++;
                        if (i < index) inFolder++;
                    }
                }
            }
            Rules.Apply(List.Name[index], List.Modified[index], List.Created[index], List.Tags[index], List.Folders[folder].Name,
                place, count, inFolder, folderCount, out example.Error, List.IsDirectory(index), example, List.Size[index]);
        }

        void ResolveFolders(ClashMode clash, int[] hashNew, int[] included, CancellationToken ct)
        {
            int n = List.Count;
            var (hashNow, first, next) = List.IndexNames(ct);
            // A narrow filter can leave most folders untouched. Visit each affected folder once,
            // still checking its changes against every original name there, including hidden rows.
            int count = first.Length;
            int[] affected = null;
            if (included != null && included.Length <= n / 8 && count > 1)
            {
                affected = new int[Math.Min(count, included.Length)];
                count = 0;
                for (int row = 0; row < included.Length; row++)
                {
                    if ((row & 4095) == 0) ct.ThrowIfCancellationRequested();
                    int i = included[row];
                    if (State[i] != FileState.Ready) continue;
                    int f = List.Folder[i];
                    if (Order[f] != null) continue;
                    Order[f] = Array.Empty<int>();   // Settle replaces this marker with the order or null.
                    affected[count++] = f;
                }
            }
            // Only allocate the waiting rows if a move depends on another one.
            // A waiter is stored as its row plus one, zero when no one waits.
            var links = new Lazy<(int[], bool[])>(() => (new int[n], new bool[n]));
            void Resolve(int slot)
            {
                int f = affected == null ? slot : affected[slot];
                Settle(f, first[f], next, clash, links, hashNow, hashNew, ct);
            }
            if (count < 8)
                for (int slot = 0; slot < count; slot++) Resolve(slot);
            else Parallel.For(0, count, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Threads }, Resolve);
        }

        // Positive entries name an original row (plus one). Negative entries name a new
        // claim (the complement of its row). An original stays indexed even when it
        // cannot move, so a later claim sees its current state. No slot is ever erased.
        void Settle(int folder, int firstFile, int[] next, ClashMode clash, Lazy<(int[], bool[])> links, int[] hashNow, int[] hashNew, CancellationToken ct)
        {
            // Rows outside the filter have no plan state. The list knows which of their names still exist.
            var flags = List.Flags;
            int present = 0, left = 0, processed = 0, only = -1;
            for (int i = firstFile; i >= 0; i = next[i])
            {
                if ((processed++ & 4095) == 0) ct.ThrowIfCancellationRequested();
                if ((flags[i] & FileFlags.Gone) == 0) present++;
                if (State[i] == FileState.Ready) { left++; only = i; }
            }
            if (left == 0) return;

            var names = List.Name;
            var others = List.Folders[folder].Others;
            // A filter or a replacement may leave one change in a very large folder.
            // Compare just that name. A clash still takes the usual numbering path.
            if (left == 1)
            {
                var want = List.Count < ParallelMinimum ? new NameKey(NewName[only]) : new NameKey(NewName[only], hashNew[only]);
                if (others.Count == 0 || !others.Contains(want))
                {
                    int i = firstFile;
                    for (; i >= 0; i = next[i])
                    {
                        if ((processed++ & 4095) == 0) ct.ThrowIfCancellationRequested();
                        if (hashNow[i] == want.Hash && i != only && (flags[i] & FileFlags.Gone) == 0 && NameComparer.Instance.Equals(names[i], want.Name)) break;
                    }
                    if (i < 0)
                    {
                        Order[folder] = new[] { only };
                        return;
                    }
                }
                // Nothing else in this folder can release the name.
                if (clash == ClashMode.Skip)
                {
                    State[only] = FileState.Taken;
                    Order[folder] = null;
                    return;
                }
            }
            int[] waiter = null;
            bool[] waits = null;
            // At most one original per present row and one additional claim per move.
            // Always leave an empty slot. Hash collisions require a full name comparison.
            int limit = present + left;
            var slots = new int[limit + (limit >> 1) + 1];
            int Find(NameKey key)
            {
                int at = (int)((uint)key.Hash % (uint)slots.Length);
                for (;;)
                {
                    int row = slots[at];
                    if (row == 0) return at;
                    if (row > 0)
                    {
                        int i = row - 1;
                        if (hashNow[i] == key.Hash && NameComparer.Instance.Equals(names[i], key.Name)) return at;
                    }
                    else
                    {
                        int i = ~row;
                        if (hashNew[i] == key.Hash && NameComparer.Instance.Equals(NewName[i], key.Name)) return at;
                    }
                    if (++at == slots.Length) at = 0;
                }
            }

            for (int i = firstFile; i >= 0; i = next[i])
            {
                if ((processed++ & 4095) == 0) ct.ThrowIfCancellationRequested();
                if ((flags[i] & FileFlags.Gone) == 0) slots[Find(new NameKey(names[i], hashNow[i]))] = i + 1;
            }

            Dictionary<NameKey, int> lastNumber = null;
            // The row that waits for the name of this one, which stays taken, is asked again next: without
            // recursion, even if the entire folder forms one chain.
            int Displaced(int i)
            {
                int other = waiter == null ? -1 : waiter[i] - 1;
                if (other >= 0)
                {
                    waiter[i] = 0;
                    waits[other] = false;
                }
                return other;
            }
            int Claim(int i)
            {
                if ((processed++ & 1023) == 0) ct.ThrowIfCancellationRequested();
                if (List.Count < ParallelMinimum) hashNew[i] = NameComparer.Hash(NewName[i]);
                var want = new NameKey(NewName[i], hashNew[i]);
                if (others.Count == 0 || !others.Contains(want))
                {
                    int at = Find(want);
                    int row = slots[at];
                    if (row == 0)
                    {
                        slots[at] = ~i;
                        return -1;
                    }
                    // A case-only change reserves its own name without depending on itself.
                    if (row == i + 1)
                    {
                        slots[at] = ~i;
                        return Displaced(i);
                    }
                    // One claimant can wait for a name to be released.
                    if (row > 0 && WillRename(State[row - 1]) && (waiter == null || waiter[row - 1] == 0))
                    {
                        if (waiter == null) (waiter, waits) = links.Value;
                        waiter[row - 1] = i + 1;
                        waits[i] = true;
                        return -1;
                    }
                }
                if (clash == ClashMode.AddNumber)
                {
                    int dot = List.IsDirectory(i) ? -1 : want.Name.LastIndexOf('.');
                    if (dot <= 0) dot = want.Name.Length;
                    // Continue after the last suffix used for this name.
                    if (!(lastNumber ??= new Dictionary<NameKey, int>(NameKeys.Instance)).TryGetValue(want, out int from)) from = 1;
                    for (int k = from + 1; k - from < 1000000; k++)
                    {
                        if ((k & 1023) == 0) ct.ThrowIfCancellationRequested();
                        var numbered = new NameKey(NumberedName(want.Name, dot, k));
                        if (others.Count > 0 && others.Contains(numbered)) continue;
                        int at = Find(numbered);
                        if (slots[at] != 0) continue;   // a numbered name never waits
                        if (Organizer.BadName(numbered.Name) != null) break;
                        NewName[i] = numbered.Name;
                        hashNew[i] = numbered.Hash;
                        State[i] = FileState.Numbered;
                        slots[at] = ~i;
                        lastNumber[want] = k;
                        return -1;
                    }
                }
                State[i] = FileState.Taken;
                left--;
                return Displaced(i);
            }
            for (int i = firstFile; i >= 0; i = next[i])
            {
                if ((processed++ & 4095) == 0) ct.ThrowIfCancellationRequested();
                if (State[i] != FileState.Ready) continue;
                int row = i;
                while (row >= 0) row = Claim(row);
            }

            var order = new int[left];
            int done = 0;
            for (int head = firstFile; head >= 0; head = next[head])
            {
                if (!WillRename(State[head]) || (waits != null && waits[head])) continue;
                for (int i = head; i >= 0; i = waiter == null ? -1 : waiter[i] - 1)
                {
                    if ((done & 4095) == 0) ct.ThrowIfCancellationRequested();
                    order[done++] = i;
                }
            }
            if (done < left)
            {
                // Every unreached row belongs to a ring.
                for (int k = 0; k < done; k++) waits[order[k]] = false;
                for (int i = firstFile; i >= 0; i = next[i])
                    if (waits[i]) State[i] = FileState.Ring;
                Array.Resize(ref order, done);
            }
            Order[folder] = done > 0 ? order : null;
        }
    }
}
