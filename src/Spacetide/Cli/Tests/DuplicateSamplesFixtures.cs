using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>A duplicate search that tells what its samples found before it compares whole files, what it remembers between
    /// two starts, and files in Google Drive, which are never read whole.</summary>
    static class DuplicateSamplesFixtures
    {
        const int Large = 3 << 20;

        public static void Run(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            Samples(Path.Combine(dir, "samples"), check);
            Remembered(Path.Combine(dir, "remembered"), check);
            Records(check);
            Drive(Path.Combine(dir, "drive"), check);
            BesideDrive(Path.Combine(dir, "beside"), check);
        }

        static FileTree Scan(string folder) =>
            ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);

        static string Make(string folder, string name, int size, int seed, params int[] changed)
        {
            var data = new byte[size];
            new Random(seed).NextBytes(data);
            foreach (int at in changed) data[at] ^= 1;
            string path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, data);
            return path;
        }

        static string Said(IEnumerable<DuplicateGroup> sets) => string.Join(" | ", sets.Select(set => string.Join(",",
            set.Files.Select(file => Path.GetFileName(file.Path)).OrderBy(name => name, StringComparer.Ordinal))).OrderBy(name => name, StringComparer.Ordinal));

        static DupOptions Media(int kind) => new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 4, LocalSsd = kind == 1, Spinning = kind == 2 };

        static void Samples(string folder, Action<bool, string> check)
        {
            const int huge = 65 << 20;
            Make(folder, "small-a", 5000, 1); Make(folder, "small-b", 5000, 1); Make(folder, "small-c", 5000, 1, 4000);
            Make(folder, "medium-a", 300_000, 2); Make(folder, "medium-b", 300_000, 2); Make(folder, "medium-c", 300_000, 2, 299_999);
            Make(folder, "medium-d", 300_000, 2, 100_000);
            Make(folder, "large-a", Large, 3); Make(folder, "large-b", Large, 3);
            Make(folder, "large-start", Large, 3, 5); Make(folder, "large-middle", Large, 3, Large / 2 + 9); Make(folder, "large-end", Large, 3, Large - 5);
            // it agrees with two others wherever samples are taken
            string hidden = Make(folder, "large-hidden", Large, 3, 700_001);
            foreach (string name in new[] { "huge-a", "huge-b", "huge-quarter" })
                using (var file = File.Create(Path.Combine(folder, name)))
                {
                    file.SetLength(huge);
                    if (name != "huge-quarter") continue;
                    file.Position = huge / 4 + 11;
                    file.WriteByte(1);
                }
            var tree = Scan(folder);
            string expected = null;
            for (int kind = 0; kind < 3; kind++)
            {
                string on = kind == 0 ? "another drive" : kind == 1 ? "an SSD" : "a hard disk";
                var opt = Media(kind);
                opt.SkipReuse = true;
                string plain = Said(DuplicateFinder.Find(tree, tree.Root, opt, new DupProgress(), CancellationToken.None));
                expected ??= plain;
                check(plain == "huge-a,huge-b | large-a,large-b | medium-a,medium-b | small-a,small-b" && plain == expected, $"on {on} the same sets are found ({plain})");

                var p = new DupProgress();
                var order = new List<string>();
                opt.Early = true;
                opt.ReadForTests = (file, whole) => { lock (order) if (whole && file.Size >= DuplicateFinder.LikelySize) order.Add("read"); };
                opt.MatchFound = (first, copy, newSet) => { lock (order) order.Add((copy.Likely ? "likely " : "") + Path.GetFileName(copy.Path)); };
                var sets = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
                int firstRead = order.IndexOf("read"), told = order.Count(line => line != "read");
                check(Said(sets) == expected && !sets.Any(set => set.Likely) && p.AllListed && p.Known == null && p.Done == p.Candidates && p.Fraction == 1,
                    $"on {on} samples first find the same sets, all compared whole at the end ({Said(sets)}, {p.Done} of {p.Candidates}, {p.Fraction})");
                check(firstRead > 0 && order.FindLastIndex(line => line != "read") < firstRead && told == (kind == 0 ? 7 : 5) && order.Take(firstRead).Count(line => line.StartsWith("likely")) == told - 2,
                    $"on {on} every set is told once, before the first large file is read whole ({string.Join(", ", order)})");
                // (a drive that is neither an SSD nor a hard disk in this PC has only its starts and ends looked at below 64 MB, unless samples are all there is)

                // ... and nothing after the samples
                order.Clear();
                p = new DupProgress();
                opt.SamplesOnly = true;
                sets = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
                string alike = "huge-a,huge-b | large-a,large-b,large-hidden | medium-a,medium-b | small-a,small-b";
                check(!order.Contains("read") && Said(sets) == alike &&
                      sets.Count(set => set.Likely) == 2 && p.Done == p.Candidates && p.Fraction == 1,
                    $"on {on} a search by samples reads no large file whole, and says which sets it did not ({Said(sets)}, {p.Done} of {p.Candidates}, {p.Fraction})");
                var likely = sets.Single(set => set.Files.Count == 3);
                bool went = new DuplicateFinder.CopyVerifier().Act(Path.Combine(folder, "large-a"), hidden, Large, DuplicateFinder.CopyAction.Delete, null, out string reason);
                check(!went && File.Exists(hidden) && reason != null && likely.Files.Any(file => file.Path == hidden), "a file that is the same only in its samples is not deleted: " + reason);

                // Stopped while the large ones are compared: what the samples found stays.
                using var stop = new CancellationTokenSource();
                p = new DupProgress();
                opt.SamplesOnly = false;
                opt.MatchFound = null;
                opt.ReadForTests = (file, whole) => { if (whole && file.Size >= DuplicateFinder.LikelySize) stop.Cancel(); };
                bool stopped = false;
                try { DuplicateFinder.Find(tree, tree.Root, opt, p, stop.Token); }
                catch (OperationCanceledException) { stopped = true; }
                if (kind == 0) alike = alike.Replace("huge-b", "huge-b,huge-quarter").Replace("large-hidden", "large-hidden,large-middle");
                check(stopped && p.Known != null && Said(p.Known) == alike && p.Known.Count(set => set.Likely) == 2,
                    $"on {on} a search stopped after its samples keeps every set ({(p.Known == null ? "none" : Said(p.Known))})");

                // It ends with an error there: the same.
                p = new DupProgress();
                opt.ReadForTests = (file, whole) => { if (whole && file.Size >= DuplicateFinder.LikelySize) throw new IOException("gone"); };
                bool broken = false;
                try { DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None); }
                catch (Exception ex) when (ex is not OperationCanceledException) { broken = true; }
                check(broken && p.Known != null && Said(p.Known) == alike, $"on {on} so does one that ends with an error ({(p.Known == null ? "none" : Said(p.Known))})");
            }
        }

        static void Remembered(string folder, Action<bool, string> check)
        {
            for (int i = 0; i < 6; i++) Make(folder, "f" + i, 400_000 + i / 2, 10 + i / 2);
            var tree = Scan(folder);
            var opt = Media(2);
            var p = new DupProgress();
            string first = Said(DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None));
            long before = p.Reused;
            DuplicateHashCache.ForgetForTests();
            p = new DupProgress();
            string again = Said(DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None));
            check(first == "f0,f1 | f2,f3 | f4,f5" && again == first && before == 0 && p.Reused == 6, $"hashes of whole files are remembered between two starts ({before}, then {p.Reused})");

            string saved = AppData.Sub("file-hashes.bin");
            var bytes = File.ReadAllBytes(saved);
            foreach (int at in new[] { 0, 9, bytes.Length / 2, bytes.Length - 3 })
            {
                var damaged = (byte[])bytes.Clone();
                damaged[at] ^= 0x40;
                File.WriteAllBytes(saved, damaged);
                DuplicateHashCache.ForgetForTests();
                p = new DupProgress();
                again = Said(DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None));
                check(again == first && p.Reused == 0, $"a damaged list of hashes is not used (byte {at})");
            }
            File.WriteAllBytes(saved, bytes.Take(bytes.Length / 2).ToArray());
            DuplicateHashCache.ForgetForTests();
            p = new DupProgress();
            check(Said(DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None)) == first && p.Reused == 0, "nor one that was cut off");

            // the same size and the same date: the drive still knows that it changed
            string changed = Path.Combine(folder, "f1");
            DateTime when = File.GetLastWriteTimeUtc(changed);
            using (var file = File.OpenWrite(changed)) { file.Position = 200_000; file.WriteByte(1); file.WriteByte(2); }
            File.SetLastWriteTimeUtc(changed, when);
            DuplicateHashCache.ForgetForTests();
            p = new DupProgress();
            again = Said(DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None));
            check(again == "f2,f3 | f4,f5" && p.Reused == 5, $"a file that changed since is read again ({again}, {p.Reused})");
        }

        // ------------------------------------------------------------------ Google Drive

        static long Millis(DateTime utc) => (utc.ToFileTimeUtc() - 116444736000000000L) / 10000;

        static string Record(string md5, long size, DateTime changed, string more = "") =>
            "id: \"1abc\"\ntitle: \"md5_checksum: \\n\"\nmime_type: \"image/jpeg\"\ntrashed: false\nmodified_date_millis: " + Millis(changed) + "\nfile_size: " + size + "\n" + more +
            "property {\n  key: \"x\"\n  md5_checksum: \"ffffffffffffffffffffffffffffffff\"\n}\nmd5_checksum: \"" + md5 + "\"\nversion: 7\n";

        static unsafe void Records(Action<bool, string> check)
        {
            var when = new DateTime(2026, 3, 4, 5, 6, 7, 89, DateTimeKind.Utc);
            const string sum = "0123456789abcdef00112233445566ff";
            bool stored = false;
            bool Read(string text, long size, DateTime changed, out DuplicateFinder.GoogleDrive.Sum found)
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                fixed (byte* p = bytes) return DuplicateFinder.GoogleDrive.TryParse(p, bytes.Length, size, changed.ToFileTimeUtc(), out found, out stored);
            }
            string good = Record(sum, 1234, when);
            check(Read(good, 1234, when, out var one) && one.First == 0x0123456789abcdef && one.Rest == 0x00112233445566ff && Read(good.Replace("\n", "\r\n"), 1234, when.AddTicks(9000), out _),
                "Google Drive's record of a file gives its checksum");
            check(!Read(good, 1235, when, out _) && !Read(good, 1234, when.AddMilliseconds(1), out _) && !Read(good, 1234, when.AddMilliseconds(-1), out _),
                "a record of another size or another date does not count");
            check(!Read(good.Replace("trashed: false", "trashed: true"), 1234, when, out _) && !Read(good.Replace(sum, sum.Substring(1)), 1234, when, out _) &&
                  !Read(good.Replace(sum, sum.Replace('a', 'x')), 1234, when, out _) && !Read(good.Replace("\nmd5_checksum", "\n md5_checksum"), 1234, when, out _) &&
                  !Read(good.Replace("file_size: 1234", "file_size: 12x4"), 1234, when, out _) && !Read(good.Replace("modified_date_millis", "modified_date"), 1234, when, out _) && !Read("x", 1234, when, out _),
                "nor one that is in the bin, damaged, or written another way");
            // (as Google Drive for desktop writes them: made on this PC and uploaded; then changed, its old checksum still there)
            string Of(DateTime own, DateTime heard, string marks = "") => Record(sum, 1234, when, marks + "property {\n  key: \"local-content-modified-date\"\n  int64_value: " + Millis(own) +
                "\n}\nproperty {\n  key: \"local-insertion-time\"\n  int64_value: " + Millis(heard) + "\n}\nproperty {\n  key: \"version-counter\"\n  int64_value: " + Millis(when.AddSeconds(9)) + "\n}\n");
            string Mark(string name, string value) => "property {\n  key: \"" + name + "\"\n  " + value + "\n}\n";
            DateTime later = when.AddMilliseconds(1), heard = when.AddSeconds(8), changed = when.AddSeconds(20);
            check(Read(Of(later, heard), 1234, later, out _) && Read(Of(when.AddDays(-30), heard), 1234, when.AddDays(-30), out _) && Read(Of(later, heard), 1234, when, out _) &&
                  !Read(Of(later, heard), 1234, later.AddMilliseconds(1), out _) && !Read(Of(later, heard), 1234, when.AddSeconds(9), out _),
                "a file written on this PC counts once it is uploaded, by the date it has here");
            check(new[] { ("dirty-handle", "bool_value: true"), ("local-content-size", "int64_value: 1234") }.All(mark =>
                    !Read(Of(when, heard, Mark(mark.Item1, mark.Item2)), 1234, when, out _) && !Read(Of(when, heard, Mark(mark.Item1, mark.Item2)).Replace("\n", "\r\n"), 1234, when, out _)),
                "while a change waits to be uploaded its record does not count, not even with the old date put back");
            check(Read(Of(when, heard, Mark("modified-date", "int64_value: " + Millis(changed))), 1234, when, out _) && !Read(Of(when, heard, Mark("modified-date", "int64_value: " + Millis(changed))), 1234, changed, out _),
                "a date that waits does not make its checksum wrong");
            check(!Read(Of(changed, heard), 1234, changed, out _) && !Read(Of(changed, heard).Replace("local-insertion-time", "x"), 1234, changed, out _),
                "nor where Google Drive has not heard of the file since");
            string Stored(string entry, string why) => Record(sum, 1234, when, (entry == null ? "" : Mark("content-entry", entry)) + (why == null ? "" : Mark("local-cache-reason", why)));
            check(!(Read(good, 1234, when, out _) && stored) && Read(Stored("binary_value: \"\\010\\205\"", "int64_value: 1"), 1234, when, out _) && stored &&
                  Read(Stored("binary_value: \"\\010\\205\"", null), 1234, when, out _) && !stored && Read(Stored(null, "int64_value: 1"), 1234, when, out _) && !stored &&
                  Read(Stored("binary_value: \"\\010\\205\"", "int64_value: 0"), 1234, when, out _) && !stored,
                "only a file that was made available offline, and has been fetched, counts as being on this PC");
            check(DuplicateFinder.GoogleDrive.IsLink("Plan.gdoc") && DuplicateFinder.GoogleDrive.IsLink("a.b.GSHEET") && !DuplicateFinder.GoogleDrive.IsLink("gdoc") && !DuplicateFinder.GoogleDrive.IsLink("photo.jpg"),
                "links to Google's own documents are known by their names");
        }

        static string Md5(string path)
        {
            using var md5 = MD5.Create();
            return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        static void Note(string path, string md5, long size = -1, DateTime? changed = null, string more = "")
        {
            var when = new DateTime(2026, 5, 6, 7, 8, 9, 123, DateTimeKind.Utc);
            CopyFixtures.SetStream(path, "user.drive.itemprotostr", Record(md5, size < 0 ? new FileInfo(path).Length : size, changed ?? when, more));
            File.SetLastWriteTimeUtc(path, when);
        }

        static void Drive(string folder, Action<bool, string> check)
        {
            string there = Path.Combine(folder, "My Drive"), here = Path.Combine(folder, "Local");
            string same = new string('a', 31) + "1", other = new string('b', 32);
            // (what is in them differs: only the records can make them alike, so nothing was read)
            foreach (var (name, seed) in new[] { ("a.jpg", 1), ("b.jpg", 2), (@"in\c.jpg", 3) }) Note(Make(there, name, Large, seed), same);
            Note(Make(there, "d.jpg", Large, 1), other);
            Note(Make(there, "edited.jpg", Large, 1), same, changed: new DateTime(2026, 5, 6, 7, 8, 9, 122, DateTimeKind.Utc));
            Make(there, "new.jpg", Large, 1);
            Make(there, "Plan.gdoc", 171, 1); Make(there, "Copy of plan.gdoc", 171, 1);
            string linked = Make(there, "one.txt", 9000, 1);
            Note(linked, other);
            Link(Path.Combine(there, "in", "one.txt"), linked);
            string twin = Make(there, "twin.bin", 50_000, 7), localTwin = Make(here, "twin.bin", 50_000, 7), notTwin = Make(here, "not twin.bin", 50_000, 8);
            Note(twin, Md5(twin));
            try
            {
                DuplicateFinder.GoogleDrive.FolderForTests = there;
                var tree = Scan(there);
                var opt = Media(0);
                var read = new List<string>();
                opt.Early = true;
                opt.ReadForTests = (file, _) => { lock (read) read.Add(Path.GetFileName(file.Path)); };
                var p = new DupProgress();
                var sets = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
                check(Said(sets) == "a.jpg,b.jpg,c.jpg" && sets[0].Online && !sets[0].Likely && read.Count == 0 && p.BytesHashed == 0 && p.Fraction == 1,
                    $"files in Google Drive are compared by its checksums and never read ({Said(sets)}; read: {string.Join(", ", read)})");
                check(p.NoSum == 2 && p.Unread == 0 && p.Done == p.Candidates, $"what changed since, or has no record, is left out and counted ({p.NoSum}, {p.Done} of {p.Candidates})");

                var both = Scan(ScanSet.Canonical(new[] { there, here }));
                p = new DupProgress();
                read.Clear();
                sets = DuplicateFinder.Find(both, new[] { both.FindByPath(there), both.FindByPath(here) }, opt, p, CancellationToken.None);
                check(Said(sets) == "a.jpg,b.jpg,c.jpg | twin.bin,twin.bin" && read.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(new[] { "not twin.bin", "twin.bin" }) && p.Done == p.Candidates && p.Fraction == 1,
                    $"a file on this PC is found to be in Google Drive too, by reading only the one on this PC ({Said(sets)}; read: {string.Join(", ", read)})");

                var verifier = new DuplicateFinder.CopyVerifier();
                string a = Path.Combine(there, "a.jpg"), b = Path.Combine(there, "b.jpg"), d = Path.Combine(there, "d.jpg"), edited = Path.Combine(there, "edited.jpg");
                bool went = verifier.Act(a, d, Large, DuplicateFinder.CopyAction.Delete, null, out string reason);
                check(!went && File.Exists(d) && reason == "content changed since the search", "a copy whose checksum differs stays: " + reason);
                went = verifier.Act(a, edited, Large, DuplicateFinder.CopyAction.Delete, null, out reason) | verifier.Act(edited, a, Large, DuplicateFinder.CopyAction.Delete, null, out string kept);
                check(!went && File.Exists(edited) && File.Exists(a) && reason == DuplicateFinder.GoogleDrive.NoSum && kept == reason, "so does one that changed and is not uploaded yet: " + reason);
                went = verifier.Act(twin, notTwin, 50_000, DuplicateFinder.CopyAction.Delete, null, out reason);
                check(!went && File.Exists(notTwin), "a file on this PC with other contents stays: " + reason);
                check(DuplicateFinder.GoogleDrive.Compare(a, b, default) == true && DuplicateFinder.GoogleDrive.Compare(a, d, default) == false && DuplicateFinder.GoogleDrive.Compare(twin, localTwin, default) == true &&
                      DuplicateFinder.GoogleDrive.Compare(localTwin, notTwin, default) == null, "two folders are compared by the checksums as well");
                File.SetLastWriteTimeUtc(localTwin, File.GetLastWriteTimeUtc(twin));
                both = Scan(ScanSet.Canonical(new[] { there, here }));
                var match = FolderMatch.Of(both, both.FindByPath(there), both.FindByPath(here), default);
                int unread;
                using (new FileStream(localTwin, FileMode.Open, FileAccess.Read, FileShare.None)) unread = match.CheckContents(default);
                string locked = string.Join(" | ", match.Failed);
                check(match.Same == 1 && unread == 1 && match.Unread == 1 && match.Failed.Single().Path == localTwin && match.Failed[0].Reason.Length > 0 && match.CheckContents(default) == 0 && match.Unread == 0 && match.Same == 1,
                    "a file in use does not end the check of two folders, it is named: " + locked);
                went = verifier.Act(a, b, Large, DuplicateFinder.CopyAction.Delete, null, out reason);
                check(went && !File.Exists(b) && File.Exists(a), "a copy with the same checksum, size and date is deleted " + reason);
                went = verifier.Act(b, a, Large, DuplicateFinder.CopyAction.Delete, null, out reason) | verifier.Act(a, b, Large, DuplicateFinder.CopyAction.Verify, null, out kept);
                check(!went && File.Exists(a) && reason == "the files changed since the search" && kept == reason, "when the copy that stays is gone meanwhile, the other is not touched: " + reason);
            }
            finally { DuplicateFinder.GoogleDrive.FolderForTests = null; }
            check(!DuplicateFinder.GoogleDrive.Holds(there) && !DuplicateFinder.GoogleDrive.Holds(Path.Combine(there, "a.jpg")) && DuplicateFinder.GoogleDrive.Compare(Path.Combine(there, "a.jpg"), Path.Combine(there, "d.jpg"), default) == null,
                "a drive that keeps streams is not Google Drive, whatever a file on it says");
        }

        /// <summary>Files on this PC beside others of the same sizes in Google Drive: what is read of which, and that the same sets are found
        /// on every kind of drive, with samples first or not.</summary>
        static void BesideDrive(string folder, Action<bool, string> check)
        {
            string there = Path.Combine(folder, "My Drive"), here = Path.Combine(folder, "Local");
            const string offline = "property {\n  key: \"content-entry\"\n  binary_value: \"\\010\\205\"\n}\nproperty {\n  key: \"local-cache-reason\"\n  int64_value: 1\n}\n";
            void InDrive(string name, int size, int seed, bool stored) { string path = Make(there, name, size, seed); Note(path, Md5(path), more: stored ? offline : ""); }
            // each size is a case of its own; "away" is only in the cloud
            InDrive("stored a", Large, 1, true); Make(here, "other a", Large, 2);
            InDrive("stored b", Large + 1, 3, true); Make(here, "equal b", Large + 1, 3); Make(here, "other b", Large + 1, 4);
            InDrive("away c", Large + 2, 5, false); Make(here, "equal c", Large + 2, 5); Make(here, "other c", Large + 2, 6);
            InDrive("stored d", Large + 3, 7, true); InDrive("away d", Large + 3, 8, false); Make(here, "equal d", Large + 3, 8);
            Make(there, "new e", Large + 4, 9); Make(here, "alone e", Large + 4, 9);
            Make(there, "new f", Large + 5, 10); Make(here, "pair f1", Large + 5, 10); Make(here, "pair f2", Large + 5, 10); Make(here, "other f", Large + 5, 11);
            InDrive("away g", 5000, 12, false); Make(here, "equal g", 5000, 12); Make(here, "other g", 5000, 13);
            InDrive("stored h1", Large + 6, 14, true); InDrive("away h2", Large + 6, 14, false); InDrive("away h3", Large + 6, 15, false);
            // (it agrees with the one in Google Drive wherever samples are taken)
            InDrive("stored i", Large, 16, true); Make(here, "hidden i", Large, 16, 700_001);
            InDrive("stored j", 65 << 20, 17, true); Make(here, "equal j", 65 << 20, 17); Make(here, "other j", 65 << 20, 18);
            InDrive("stored k", Large + 7, 19, true); Make(here, "equal k", Large + 7, 19);
            string[] expected = { "equal b,stored b", "away c,equal c", "away d,equal d", "pair f1,pair f2", "away g,equal g", "away h2,stored h1", "equal j,stored j", "equal k,stored k" };
            try
            {
                DuplicateFinder.GoogleDrive.FolderForTests = there;
                var both = Scan(ScanSet.Canonical(new[] { there, here }));
                var scopes = new[] { both.FindByPath(there), both.FindByPath(here) };
                // (another program has it open for itself: no sample can be read, and its checksum is still known)
                using var held = new FileStream(Path.Combine(there, "stored k"), FileMode.Open, FileAccess.Read, FileShare.None);
                foreach (var (kind, early, samples) in new[] { (0, true, false), (1, true, false), (2, true, false), (0, false, false), (1, false, false), (2, false, false), (0, true, true), (1, true, true), (2, true, true) })
                {
                    var whole = new List<string>();
                    var sampled = new List<string>();
                    var told = new List<string>();
                    var opt = Media(kind);
                    opt.Early = early;
                    opt.SamplesOnly = samples;
                    opt.ReadForTests = (file, all) => { lock (whole) (all ? whole : sampled).Add(Path.GetFileName(file.Path)); };
                    opt.MatchFound = (first, copy, newSet) => { if (newSet) told.Add(first.Path); told.Add(copy.Path); };
                    var p = new DupProgress();
                    var sets = DuplicateFinder.Find(both, scopes, opt, p, CancellationToken.None);
                    string way = $"drive {kind}{(samples ? ", samples only" : early ? ", samples first" : "")}";
                    string Names(DuplicateGroup set) => string.Join(",", set.Files.Select(f => Path.GetFileName(f.Path)).OrderBy(n => n, StringComparer.Ordinal));
                    var found = sets.Select(Names).ToList();
                    // (samples alone cannot tell the hidden one, and say so)
                    bool right = found.Count == found.Distinct().Count() && new HashSet<string>(found).SetEquals(samples ? expected.Concat(new[] { "hidden i,stored i" }) : expected);
                    check(right && (!samples || sets.Where(set => set.Files.Exists(f => f.Path.EndsWith(" i"))).All(set => set.Likely)) && (samples || !sets.Exists(set => set.Likely)),
                        $"beside Google Drive, {way}: the right sets ({string.Join(" | ", found.OrderBy(n => n, StringComparer.Ordinal))})");
                    check(!whole.Concat(sampled).Any(n => n.StartsWith("away") || n.StartsWith("new")) && !whole.Any(n => n.StartsWith("stored")),
                        $"beside Google Drive, {way}: what is only in the cloud is not read at all, and nothing there whole ({string.Join(", ", whole.Concat(sampled).Where(n => n.StartsWith("away") || n.StartsWith("new") || n.StartsWith("stored")).Distinct())})");
                    check(!whole.Any(n => n is "other a" or "other b" or "other f" or "other j" or "alone e") && !sampled.Contains("alone e") && whole.Count == whole.Distinct().Count() && (!samples || !whole.Contains("equal b")),
                        $"beside Google Drive, {way}: a file whose samples differ is not read whole, and none twice ({string.Join(", ", whole.OrderBy(n => n, StringComparer.Ordinal))})");
                    var once = sets.SelectMany(set => set.Files).Select(f => f.Path).ToList();
                    check(told.Count == told.Distinct().Count() && once.All(told.Contains), $"beside Google Drive, {way}: every copy is told of once ({told.Count})");
                    check(p.Done == p.Candidates && p.Fraction == 1 && p.NoSum == 2 && p.Unread == 0, $"beside Google Drive, {way}: all is counted ({p.Done} of {p.Candidates}, {p.Fraction:0.0000}, {p.NoSum} without a checksum)");
                }
                VolumeInfo Of(string root, string system, bool? seeks) => new VolumeInfo { Root = root, FileSystem = system, Kind = DriveKind.Fixed, SeekPenalty = seeks };
                VolumeInfo ssd = Of(@"X:\", "NTFS", false), disk = Of(@"Y:\", "NTFS", true), cloud = Of(there, "FAT32", null), stick = Of(@"Z:\", "FAT32", null);
                string Suits(params VolumeInfo[] of) { var o = DupOptions.For(of, 1, true, root => root); return o.LocalSsd ? "ssd" : o.Spinning ? "disk" : "any"; }
                string suits = string.Join(" ", Suits(ssd, cloud), Suits(cloud, ssd), Suits(disk, cloud), Suits(ssd, stick), Suits(cloud), Suits(ssd));
                check(suits == "ssd ssd disk any any ssd", $"Google Drive beside other drives does not change how those are read ({suits})");
            }
            finally { DuplicateFinder.GoogleDrive.FolderForTests = null; }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLinkW(string name, string existing, IntPtr security);
        static void Link(string name, string existing)
        {
            if (!CreateHardLinkW(name, existing, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
        }
    }
}
