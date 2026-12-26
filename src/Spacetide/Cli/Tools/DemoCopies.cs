#if TESTS   // the developer copy only: screenshots use it
using System;
using System.Collections.Generic;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Duplicates;

namespace Spacetide.Cli
{
    /// <summary>
    /// The sets of equal files a search of the made-up PC (<see cref="DemoTree"/>) finds in the user's folder and in a second
    /// drive of photos: for the pictures of the Duplicates page.  Nothing of it is on a disk.
    /// </summary>
    static class DemoCopies
    {
        const string Home = @"C:\Users\Alex", Photos = @"D:\Photos";
        internal static readonly string[] Places = { Home, Photos };

        sealed class Builder
        {
            readonly TreeBuilder _nodes = new TreeBuilder(4096, 1 << 16, trackFileIds: false);
            readonly Dictionary<string, int> _folders = new Dictionary<string, int>();
            internal readonly int Root;

            internal Builder()
            {
                Root = _nodes.AddNode(-1, "Photos", NodeFlags.Directory);
                _folders[""] = Root;
            }

            int Folder(string path)
            {
                if (_folders.TryGetValue(path, out int node)) return node;
                int cut = path.LastIndexOf('\\');
                return _folders[path] = _nodes.AddNode(Folder(cut < 0 ? "" : path.Substring(0, cut)), path.Substring(cut + 1), NodeFlags.Directory);
            }

            internal void Add(string folder, string name, long size, DateTime changed)
            {
                int node = _nodes.AddNode(Folder(folder), name, NodeFlags.None);
                _nodes.Size[node] = size;
                _nodes.Alloc[node] = (size + 4095) / 4096 * 4096;
                _nodes.Modified[node] = changed.ToFileTimeUtc();
            }

            internal FileTree Build() => FileTree.Build(_nodes, Root, Photos);
        }

