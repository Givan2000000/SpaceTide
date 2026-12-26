using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Cleanup;

namespace Spacetide.Cli
{
    /// <summary>
    /// A made-up drive for the screenshots in the README and on the website: the folders a typical PC has, with
    /// believable sizes, file types and ages - and nothing from the PC the pictures are made on.  It exists only in
    /// memory; the same seed gives the same drive.  Used by --render --demo and --demo-history demo.
    /// </summary>
    static class DemoTree
    {
        // The public Cleanup picture shows full paths. Its paths and estimates both come from the made-up drive.
        internal static List<CleanupItem> Cleanup(FileTree tree)
        {
            const string local = @"C:\Users\Alex\AppData\Local\", roaming = @"C:\Users\Alex\AppData\Roaming\";
            const long MB = 1L << 20;
            // (a size and a number of files for what is not on the made-up drive)
            var places = new Dictionary<string, (string[] Paths, long Bytes, int Files)>
            {
                ["temp-user"] = (new[] { local + "Temp" }, 0, 0),
                ["temp-windows"] = (new[] { @"C:\Windows\Temp" }, 0, 0),
                ["recycle"] = (new string[0], 47 * MB, 3),
                ["wu-cache"] = (new[] { @"C:\Windows\SoftwareDistribution\Download" }, 0, 0),
                ["thumbs"] = (new[] { local + @"Microsoft\Windows\Explorer" }, 96 * MB, 24),
                ["error-reports"] = (new[] { @"C:\ProgramData\Microsoft\Windows\WER\ReportArchive", @"C:\ProgramData\Microsoft\Windows\WER\ReportQueue", local + "CrashDumps" }, 38 * MB, 61),
                ["shader-cache"] = (new[] { local + @"NVIDIA\DXCache" }, 0, 0),
                ["inetcache"] = (new[] { local + @"Microsoft\Windows\INetCache" }, 12 * MB, 1207),
                ["chrome-cache"] = (new[] { local + @"Google\Chrome\User Data\Default\Cache\Cache_Data" }, 0, 0),
                ["edge-cache"] = (new[] { local + @"Microsoft\Edge\User Data\Default\Cache\Cache_Data" }, 0, 0),
                ["discord-cache"] = (new[] { roaming + @"discord\Cache", roaming + @"discord\Code Cache", roaming + @"discord\GPUCache" }, 412 * MB, 3118),
                ["vscode-cache"] = (new[] { roaming + @"Code\Cache", roaming + @"Code\CachedData", roaming + @"Code\CachedExtensionVSIXs" }, 348 * MB, 2406),
                ["npm-cache"] = (new[] { local + @"npm-cache\_cacache" }, 0, 0),
                ["pip-cache"] = (new[] { local + @"pip\Cache" }, 214 * MB, 1376),
                ["nuget-cache"] = (new[] { @"C:\Users\Alex\.nuget\packages" }, 0, 0),
                ["gradle-cache"] = (new[] { @"C:\Users\Alex\.gradle\caches" }, 0, 0),
                ["hibernation"] = default, ["component-store"] = default, ["restore-points"] = default, ["pagefile"] = default,
                ["compactos"] = default, ["storage-sense"] = default, ["disk-cleanup"] = default,
            };
            CleanupCatalog.Everything = true;
            var items = CleanupCatalog.Build();
            CleanupCatalog.Everything = false;
            items.RemoveAll(i => !places.ContainsKey(i.Id) || FilmLines != null && i.Group != "Windows");
            foreach (var item in items)
            {
                var place = places[item.Id];
                item.Folders.Clear();
                item.Measured = true;
                if (item.TreeMeasure != null) item.Bytes = item.TreeMeasure(tree) is long size && size > 0 ? size : -1;
                else if (item.FixedEstimate > 0) item.Bytes = item.FixedEstimate;
                if (place.Paths == null) continue;
                item.Folders.AddRange(place.Paths);
                if (item.Action == CleanupAction.Open) item.OpenTarget = place.Paths[0];
                (item.Bytes, item.Files) = FilmLines == null ? (place.Bytes, place.Files) : (0, 0);
                long cutoff = (tree.ScannedAt.ToUniversalTime() - item.MinAge).ToFileTimeUtc();
                foreach (int node in place.Paths.Select(tree.FindByPath).Where(node => node >= 0))
                    foreach (int file in tree.Descendants(node))
                        if (!tree.IsDir(file) && tree.Modified[file] <= cutoff) { item.Bytes += tree.Size[file]; item.Files++; }
            }
            if (FilmLines != null) items.RemoveAll(i => i.Bytes <= 0);
            return items;
        }

