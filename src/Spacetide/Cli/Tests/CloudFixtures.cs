using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>Files of OneDrive, Dropbox and Box: those on this PC are treated like any other file, and those that are only
    /// in the cloud are never downloaded by looking for copies, comparing or removing.</summary>
    static class CloudFixtures
    {
        const int Large = 3 << 20;

        public static void Run(string dir, Action<bool, string> check)
        {
            if (!CloudFolder.Works || !NtfsAt(dir)) { check(true, "cloud files: this Windows or drive has none, not tested"); return; }
            // Windows shows the marks of cloud files to the service itself and may hide them from others: it runs beside the tests,
            // and they are made with either view.
            int usual = RtlQueryProcessPlaceholderCompatibilityMode();
            try
            {
                // The usual mode can itself be 1 or 2. Start each pass with a fresh sync root and outside file.
                foreach (var (view, how) in new[] { (usual, "as usual, " + usual), (1, "marks hidden"), (2, "marks shown") })
                {
                    RtlSetProcessPlaceholderCompatibilityMode((sbyte)view);
                    using var cloud = new Service(Path.Combine(Path.GetFullPath(dir), Guid.NewGuid().ToString("N"), "Cloud"));
                    void Check(bool passed, string what) => check(passed, "cloud files (" + how + "): " + what);
                    Search(cloud, Check);
                    Removal(cloud, Check);
                    Elsewhere(cloud, Check);

                    // Prove that the same service really counts reads of online files.
                    const int size = 65539;
                    string probe = cloud.Online("read.bin", size, 17);
                    int before = cloud.Downloads;
                    byte[] bytes = File.ReadAllBytes(probe);
                    int after = cloud.Downloads;
                    Check(after > before && bytes.SequenceEqual(CloudFolder.Data(size, 17)), "an explicit read downloads the expected bytes");
                    Check(File.ReadAllBytes(probe).SequenceEqual(bytes) && cloud.Downloads == after, "the next read is local");
                }
            }
            finally { RtlSetProcessPlaceholderCompatibilityMode((sbyte)usual); }
        }

        [DllImport("ntdll.dll")] static extern sbyte RtlQueryProcessPlaceholderCompatibilityMode();
        [DllImport("ntdll.dll")] static extern sbyte RtlSetProcessPlaceholderCompatibilityMode(sbyte mode);

        /// <summary>The cloud service of the tests (<see cref="CloudFolder"/>) in a process of its own.</summary>
        sealed class Service : IDisposable
        {
            internal readonly string Path;
            readonly Process _process;

            internal Service(string path)
            {
                Path = path;
                Directory.CreateDirectory(path);
                _process = Process.Start(new ProcessStartInfo(typeof(CloudFixtures).Assembly.Location, "--cloud-folder \"" + path + "\" --no-elevate")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true });
                if (_process.StandardOutput.ReadLine() != "ready") throw new IOException("The cloud service of the tests did not start.");
            }

            internal int Downloads => Order("count");
            internal string Online(string name, int size, int seed) { Order("online\t" + name + "\t" + size + "\t" + seed); return System.IO.Path.Combine(Path, name); }
            internal string Local(string name, int size, int seed) { Order("local\t" + name + "\t" + size + "\t" + seed); return System.IO.Path.Combine(Path, name); }
            internal void FreeUp(string file) => Order("free\t" + file.Substring(Path.Length + 1));

            int Order(string line)
            {
                _process.StandardInput.WriteLine(line);
                _process.StandardInput.Flush();
                string[] said = (_process.StandardOutput.ReadLine() ?? throw new IOException("The cloud service of the tests is gone.")).Split('\t');
                return said[1].Length == 0 ? int.Parse(said[0]) : throw new IOException(line + ": " + said[1]);
            }

            public void Dispose()
            {
                _process.StandardInput.Close();
                _process.WaitForExit(10000);
                _process.Dispose();
            }
        }

        static bool NtfsAt(string dir)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).DriveFormat == "NTFS"; }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException) { return false; }
        }

        static FileTree Scan(string folder) =>
            ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);

        static string Said(System.Collections.Generic.IEnumerable<DuplicateGroup> sets) => string.Join(" | ", sets.Select(set => string.Join(",",
            set.Files.Select(file => Path.GetFileName(file.Path)).OrderBy(name => name, StringComparer.Ordinal))).OrderBy(name => name, StringComparer.Ordinal));

        static void Search(Service cloud, Action<bool, string> check)
        {
            cloud.Local(@"find\photo.jpg", Large, 1); cloud.Local(@"find\in\photo 2.jpg", Large, 1); cloud.Online(@"find\photo online.jpg", Large, 1);
            cloud.Local(@"find\note.txt", 9000, 2); cloud.Local(@"find\note 2.txt", 9000, 2);
            cloud.Online(@"find\film a.mp4", Large + 5, 3); cloud.Online(@"find\film b.mp4", Large + 5, 3);
            string leaves = cloud.Local(@"find\leaves.bin", Large + 9, 4), stays = cloud.Local(@"find\stays.bin", Large + 9, 4);
            var tree = Scan(Path.Combine(cloud.Path, "find"));
            bool Is(string name, NodeFlags flag) => tree.Has(tree.FindByPath(Path.Combine(cloud.Path, "find", name)), flag);
            string Marks(string name) => ((int)File.GetAttributes(Path.Combine(cloud.Path, "find", name))).ToString("X");
            check(Is("photo online.jpg", NodeFlags.Offline) && !Is("photo.jpg", NodeFlags.Offline) && !Is("photo.jpg", NodeFlags.Junction) && cloud.Downloads == 0,
                "a scan tells files that are only in the cloud from those on this PC, and downloads none (" + Marks("photo online.jpg") + ", " + Marks("photo.jpg") + ")");

            cloud.FreeUp(leaves);
            var p = new DupProgress();
            var opt = new DupOptions { MinSize = 1, Threads = 2, ProbeThreads = 4 };
            var sets = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(Said(sets) == "note 2.txt,note.txt | photo 2.jpg,photo.jpg", "copies on this PC are found in a cloud folder like anywhere else: " + Said(sets));
            check(cloud.Downloads == 0, $"looking for copies downloads nothing, also of a file that left this PC after the scan ({cloud.Downloads} downloads)");
            check(p.InCloud == 4 && p.Unread == 0, $"what is only in the cloud is counted, and not as unreadable ({p.InCloud}, {p.Unread})");
            check(File.Exists(stays), "the file it was compared with stays");
        }

        /// <summary>What else looks at files, and the ordinary ways to delete them.</summary>
        static void Elsewhere(Service cloud, Action<bool, string> check)
        {
            string folder = Path.Combine(cloud.Path, "other"), here = cloud.Local(@"other\here.jpg", 40000, 11), away = cloud.Online(@"other\away.jpg", 40000, 11);
            cloud.Local(@"other\in\one.bin", 5000, 12); cloud.Online(@"other\in\two.bin", 5000, 13);
            const NodeFlags link = NodeFlags.Reparse | NodeFlags.Junction;
            const uint sparse = 0x401620, whole = 0x420, tag = 0x9000601A;
            var tree = Scan(folder);
            check(Enumerable.Range(0, tree.Count).All(node => !tree.Has(node, link)) && Core.Rename.FolderListing.List(folder).All(entry => !entry.IsLink),
                "files and folders of a cloud folder are no links, neither in a scan nor in a list");
            check((DirectoryScanner.MapAttributes(whole, tag) & (link | NodeFlags.Offline)) == 0 && (DirectoryScanner.MapAttributes(sparse, tag) & (link | NodeFlags.Offline)) == NodeFlags.Offline &&
                (DirectoryScanner.MapAttributes(whole, Native.IO_REPARSE_TAG_SYMLINK) & NodeFlags.Reparse) != 0,
                "nor where the scan reads their mark from the drive itself; a symbolic link stays one");
            int before = cloud.Downloads;
            FileTags.Read(away);
            check(cloud.Downloads == before, "what a photo says of itself is not read while it is only in the cloud");
            int Node(string path) => tree.FindByPath(path);
            var one = ScannedDelete.Remove(tree, Node(here), here, ScannedDelete.Review(tree, Node(here), here), new FastDelete.Progress(), default, 1);
            var two = ScannedDelete.Remove(tree, Node(away), away, ScannedDelete.Review(tree, Node(away), away), new FastDelete.Progress(), default, 1);
            string inside = Path.Combine(folder, "in");
            ScannedDelete.CheckRecycleContents(tree, Node(inside), inside);
            var all = ScannedDelete.Remove(tree, Node(inside), inside, ScannedDelete.Review(tree, Node(inside), inside), new FastDelete.Progress(), default, 3);
            check(one.RootRemoved && two.RootRemoved && all.RootRemoved && !File.Exists(here) && !File.Exists(away) && !Directory.Exists(inside) && cloud.Downloads == before,
                "files and folders of a cloud folder are deleted after a scan, and none is downloaded for it");
        }

        static void Removal(Service cloud, Action<bool, string> check)
        {
            string keep = cloud.Local(@"go\keep.bin", Large, 7), copy = cloud.Local(@"go\copy.bin", Large, 7), other = cloud.Local(@"go\other.bin", Large, 8),
                left = cloud.Local(@"go\left.bin", Large, 7), link = cloud.Local(@"go\link.bin", Large, 7), outside = Path.Combine(Path.GetDirectoryName(cloud.Path), "outside.bin");
            File.WriteAllBytes(outside, CloudFolder.Data(Large, 7));
            cloud.FreeUp(left);
            int before = cloud.Downloads;
            var verifier = new DuplicateFinder.CopyVerifier();
            (bool Done, string Why) Act(string a, string b, DuplicateFinder.CopyAction action)
            {
                try { return (verifier.Act(a, b, Large, action, null, out string reason), reason); }
                catch (Exception ex) { return (false, ex.Message); }
            }
            var said = Act(keep, other, DuplicateFinder.CopyAction.Delete);
            check(!said.Done && File.Exists(other), "a file with other contents stays: " + said.Why);
            said = Act(keep, left, DuplicateFinder.CopyAction.Delete);
            var second = Act(left, copy, DuplicateFinder.CopyAction.Delete);
            check(!said.Done && !second.Done && File.Exists(left) && File.Exists(copy) && said.Why == DuplicateFinder.OnlyInCloud && second.Why == said.Why && cloud.Downloads == before,
                $"a file that is only in the cloud is neither read nor removed, nor does it vouch for a copy: {said.Why} ({cloud.Downloads - before} downloads)");
            said = Act(keep, link, DuplicateFinder.CopyAction.HardLink);
            second = Act(outside, link, DuplicateFinder.CopyAction.HardLink);
            check(!said.Done && !second.Done && File.Exists(link) && !File.GetAttributes(link).HasFlag(FileAttributes.Offline) && Directory.GetFiles(Path.GetDirectoryName(link)).Length == 5 &&
                said.Why == DuplicateFinder.NoCloudLinks && second.Why == said.Why, "a file of a cloud folder is not made a hard link: " + said.Why + " / " + second.Why);
            said = Act(keep, copy, DuplicateFinder.CopyAction.Delete);
            check(said.Done && !File.Exists(copy) && File.Exists(keep), "a copy on this PC is compared and deleted " + said.Why);
            said = Act(outside, keep, DuplicateFinder.CopyAction.Delete);
            check(said.Done && !File.Exists(keep) && File.Exists(outside), "also when the other one is outside the cloud folder " + said.Why);
            check(cloud.Downloads == before, "removing copies downloads nothing");
        }
    }
}
