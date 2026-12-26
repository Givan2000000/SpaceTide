using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core.Duplicates;

namespace Spacetide.Core.Recover
{
    /// <summary>What can be seen of a deleted file, before it is saved: one of the three.</summary>
    internal sealed class RecoveryPreview
    {
        /// <summary>The picture as it will be saved, and how much of its height is there (1: what is missing is spread over it).</summary>
        internal byte[] Picture;
        internal double Top = 1;
        /// <summary>The entries of an archive, the missing ones among them.</summary>
        internal (string Name, long Bytes, bool Missing)[] Entries;
        /// <summary>The beginning of the text, or the part around the first gap.</summary>
        internal string Text;
    }

    public static partial class Recovery
    {
        const int PreviewText = 4000;

        /// <summary>Read only from the source that the check identified. The original path may now be another file.</summary>
        internal static RecoveryPreview PreviewOf(DeletedSearch search, int file, FreeSpace free, int found, string name, Outcome outcome, CancellationToken token)
        {
            bool Read(long cluster, int count, byte[] buffer)
            {
                token.ThrowIfCancellationRequested();
                return search.Read(cluster, count, buffer);
            }
            var files = search.Files;
            token.ThrowIfCancellationRequested();
            if (found < 0 && outcome?.Proof is not (Proof.Partly or Proof.InRecord or Proof.EveryByte or Proof.Structure or Proof.RestorePoint))
                return null;
            if (outcome?.Proof == Proof.Partly)
                return PreviewOf(files, file, search.ClusterSize, Read, search.InUse, outcome, token);

            string ext = FileChecks.Extension(name).ToLowerInvariant();
            bool text = FileChecks.TextTypes.Contains(ext), zip = ext == "zip";
            if (!text && !zip && !FoundMeta.IsPicture(ext) && ext is not ("jpeg" or "gif" or "bmp" or "tiff" or "ico") &&
                outcome?.Kind is not ("jpeg" or "png" or "gif")) return null;

            // Resident files share a brief verdict, never another file's bytes or hash.
            byte[] bytes;
            lock (files.ReadTurn)
            {
                token.ThrowIfCancellationRequested();
                using Stream from = found >= 0 ? free.Open(found)
                    : outcome.Proof == Proof.RestorePoint ? RestorePoints.Open(outcome.Copy)
                    : new DeletedStream(files, file, search.ClusterSize, Read, Holes(files, file, search.InUse), allowGaps: true);
                if (from.Length <= 0 || from.Length > InMemory) return null;
                bytes = new byte[(int)from.Length];
                for (int at = 0; at < bytes.Length;)
                {
                    token.ThrowIfCancellationRequested();
                    int n = from.Read(bytes, at, Math.Min(1 << 20, bytes.Length - at));
                    if (n == 0) return null;
                    at += n;
                }
            }
            token.ThrowIfCancellationRequested();
            // Free clusters can change between checking and selecting the file.
            if (outcome?.Proof is Proof.EveryByte or Proof.Structure &&
                (bytes.Length != outcome.Bytes || XxHash64.Hash(bytes, 0, bytes.Length) != outcome.Hash)) return null;
            using var stream = new MemoryStream(bytes, false);
            if (zip) return EntriesOf(stream, null, token);
            if (!text) return new RecoveryPreview { Picture = bytes };
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var chars = new char[PreviewText];
            int length = reader.ReadBlock(chars, 0, chars.Length);
            return new RecoveryPreview { Text = new string(chars, 0, length) };
        }

        /// <summary>
        /// What is left of a partial file, put together in memory the way restoring writes it.  Null: its kind has nothing to
        /// show, or it is too large for that.  Reads the drive and writes nothing.
        /// </summary>
        static RecoveryPreview PreviewOf(DeletedFiles d, int i, int clusterSize, ClusterRead read, ClusterBits inUse, Outcome o, CancellationToken token)
        {
            if (o.Left == null) return null;
            string name = d.PathOf(i, out _);
            if (o.Kind == "zip" && o.Left.Of > 0)
                lock (d.ReadTurn)
                    using (var archive = new DeletedStream(d, i, clusterSize, read, Holes(d, i, inUse), allowGaps: true)) return EntriesOf(archive, o, token);
            bool picture = o.Kind == "jpeg" || o.Kind == "png";
            if (!picture && !o.Left.What.StartsWith("text", StringComparison.Ordinal) || d.Size[i] > InMemory) return null;
            MemoryStream whole;
            lock (d.ReadTurn)
            {
                token.ThrowIfCancellationRequested();
                using var source = new DeletedStream(d, i, clusterSize, read, Holes(d, i, inUse), allowGaps: true);
                whole = ReadIntoMemory(source);
            }
            var saved = new MemoryStream();
            if (Salvage.Try(name, whole, o.Blanks, saved) == null) return null;
            token.ThrowIfCancellationRequested();
            if (picture) return new RecoveryPreview { Picture = saved.ToArray(), Top = o.Left.What.Contains(": the top ") ? o.Left.Kept / (double)Math.Max(1, o.Left.Of) : 1 };
            return new RecoveryPreview { Text = AroundGap(saved) };
        }

        static RecoveryPreview EntriesOf(Stream s, Outcome o, CancellationToken token)
        {
            var names = new List<(long At, string Name)>();
            var listed = Salvage.ZipList(s, s.Length, out _, (at, name) =>
            {
                token.ThrowIfCancellationRequested();
                names.Add((at, name));
            });
            if (listed == null) return null;
            if (o == null)
                return new RecoveryPreview { Entries = names.Where(entry => !entry.Name.EndsWith("/", StringComparison.Ordinal))
                    .Select(entry => (entry.Name, listed[entry.At].Unpacked, false)).ToArray() };
            names.Sort((a, b) => a.At.CompareTo(b.At));
            var damage = o.Ranges().ToArray();
            bool Damaged(int k)
            {
                long end = k + 1 < names.Count ? names[k + 1].At : s.Length;
                return damage.Any(part => part.Start < end && part.End > names[k].At);
            }
            var entries = new (string Name, long Bytes, bool Missing)[names.Count];
            int missing = 0;
            // Only the entries that lie where something is gone are unpacked once more - all of them, where that does not
            // come to what the check counted.
            foreach (bool all in new[] { false, true })
            {
                missing = 0;
                for (int k = 0; k < entries.Length; k++)
                {
                    token.ThrowIfCancellationRequested();
                    bool gone = (all || Damaged(k)) && Salvage.EntryAt(s, names[k].At, s.Length, listed, o.Blanks) == null;
                    if (gone) missing++;
                    entries[k] = (names[k].Name, listed[names[k].At].Unpacked, gone);
                }
                if (missing == o.Left.Of - o.Left.Kept) break;
            }
            return new RecoveryPreview { Entries = Array.FindAll(entries, entry => !entry.Name.EndsWith("/", StringComparison.Ordinal)) };
        }

        static string AroundGap(MemoryStream saved)
        {
            saved.Position = 0;
            string text;
            using (var reader = new StreamReader(saved, Encoding.UTF8)) text = reader.ReadToEnd();
            if (text.IndexOf('\uFFFD') >= 0) text = Encoding.Default.GetString(saved.ToArray());
            int gap = Math.Max(0, text.IndexOf("[... ", StringComparison.Ordinal)), from = Math.Max(0, Math.Min(gap - PreviewText / 3, text.Length - PreviewText));
            if (from > 0) from = text.IndexOf('\n', from, Math.Min(gap - from, text.Length - from)) + 1 is int line && line > 0 ? line : from;
            return text.Substring(from, Math.Min(PreviewText, text.Length - from)).Trim();
        }
    }
}
