using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Cleanup
{
    /// <summary>A rule that applies to this PC, with the places it cleans or the registry entries it removes.</summary>
    internal sealed class WinappMatch
    {
        internal WinappStore List;
        internal WinappRule Rule;
        internal List<WinappPlace> Places;
        /// <summary>Those of them that can be cleaned with the rights SpaceTide has.</summary>
        internal List<WinappPlace> Here;
        internal List<Func<string, string, bool>> Except;
        /// <summary>Folders that SpaceTide's own items clean: what is in them counts there.</summary>
        internal string[] Own;
        /// <summary>Those of SpaceTide's items that only measure what this rule cleans.</summary>
        internal CleanupItem[] Beside = new CleanupItem[0];
        /// <summary>The files of the last measurement, until it is known which of them other rules name too.</summary>
        internal SharedFiles.Named[] Named;
        internal List<WinappRegistry.Entry> Entries;

        bool Spared(string folder, string name)
        {
            foreach (string own in Own) if (Safety.IsUnder(folder, own)) return true;
            foreach (var test in Except) if (test(folder, name)) return true;
            return false;
        }

        /// <summary>The files it would remove now.</summary>
        /// <param name="seen">What counts already, for another rule of the same run.</param>
        internal CleanupRunner.RuleFiles Files(HashSet<string> seen, CancellationToken ct, CleanupRunner.SharedFolders shared = null) => new CleanupRunner.RuleFiles(Here ?? Places, Spared, seen, ct, shared);

        /// <summary>The rule as it is written in the list.</summary>
        internal string Source => List.Current is WinappList list && Rule.End <= list.Text.Length ? list.Text.Substring(Rule.Start, Rule.End - Rule.Start).Trim() : "";
    }

    /// <summary>
    /// The cleaning lists that people may turn on: winapp2.ini and winapp3.ini of the Winapp2 project (CC BY-SA 4.0).  They
    /// do not come with SpaceTide. Turning one on downloads it from the project's own page on GitHub into SpaceTide's data
    /// folder, and it is brought up to date there without an update of the app.
    /// </summary>
    internal sealed class WinappStore
    {
        internal const string Project = "https://github.com/MoscaDotTo/Winapp2", License = "https://creativecommons.org/licenses/by-sa/4.0/";
        const string From = "https://raw.githubusercontent.com/MoscaDotTo/Winapp2/master/";

        internal static readonly WinappStore Two = new WinappStore("winapp2.ini", From + "Winapp2.ini", 1000);
        internal static readonly WinappStore Three = new WinappStore("winapp3.ini", From + "Winapp3/Winapp3.ini", 200);
        internal static readonly WinappStore[] Both = { Two, Three };

        /// <summary>The group of the registry entries of both.</summary>
        internal const string Registry = "Registry entries";
        const int MostBytes = 16 << 20;

        internal readonly string Name;
        internal string Address;
        readonly int _least;     // fewer rules than this is no whole list
        readonly object _gate = new object();
        WinappList _list;
        DateTime _written;

        WinappStore(string name, string address, int least) { Name = name; Address = address; _least = least; }

        string FileName => Path.Combine(AppData.Sub("cleaning-lists"), Name);

        /// <summary>The list that was read last.</summary>
        internal WinappList Current { get { lock (_gate) return _list; } }

        /// <summary>When it was last downloaded or found unchanged; null while there is none.</summary>
        internal DateTime? Fetched
        {
            get
            {
#if TESTS
                if (_sample) return DateTime.Now.AddDays(-2);
#endif
                try { return File.Exists(FileName) ? File.GetLastWriteTimeUtc(FileName).ToLocalTime() : (DateTime?)null; }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
            }
        }

        /// <summary>The downloaded list, read again only when it is another one.  Null: there is none.</summary>
        internal WinappList Load()
        {
            lock (_gate)
            {
#if TESTS
                if (_sample) return _list;
#endif
                try
                {
                    if (!File.Exists(FileName)) return _list = null;
                    var written = File.GetLastWriteTimeUtc(FileName);
                    if (_list != null && written == _written) return _list;
                    var list = WinappList.Read(File.ReadAllText(FileName, Encoding.UTF8));
                    if (!Whole(list)) return _list = null;
                    _written = written;
                    return _list = list;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return _list = null; }
            }
        }

        bool Whole(WinappList list) => list.Version.Length is > 0 and <= 20 && list.Rules.Count >= _least;

        internal enum Answer { New, Same, NoAnswer, NotSaved }

        /// <summary>Asks for the newest list and keeps it.  The one that is there stays when none comes, or not a whole one.  Blocks.</summary>
        internal Answer Update()
        {
            string text = UpdateCheck.Fetch(Address, 15000, MostBytes);
            if (text == null || text.IndexOf('\0') >= 0 || !Whole(WinappList.Read(text))) return Answer.NoAnswer;
            if (AppData.WritesHeld) return Answer.NotSaved;
            lock (_gate)
            {
                try
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(text.TrimStart('\uFEFF'));
                    if (File.Exists(FileName) && new FileInfo(FileName).Length == bytes.Length && File.ReadAllBytes(FileName).SequenceEqual(bytes))
                    {
                        File.SetLastWriteTimeUtc(FileName, DateTime.UtcNow);
                        if (_list != null) _written = File.GetLastWriteTimeUtc(FileName);
                        return Answer.Same;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(FileName));
                    string part = FileName + ".new";
                    using (var stream = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                    }
                    if (File.Exists(FileName)) File.Replace(part, FileName, null);
                    else File.Move(part, FileName);
                    return Answer.New;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return Answer.NotSaved; }
            }
        }

#if TESTS
        bool _sample;
        /// <summary>For a picture or a check: this list, as if it had been downloaded.</summary>
        internal void UseForTest(string text) { lock (_gate) (_list, _sample) = (WinappList.Read(text), true); }

        /// <summary>What each rule for this PC takes by itself, also those that come to nothing: finding its places, and counting there.</summary>
        internal static IEnumerable<(string Name, double Look, double Count, long Files)> TimesForTest(WinappList list, string name, WinappPlaces pc, IEnumerable<CleanupItem> own)
        {
            var store = new WinappStore(name, "", 0) { _list = list };
            var mine = own.Where(item => item.Action == CleanupAction.CleanFolders).SelectMany(item => item.Folders).Select(folder => folder.TrimEnd('\\')).ToArray();
            foreach (var rule in list.Rules.Where(pc.Applies))
            {
                int kept = 0;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var item = store.FilesOf(rule, pc, mine, new CleanupItem[0], ref kept);
                if (rule.Registry.Count > 0) store.RegistryOf(rule, ref kept);
                double look = clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                if (item != null) Measure(item, CancellationToken.None);
                yield return (rule.Name, look, clock.Elapsed.TotalMilliseconds, item?.Files ?? 0);
            }
        }

        /// <summary>What the last search took before anything was counted.</summary>
        internal static TimeSpan LookedFor;

        /// <summary>A list by itself, from no file: what it comes to here.</summary>
        internal static Outcome FindForTest(WinappList list, string name, WinappPlaces pc, IEnumerable<CleanupItem> own, CancellationToken ct) =>
            new WinappStore(name, "", 0) { _list = list }.Find(list, pc, own, files: true, registry: true, ct);
#endif

        internal static string BackupFolder => AppData.Sub("registry-backups");

        /// <summary>A new file for the backup of a run.</summary>
        internal static string NewBackup()
        {
            string start = Path.Combine(BackupFolder, "Registry " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture)), file = start + ".reg";
            for (int i = 2; File.Exists(file); i++) file = start + " (" + i.ToString(CultureInfo.InvariantCulture) + ").reg";
            return file;
        }

        // ---- what of a list there is to do on this PC

        /// <summary>What a list came to on this PC.</summary>
        internal sealed class Outcome
        {
            internal readonly List<CleanupItem> Items = new List<CleanupItem>();
            /// <summary>Rules for what this PC has, and how many of them SpaceTide left out in part or whole, as it keeps those places.</summary>
            internal int Applies, Kept;
        }

        /// <summary>The rules of this list that apply to this PC and have something to clean, measured.</summary>
        /// <param name="own">SpaceTide's own items.</param>
        /// <param name="files">The rules for files; or only those for the registry.</param>
        internal Outcome Find(WinappPlaces pc, IEnumerable<CleanupItem> own, bool files, bool registry, CancellationToken ct)
        {
            var list = Load();
            return list == null ? new Outcome() : Find(list, pc, own, files, registry, ct);
        }

        Outcome Find(WinappList list, WinappPlaces pc, IEnumerable<CleanupItem> own, bool files, bool registry, CancellationToken ct)
        {
            var outcome = new Outcome();
            var mine = own.Where(item => item.Rule == null && item.Action == CleanupAction.CleanFolders).SelectMany(item => item.Folders).Select(folder => folder.TrimEnd('\\')).ToArray();
            var beside = own.Where(item => item.Rule == null && item.Action != CleanupAction.CleanFolders && item.Folders.Count > 0).ToArray();
            var rules = list.Rules;
            var found = new (CleanupItem Files, CleanupItem Registry)[rules.Count];
            int applies = 0, keeps = 0;
#if TESTS
            var clock = System.Diagnostics.Stopwatch.StartNew();
#endif
            Parallel.For(0, rules.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Math.Min(8, Environment.ProcessorCount)), CancellationToken = ct }, i =>
            {
                WorkPause.Point(ct);
                var rule = rules[i];
                if (pc.Applies(rule))
                {
                    int kept = 0;
                    if (files && rule.Files.Count > 0) found[i].Files = FilesOf(rule, pc, mine, beside, ref kept);
                    if (registry && rule.Registry.Count > 0) found[i].Registry = RegistryOf(rule, ref kept);
                    Interlocked.Increment(ref applies);
                    if (kept > 0) Interlocked.Increment(ref keeps);
                }
            });
