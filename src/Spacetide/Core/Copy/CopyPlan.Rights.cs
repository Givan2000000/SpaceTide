using System;
using System.Collections.Generic;
using System.IO;

namespace Spacetide.Core.Copy
{
    // What a copy or move may not do without administrator rights is asked for once, and done by a second program that
    // Windows starts with them. It takes only the rest: what this run did goes along in a file.
    internal sealed partial class CopyPlan
    {
        internal const uint MakeFile = 2, MakeFolder = 4;
        const uint Read = 0x80000000, Write = 0x40000000, Delete = 0x10000;

        /// <summary>The first of what this run left undone that only an administrator may do, or null. Windows gives the same
        /// answer for a program that is running, for one: each is tried.</summary>
        internal string Locked(CopyResult result)
        {
            if (result.ErrorCount == 0 || result.Stopped || Elevation.IsAdministrator || !result.Errors.Exists(Elevation.Lacks)) return null;
            foreach (string unread in Unread)
            {
                string path = unread.Substring(0, unread.IndexOf('\n'));
                if (Elevation.Refuses(path, Read)) return path;
            }
            const int most = 1000;   // (tried, of those that failed)
            int tried = 0;
            for (int d = 0; d < Folders && tried < most; d++)
            {
                if (Move && (FolderFlags[d] & FolderShort) != 0)
                {
                    tried++;
                    if (Elevation.Refuses(From[d], Delete)) return From[d];
                }
                if (Problem[d] != null)
                {
                    tried++;
                    if (Elevation.Refuses(From[d], Read)) return From[d];
                    string above = Path.GetDirectoryName(To[d].TrimEnd('\\'));
                    if (above != null && Elevation.Refuses(above, MakeFolder, follow: true)) return above;
                }
                if (Count[d] == 0) continue;
                var part = Parts[PartOf[d]];
                bool folderTried = false;
                for (int i = First[d], end = i + Count[d]; i < end && tried < most; i++)
                {
                    bool kept = Move && part.Result[i] == Copied;
                    if (part.Result[i] != Failed && !kept) continue;
                    tried++;
                    string file = PathOf(d, part, i), there = Join(To[d], part.Name(i));
                    if (Elevation.Refuses(file, Read) || Move && Elevation.Refuses(file, Delete)) return file;
                    if (kept) continue;
                    if (!folderTried && Elevation.Refuses(To[d], MakeFile, follow: true)) return To[d];
                    folderTried = true;
                    if (Elevation.Refuses(there, Write | Delete)) return there;
                }
            }
            return null;
        }

        // Copies a check found not to be like their originals, by part and index.
        HashSet<long> _damaged;
        internal bool Damaged(int part, int index) => _damaged != null && _damaged.Contains(Key(part, index));

        internal void Judged(int part, int index, bool good)
        {
            if (good && _damaged == null) return;
            lock (this)
                if (good) _damaged.Remove(Key(part, index));
                else (_damaged ??= new HashSet<long>()).Add(Key(part, index));
        }

        /// <summary>Something of a folder itself was not done: it could not be read, made or moved, or it stayed.</summary>
        internal bool FolderFailed(int d) => Problem[d] != null || (FolderFlags[d] & FolderShort) != 0;

        /// <summary>The first files that stayed because their names were taken, and the size of all of them.</summary>
        /// <param name="off">A file taken off the run, by folder, part and place.</param>
        internal List<(string Path, long Size, long Modified)> Stayed(Func<int, int, int, bool> off, out long bytes)
        {
            const int most = 1000;
            var stayed = new List<(string, long, long)>();
            bytes = 0;
            for (int d = 0; d < Folders; d++)
            {
                if (Count[d] == 0) continue;
                var part = Parts[PartOf[d]];
                for (int i = First[d], end = i + Count[d]; i < end; i++)
                {
                    if ((part.Flags[i] & Leave) == 0 && (part.Result[i] != Skipped || off(d, PartOf[d], i))) continue;
                    bytes += part.Size[i];
                    if (stayed.Count < most) stayed.Add((PathOf(d, part, i), part.Size[i], part.Modified[i]));
                }
            }
            return stayed;
        }