        /// <summary>One folder of the drive: how many files, how much data, what kind, how old (days, newest-oldest).</summary>
        sealed class Spec
        {
            public string Path;
            public int Files;
            public double GB;
            public string[] Ext;
            public int NewestDays, OldestDays;
            public int Subfolders;      // the files are spread over this many sub folders (0: all in the folder itself)
            public string[] SubNames;   // their names (else numbered)
        }

        static Spec F(string path, int files, double gb, string ext, int newest, int oldest, int subs = 0, string subNames = null) =>
            new Spec { Path = path, Files = files, GB = gb, Ext = ext.Split(','), NewestDays = newest, OldestDays = oldest, Subfolders = subs, SubNames = subNames?.Split(',') };

        static readonly Spec[] Drive =
        {
            // the user's own files
            F(@"Users\Alex\Videos\Family", 160, 41.5, "mp4,mov", 20, 1400, 6, "2021,2022,2023,2024,2025,2026"),
            F(@"Users\Alex\Videos\Screen recordings", 70, 13.2, "mp4", 0, 60),
            F(@"Users\Alex\Pictures\Camera Roll", 5200, 24.8, "jpg,heic,png", 1, 1500, 8, "2019,2020,2021,2022,2023,2024,2025,2026"),
            F(@"Users\Alex\Pictures\Wallpapers", 240, 0.9, "jpg,png", 100, 900),
            F(@"Users\Alex\Music\Library", 3400, 18.6, "flac,mp3", 200, 2500, 40),
            F(@"Users\Alex\Documents\Taxes", 180, 0.4, "pdf,xlsx", 30, 1500),
            F(@"Users\Alex\Documents\Work", 1300, 3.9, "docx,pptx,xlsx,pdf", 0, 700, 12),
            F(@"Users\Alex\Documents\Virtual Machines\Ubuntu 24.04", 6, 38.0, "vmdk,vmx,nvram", 3, 90),
            F(@"Users\Alex\Downloads", 420, 16.7, "zip,exe,msi,iso,pdf,mp4", 0, 400),
            F(@"Users\Alex\OneDrive\Photos", 2100, 9.5, "jpg,heic", 5, 800, 4),
            // caches and temporary files - what the Cleanup page finds
            F(@"Users\Alex\AppData\Local\Temp", 3100, 4.3, "tmp,log,etl,dmp", 0, 120, 30),
            F(@"Users\Alex\AppData\Local\Google\Chrome\User Data\Default\Cache\Cache_Data", 9800, 1.7, "", 0, 30),
            F(@"Users\Alex\AppData\Local\Microsoft\Edge\User Data\Default\Cache\Cache_Data", 5200, 0.8, "", 0, 30),
            F(@"Users\Alex\AppData\Local\npm-cache\_cacache", 41000, 3.6, "", 2, 300, 60),
            F(@"Users\Alex\AppData\Local\NVIDIA\DXCache", 900, 1.2, "bin,toc", 1, 60),
            F(@"Users\Alex\AppData\Roaming\Spotify\Storage", 4200, 6.1, "file", 0, 90, 16),
            F(@"Users\Alex\AppData\Local\Packages\Microsoft.WindowsTerminal\LocalState", 30, 0.02, "json,log", 0, 30),
            // projects, with the build folders the Cleanup page lists
            F(@"Users\Alex\source\repos\web-shop\node_modules", 52000, 1.4, "js,json,map,ts,md", 6, 200, 420),
            F(@"Users\Alex\source\repos\web-shop\src", 640, 0.04, "ts,tsx,css,svg", 0, 90, 18),
            F(@"Users\Alex\source\repos\web-shop\dist", 300, 0.12, "js,css,map", 0, 6),
            F(@"Users\Alex\source\repos\tide-engine\target", 2600, 7.4, "obj,pdb,lib,exe,dll", 0, 14, 22),
            F(@"Users\Alex\source\repos\tide-engine\src", 1800, 0.09, "cpp,h,cmake", 0, 400, 30),
            F(@"Users\Alex\source\repos\tide-engine\assets", 900, 5.2, "png,wav,fbx", 2, 300, 9),
            F(@"Users\Alex\.gradle\caches", 14000, 2.9, "jar,bin,lock", 10, 500, 80),
            F(@"Users\Alex\.nuget\packages", 22000, 3.3, "dll,nupkg,xml", 15, 600, 300),
            // programs and games
            F(@"Program Files\Adobe\Photoshop 2026", 6400, 4.9, "dll,exe,8bf,dat", 25, 60, 30),
            F(@"Program Files\Adobe\Premiere Pro 2026", 7100, 6.2, "dll,exe,prm", 25, 60, 30),
            F(@"Program Files\Microsoft Office\root", 9300, 4.6, "dll,exe,dat", 12, 40, 40),
            F(@"Program Files\Docker\Docker\resources", 600, 2.2, "exe,dll,iso", 8, 30, 6),
            F(@"Program Files\PostgreSQL\17", 3100, 1.7, "dll,exe,sql", 40, 200, 12),
            F(@"Program Files (x86)\Steam\steamapps\common\Skyreach", 2300, 92.4, "pak,bin,dll,exe", 3, 400, 12),
            F(@"Program Files (x86)\Steam\steamapps\common\Driftline Rally", 1400, 48.7, "pak,bin,exe", 9, 300, 8),
            F(@"Program Files (x86)\Steam\steamapps\common\Lanternfall", 900, 21.3, "pak,bin,exe", 40, 700, 6),
            F(@"Program Files (x86)\Steam\steamapps\shadercache", 1200, 3.4, "bin", 0, 30, 10),
            F(@"Program Files (x86)\Steam\steamapps\downloading", 40, 6.8, "pak", 0, 1),
            // Windows itself
            F(@"Windows\WinSxS", 62000, 10.4, "dll,manifest,cat,mum", 20, 900, 500),
            F(@"Windows\System32", 19000, 6.8, "dll,exe,sys,mui", 20, 900, 60),
            F(@"Windows\SysWOW64", 9000, 2.1, "dll,exe", 20, 900, 20),
            F(@"Windows\Installer", 420, 3.3, "msi,msp", 30, 1200),
            F(@"Windows\SoftwareDistribution\Download", 260, 2.6, "cab,esd,psf", 2, 40, 12),
            F(@"Windows\Temp", 700, 0.6, "tmp,log", 0, 60),
            F(@"ProgramData\Package Cache", 800, 2.4, "msi,cab,exe", 30, 900, 70),
            F(@"ProgramData\Microsoft\Windows Defender\Definition Updates", 40, 0.5, "vdm", 0, 10, 2),
            F(@"Users\Alex\source\repos\photo-sorter\bin", 90, 0.3, "dll,exe,pdb", 270, 300),
            // small apps (last, so that the files of the folders above stay as they are)
            F(@"Program Files\Blender Foundation\Blender 5.0", 4200, 1.02, "dll,exe,py,blend", 30, 120, 20),
            F(@"Users\Alex\AppData\Local\Programs\Microsoft VS Code", 1900, 0.39, "dll,exe,js,json", 0, 60, 12),
            F(@"Program Files\obs-studio", 900, 0.31, "dll,exe,ini", 120, 300, 8),
            F(@"Users\Alex\AppData\Local\Discord", 380, 0.3, "dll,exe,pak", 1, 30, 4),
            F(@"Program Files\Git", 3400, 0.28, "exe,dll,pl,sh", 60, 200, 16),
            F(@"Program Files\VideoLAN\VLC", 600, 0.16, "dll,exe,lua", 380, 500, 6),
            F(@"Program Files\Notepad++", 220, 0.017, "dll,exe,xml", 190, 400),
            F(@"Program Files\7-Zip", 110, 0.0055, "dll,exe,txt", 700, 900),
        };