#if TESTS
            LookedFor = clock.Elapsed;
#endif
            Measure(found.Select(one => one.Files).Where(item => item != null).ToList(), ct);
            foreach (var (one, two) in found)
            {
                if (one?.Files > 0) outcome.Items.Add(one);
                if (two != null) outcome.Items.Add(two);
            }
            outcome.Applies = applies;
            outcome.Kept = keeps;
            return outcome;
        }

        CleanupItem FilesOf(WinappRule rule, WinappPlaces pc, string[] own, CleanupItem[] beside, ref int kept)
        {
            var places = pc.Of(rule, out int refused, own);
            kept += refused;
            if (places.Count == 0) return null;
            var except = pc.Exceptions(rule);
            if (except == null) return null;
            string[] programs = WinappList.ProgramsOf(rule.Section);
            return new CleanupItem
            {
                Id = Name + "/" + rule.Name, Group = Name, Title = rule.Name, Risk = Risk.Review, Short = rule.Section,
                BlockingProcesses = programs, BlockingName = programs.Length > 0 ? rule.Section : "",
                Rule = new WinappMatch { List = this, Rule = rule, Places = places, Except = except, Own = own, Beside = SharedFiles.Beside(places, beside) },
            };
        }

        CleanupItem RegistryOf(WinappRule rule, ref int kept)
        {
            var entries = WinappRegistry.Of(rule, out int refused);
            kept += refused;
            if (entries.Count == 0) return null;
            // (without an administrator's rights the entries of the account still can go)
            if (!Elevation.IsAdministrator && entries.Any(entry => !entry.Machine)) entries.RemoveAll(entry => entry.Machine);
            string[] programs = WinappList.ProgramsOf(rule.Section);
            var item = new CleanupItem
            {
                Id = Name + "/registry/" + rule.Name, Group = Registry, Title = rule.Name, Risk = Risk.Review, Short = rule.Section, Action = CleanupAction.CleanRegistry,
                BlockingProcesses = programs, BlockingName = programs.Length > 0 ? rule.Section : "",
                Rule = new WinappMatch { List = this, Rule = rule, Entries = entries },
            };
            Measure(item, CancellationToken.None);
            return item;
        }

        /// <summary>
        /// Counts what each of these would remove now, a few at a time.  On threads of its own: a folder that is counted asks the
        /// pool for helpers and waits for them, and with the pool taken up by the items that wait there are none to come.
        /// </summary>
        internal static void Measure(IReadOnlyList<CleanupItem> items, CancellationToken ct)
        {
            int next = -1;
            Exception failed = null;
            var shared = new CleanupRunner.SharedFolders(items.SelectMany(item => item.Rule.Places));
            void Work()
            {
                try
                {
                    for (int i; failed == null && (i = Interlocked.Increment(ref next)) < items.Count;)
                    {
                        WorkPause.Point(ct);
                        ct.ThrowIfCancellationRequested();
                        Measure(items[i], ct, shared);
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Interlocked.CompareExchange(ref failed, ex, null); }
            }
            var others = Enumerable.Range(1, Math.Max(0, Math.Min(Math.Min(4, Environment.ProcessorCount), items.Count) - 1)).Select(i => new Thread(Work) { IsBackground = true, Name = "cleaning-lists" }).ToList();
            foreach (var thread in others) thread.Start();
            Work();
            foreach (var thread in others) thread.Join();
            if (failed != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
        }

        /// <summary>Counts what an item made of a rule would remove now.</summary>
        internal static void Measure(CleanupItem item, CancellationToken ct, CleanupRunner.SharedFolders shared = null)
        {
            var match = item.Rule;
            item.Measured = true;
            if (match.Entries != null)
            {
                foreach (var entry in match.Entries) entry.Count = WinappRegistry.CountOf(entry);
                item.Bytes = 0;
                item.Files = match.Entries.Sum(entry => entry.Count);
                item.NeedsAdmin = match.Entries.Any(entry => entry.Machine);
                return;
            }
            // What is in the folder of a program goes only as an administrator. Without the rights the rest of a rule still can.
            var here = Elevation.IsAdministrator ? null : match.Places.Where(place => !UnderPrograms(place.Folder)).ToList();
            CleanupRunner.RuleFiles files = null;
            foreach (var some in here == null || here.Count == match.Places.Count ? new[] { match.Places } : new[] { here, match.Places })
            {
                match.Here = some;
                files = match.Files(new HashSet<string>(StringComparer.OrdinalIgnoreCase), ct, shared);
                if (files.Count > 0) break;
            }
            item.Bytes = files.Bytes;
            item.Files = files.Count;
            match.Named = SharedFiles.Of(files, match.Beside);
            item.Folders.Clear();
            foreach (var place in match.Here.Where(place => place.Files > 0).OrderByDescending(place => place.Bytes))
                if (!item.Folders.Contains(place.Folder, StringComparer.OrdinalIgnoreCase)) item.Folders.Add(place.Folder);
            item.NeedsAdmin = item.Folders.Any(UnderPrograms);
        }

        static readonly string[] Programs = new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }
            .Where(folder => !string.IsNullOrEmpty(folder)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        static bool UnderPrograms(string folder)
        {
            foreach (string programs in Programs) if (Safety.IsUnder(folder, programs)) return true;
            return false;
        }
    }
}