        /// <summary>What a run with administrator rights did, for the one that asked for it.</summary>
        /// <param name="picked">The items it was given.</param>
        /// <param name="skips">The files skipped one by one.</param>
        internal Report Told(CopyResult result, string[] picked, CopyItems skips = null)
        {
            var report = new Report { Did = result, Left = Rest((d, part, i) => false, settled: true, skips) };
            var items = new CopyItems(this, picked);
            for (int k = 0; k < picked.Length; k++)
            {
                bool before = !items.Planned(k) && _before?.Contains(picked[k]) == true, stays = before && _earlier.Stays.Contains(picked[k]);
                report.Ways[picked[k]] = (!before ? items.How(k, result, skips) : stays ? Went.Left : Went.All, before ? !stays : items.Did(k, result));
            }
            report.Skipped = Stayed((d, part, i) => skips?.Skipped(part, i) == true, out report.SkippedBytes);
            // (what it put over a copy of the run before is counted there)
            for (int d = 0; _earlier?.Copies.Count > 0 && d < Folders; d++)
                for (int i = First[d], end = i + Count[d]; i < end; i++)
                {
                    var part = Parts[PartOf[d]];
                    if ((part.Flags[i] & Mine) == 0 || part.Result[i] is not (Moved or Copied)) continue;
                    report.AgainBytes += part.Size[i];
                    if (!Move) report.Again++;
                }
            return report;
        }

        /// <summary>A name as Windows has it: there can be half a character in it, which an encoding refuses or puts another for.</summary>
        internal static byte[] Raw(string text)
        {
            var bytes = new byte[text.Length * sizeof(char)];
            Buffer.BlockCopy(text.ToCharArray(), 0, bytes, 0, bytes.Length);
            return bytes;
        }

        static void Put(BinaryWriter to, string text)
        {
            to.Write(text.Length);
            to.Write(Raw(text));
        }

        static string Next(BinaryReader from)
        {
            var text = new char[from.ReadInt32()];
#if NATIVE_PASTE
            // Read the raw UTF-16 directly, including unpaired surrogate code units.
            from.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(text.AsSpan()));
#else
            var bytes = from.ReadBytes(text.Length * sizeof(char));
            if (bytes.Length < text.Length * sizeof(char)) throw new EndOfStreamException();
            Buffer.BlockCopy(bytes, 0, text, 0, bytes.Length);
#endif
            return new string(text);
        }

        internal sealed class Report
        {
            /// <summary>What it left, for a run after it.</summary>
            internal Earlier Left;
            internal CopyResult Did;
            /// <summary>What became of each item, and whether anything of it was done.</summary>
            internal readonly Dictionary<string, (Went Way, bool Some)> Ways = new Dictionary<string, (Went, bool)>(StringComparer.OrdinalIgnoreCase);
            /// <summary>The first files it left because their names were taken, and the size of all of them.</summary>
            internal List<(string Path, long Size, long Modified)> Skipped = new List<(string, long, long)>();
            internal long SkippedBytes;
            /// <summary>The files, and their size, that it copied once more over a copy of the run before.</summary>
            internal long Again, AgainBytes;

            // The figures of a result, always in this order.
            static void Pass(CopyResult r, Func<long, long> one)
            {
                r.Files = one(r.Files); r.Moved = one(r.Moved); r.Removed = one(r.Removed); r.Bytes = one(r.Bytes);
                r.Checked = one(r.Checked); r.FoldersMoved = one(r.FoldersMoved); r.Failed = one(r.Failed); r.Kept = one(r.Kept);
                r.KeptLocked = one(r.KeptLocked); r.KeptByStop = one(r.KeptByStop); r.Skipped = one(r.Skipped); r.TakenOff = one(r.TakenOff);
                r.DatesLeft = one(r.DatesLeft); r.StreamsLost = one(r.StreamsLost); r.LinksLeft = one(r.LinksLeft);
                r.VerificationFailures = one(r.VerificationFailures); r.ErrorCount = one(r.ErrorCount);
                r.Move = one(r.Move ? 1 : 0) != 0; r.Verified = one(r.Verified ? 1 : 0) != 0;
                r.Stopped = one(r.Stopped ? 1 : 0) != 0; r.NoAnswer = one(r.NoAnswer ? 1 : 0) != 0;
            }

            internal byte[] Saved()
            {
                var bytes = new MemoryStream();
                using var to = new BinaryWriter(bytes);
                Left.Save(to);
                Pass(Did, n => { to.Write(n); return n; });
                to.Write(Did.Errors.Count);
                foreach (string error in Did.Errors) Put(to, error);
                to.Write(Ways.Count);
                foreach (var item in Ways)
                {
                    Put(to, item.Key);
                    to.Write((byte)item.Value.Way);
                    to.Write(item.Value.Some);
                }
                to.Write(Skipped.Count);
                foreach (var (path, size, modified) in Skipped)
                {
                    Put(to, path);
                    to.Write(size);
                    to.Write(modified);
                }
                to.Write(SkippedBytes);
                to.Write(Again);
                to.Write(AgainBytes);
                to.Flush();
                return bytes.ToArray();
            }