        /// <summary>How large the made-up C: is (--demo-drive 476: a 512 GB SSD, all but full).</summary>
        internal static int DriveGB = 931;

        /// <summary>Folders and single files for a film instead of the drive above (--demo-tree: path|files|GB|types|newest|oldest|folders|names, or path|GB|days for one file).</summary>
        internal static string[] FilmLines;
        internal static double FilmFreeGB;

        /// <summary>Files at the top of the drive (name, GB, NTFS's own files are marked as such).</summary>
        static readonly (string Name, double GB, bool System)[] TopFiles =
        {
            ("pagefile.sys", 12.0, true),
            ("hiberfil.sys", 6.4, true),
            ("swapfile.sys", 0.25, true),
        };

        /// <summary>What tells that a folder beside it is a project's build folder.</summary>
        static readonly (string Folder, string Name)[] ProjectFiles =
        {
            (@"Users\Alex\source\repos\web-shop", "package.json"),
            (@"Users\Alex\source\repos\tide-engine", "Cargo.toml"),
            (@"Users\Alex\source\repos\photo-sorter", "photo-sorter.csproj"),
        };

        static readonly string[] Words = { "alpha", "brook", "cedar", "delta", "ember", "fjord", "grove", "harbor", "iris", "jade", "kestrel", "lumen", "marsh", "nova", "orbit", "pine", "quill", "reef", "slate", "tide", "umber", "vale", "willow", "zephyr" };

