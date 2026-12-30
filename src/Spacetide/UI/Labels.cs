using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>
    /// The colors, notes and signs a person gives to files and folders.  They stand in a small file of SpaceTide's own, by path: the files
    /// themselves are never written to.  An item that got another name or place on its drive is found again by the number the drive has for it.
    /// Every window of SpaceTide is a program of its own with the same file: each writes only what was changed in it, and takes in the rest.
    /// </summary>
    internal static class Labels
    {
        internal sealed class Mark
        {
            internal int Color, Sign;       // places in Colors and FileCategory; 0 for none
            internal string Note = "";
            internal (ulong Volume, ulong Low, ulong High) Id;
            internal Mark Copy() => (Mark)MemberwiseClone();
            internal bool Empty => Color == 0 && Sign == 0 && Note.Length == 0;
            internal string Line => Note.Replace("\r", "").Replace('\n', '\u2028').Replace('\t', ' ');
            internal bool Same(Mark other) => Color == other.Color && Sign == other.Sign && Id == other.Id && Line == other.Line;
        }

        internal static readonly string[] Colors = { "None", "Red", "Orange", "Yellow", "Green", "Blue", "Purple", "Gray" };

        static Dictionary<string, Mark> _all;
        static readonly Dictionary<string, Mark> _own = new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase);     // changed here and not in the file yet; null: taken away
        static long _seen;                  // the file as it was when it was last read or written here
        static readonly HashSet<string> _followed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> _moves = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static bool _following;
        static readonly Dictionary<string, Views.FolderContents> _again = new Dictionary<string, Views.FolderContents>(StringComparer.OrdinalIgnoreCase);
        static Task _writer = Task.CompletedTask;

#if TESTS
        /// <summary>The checks have a file of their own, and never write to that of the person.</summary>
        internal static string FileForTest;
        static string File => FileForTest ?? AppData.Sub("labels.tsv");
        static bool Kept => FileForTest != null || !Settings.Disabled;
#else
        static string File => AppData.Sub("labels.tsv");
        static bool Kept => !Settings.Disabled;