            internal static Report Load(BinaryReader from)
            {
                var report = new Report { Left = Earlier.Load(from), Did = new CopyResult() };
                Pass(report.Did, _ => from.ReadInt64());
                for (int n = from.ReadInt32(); n > 0; n--) report.Did.Errors.Add(Next(from));
                for (int n = from.ReadInt32(); n > 0; n--) report.Ways[Next(from)] = ((Went)from.ReadByte(), from.ReadBoolean());
                for (int n = from.ReadInt32(); n > 0; n--) report.Skipped.Add((Next(from), from.ReadInt64(), from.ReadInt64()));
                report.SkippedBytes = from.ReadInt64();
                report.Again = from.ReadInt64();
                report.AgainBytes = from.ReadInt64();
                return report;
            }

            /// <summary>The last report in what was said: one checked after it was copied is told of again. Null for none.</summary>
            internal static Report Last(Stream said)
            {
                using var from = new BinaryReader(said);
                Report last = null;
                try { while (said.Position < said.Length) last = Load(from); }
                catch (EndOfStreamException) { }   // (it ended while it told: what it said before counts)
                return last;
            }
        }

        internal sealed partial class Earlier
        {
            internal byte[] Saved()
            {
                var bytes = new MemoryStream();
                using var to = new BinaryWriter(bytes);
                Save(to);
                to.Flush();
                return bytes.ToArray();
            }

            internal void Save(BinaryWriter to)
            {
                to.Write(Files);
                to.Write(ByHand);
                to.Write(To.Count);
                foreach (var went in To)
                {
                    Put(to, went.Key);
                    Put(to, went.Value);
                }
                to.Write(Done.Count);
                foreach (var done in Done)
                {
                    Put(to, done.Key);
                    to.Write(done.Value?.Count ?? -1);
                    if (done.Value != null) foreach (string name in done.Value) Put(to, name);
                }
                to.Write(Copies.Count);
                foreach (var copy in Copies)
                {
                    Put(to, copy.Key);
                    Put(to, copy.Value);
                }
                foreach (var picked in new[] { Whole, Stays })
                {
                    to.Write(picked.Count);
                    foreach (string path in picked) Put(to, path);
                }
            }

            /// <summary>For files that each have a place of their own: moved there, and nowhere else.</summary>
            /// <param name="copied">Whether a file is there already, and only its original stayed.</param>
            internal static Earlier Sorted(IEnumerable<(string From, string To)> files, Func<string, bool> copied = null)
            {
                var sorted = new Earlier();
                foreach (var (from, to) in files)
                {
                    sorted.To[from] = to;
                    if (copied?.Invoke(from) == true) sorted.Copies[CopyKey(from, true)] = Path.GetFileName(to);
                }
                return sorted;
            }

            /// <summary>Whether a picked item that is no longer there is where that run moved it.</summary>
            internal bool Took(string path, string target)
            {
                if (Whole.Contains(path)) return To.TryGetValue(path, out string went) && Directory.Exists(Organize.Organizer.Long(went));
                string folder = Path.GetDirectoryName(path);
                // (a sorted file has a folder of its own)
                return folder != null && Done.TryGetValue(DoneKey(CopyPlan.Trim(folder), FolderOf(path) ?? target, loose: true), out var done) &&
                    (done == null || done.Contains(Path.GetFileName(path)));
            }

            /// <summary>The folder a picked file has of its own, or null: it goes into the one of the run.</summary>
            internal string FolderOf(string file) => To.TryGetValue(file, out string to) && Path.IsPathRooted(to) ? Path.GetDirectoryName(to) : null;

            /// <summary>... which may not be there yet.</summary>
            internal void MakeFolders()
            {
                foreach (string file in To.Keys)
                    if (FolderOf(file) is string folder) Directory.CreateDirectory(folder);
            }

            internal static Earlier Load(string file)
            {
                using var from = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read));
                return Load(from);
            }

            internal static Earlier Load(BinaryReader from)
            {
                var earlier = new Earlier { Files = from.ReadInt64(), ByHand = from.ReadInt64() };
                for (int n = from.ReadInt32(); n > 0; n--) earlier.To[Next(from)] = Next(from);
                for (int n = from.ReadInt32(); n > 0; n--)
                {
                    string folder = Next(from);
                    int names = from.ReadInt32();
                    var done = names < 0 ? null : Names(loose: folder.IndexOf(Own) >= 0);
                    for (; names > 0; names--) done.Add(Next(from));
                    earlier.Done[folder] = done;
                }
                for (int n = from.ReadInt32(); n > 0; n--) earlier.Copies[Next(from)] = Next(from);
                foreach (var picked in new[] { earlier.Whole, earlier.Stays })
                    for (int n = from.ReadInt32(); n > 0; n--) picked.Add(Next(from));
                return earlier;
            }
        }
    }
}
