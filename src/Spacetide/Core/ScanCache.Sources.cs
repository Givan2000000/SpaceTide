using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Spacetide.Core.Duplicates;

namespace Spacetide.Core
{
    public static unsafe partial class ScanCache
    {
        // Optional, between drive timings and the NTFS index. Older files have no source identities.
        // Never guess them from what occupies a drive letter when the file is opened.
        const ulong SourceTag = 0x314352534353;    // SCSRC1
        const int SourceLimit = 16 << 20;

        static ulong SourceChecksum(byte[] data, int length)
        {
            var hash = new XxHash64();
            hash.Update(data, 0, length);
            return hash.Digest();
        }

        /// <param name="drives">What each drive brought is written as well.</param>
        static void WriteSources(BinaryWriter writer, FileTree tree, bool drives)
        {
            using var data = new MemoryStream();
            using var w = new BinaryWriter(data, Encoding.UTF8, leaveOpen: true);
            void Strings(string[] values)
            {
                w.Write(values.Length);
                foreach (string value in values) w.Write(value);
            }
            void Source(string path, FileTree.DriveFacts f)
            {
                w.Write(path);
                w.Write(f.Serial);
                w.Write(f.External);
                w.Write(f.Identity.Serial);
                w.Write(f.Identity.File);
                w.Write(f.Identity.Created);
                w.Write(f.Identity.Written);
                Strings(f.Methods);
                Strings(f.FileSystems);
                w.Write(f.Denied);
                w.Write(f.Orphans);
                w.Write(f.HardLinks);
                w.Write(f.HardLinkBytes);
                w.Write(f.Threads);
                w.Write(f.FastScanFailed);
                w.Write(f.Time.Ticks);
            }

            w.Write(tree.RootPath);
            w.Write(tree.RequestedPath ?? "");
            w.Write(tree.Count);
            w.Write(drives ? tree.FactsByDrive.Count : 0);
            if (drives)
                foreach (var pair in tree.FactsByDrive)
                {
                    Source(pair.Key, pair.Value);
                    var folders = pair.Value.Folders;
                    w.Write(folders?.Count ?? 0);
                    if (folders != null)
                        foreach (var folder in folders) Source(folder.Key, folder.Value);
                }
            w.Write(tree.PartUsedBytes?.Count ?? 0);
            if (tree.PartUsedBytes != null)
                foreach (var pair in tree.PartUsedBytes)
                {
                    w.Write(pair.Key);
                    w.Write(pair.Value);
                }
            // (only where the locations were scanned at different times)
            if (tree.PartTimes is { } times)
            {
                w.Write(times.Count);
                foreach (var pair in times)
                {
                    w.Write(pair.Key);
                    w.Write(pair.Value.ToBinary());
                }
            }
            w.Flush();
            if (data.Length > SourceLimit) return;
            int length = (int)data.Length;
            writer.Write(SourceTag);
            writer.Write(length);
            writer.Write(data.GetBuffer(), 0, length);
            writer.Write(SourceChecksum(data.GetBuffer(), length));
            writer.Write(SourceTag);
        }

        // Optional, after the sources: what SpaceTide deleted or changed in the scan and no scan has recorded yet.
        const ulong EditTag = 0x315444454353;    // SCEDT1

        static void WriteEdits(BinaryWriter writer, DateTime recorded, FileTree.Edit[] edits)
        {
            using var data = new MemoryStream();
            using var w = new BinaryWriter(data);
            w.Write(recorded.ToBinary());
            foreach (var edit in edits)
            {
                w.Write(edit.Id);
                w.Write(edit.Size);
                w.Write(edit.Alloc);
            }
            w.Flush();
            int length = (int)data.Length;
            writer.Write(EditTag);
            writer.Write(length);
            writer.Write(data.GetBuffer(), 0, length);
            writer.Write(SourceChecksum(data.GetBuffer(), length));
            writer.Write(EditTag);
        }