#endif
        static Dictionary<string, Mark> All
        {
            get
            {
                if (_all != null) return _all;
                long now = Stamp(File);
                try { (_all, _seen) = (Read(File), now); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { (_all, _seen) = (new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase), -1); }
                return _all;
            }
        }

        /// <summary>Told on the window's thread.</summary>
        internal static event Action Changed;

        internal static bool Any => All.Count > 0;
        internal static Mark Of(string path) => path != null && All.Count > 0 && _all.TryGetValue(path, out var mark) ? mark : null;

        /// <summary>For a list that only holds names. Avoid building a full path for every item in a large folder.</summary>
        internal static Dictionary<string, int> ColorsIn(string folder)
        {
            string prefix = FileTree.Join(folder, "");
            var colors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in All)
                if (pair.Value.Color != 0 && pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && pair.Key.IndexOf('\\', prefix.Length) < 0)
                    colors[pair.Key.Substring(prefix.Length)] = pair.Value.Color;
            return colors;
        }

        /// <summary>What another window changed in the file is taken in here.</summary>
        internal static void TakeIn()
        {
            if (_all == null || !Kept) return;
            long now = Stamp(File);
            if (now == System.Threading.Volatile.Read(ref _seen)) return;
            KeyValuePair<string, Mark>[] own;
            lock (_own) own = _own.ToArray();       // (before the file is read: one saved meanwhile is in both, and none is missed)
            Dictionary<string, Mark> read;
            try { read = Read(File); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }     // (tried again the next time)
            Put(own, read);
            System.Threading.Volatile.Write(ref _seen, now);
            bool same = read.Count == _all.Count;
            foreach (var one in _all)
                if (read.TryGetValue(one.Key, out var mark) && mark.Same(one.Value)) read[one.Key] = one.Value;
                else same = false;
            if (same) return;
            _all = read;
            Changed?.Invoke();
        }

        static void Put(KeyValuePair<string, Mark>[] changes, Dictionary<string, Mark> into)
        {
            foreach (var one in changes)
                if (one.Value == null) into.Remove(one.Key);
                else into[one.Key] = one.Value.Copy();
        }

        static void Put(string path, Mark mark)
        {
            if (mark != null) All[path] = mark;
            else
            {
                All.Remove(path);
                _moves.Remove(path);
            }
            lock (_own) _own[path] = mark?.Copy();
        }

        internal static async void Set(string[] paths, Action<Mark> change)
        {
            TakeIn();
            foreach (string path in paths)
            {
                var mark = Of(path)?.Copy() ?? new Mark();   // (what shows one sees by it that it changed)
                change(mark);
                Put(path, mark.Empty ? null : mark);
            }
            Save();
            Changed?.Invoke();
            var unknown = paths.Select(path => (Path: path, Mark: Of(path))).Where(one => one.Mark != null && one.Mark.Id == default).ToArray();
            if (unknown.Length == 0) return;
            var ids = await Task.Run(() => Array.ConvertAll(unknown, one => IdOf(one.Path)));
            bool changed = false;
            for (int i = 0; i < unknown.Length; i++)
                if (ids[i] != default && Of(unknown[i].Path) == unknown[i].Mark && unknown[i].Mark.Id == default)
                {
                    unknown[i].Mark.Id = ids[i];
                    Put(unknown[i].Path, unknown[i].Mark);
                    changed = true;
                }
            if (changed) Save();
        }

        /// <summary>SpaceTide moves these into a folder, on another drive too, where they get another number.</summary>
        internal static void Moving(string[] paths, string folder)
        {
            if (All.Count == 0 || paths.Length == 0) return;
            void Keep(string at, string path)
            {
                int cut = path.LastIndexOf('\\', Math.Max(0, PathScope.Trimmed(path) - 1));
                _moves[at] = FileTree.Join(folder, at.Substring(cut + 1));
            }
            if (paths.Length <= 24 || _all.Count <= 8)
            {
                foreach (string path in paths)
                    foreach (string at in _all.Keys) if (PathScope.IsUnder(at, path)) Keep(at, path);
                return;
            }
            // Look up each marked item and its parents once, instead of walking all labels for every item moved.
            var moving = new Dictionary<string, int>(paths.Length, StringComparer.OrdinalIgnoreCase);
            int shortest = int.MaxValue, longest = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                int n = PathScope.Trimmed(paths[i]);
                if (n == 0) continue;
                moving[paths[i].Substring(0, n)] = i;
                shortest = Math.Min(shortest, n);
                longest = Math.Max(longest, n);
            }
            foreach (string at in _all.Keys)
            {
                int last = -1;
                int n = at.Length > longest ? at.LastIndexOf('\\', longest) : at.Length;
                for (; n >= shortest; n = at.LastIndexOf('\\', n - 1))
                    if (moving.TryGetValue(at.Substring(0, n), out int which) && which > last) last = which;
                if (last >= 0) Keep(at, paths[last]);
            }
        }

        /// <summary>Check the drive on first use, then the folder just read. A name can still be there and belong to a different file.</summary>
        internal static async void Follow(Views.FolderContents list)
        {
            TakeIn();
            if (All.Count == 0 || list.Folder == null || list.Zip != null) return;
            if (_following)
            {
                // Several panels can finish reading before the drive answers. Keep the latest list of each folder.
                _again[list.Folder] = list;
                return;
            }
            _following = true;
            try
            {
                while (true)
                {
                    if (Path.GetPathRoot(list.Folder) is { Length: > 0 } root)
                        await Look(root, _followed.Add(root) ? null : list);
                    if (_again.Count == 0) break;
                    list = _again.First().Value;
                    _again.Remove(list.Folder);
                }
            }
            finally { _following = false; }
        }

        static async Task Look(string root, Views.FolderContents list)
        {
            string folder = list?.Folder ?? root;
            int start = PathScope.Trimmed(folder) + 1;
            var those = _all.Where(one => one.Key.Length > start && PathScope.IsUnder(one.Key, folder))
                .Select(one => (one.Key, Mark: one.Value, one.Value.Id, To: _moves.TryGetValue(one.Key, out string to) ? to : null)).ToArray();
            if (those.Length == 0) return;
            (string Path, (ulong Volume, ulong Low, ulong High) Id)[] now = await Task.Run(() =>
            {
                // A folder that went away takes the labels on its children with it. Check for all such
                // folders in one pass over the names, and leave the contents of the others alone.
                string[] inside = null;
                HashSet<string> gone = null;
                if (list != null)
                {
                    for (int i = 0; i < those.Length; i++)
                    {
                        int end = those[i].Key.IndexOf('\\', start);
                        if (end < 0 || those[i].To != null) continue;
                        inside ??= new string[those.Length];
                        gone ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        gone.Add(inside[i] = those[i].Key.Substring(start, end - start));
                    }
                    if (gone != null)
                        for (int i = 0; i < list.Count && gone.Count > 0; i++)
                            if (list.IsFolder(i)) gone.Remove(list.Name(i));
                }
                var result = new (string, (ulong, ulong, ulong))[those.Length];
                for (int i = 0; i < those.Length; i++)
                {
                    var one = those[i];
                    if (inside?[i] is string child && !gone.Contains(child)) continue;
                    var id = IdOf(one.Key);
                    if (id != one.Id && Find(root, one.Id) is { } found) result[i] = (found, one.Id);
                    else if (id != default) result[i] = (one.Key, id);
                    else if (one.To != null && IdOf(one.To) is var there && there != default) result[i] = (one.To, there);
                }
                return result;
            });
            // A swap can span folders. Find both sides before putting either label at the other name.
            if (list != null)
                for (int i = 0; i < those.Length; i++)
                    if (now[i].Path is string path && path != those[i].Key && Of(path) != null &&
                        (path.LastIndexOf('\\') != start - 1 || !PathScope.IsUnder(path, folder)))
                    {
                        await Look(root, null);
                        return;
                    }

            bool moved = false, changed = false;
            for (int i = 0; i < those.Length; i++)
            {
                var mark = those[i].Mark;
                if (Of(those[i].Key) != mark) { now[i] = default; continue; }
                if (now[i].Path == null) continue;
                bool other = mark.Id != now[i].Id;
                changed |= other;
                mark.Id = now[i].Id;
                if (now[i].Path == those[i].Key)
                {
                    if (other) Put(those[i].Key, mark);
                    continue;
                }
                Put(those[i].Key, null);
                moved = true;
            }
            if (moved)
                for (int i = 0; i < those.Length; i++)
                    if (now[i].Path is string path && path != those[i].Key) Put(path, those[i].Mark);
            if (moved || changed) Save();
            if (moved) Changed?.Invoke();
        }

        // ------------------------------------------------------------------ the file: a line for each

        static long Stamp(string file) => new FileInfo(file) is { Exists: true } about ? unchecked(about.LastWriteTimeUtc.Ticks * 31 + about.Length) : 0;

        static Dictionary<string, Mark> Read(string file)
        {
            var all = new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase);
            if (System.IO.File.Exists(file))
                foreach (string line in System.IO.File.ReadLines(file))
                    if (line.Split('\t') is { Length: 7 } part && int.TryParse(part[0], out int color) && int.TryParse(part[1], out int sign) && part[5].Length > 0 &&
                        color >= 0 && color < Colors.Length && sign >= 0 && sign < (int)FileCategory.Folder &&
                        ulong.TryParse(part[2], out ulong volume) && ulong.TryParse(part[3], out ulong low) && ulong.TryParse(part[4], out ulong high))
                        all[part[5]] = new Mark { Color = color, Sign = sign, Id = (volume, low, high), Note = part[6].Replace('\u2028', '\n') };
            return all;
        }

        static void Save()
        {
            if (!Kept) return;
            string file = File;
            _writer = _writer.ContinueWith(_ =>
            {
                // (nothing of SpaceTide's own goes on a drive while its deleted files are looked for)
                while (AppData.WritesHeld) System.Threading.Thread.Sleep(500);
                KeyValuePair<string, Mark>[] own;
                lock (_own) own = _own.ToArray();
                if (own.Length == 0) return;        // (the save before took them along)
                string next = file + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using (new Snapshots.RootLock(file))
                    {
                        // Into the file as it is now.  One that cannot be read is not replaced: what is in it would be lost.
                        long before = Stamp(file);
                        var all = Read(file);
                        Put(own, all);
                        var text = new StringBuilder();
                        foreach (var one in all)
                            text.Append(one.Value.Color).Append('\t').Append(one.Value.Sign).Append('\t').Append(one.Value.Id.Volume).Append('\t').Append(one.Value.Id.Low).Append('\t').Append(one.Value.Id.High)
                                .Append('\t').Append(one.Key).Append('\t').Append(one.Value.Line).Append('\n');
                        System.IO.File.WriteAllText(next, text.ToString());
                        Snapshots.ReplaceWith(next, file);
                        System.Threading.Interlocked.CompareExchange(ref _seen, Stamp(file), before);      // (nothing new in it for this window)
                    }
                    lock (_own)
                        foreach (var one in own)
                            if (_own.TryGetValue(one.Key, out var now) && ReferenceEquals(now, one.Value)) _own.Remove(one.Key);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Failed?.Invoke(ex.Message); }
                catch (TimeoutException) { Failed?.Invoke(Path.GetFileName(file)); }
            }, TaskScheduler.Default);
        }

        /// <summary>They could not be saved, and why; told on a thread of its own.</summary>
        internal static event Action<string> Failed;

        /// <summary>Returns once they are in the file: before the program ends.</summary>
        internal static void WaitForSave() => _writer.Wait(5000);

        // ------------------------------------------------------------------ the number a drive has for an item

        static SafeFileHandle Open(string path) => Native.CreateFileW(Core.Organize.Organizer.Long(path), 0, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);

        static (ulong, ulong, ulong) IdOf(string path)
        {
            using var item = Open(path);
            return item.IsInvalid ? default : Core.Copy.CopyRun.WindowsCopyId(item.DangerousGetHandle()) ?? default;
        }

        static string Find(string root, (ulong Volume, ulong Low, ulong High) id)
        {
            if (id == default) return null;
            using var drive = Open(root);
            if (drive.IsInvalid) return null;
            var wanted = new Wanted { Size = 24, Kind = id.High == 0 ? 0 : 2, Low = id.Low, High = id.High };
            using var item = OpenFileById(drive, ref wanted, 0, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.FILE_FLAG_BACKUP_SEMANTICS);
            // (another disk with this letter has other files of these numbers; and what was deleted is in the Recycle Bin)
            if (item.IsInvalid || Core.Copy.CopyRun.WindowsCopyId(item.DangerousGetHandle()) != id || Native.FinalPath(item) is not { Length: > 4 } path) return null;
            path = path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\" + path.Substring(7) : path.Substring(4);
            return path.IndexOf(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) >= 0 ? null : path;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Wanted { public int Size, Kind; public ulong Low, High; }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern SafeFileHandle OpenFileById(SafeFileHandle drive, ref Wanted id, uint access, uint share, IntPtr security, uint flags);

#if TESTS
        internal static void ForgetForTest()
        {
            WaitForSave();
            _all = null;
            lock (_own) _own.Clear();
            _moves.Clear();
            _again.Clear();
            _followed.Clear();
        }
#endif
    }
}