        /// <summary>A name such files have: camera names for photos and videos, tracks for music, and so on.</summary>
        static string FileName(string ext, DateTime when, int i, Random rnd)
        {
            string word = Words[rnd.Next(Words.Length)];
            switch (ext)
            {
                case "mp4": case "mov": return "VID_" + when.ToString("yyyyMMdd_HHmmss") + "." + ext;
                case "jpg": case "heic": return "IMG_" + (1000 + i % 9000) + "." + ext;
                case "png": return "Screenshot " + when.ToString("yyyy-MM-dd HHmmss") + ".png";
                case "flac": case "mp3": return (1 + i % 14).ToString("D2") + " - " + char.ToUpper(word[0]) + word.Substring(1) + " " + (i % 7 + 1) + "." + ext;
                case "vmdk": return "Ubuntu 24.04-disk" + (i + 1) + ".vmdk";
                case "pak": return "pakchunk" + i + "-Windows.pak";
                case "": return "f_" + (i * 2654435761u % 1000000).ToString("x6");   // browser and package caches
                case "docx": case "pptx": case "xlsx": case "pdf":
                    return char.ToUpper(word[0]) + word.Substring(1) + " " + new[] { "report", "notes", "budget", "plan", "invoice", "summary" }[i % 6] + (i % 3 == 0 ? " v" + (i % 4 + 2) : "") + "." + ext;
                default: return word + (i % 3 == 0 ? "_" + (i % 97) : "") + "." + ext;
            }
        }

