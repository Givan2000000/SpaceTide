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
        /// <summary>The entries are the parts of a document. Its words: the first ones in an entry, by its place; null where there are none.</summary>
        internal bool Document;
        internal Func<int, string> WordsIn;
        /// <summary>The start of a text, and whether it goes on after that.</summary>
        internal string Text;
        internal bool GoesOn;
        /// <summary>What stands around a byte of a partial text; null: nothing that can be read.</summary>
        internal Func<long, string> WordsAt;
    }

    public static partial class Recovery
    {
        const int StartOfText = 600, StartLines = 12;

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

            if (!Shows(name) && outcome?.Kind is not ("jpeg" or "png" or "gif")) return null;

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
                    if (n == 0) throw new EndOfStreamException();
                    at += n;
                }
            }
            token.ThrowIfCancellationRequested();
            // Free clusters can change between checking and selecting the file: it is not what was checked, so it is not shown as whole.
            if (outcome?.Proof is Proof.EveryByte or Proof.Structure &&
                (bytes.Length != outcome.Bytes || XxHash64.Hash(bytes, 0, bytes.Length) != outcome.Hash)) throw new InvalidDataException();
            return PreviewOf(name, bytes, token);
        }

        /// <summary>An item of the Recycle Bin, which is a file like any other.</summary>
        internal static RecoveryPreview PreviewOf(string path, string name, CancellationToken token)
        {
            using var from = new FileStream(Organize.Organizer.Long(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            if (!Shows(name) || from.Length <= 0 || from.Length > InMemory) return null;
            return PreviewOf(name, ReadIntoMemory(from).GetBuffer(), token);
        }

        internal static RecoveryPreview PreviewOf(string name, byte[] bytes, CancellationToken token)
        {
            string ext = FileChecks.Extension(name).ToLowerInvariant();
            var stream = new MemoryStream(bytes, false);
            if (ext == "zip" || DocumentParts.Knows(name)) return EntriesOf(stream, null, DocumentParts.Knows(name), token);
            if (!FileChecks.TextTypes.Contains(ext)) return new RecoveryPreview { Picture = bytes };
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var chars = new char[StartOfText + 1];
            int length = reader.ReadBlock(chars, 0, chars.Length), end = -1;
            string text = new string(chars, 0, Math.Min(length, StartOfText)).TrimEnd();
            for (int line = 0; line < StartLines && (line == 0 || end >= 0); line++) end = text.IndexOf('\n', end + 1);
            if (end >= 0) text = text.Substring(0, end).TrimEnd();
            return new RecoveryPreview { Text = text, GoesOn = length > StartOfText || end >= 0 };
        }

        /// <summary>The words around a byte of a text, in the encoding its beginning names or else the one that fits there.</summary>
        static string WordsAt(byte[] text, long at)
        {
            const int Around = 360;
            var wide = text.Length < 2 ? null : text[0] == 0xFF && text[1] == 0xFE ? Encoding.Unicode : text[0] == 0xFE && text[1] == 0xFF ? Encoding.BigEndianUnicode : null;
            int from = (int)Math.Max(0, Math.Min(at, text.Length)) & ~1, count = Math.Min(Around, text.Length - from);
            string words = (wide ?? Encoding.UTF8).GetString(text, from, count).Trim('\uFFFD', '\uFEFF');
            if (wide == null && words.IndexOf('\uFFFD') >= 0) words = Encoding.Default.GetString(text, from, count);
            return DocumentParts.Short(words.Split('\n', '\r', '\0'));
        }

        /// <summary>A kind whose complete files can be looked at.</summary>
        internal static bool Shows(string name)
        {
            string ext = FileChecks.Extension(name).ToLowerInvariant();
            return ext == "zip" || FileChecks.TextTypes.Contains(ext) || NamedPicture(name) || DocumentParts.Knows(name);
        }

        internal static bool NamedPicture(string name)
        {
            string ext = FileChecks.Extension(name).ToLowerInvariant();
            return FoundMeta.IsPicture(ext) || ext is "jpeg" or "gif" or "bmp" or "tiff" or "ico";
        }

        /// <summary>A partial file of a kind that can be looked at. Whether it opens is known once it was read.</summary>
        internal static bool HasPreview(Outcome o, string name, long size) => o?.Left != null &&
            (o.Kind == "zip" && o.Left.Of > 0 || size <= InMemory && o.Kind is "jpeg" or "png");

        /// <summary>
        /// What is left of a partial file, put together in memory the way restoring writes it.  Null: its kind has nothing to
        /// show, or it is too large for that.  Reads the drive and writes nothing.
        /// </summary>
        static RecoveryPreview PreviewOf(DeletedFiles d, int i, int clusterSize, ClusterRead read, ClusterBits inUse, Outcome o, CancellationToken token)
        {
            string name = d.PathOf(i, out _);
            bool text = o.Left?.What.StartsWith("text", StringComparison.Ordinal) == true && d.Size[i] <= InMemory, document = DocumentParts.Knows(name);
            if (!text && !HasPreview(o, name, d.Size[i])) return null;
            if (o.Kind == "zip" && !(document && d.Size[i] <= InMemory))
                lock (d.ReadTurn)
                    using (var archive = new DeletedStream(d, i, clusterSize, read, Holes(d, i, inUse), allowGaps: true)) return EntriesOf(archive, o, document, token);
            MemoryStream whole;
            lock (d.ReadTurn)
            {
                token.ThrowIfCancellationRequested();
                using var source = new DeletedStream(d, i, clusterSize, read, Holes(d, i, inUse), allowGaps: true);
                whole = ReadIntoMemory(source);
            }
            if (text) return new RecoveryPreview { WordsAt = at => WordsAt(whole.GetBuffer(), at) };
            if (o.Kind == "zip") return EntriesOf(whole, o, true, token);
            var saved = new MemoryStream();
            if (Salvage.Try(name, whole, o.Blanks, saved) == null) return null;
            token.ThrowIfCancellationRequested();
            return new RecoveryPreview { Picture = saved.ToArray(), Top = o.Left.Top };
        }

        static RecoveryPreview EntriesOf(Stream s, Outcome o, bool document, CancellationToken token)
        {
            var names = new List<(long At, string Name)>();
            var listed = Salvage.ZipList(s, s.Length, out _, (at, name) =>
            {
                token.ThrowIfCancellationRequested();
                names.Add((at, name));
            });
            if (listed == null) return null;
            RecoveryPreview Made((string Name, long Bytes, bool Missing)[] all)
            {
                // (an entry that ends in a stroke is a folder)
                int[] files = Enumerable.Range(0, all.Length).Where(i => !all[i].Name.EndsWith("/", StringComparison.Ordinal)).ToArray();
                Stream Part(int place) => place < 0 ? null : Salvage.Unpacked(s, names[place].At, listed[names[place].At]);
                string Words(int file)
                {
                    var kind = DocumentParts.Of(all[files[file]].Name).Kind;
                    if (all[files[file]].Missing || kind is DocumentParts.Kind.Other or DocumentParts.Kind.Picture) return null;
                    int strings = kind != DocumentParts.Kind.Sheet ? -1 : Array.FindIndex(all, entry => !entry.Missing && entry.Name.Equals("xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase));
                    try { return DocumentParts.Words(Part(files[file]), Part(strings)); }
                    catch (Exception ex) when (ex is IOException || ex is InvalidDataException) { return null; }
                }
                return new RecoveryPreview { Entries = files.Select(i => all[i]).ToArray(), Document = document, WordsIn = document && s is MemoryStream ? Words : null };
            }
            if (o == null) return Made(names.Select(entry => (entry.Name, listed[entry.At].Unpacked, false)).ToArray());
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
            return Made(entries);
        }
    }
}