        /// <param name="more">So many sets besides, of small pictures: a long list.</param>
        internal static (FileTree Tree, List<DuplicateGroup> Groups) Make(FileTree pc, int more = 0)
        {
            var photos = new Builder();
            var now = pc.ScannedAt.ToUniversalTime();
            var sets = new List<List<string>>();
            List<int> In(string folder, int count) => pc.Descendants(pc.FindByPath(folder)).Where(f => !pc.IsDir(f)).OrderByDescending(f => pc.Size[f]).Take(count).ToList();
            void Copy(int file, params string[] to)
            {
                var set = new List<string> { pc.GetPath(file) };
                foreach (string place in to)
                {
                    int cut = place.LastIndexOf('\\');
                    string name = cut == place.Length - 1 ? pc.GetName(file) : place.Substring(cut + 1);
                    photos.Add(place.Substring(0, cut), name, pc.Size[file], DateTime.FromFileTimeUtc(pc.Modified[file]).AddDays(set.Count * 4).AddMinutes(37 * set.Count));
                    set.Add(Photos + "\\" + place.Substring(0, cut) + "\\" + name);
                }
                sets.Add(set);
            }
            if (DemoTree.FilmLines != null)
            {   // for a film: what a player keeps twice
                var kept = In(Home + @"\Downloads", 60).Where(f => !pc.GetName(f).EndsWith(".pdf")).Take(18).ToList();
                for (int i = 0; i < kept.Count; i++)
                    if (i % 3 == 0) Copy(kept[i], @"Old PC\Downloads\", @"Backup 2025\Downloads\"); else Copy(kept[i], @"Old PC\Downloads\");
                var old = photos.Build();
                var both = FileTree.Combine(new[] { (pc, pc.FindByPath(Home), Home), (old, old.Root, Photos) }, string.Join("|", Places), SizeMetric.OnDisk, 30);
                return (both, sets.Select(set => Group(both, set)).OrderByDescending(g => g.Wasted).ToList());
            }
            var films = In(Home + @"\Videos\Family", 6);
            Copy(films[0], @"Phone backup\2023\", @"2023\Snow at last.mp4");
            Copy(films[1], @"2026\Harbor at dusk.mov", @"Film export\Harbor at dusk.mov", @"Phone backup\2026\");
            Copy(films[2], @"Phone backup\2024\");
            var downloads = In(Home + @"\Downloads", 40);
            Copy(downloads[1], @"Phone backup\Exports\");
            foreach (int picture in In(Home + @"\OneDrive\Photos", 24)) Copy(picture, @"2025\Cloud\");
            for (int i = 0; i < more; i++)
            {
                string name = "IMG_" + (20000 + i) + ".jpg";
                long size = 3_000_000 + i * 137L % 900_000;
                photos.Add(@"Albums\" + i / 500, name, size, now.AddDays(-i % 900));
                photos.Add(@"Phone backup\Albums\" + i / 500, name, size, now.AddDays(-i % 900 + 1));
                sets.Add(new List<string> { Photos + @"\Albums\" + i / 500 + "\\" + name, Photos + @"\Phone backup\Albums\" + i / 500 + "\\" + name });
            }
            AddTrip(photos, now, sets);
            AddBackups(photos, now, sets);
            // and most of the drive, of which there is one copy
            for (int i = 0; i < 1400; i++)
                photos.Add(2016 + i % 11 + "\\" + new[] { "Garden", "Mountains", "Family", "City" }[i / 11 % 4], "DSC_" + (1000 + i) + (i % 17 == 0 ? ".mov" : ".jpg"), i % 17 == 0 ? 640_000_000 + i * 220_000L : 9_000_000 + i * 7919L % 21_000_000, now.AddDays(-i * 2 % 3000));
            var drive = photos.Build();
            var tree = FileTree.Combine(new[] { (pc, pc.FindByPath(Home), Home), (drive, drive.Root, Photos) }, string.Join("|", Places), SizeMetric.OnDisk, 30);

            // copies within the user's folder: two files of it are made as large as each other
            void Same(int first, int second)
            {
                string path = pc.GetPath(second);
                int node = tree.FindByPath(path);
                tree.AdjustFile(node, pc.Size[first], pc.Alloc[first]);
                sets.Add(new List<string> { pc.GetPath(first), path });
            }
            Same(downloads[4], downloads[5]);
            Same(downloads[9], downloads[10]);
            var libraries = In(Home + @"\source\repos", 400).Where(f => pc.GetName(f).EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if (libraries.Count == 2) Same(libraries[0], libraries[1]);
            return (tree, sets.Select(set => Group(tree, set)).OrderByDescending(g => g.Wasted).ToList());
        }

        // two folders of one trip: thirty pictures in both, one that was edited, and some in only one of them
        static void AddTrip(Builder photos, DateTime now, List<List<string>> sets)
        {
            const string album = @"2024\Lisbon", phone = @"Phone backup\2024\Lisbon";
            for (int i = 0; i < 30; i++)
            {
                string name = "IMG_20240716_" + (912 + i * 7).ToString("0000") + ".jpg";
                long size = 6_900_000 - i * 141_000;
                photos.Add(album, name, size, now.AddDays(-520).AddMinutes(i * 9));
                photos.Add(phone, name, size, now.AddDays(-520).AddMinutes(i * 9));
                sets.Add(new List<string> { Photos + "\\" + album + "\\" + name, Photos + "\\" + phone + "\\" + name });
            }
            photos.Add(album, "Tram 28.mp4", 21_400_000, now.AddDays(-505));
            photos.Add(phone, "Tram 28.mp4", 24_900_000, now.AddDays(-520));
            photos.Add(album, "Map of the old town.pdf", 1_900_000, now.AddDays(-530));
            photos.Add(album, "Tickets.pdf", 420_000, now.AddDays(-531));
            photos.Add(phone, "IMG_20240718_2140.jpg", 5_100_000, now.AddDays(-518));
        }

        // a folder that was copied twice, and one whose files are too small for the search
        static void AddBackups(Builder photos, DateTime now, List<List<string>> sets)
        {
            string[] places = { @"Projects\Harbor film", @"Old laptop\Desktop\Harbor film", @"Backup of 2023\Projects\Harbor film" };
            for (int i = 0; i < 24; i++)
            {
                string name = (i % 3 == 0 ? "Sound\\Take " : "Clips\\Shot ") + (i + 1).ToString("00") + (i % 3 == 0 ? ".wav" : ".mov");
                int cut = name.IndexOf('\\');
                var set = new List<string>();
                foreach (string place in places.Take(i % 11 == 5 ? 2 : 3))
                {
                    photos.Add(place + "\\" + name.Substring(0, cut), name.Substring(cut + 1), 118_000_000 - i * 3_100_000, now.AddDays(-900 + i));
                    set.Add(Photos + "\\" + place + "\\" + name);
                }
                sets.Add(set);
            }
            for (int i = 0; i < 58; i++)
                foreach (string place in new[] { @"Household\Taxes 2025", @"Scanner\Taxes 2025" })
                    photos.Add(place, "Receipt " + (i + 1).ToString("000") + ".pdf", 210_000 - i * 1_900, now.AddDays(-300 + i));
        }

        static DuplicateGroup Group(FileTree tree, List<string> paths)
        {
            var group = new DuplicateGroup();
            foreach (string path in paths)
            {
                int node = tree.FindByPath(path);
                group.Size = tree.Size[node];
                group.Files.Add(new DupFile { Node = node, Path = path, Size = tree.Size[node], Modified = tree.Modified[node], ProgramFile = path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) });
            }
            return group;
        }
    }
}
#endif