        public static FileTree Make(DateTime now, int seed = 11)
        {
            var rnd = new Random(seed);
            var b = new TreeBuilder(1 << 19, 1 << 23, false);
            int root = b.AddNode(-1, @"C:\", NodeFlags.Directory);
            var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [""] = root };

            int Folder(string path)
            {
                if (folders.TryGetValue(path, out int id)) return id;
                int cut = path.LastIndexOf('\\');
                int parent = Folder(cut < 0 ? "" : path.Substring(0, cut));
                id = b.AddNode(parent, cut < 0 ? path : path.Substring(cut + 1), NodeFlags.Directory);   // its last change: its newest file's
                folders[path] = id;
                return id;
            }

            var film = FilmLines?.Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('|')).ToList();
            var drive = film == null ? Drive : film.Where(p => p.Length > 3).Select(p => F(p[0], int.Parse(p[1]), double.Parse(p[2], CultureInfo.InvariantCulture), p[3], int.Parse(p[4]), int.Parse(p[5]), p.Length > 6 ? int.Parse(p[6]) : 0, p.Length > 7 ? p[7] : null)).ToArray();
            foreach (var s in drive)
            {
                if (film != null) rnd = new Random(s.Path.Aggregate(seed, (h, c) => unchecked(h * 31 + c)));   // (a folder keeps its files when another one goes)
                int dir = Folder(s.Path);
                long total = (long)(s.GB * (1L << 30));
                // sizes that vary like real files: a few large ones, many small ones
                var weights = new double[s.Files];
                double sum = 0;
                for (int i = 0; i < s.Files; i++) sum += weights[i] = Math.Exp(rnd.NextDouble() * rnd.NextDouble() * 7);
                for (int i = 0; i < s.Files; i++)
                {
                    int parent = dir;
                    if (s.Subfolders > 0)
                    {
                        int k = rnd.Next(s.Subfolders);
                        string sub = s.SubNames != null && k < s.SubNames.Length ? s.SubNames[k] : Words[k % Words.Length] + (k >= Words.Length ? "-" + (k / Words.Length) : "");
                        parent = Folder(s.Path + "\\" + sub);
                    }
                    string ext = s.Ext[rnd.Next(s.Ext.Length)];
                    // age: most files near the old end, a share recent (what the Activity colours show)
                    double t = Math.Pow(rnd.NextDouble(), 0.6);
                    double days = s.NewestDays + (s.OldestDays - s.NewestDays) * t;
                    var when = now.AddDays(-days).AddMinutes(-rnd.Next(1440));
                    int id = b.AddNode(parent, FileName(ext, when, i, rnd), NodeFlags.None);
                    long size = (long)(total * weights[i] / sum);
                    b.Size[id] = size;
                    b.Alloc[id] = (size + 4095) / 4096 * 4096;
                    b.Modified[id] = when.ToUniversalTime().ToFileTimeUtc();
                }
            }
            if (film != null)
                foreach (var p in film.Where(p => p.Length == 3))
                {
                    int cut = p[0].LastIndexOf('\\');
                    int id = b.AddNode(Folder(cut < 0 ? "" : p[0].Substring(0, cut)), p[0].Substring(cut + 1), NodeFlags.None);
                    b.Size[id] = b.Alloc[id] = (long)(double.Parse(p[1], CultureInfo.InvariantCulture) * (1L << 30));
                    b.Modified[id] = now.AddDays(-int.Parse(p[2])).ToUniversalTime().ToFileTimeUtc();
                }
            else foreach (var f in TopFiles)
            {
                int id = b.AddNode(root, f.Name, f.System ? NodeFlags.Hidden | NodeFlags.System : NodeFlags.None);
                b.Size[id] = b.Alloc[id] = (long)(f.GB * (1L << 30));
                b.Modified[id] = now.AddHours(-3).ToUniversalTime().ToFileTimeUtc();
            }
            if (film == null) foreach (var f in ProjectFiles)
            {
                int id = b.AddNode(Folder(f.Folder), f.Name, NodeFlags.None);
                (b.Size[id], b.Alloc[id]) = (1800, 4096);
                b.Modified[id] = now.AddDays(-300).ToUniversalTime().ToFileTimeUtc();
            }

            var tree = FileTree.Build(b, root, @"C:\", SizeMetric.OnDisk, 30);
            tree.RequestedPath = tree.VolumeRoot = @"C:\";
            tree.FileSystem = "NTFS";
            tree.ScanMethod = "NTFS MFT (made-up drive)";
            tree.ScannedAt = tree.FullScanAt = now;
            tree.Elapsed = TimeSpan.FromSeconds(2.8);
            tree.VolumeTotalBytes = (long)DriveGB << 30;
            tree.VolumeFreeBytes = tree.VolumeTotalBytes - tree.Alloc[tree.Root] - (21L << 30);   // some of the drive in no file
            if (FilmFreeGB > 0) tree.VolumeFreeBytes = (long)(FilmFreeGB * (1L << 30));
            return tree;
        }
    }
}
