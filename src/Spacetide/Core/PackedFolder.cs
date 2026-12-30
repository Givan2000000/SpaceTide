using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.Core
{
    /// <summary>The inside of an archive as folders: a ZIP file, or one that Windows' own library reads.</summary>
    internal abstract class PackedFolder : FarFolder
    {
        protected struct Entry
        {
            internal string Name;       // with the folders it is in
            internal long Size, Modified;
            internal uint Attributes;
            internal bool Locked;
            internal long At, Packed;   // of a ZIP file: where it is in it, and how much of it
            internal uint Check;
            internal ushort Method;
        }

        internal readonly string File;
        readonly long _length;
        readonly DateTime _written;
        protected Entry[] _entries;
        static PackedFolder _last;

        protected PackedFolder(FileInfo about, string file) => (File, _length, _written) = (file, about.Length, about.LastWriteTimeUtc);

        internal static new PackedFolder Open(string file, CancellationToken token)
        {
            var about = new FileInfo(Organizer.Long(file));
            if (_last is { } last && last._length == about.Length && last._written == about.LastWriteTimeUtc && string.Equals(last.File, file, StringComparison.OrdinalIgnoreCase)) return last;
            return _last = file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? new ZipFolder(about, file, token) : new ArchiveFolder(about, file, token);
        }

        /// <summary>The archive this path is or leads into; null for any other place.</summary>
        internal static new string FileOf(string path)
        {
            for (int start = 0, end; path != null && start < path.Length; start = end + 1)
            {
                end = path.IndexOf('\\', start);
                if (end < 0) end = path.Length;
                if (Ending(path, start, end) > 0 && path.Substring(0, end) is var file && System.IO.File.Exists(Organizer.Long(file))) return file;
            }
            return null;
        }

        /// <summary>Whether this path leads into an archive that is only in the cloud: looking into it would download it.</summary>
        internal static bool IsAway(string path) => FileOf(path) is { } file && ((uint)System.IO.File.GetAttributes(Organizer.Long(file)) & CloudFiles.OnlineOnly) != 0;

        /// <summary>Whether a file of this name opens like a folder here.</summary>
        internal static bool Is(string path) => Ending(path, 0, path.Length) > 0;

        internal static string WithoutEnding(string name) => name.Substring(0, name.Length - Ending(name, 0, name.Length));

        // How long the ending is that says so; 0 for any other file.
        static int Ending(string path, int start, int end)
        {
            int dot = end > start ? path.LastIndexOf('.', end - 1, end - start) : -1;
            if (dot <= start || end - dot is < 3 or > 5) return 0;
            if (end - dot == 4 && string.Compare(path, dot, ".zip", 0, 4, StringComparison.OrdinalIgnoreCase) == 0) return 4;
            return ArchiveFolder.Reads(path.Substring(dot, end - dot).ToLowerInvariant()) is not { } whole ? 0 : whole ? end - dot :
                dot - start > 4 && string.Compare(path, dot - 4, ".tar", 0, 4, StringComparison.OrdinalIgnoreCase) == 0 ? end - dot + 4 : 0;
        }

        static readonly char[] Odd = "/\\:*?\"<>|".ToCharArray().Concat(Enumerable.Range(0, 32).Select(i => (char)i)).ToArray();

        // The name as it can be on a drive, which is what is shown too: never a way out of the folder it is unpacked to.
        internal static string Named(string text)
        {
            // ("./a" is a)
            var parts = Array.FindAll(text.Split('/', '\\'), part => part.Length > 0 && part != ".");
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part == "..") return null;
                if (part.IndexOfAny(Odd) >= 0) part = string.Join("_", part.Split(Odd));
                if (part[part.Length - 1] is '.' or ' ') part = part.TrimEnd('.', ' ') + "_";
                parts[i] = Organizer.ReservedName(part) ? "_" + part : part;
            }
            return parts.Length == 0 ? null : string.Join("\\", parts);
        }

        string Inside(string path) => path.Length <= File.Length ? "" : path.Substring(File.Length + 1).TrimEnd('\\') + "\\";

        internal override List<FolderListing.Item> Contents(string path, List<long> held)
        {
            string at = Inside(path), last = null;
            var items = new List<FolderListing.Item>();
            var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int into = -1;
            bool there = at.Length == 0;
            foreach (var entry in _entries)
            {
                string name = entry.Name;
                bool folder = (entry.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
                if (!name.StartsWith(at, StringComparison.OrdinalIgnoreCase))
                {
                    there |= folder && name.Length == at.Length - 1 && at.StartsWith(name, StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                there = true;
                int slash = name.IndexOf('\\', at.Length);
                if (slash < 0 && !folder)
                {
                    items.Add(new FolderListing.Item { Name = name.Substring(at.Length), Size = entry.Size, Modified = entry.Modified, Attributes = entry.Attributes });
                    held.Add(-1);
                    continue;
                }
                // (the files of one folder mostly come one after the other)
                int length = (slash < 0 ? name.Length : slash) - at.Length;
                if (last == null || last.Length != length || string.CompareOrdinal(name, at.Length, last, 0, length) != 0)
                {
                    last = name.Substring(at.Length, length);
                    if (!folders.TryGetValue(last, out into))
                    {
                        folders.Add(last, into = items.Count);
                        items.Add(new FolderListing.Item { Name = last, Attributes = Native.FILE_ATTRIBUTE_DIRECTORY });
                        held.Add(0);
                    }
                }
                held[into] = AddSize(held[into], entry.Size);
                if (entry.Modified <= items[into].Modified) continue;
                var one = items[into];
                one.Modified = entry.Modified;
                items[into] = one;
            }
            return there ? items : null;
        }

        /// <summary>The files and folders to unpack for these, which are all in one folder of it.</summary>
        protected Entry[] Of(string[] paths, out int above)
        {
            string at = Inside(paths[0].Substring(0, paths[0].LastIndexOf('\\')));
            above = at.Length;
            var names = new HashSet<string>(paths.Select(path => path.Substring(path.LastIndexOf('\\') + 1)), StringComparer.OrdinalIgnoreCase);
            return Array.FindAll(_entries, entry => entry.Name.StartsWith(at, StringComparison.OrdinalIgnoreCase) && entry.Name.IndexOf('\\', at.Length) is var slash &&
                names.Contains(slash < 0 ? entry.Name.Substring(at.Length) : entry.Name.Substring(at.Length, slash - at.Length)));
        }

        /// <summary>Makes the folders of these in one.  Returns those that could not be made.</summary>
        protected static List<(string Name, string Why)> MakeFolders(Entry[] entries, int above, string to)
        {
            string last = null;
            return OutFiles.Folders(to, entries.Select(entry =>
            {
                string name = entry.Name.Substring(above);
                int end = (entry.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0 ? name.Length : Math.Max(0, name.LastIndexOf('\\'));
                return last != null && last.Length == end && string.CompareOrdinal(last, 0, name, 0, end) == 0 ? last : last = name.Substring(0, end);
            }));
        }

        internal override string Stamp(string[] paths) => _length + ":" + _written.Ticks;

        /// <summary>Whether extraction adds only folders at the destination, including implicit folders.</summary>
        internal bool FoldersOnly(string[] paths)
        {
            var entries = Of(paths, out int above);
            return entries.Length > 0 && Array.TrueForAll(entries, entry =>
                (entry.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0 || entry.Name.IndexOf('\\', above) >= 0);
        }

        internal override long SizeOf(string[] paths) => Total(Of(paths, out _));
        /// <summary>(The sizes are what the archive says: made up, they can be more than a number holds.)</summary>
        static long AddSize(long sum, long size) => Math.Min(sum, long.MaxValue - size) + size;
        protected static long Total(IEnumerable<Entry> entries) => entries.Aggregate(0L, (sum, entry) => AddSize(sum, entry.Size));
        internal override int FilesOf(string[] paths) => Of(paths, out _).Count(entry => (entry.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) == 0);
    }
}
