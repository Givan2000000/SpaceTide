using System.Collections.Generic;
using System.Threading;
using Spacetide.Core.Scanning;

namespace Spacetide.Core
{
    public sealed unsafe partial class FileTree
    {
        // A change to one name can transfer the counted size to another directory.
        // Find only the relevant identities, then use the same winner as a new scan.
        void UpdateLinks(FileTree old, HashSet<long> links, HashSet<int> changed, CancellationToken stop)
        {
            var low = new HashSet<uint>();
            foreach (long id in links) low.Add((uint)id);
            var first = new Dictionary<long, int>();
            var names = new List<int>();
            var previous = new Dictionary<long, (long Size, int Copies)>();
            var entries = FileId.Lo;
            for (int i = 0; i < Count; i++)
            {
                if ((i & 16383) == 0) stop.ThrowIfCancellationRequested();
                if (i < old.Count && low.Contains(old.FileId.Lo[i]) && old.Has(i, NodeFlags.HardLink | NodeFlags.LinkDuplicate))
                {
                    long before = old.FileId[i];
                    if (links.Contains(before))
                    {
                        previous.TryGetValue(before, out var group);
                        if (old.Has(i, NodeFlags.HardLink)) group.Size = old.Size[i];
                        else group.Copies++;
                        previous[before] = group;
                    }
                }
                if (!low.Contains(entries[i]) || IsDir(i) || !links.Contains(FileId[i]) || !IsAlive(i)) continue;
                long file = FileId[i];
                if (!first.TryGetValue(file, out int other))
                {
                    first.Add(file, i);
                    if (Has(i, NodeFlags.HardLink | NodeFlags.LinkDuplicate)) names.Add(i);
                }
                else
                {
                    if (other >= 0 && !Has(other, NodeFlags.HardLink | NodeFlags.LinkDuplicate)) names.Add(other);
                    first[file] = -1;
                    names.Add(i);
                }
            }
            foreach (var group in previous.Values)
                HardLinkDuplicateBytes -= group.Size * group.Copies;
            if (names.Count == 0) return;

            using var b = new TreeBuilder(names.Count + 1, 4096, true);
            var parents = new Dictionary<int, int> { [Root] = b.AddNode(-1, RootPath, NodeFlags.Directory) };
            int Folder(int dir)
            {
                if (!parents.TryGetValue(dir, out int parent))
                    parents[dir] = parent = b.AddNode(Folder(Parent[dir]), GetName(dir), NodeFlags.Directory);
                return parent;
            }
            var slots = new int[names.Count];
            for (int i = 0; i < names.Count; i++)
            {
                int id = names[i], slot = slots[i] = b.AddNode(Folder(Parent[id]), GetName(id), Flags[id]);
                b.Size[slot] = Size[id];
                b.Alloc[slot] = Alloc[id];
                b.Modified[slot] = Modified[id];
                b.FileId[slot] = FileId[id];
            }
            DirectoryScanner.DedupeHardLinks(b, 0, RootPath, out long duplicates, restore: true);
            HardLinkDuplicateBytes += duplicates;
            for (int i = 0; i < names.Count; i++)
            {
                int id = names[i], slot = slots[i];
                if (Has(id, NodeFlags.HardLink)) HardLinkCount--;
                Flags[id] = b.Flags[slot];
                if (Has(id, NodeFlags.HardLink)) HardLinkCount++;
                Size[id] = b.Size[slot];
                Alloc[id] = b.Alloc[slot];
                Modified[id] = b.Modified[slot];
                changed.Add(Parent[id]);
            }
        }
    }
}
