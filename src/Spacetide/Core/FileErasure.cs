using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core.Duplicates;

namespace Spacetide.Core
{
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal static partial class FileErasure
    {
        internal enum Method { Recycle, Delete, Zero, Random, ThreePass, SevenPass, Gutmann }
        internal const int MaxPasses = 35;
        internal const int BlockSize = 1024 * 1024 - 1; // whole three-byte patterns across block boundaries
        internal static int FixedPasses(Method method) => method switch
        {
            Method.ThreePass => 3, Method.SevenPass => 7, Method.Gutmann => 35, _ => 0
        };

        const uint DeleteAccess = 0x10000, GenericWrite = 0x40000000;

        internal class Target : IListedItem
        {
            internal Target(string path, RawFiles.BY_HANDLE_FILE_INFORMATION info, long onDisk)
            {
                Key = path;
                OnDisk = onDisk;
                Volume = info.VolumeSerialNumber;
                Id = ((long)info.IndexHigh << 32) | info.IndexLow;
                Bytes = ((long)info.SizeHigh << 32) | info.SizeLow;
                Modified = info.LastWriteTime;
                Created = info.CreationTime;
            }

            internal ListedPath Key { get; private set; }
            public string Path => Key.Full;
            internal void ShareFolder(ref string folder) => Key = Key.Share(ref folder);

            // A file needs none of a folder's review. A long list of files would otherwise carry a million empty stamps.
            sealed class FolderTarget : Target
            {
                internal readonly FileTree Tree;
                internal readonly ScannedDelete.Stamp Review;
                internal readonly int Files, Subfolders;

                internal FolderTarget(string path, ScannedDelete.Stamp stamp, FileTree scan, int node, FileTree tree)
                    : base(path, scan.Size[node], scan.Alloc[node], scan.Modified[node])
                {
                    Tree = tree;
                    Review = stamp;
                    Files = scan.Files[node];
                    Subfolders = scan.Dirs[node];
                }
            }

            Target(string path, long bytes, long onDisk, long modified) =>
                (Key, Bytes, OnDisk, Modified) = (path, bytes, onDisk, modified);

            internal static Target Reviewed(string path, FileTree folder, ScannedDelete.Stamp stamp) =>
                new FolderTarget(path, stamp, folder, folder.Root, folder);

            internal static Target Preview(string path, ScannedDelete.Stamp stamp, FileTree scan, int node) =>
                new FolderTarget(path, stamp, scan, node, null);

            /// <summary>A file as a scan has it: nothing is read of it before it is deleted, and then it must still be that file.</summary>
            internal Target(string path, FileTree scan, int node)
            {
                Key = path;
                Id = scan.IdentityOf(node);
                Bytes = scan.Size[node];
                OnDisk = scan.Has(node, NodeFlags.HardLink) ? 0 : scan.Alloc[node];
                Modified = scan.Modified[node];
                _scanned = true;
            }

            /// <summary>As a scan knows it: not when it was made, and maybe not which file of the drive it is.</summary>
            readonly bool _scanned;

            public string Name => Key.Name;
            public bool IsFolder => this is FolderTarget;
            public bool Gone { get; private set; }
            public IListedItem AsGone()
            {
                var gone = (Target)MemberwiseClone();
                gone.Gone = true;
                return gone;
            }
            long IPickedItem.Bytes => Bytes;
            long IPickedItem.FileCount => FileCount;
            long IPickedItem.Modified => Modified;
            public string Contents => Say(IsFolder ? FileCount : -1, SubfolderCount);
            /// <summary><see cref="Contents"/> in the reader's words, for so many files (-1: it is a file) and subfolders. The Delete list shows it: the page sets it.</summary>
            internal static Func<long, long, string> Say = (files, folders) => null;
            internal bool NeedsFolderReview => IsFolder && Folder == null;
            internal int FileCount => this is FolderTarget entry ? entry.Files : 1;
            internal int SubfolderCount => this is FolderTarget entry ? entry.Subfolders : 0;
            internal FileTree Folder => (this as FolderTarget)?.Tree;
            internal ScannedDelete.Stamp Stamp => this is FolderTarget entry ? entry.Review : default;
            internal readonly long Id, Bytes, Modified, Created;
            /// <summary>What its drive gets back: less than its size when it is compressed, sparse or not all there, and
            /// nothing for a file that has another name.</summary>
            internal readonly long OnDisk;
            internal readonly uint Volume;
            internal bool Same(Target now) => Bytes == now.Bytes && Modified == now.Modified &&
                (_scanned ? Id == 0 || Id == now.Id : Volume == now.Volume && Id == now.Id && Created == now.Created);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, byte[] buffer, uint length);

        /// <summary>The item is opened by exactly this name: it may end in a dot or a space or be called "nul", which
        /// Windows' own path calls read as something else.</summary>
        internal static void CheckLocalPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' ||
                path[2] != '\\' || path.IndexOf(':', 2) >= 0 || path != Copy.CopyPlan.Full(path) ||
                Native.GetDriveTypeW(path.Substring(0, 3)) is not (2 or 3))
                throw new IOException("Choose a location on a local drive.");
        }

        static SafeFileHandle TryOpen(string path, uint access, uint sharing, bool folder)
        {
            if (path?.Length == 3) throw new IOException("Choose a file on a local drive.");
            CheckLocalPath(path);
            return Native.CreateFileW(@"\\?\" + path, access | Native.FILE_READ_ATTRIBUTES, sharing, IntPtr.Zero,
                Native.OPEN_EXISTING, Native.FILE_FLAG_OPEN_REPARSE_POINT | (folder ? Native.FILE_FLAG_BACKUP_SEMANTICS : 0), IntPtr.Zero);
        }

        static SafeFileHandle Open(string path, uint access, uint sharing, bool folder = false)
        {
            var h = TryOpen(path, access, sharing, folder);
            if (h.IsInvalid) { int error = Marshal.GetLastWin32Error(); h.Dispose(); throw new Win32Exception(error); }
            return h;
        }

        static Target Inspect(string path, SafeFileHandle h, out RawFiles.BY_HANDLE_FILE_INFORMATION info)
        {
            if (!RawFiles.GetFileInformationByHandle(h, out info)) throw new Win32Exception();
            if ((info.Attributes & (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT |
                Native.FILE_ATTRIBUTE_SYSTEM | Native.FILE_ATTRIBUTE_OFFLINE | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS |
                Native.FILE_ATTRIBUTE_RECALL_ON_OPEN)) != 0)
                throw new IOException("Only ordinary files on this PC can be added. Links, system files and cloud-only files are skipped.");
            CheckOriginalLocation(path, h, "file");
            string why = Safety.WhyKept(path, false);
            if (why != null) throw new IOException(why);
            if ((info.IndexHigh | info.IndexLow) == 0) throw new IOException("The drive could not identify this file.");
            return new Target(path, info, info.Links > 1 ? 0 : Stored(h) ?? ((long)info.SizeHigh << 32 | info.SizeLow));
        }

        /// <summary>How much of the drive a file takes: its size, or less where Windows keeps it compressed or with holes; null when it does not say.</summary>
        static long? Stored(SafeFileHandle h)
        {
            const int compression = 8;   // FileCompressionInfo, which begins with that number
            var said = new byte[16];
            return GetFileInformationByHandleEx(h, compression, said, (uint)said.Length) ? BitConverter.ToInt64(said, 0) : (long?)null;
        }

        static void CheckOriginalLocation(string path, SafeFileHandle h, string kind)
        {
            // CheckLocalPath requires a local drive. Compare the same open handle as
            // a scan pick, retaining the final path limit including prefix and terminator.
            if (path.Length >= 32768 - 4 || !ScannedDelete.AtLocation(h, path, exactLocation: true))
                throw new IOException(kind == "file" ? "The file's location could not be verified. Choose the file at its original location."
                    : "The folder's location could not be verified. Choose the folder at its original location.");
        }

        internal static Target Review(string path)
        {
            using var h = Open(path, 0, Native.FILE_SHARE_ALL);
            return Inspect(path, h, out _);
        }

        // Inspect already checks the open file's attributes. Only a failed file open
        // needs a separate lookup to decide whether to review a folder instead.
        internal static Target ReviewUnlessFolder(string path)
        {
            using var h = TryOpen(path, 0, Native.FILE_SHARE_ALL, folder: false);
            if (!h.IsInvalid) return Inspect(path, h, out _);
            int error = Marshal.GetLastWin32Error();
            if ((File.GetAttributes(Organize.Organizer.Long(path)) & FileAttributes.Directory) != 0) return null;
            throw new Win32Exception(error);
        }

        internal static bool MatchesScan(Target target, FileTree tree, int node)
        {
            long id = tree.IdentityOf(node);
            return (id == 0 || id == target.Id) && (tree.Has(node, NodeFlags.LinkDuplicate) || target.Bytes == tree.Size[node]) &&
                (tree.Modified[node] == 0 || tree.Modified[node] == target.Modified);
        }

        /// <summary>A file of a scan as that has it, so that many are taken without a look at the drive for each; the few a scan
        /// does not know well enough are read there.</summary>
        internal static Target FromScan(FileTree tree, int node, string path)
        {
            const NodeFlags inspect = NodeFlags.LinkDuplicate | NodeFlags.Reparse | NodeFlags.System | NodeFlags.Offline;
            if (tree.Modified[node] != 0 && !tree.Has(node, inspect))
            {
                CheckLocalPath(path);
                return new Target(path, tree, node);
            }
            var target = Review(path);
            if (!MatchesScan(target, tree, node)) throw new IOException("This file changed since the scan. Refresh and select it again.");
            return target;
        }

        // A second stream would be unlinked without ever passing through our writer. Inspect the open file,
        // including its default stream name. An unsupported/oversized answer fails closed.
        static void CheckStreams(SafeFileHandle h)
        {
            var data = new byte[512];
            if (!GetFileInformationByHandleEx(h, 7, data, (uint)data.Length) ||
                BitConverter.ToUInt32(data, 0) != 0 || BitConverter.ToUInt32(data, 4) != 14 ||
                Encoding.Unicode.GetString(data, 24, 14) != "::$DATA")
                throw new IOException("This file cannot be overwritten reliably, because Windows stores extra data with it or keeps it in a special way.");
        }

        internal sealed class Writer : IDisposable
        {
            readonly Method _method;
            readonly bool _verify;
            readonly int _passes;
            readonly byte[] _buffer, _readBack;
            readonly RandomNumberGenerator _random;
            /// <summary>How far the run is, counted on as it writes; null for nobody who asks.</summary>
            internal FastDelete.Progress Progress;
            long _counted;
            /// <summary>The last file it was given stayed although it was written to.</summary>
            internal bool Damaged { get; private set; }

            internal Writer(Method method, int passes, bool verify = false)
            {
                if (method < Method.Delete || method > Method.Gutmann || passes < 1 || passes > MaxPasses ||
                    (FixedPasses(method) != 0 && passes != FixedPasses(method)))
                    throw new ArgumentException("Invalid deletion method or pass count.");
                _method = method;
                _verify = method != Method.Delete && (verify || method == Method.ThreePass);
                _passes = passes;
                if (method != Method.Delete) _buffer = new byte[BlockSize];
                if (_verify) _readBack = new byte[BlockSize];
                if (method >= Method.Random) _random = RandomNumberGenerator.Create();
            }

            public void Dispose() => _random?.Dispose();

            void Verify(FileStream stream, byte[] expected, CancellationToken stop, Action<long> progress)
            {
                stream.Position = 0;
                using var actual = SHA256.Create();
                int n;
                while ((n = stream.Read(_readBack, 0, _readBack.Length)) > 0)
                {
                    WorkPause.Point(stop);
                    stop.ThrowIfCancellationRequested();
                    actual.TransformBlock(_readBack, 0, n, null, 0);
                    progress(stream.Position);
                }
                actual.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                var digest = actual.Hash;
                for (int i = 0; i < expected.Length; i++)
                    if (expected[i] != digest[i]) throw new IOException("Verification of the final pass failed.");
            }

            internal void Remove(Target target, CancellationToken stop, Action<int, long> progress = null)
                => Counted(target.Bytes, () => Remove(target.Path, target, null, 0, stop, progress));

            internal void RemoveFromScan(FileTree tree, int node, string path, CancellationToken stop)
                => Counted(tree.Size[node], () => Remove(path, null, tree, node, stop, null));

            // What is not written of a file that stays is not to come either: the run is that much further all the same.
            void Counted(long bytes, Action remove)
            {
                if (Progress == null || _buffer == null) { remove(); return; }
                _counted = 0;
                try { remove(); }
                finally { Interlocked.Add(ref Progress.Written, bytes * (_passes + (_verify ? 1 : 0)) - _counted); }
            }

            // (offset: how far this pass is)
            void Wrote(int pass, long offset, long bytes)
            {
                if (Progress == null) return;
                long all = (pass - 1) * bytes + offset;
                Progress.Pass = pass;
                Interlocked.Add(ref Progress.Written, all - _counted);
                _counted = all;
            }

            SafeFileHandle Take(string path)
            {
                try { return Open(path, DeleteAccess | (_buffer != null ? GenericWrite : 0) | (_verify ? Native.GENERIC_READ : 0), 0); }
                catch (Win32Exception ex) when (_buffer != null && ex.NativeErrorCode == 5 &&
                    (File.GetAttributes(@"\\?\" + path) & FileAttributes.ReadOnly) != 0)
                { throw new IOException("This file is read-only, so it cannot be overwritten.", ex); }
            }

            void Remove(string path, Target target, FileTree tree, int node, CancellationToken stop, Action<int, long> progress)
            {
                WorkPause.Point(stop);   // between files
                stop.ThrowIfCancellationRequested();
                using var h = Take(path);
                var current = Inspect(path, h, out var info);
                if (tree == null ? !target.Same(current) : !MatchesScan(current, tree, node))
                    throw new IOException("The file changed since review. Remove it from the list and add it again.");
                FileStream stream = null;
                bool wrote = Damaged = false;
                if (Progress != null) Progress.Now = path;
                try
                {
                    if (_buffer != null)
                    {
                        if (info.Links != 1) throw new IOException("This file has more than one name (hard links), so it was not overwritten.");
                        if ((info.Attributes & (Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_ENCRYPTED)) != 0)
                            throw new IOException("Sparse, compressed and encrypted files cannot be overwritten reliably.");
                        CheckStreams(h);
                        stream = new FileStream(h, _verify ? FileAccess.ReadWrite : FileAccess.Write, 4096, false);
                        int[] patterns = OverwritePatterns.For(_method, _passes, _random);
                        using var expected = _verify ? SHA256.Create() : null;
                        for (int pass = 1; pass <= _passes; pass++)
                        {
                            stream.Position = 0;
                            int pattern = patterns[pass - 1];
                            if (pattern >= 0 && _method != Method.Zero) OverwritePatterns.Fill(_buffer, pattern, (int)Math.Min(_buffer.Length, current.Bytes));
                            for (long offset = 0; offset < current.Bytes;)
                            {
                                WorkPause.Point(stop);   // between blocks: a paused overwrite keeps the file open, and nobody else can open it
                                stop.ThrowIfCancellationRequested();
                                int n = (int)Math.Min(_buffer.Length, current.Bytes - offset);
                                if (pattern < 0) _random.GetBytes(_buffer, 0, n);
                                if (_verify && pass == _passes) expected.TransformBlock(_buffer, 0, n, null, 0);
                                wrote = true;
                                stream.Write(_buffer, 0, n);
                                offset += n;
                                Wrote(pass, offset, current.Bytes);
                                progress?.Invoke(pass, offset);
                            }
                            stream.Flush(true);
                        }
                        if (_verify)
                        {
                            expected.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                            Verify(stream, expected.Hash, stop, offset =>
                            {
                                Wrote(_passes + 1, offset, current.Bytes);
                                progress?.Invoke(_passes + 1, offset);
                            });
                        }
                    }
                    stop.ThrowIfCancellationRequested();
                    if (!ScannedDelete.Unlink(h, (FileAttributes)info.Attributes, out string error)) throw new IOException(error);
                }
                catch (Exception ex) when (wrote)
                {
                    Damaged = true;
                    Progress?.Damaged?.Invoke(path, current.Bytes);
                    throw new IOException("Overwriting started. The file may be partly or fully overwritten and still at its path. " +
                        (ex is OperationCanceledException ? "The run was stopped before this item was finished." : ex.Message), ex);
                }
                finally { stream?.Dispose(); }
            }
        }
    }
}