        static void ReadEdits(BinaryReader reader, FileTree tree, int nodes)
        {
            var stream = reader.BaseStream;
            if (stream.Length - stream.Position < 8) return;
            if (reader.ReadUInt64() != EditTag)
            {
                stream.Position -= 8;   // the NTFS index
                return;
            }
            const int Each = 20;
            int length = reader.ReadInt32();
            if (length < 8 + Each || (length - 8) % Each != 0 || length > stream.Length - stream.Position - 16) throw new InvalidDataException("Invalid length of the saved changes.");
            byte[] bytes = reader.ReadBytes(length);
            if (bytes.Length != length || reader.ReadUInt64() != SourceChecksum(bytes, length) || reader.ReadUInt64() != EditTag)
                throw new InvalidDataException("The saved changes are incomplete or damaged.");
            using var r = new BinaryReader(new MemoryStream(bytes, writable: false));
            var recorded = DateTime.FromBinary(r.ReadInt64());
            var edits = new FileTree.Edit[(length - 8) / Each];
            for (int i = 0; i < edits.Length; i++)
            {
                edits[i] = new FileTree.Edit { Id = r.ReadInt32(), Size = r.ReadInt64(), Alloc = r.ReadInt64() };
                if ((edits[i].Id < 0 ? ~edits[i].Id : edits[i].Id) >= nodes) throw new InvalidDataException("The saved changes belong to another scan.");
            }
            tree.Reopened(recorded, edits);
        }

        static void ReadSources(BinaryReader reader, FileTree tree)
        {
            var stream = reader.BaseStream;
            if (stream.Length - stream.Position < 8) return;
            if (reader.ReadUInt64() != SourceTag)
            {
                stream.Position -= 8;   // existing NTFS appendix
                return;
            }
            int length = reader.ReadInt32();
            if (length <= 0 || length > SourceLimit || length > stream.Length - stream.Position - 16)
                throw new InvalidDataException("Invalid source data length.");
            byte[] bytes = reader.ReadBytes(length);
            if (bytes.Length != length || reader.ReadUInt64() != SourceChecksum(bytes, length) || reader.ReadUInt64() != SourceTag)
                throw new InvalidDataException("The saved scan sources are incomplete or damaged.");

            using var r = new BinaryReader(new MemoryStream(bytes, writable: false));
            int Count()
            {
                int n = r.ReadInt32();
                if (n < 0 || n > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException("Invalid source count.");
                return n;
            }
            string[] Strings()
            {
                var values = new string[Count()];
                for (int i = 0; i < values.Length; i++) values[i] = r.ReadString();
                return values;
            }
            FileTree.DriveFacts Source() => new FileTree.DriveFacts
            {
                Serial = r.ReadUInt32(), External = r.ReadBoolean(),
                Identity = (r.ReadUInt32(), r.ReadUInt64(), r.ReadInt64(), r.ReadInt64()),
                Methods = Strings(), FileSystems = Strings(),
                Denied = r.ReadInt32(), Orphans = r.ReadInt32(), HardLinks = r.ReadInt32(),
                HardLinkBytes = r.ReadInt64(), Threads = r.ReadInt32(), FastScanFailed = r.ReadBoolean(),
                Time = TimeSpan.FromTicks(r.ReadInt64())
            };

            if (r.ReadString() != tree.RootPath || r.ReadString() != tree.RequestedPath || r.ReadInt32() != tree.Count)
                throw new InvalidDataException("The saved sources belong to another scan.");
            var drives = new Dictionary<string, FileTree.DriveFacts>(StringComparer.OrdinalIgnoreCase);
            for (int i = Count(); i > 0; i--)
            {
                string root = r.ReadString();
                var drive = Source();
                drives.Add(root, drive);
                int folders = Count();
                if (folders == 0) continue;
                drive.Folders = new Dictionary<string, FileTree.DriveFacts>(StringComparer.OrdinalIgnoreCase);
                for (int j = 0; j < folders; j++) drive.Folders.Add(r.ReadString(), Source());
            }
            int used = Count();
            if (used > 0)
            {
                tree.PartUsedBytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < used; i++) tree.PartUsedBytes.Add(r.ReadString(), r.ReadInt64());
            }
            if (r.BaseStream.Position != length)
            {
                tree.PartTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                for (int i = Count(); i > 0; i--) tree.PartTimes.Add(r.ReadString(), DateTime.FromBinary(r.ReadInt64()));
            }
            if (r.BaseStream.Position != length) throw new InvalidDataException("Unexpected data after the saved sources.");
            if (drives.Count > 0) tree.FactsByDrive = drives;
        }
    }
}
