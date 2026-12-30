using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Organize;

namespace Spacetide.Core
{
    // File browsers display a snapshot. Only names in that snapshot are eligible, even inside a selected folder.
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal static class ScannedDelete
    {
        internal readonly struct Stamp
        {
            readonly long _id, _created, _modified, _size;
            readonly uint _volume;

            internal Stamp(RawFiles.BY_HANDLE_FILE_INFORMATION info)
            {
                _id = ((long)info.IndexHigh << 32) | info.IndexLow;
                _volume = info.VolumeSerialNumber;
                _created = info.CreationTime;
                _modified = info.LastWriteTime;
                _size = ((long)info.SizeHigh << 32) | info.SizeLow;
            }

            bool SameObject(Stamp other) => _id == other._id && _volume == other._volume && _created == other._created;

            internal bool IdentifiesSameObject(Stamp other) => _id != 0 && SameObject(other);

            internal bool Matches(Stamp other) => SameObject(other) && _modified == other._modified && _size == other._size;
        }

        const uint DeleteAccess = 0x10000;
        const string Changed = "The item changed since the scan. Refresh and select it again.";

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, ref uint info, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out long attributesAndTag, uint size);

        [DllImport("ntdll.dll")]
        static extern int RtlNtStatusToDosError(int status);

        static unsafe SafeFileHandle OpenChild(SafeFileHandle parent, string leaf)
        {
            if (leaf.Length == 0 || leaf.Length > ushort.MaxValue / 2 || leaf == "." || leaf == ".." ||
                leaf.IndexOf('\\') >= 0 || leaf.IndexOf('/') >= 0 || leaf.IndexOf(':') >= 0) throw new IOException(Changed);
            fixed (char* p = leaf)
            {
                var name = new Native.UNICODE_STRING { Length = (ushort)(leaf.Length * 2), MaximumLength = (ushort)(leaf.Length * 2), Buffer = (IntPtr)p };
                var oa = new Native.OBJECT_ATTRIBUTES { Length = sizeof(Native.OBJECT_ATTRIBUTES), RootDirectory = parent.DangerousGetHandle(), ObjectName = (IntPtr)(&name) };
                int status = Native.NtOpenFile(out IntPtr h, DeleteAccess | Native.FILE_READ_ATTRIBUTES | Native.SYNCHRONIZE,
                    ref oa, out _, Native.FILE_SHARE_READ, Native.FILE_SYNCHRONOUS_IO_NONALERT | Native.FILE_OPEN_REPARSE_POINT | Native.FILE_OPEN_FOR_BACKUP_INTENT);
                if (status != 0) throw new Win32Exception(RtlNtStatusToDosError(status));
                return new SafeFileHandle(h, true);
            }
        }

        static SafeFileHandle Open(FileTree tree, int node, string path, bool remove, SafeFileHandle parent, string leaf,
            out RawFiles.BY_HANDLE_FILE_INFORMATION info, bool listDirectory = false, bool exactLocation = false)
        {
            var flags = tree.Flags[node];
            if ((flags & (NodeFlags.Exists | NodeFlags.Deleted | NodeFlags.Virtual | NodeFlags.Metadata)) != NodeFlags.Exists)
                throw new IOException(Changed);
            var h = parent != null ? OpenChild(parent, leaf) : Native.CreateFileW(Organizer.Long(path), Native.FILE_READ_ATTRIBUTES | (remove ? DeleteAccess : 0) | (listDirectory ? 1u : 0),
                remove || listDirectory ? Native.FILE_SHARE_READ : Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING,
                Native.FILE_FLAG_OPEN_REPARSE_POINT | Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            try
            {
                if (h.IsInvalid || !RawFiles.GetFileInformationByHandle(h, out info)) throw new Win32Exception();
                bool dir = tree.IsDir(node);
                long expectedId = tree.IdentityOf(node);
                long id = ((long)info.IndexHigh << 32) | info.IndexLow;
                // Windows shows programs no reparse point on a file it stores in its own way (a OneDrive file, one it
                // compressed itself), and a Fast scan reads it from the drive all the same: asking for the two to be
                // equal refused every such file as changed.  A change is a link the scan did not have, or a junction
                // the scan had where there is none now.
                bool link = (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && !CloudFiles.IsTagged(h);
                if (dir != ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) ||
                    (link ? !tree.Has(node, NodeFlags.Reparse) : tree.Has(node, NodeFlags.Junction)) ||
                    (expectedId != 0 && expectedId != id) ||
                    (!dir && (tree.Modified[node] != 0 && tree.Modified[node] != info.LastWriteTime ||
                        !tree.Has(node, NodeFlags.LinkDuplicate) && tree.Size[node] != (((long)info.SizeHigh << 32) | info.SizeLow))))
                    throw new IOException(Changed);

                if (dir && link && !tree.Has(node, NodeFlags.Junction) &&
                    (!GetFileInformationByHandleEx(h, 9, out long tag, 8) || ((tag >> 32) & 0x20000000) != 0))
                    throw new IOException(Changed);
                if (parent == null) CheckLocation(tree, node, path, h, exactLocation);
                return h;
            }
            catch { h.Dispose(); throw; }
        }

        internal static unsafe bool AtLocation(SafeFileHandle file, string expected, bool exactLocation)
        {
            // Most names are an exact match after the extended path prefix.
            // Compare in place and keep the full path rules for all other cases.
            const int local = 512;
            int capacity = Math.Max(local, expected.Length + 16);
            char* small = stackalloc char[local];
            fixed (char* large = capacity > local ? new char[capacity] : null)
            {
                char* path = large == null ? small : large;
                uint n = Native.GetFinalPathNameByHandleW(file, path, (uint)capacity, 0);
                if (n == 0 || n >= capacity) return false;
                if (expected.Length >= 3 && expected[1] == ':' && expected[2] == '\\' && n == expected.Length + 4 &&
                    path[0] == '\\' && path[1] == '\\' && path[2] == '?' && path[3] == '\\')
                {
                    fixed (char* name = expected)
                        if (Copy.CopyNative.Same((byte*)(path + 4), (byte*)name, expected.Length * 2)) return true;
                }
                string resolved = new string(path, 0, (int)n);
                return string.Equals(resolved, Organizer.Long(expected), StringComparison.OrdinalIgnoreCase) ||
                    (!exactLocation && Safety.IsOnMappedDrive(expected, resolved));
            }
        }

        /// <param name="stays">The item is only compared with, so that it may be one that is never deleted.</param>
        internal static void CheckLocation(FileTree tree, int node, string path, SafeFileHandle h, bool exactLocation = false, bool stays = false)
        {
            // A junction inserted above the selected name must not redirect an old scan. A scan started
            // through a junction legitimately uses the resolved scan root. Check the same open handle.
            string expected = exactLocation ? path : Safety.RealOf(tree, node, path) ?? path;
            if (!AtLocation(h, expected, exactLocation))
                throw new IOException("The item's location changed or could not be verified.");
            if (stays) return;
            string reason = Safety.WhyKept(expected, tree.IsDir(node));
            if (reason != null) throw new IOException(reason);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetFileAttributesW(string path, uint attributes);

#if TESTS
        /// <summary>For the tests: as on a drive that knows only the plain way to delete (FAT, exFAT, many network drives).</summary>
        [ThreadStatic] internal static bool PlainOnly;
#endif

        /// <summary>Only the opened name, without changing attributes that other hard links share.</summary>
        internal static bool UnlinkHandle(SafeFileHandle file)
        {
            const uint Delete = 0x1, PosixSemantics = 0x2, IgnoreReadOnly = 0x10;
            uint disposition = Delete | PosixSemantics | IgnoreReadOnly;
#if TESTS
            if (!PlainOnly)
#endif
                if (SetFileInformationByHandle(file, 21, ref disposition, 4)) return true;
            disposition = Delete;
            return SetFileInformationByHandle(file, 4, ref disposition, 1);
        }

        /// <summary>
        /// Marks an open file or folder to go when it is closed.  Windows' newer call takes read-only files too, and
        /// the name goes at once, even while another program still reads the file, so that the folder it was in can go
        /// as well.  FAT, exFAT and many network drives know only the plain call, which refuses a read-only file: the
        /// attribute is lifted for it, and put back when the file stays after all.
        /// </summary>
        internal static bool Unlink(SafeFileHandle file, FileAttributes attributes, out string error)
        {
            const uint Settable = 0x3127, Normal = 0x80;
            error = null;
            if (UnlinkHandle(file)) return true;
            var refused = new Win32Exception();
            if ((attributes & FileAttributes.ReadOnly) != 0 && Native.FinalPath(file) is string path)
            {
                uint disposition = 1;
                // the open file keeps its name to itself: nothing else can be at this path meanwhile
                uint own = (uint)attributes & Settable, writable = own & ~Native.FILE_ATTRIBUTE_READONLY;
                if (SetFileAttributesW(path, writable == 0 ? Normal : writable))
                {
                    if (SetFileInformationByHandle(file, 4, ref disposition, 1)) return true;
                    refused = new Win32Exception();
                    SetFileAttributesW(path, own);
                }
            }
            error = ShellRecycle.Failure(refused);
            return false;
        }

        internal static Stamp Review(FileTree tree, int node, string path, bool exactLocation = false)
        {
            if (!Safety.CanDelete(tree, node, path, out string reason)) throw new IOException(reason);
            using var handle = Open(tree, node, path, false, null, null, out var info, exactLocation: exactLocation);
            return new Stamp(info);
        }

        internal static Stamp ReviewFolderRoot(FileTree tree, string path)
        {
            if (tree.IsSet || !tree.IsDir(tree.Root) || ScanSet.IsDriveRoot(path) || tree.RootPath != path)
                throw new IOException("Choose a folder on a local drive.");
            using var handle = Open(tree, tree.Root, path, false, null, null, out var info, exactLocation: true);
            return new Stamp(info);
        }

#if TESTS
        internal static int CheckTogether = 16;
#else
        const int CheckTogether = 16;
#endif

        // The Shell recycles a folder as a unit. Check its entire current membership immediately before
        // handing it over, including names that arrived in subfolders after the top folder was reviewed.
        // Each folder is compared whole by one thread, several folders at once where the drive has no head
        // to move. The first difference anywhere refuses all of it.
        internal static void CheckRecycleContents(FileTree tree, int node, string path, CancellationToken stop = default, bool exactLocation = false)
        {
            if (!tree.IsDir(node) || tree.Has(node, NodeFlags.Junction)) return;
            var pending = new Stack<(int Node, string Path)>();
            var children = new Dictionary<string, int>(StringComparer.Ordinal);
            pending.Push((node, path));
            int threads = 0;
            while (pending.Count != 0)
            {
                if (pending.Count < CheckTogether || (threads = threads > 0 ? threads : FastDelete.DefaultThreads(path)) <= 2)
                {
                    CheckFolder(pending.Pop(), children, pending);
                    continue;
                }
                var these = pending.ToArray();
                pending.Clear();
                try
                {
                    Parallel.ForEach(these, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = stop },
                        () => (Children: new Dictionary<string, int>(StringComparer.Ordinal), Below: new Stack<(int, string)>()),
                        (folder, _, own) =>
                        {
                            CheckFolder(folder, own.Children, own.Below);
                            return own;
                        },
                        own => { lock (pending) foreach (var folder in own.Below) pending.Push(folder); });
                }
                catch (AggregateException ex)
                {
                    stop.ThrowIfCancellationRequested();
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.Flatten().InnerExceptions[0]).Throw();
                }
            }

            void CheckFolder((int Node, string Path) folder, Dictionary<string, int> children, Stack<(int, string)> below)
            {
                WorkPause.Point(stop);
                stop.ThrowIfCancellationRequested();
                using var h = Open(tree, folder.Node, folder.Path, false, null, null, out _, listDirectory: true, exactLocation: exactLocation);
                var entries = Rename.FolderListing.List(h.DangerousGetHandle());
                if (entries == null) throw new IOException(string.Format(SafetyReasons.NotVerified, folder.Path));
                children.Clear();
                foreach (int child in tree.Children(folder.Node))
                    if (tree.Parent[child] == folder.Node && tree.IsAlive(child) && !tree.Has(child, NodeFlags.Virtual))
                        children.Add(tree.GetName(child), child);
                if (entries.Count != children.Count) throw new IOException(Changed);
                foreach (var entry in entries)
                {
                    if (!children.TryGetValue(entry.Name, out int child) || tree.IsDir(child) != entry.IsFolder ||
                        (entry.IsLink ? !tree.Has(child, NodeFlags.Reparse) : tree.Has(child, NodeFlags.Junction)) ||   // (as in Open)
                        tree.Has(child, NodeFlags.Metadata)) throw new IOException(Changed);
                    long expectedId = tree.IdentityOf(child);
                    if ((expectedId != 0 && entry.FileId != expectedId) || (!entry.IsFolder &&
                        ((tree.Modified[child] != 0 && tree.Modified[child] != entry.Modified) ||
                         (!tree.Has(child, NodeFlags.LinkDuplicate) && tree.Size[child] != entry.Size)))) throw new IOException(Changed);
                    if (entry.IsFolder && !tree.Has(child, NodeFlags.Junction))
                        below.Push((child, FileTree.Join(folder.Path, entry.Name)));
                }
            }
        }

        sealed class Folder
        {
            internal readonly int Node, End;
            internal int Next;
            /// <summary>The folder it is in, of those opened to share out what is in them.</summary>
            internal Folder In;
            /// <summary>Something in it could not go, so it is not tried itself: Windows would only say that it is not empty.</summary>
            internal bool Stays;
            internal readonly string Path;
            internal readonly SafeFileHandle Handle;
            internal readonly RawFiles.BY_HANDLE_FILE_INFORMATION Info;

            internal Folder(FileTree tree, int node, string path, SafeFileHandle handle, RawFiles.BY_HANDLE_FILE_INFORMATION info)
            {
                Node = node;
                Next = tree.ChildStart[node];
                End = Next + tree.ChildCount[node];
                Path = path;
                Handle = handle;
                Info = info;
            }
        }

        /// <param name="went">Told of every entry of the scan that is gone, by its number.</param>
        internal static FastDelete.Result Remove(FileTree tree, int node, string path, Stamp reviewed,
            FastDelete.Progress progress, CancellationToken stop, int threads, bool exactLocation = false, Action<int, string> eraseFile = null, bool[] went = null)
        {
            var result = new FastDelete.Result();
            void Went(int gone, string name, long bytes)
            {
                if (went != null) went[gone] = true;
                if (bytes < 0)
                {
                    Interlocked.Increment(ref progress.Dirs);
                    Interlocked.Increment(ref result.Dirs);
                }
                else
                {
                    Interlocked.Increment(ref progress.Files);
                    Interlocked.Add(ref progress.Bytes, bytes);
                    Interlocked.Increment(ref result.Files);
                    Interlocked.Add(ref result.Bytes, bytes);
                }
                progress.Now = name;
                progress.Removed?.Invoke(name, bytes);
            }
            bool Finish(int gone, SafeFileHandle handle, string name, RawFiles.BY_HANDLE_FILE_INFORMATION info)
            {
                WorkPause.Point(stop);   // (paused, the folders above stay open: nothing else can move them meanwhile)
                stop.ThrowIfCancellationRequested();
                if (!Unlink(handle, (FileAttributes)info.Attributes, out string error))
                {
                    result.Error(name, error);
                    if (!tree.IsDir(gone)) Interlocked.Increment(ref progress.Errors);
                    return false;
                }
                Went(gone, name, (info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0 ? -1 : ((long)info.SizeHigh << 32) | info.SizeLow);
                return true;
            }

            // Keep each ancestor open while working below it. An explicit stack also handles deeply nested folders.
            // False when something of it stays.
            bool Branch(int child, SafeFileHandle parent, string parentPath)
            {
                Stack<Folder> pending = null;
                bool all = true;
                void Stays()
                {
                    if (pending?.Count > 0) pending.Peek().Stays = true;
                    else all = false;
                }
                try
                {
                    while (true)
                    {
                        WorkPause.Point(stop);
                        stop.ThrowIfCancellationRequested();
                        string leaf = tree.GetName(child);
                        string name = parentPath.TrimEnd('\\') + "\\" + leaf;
                        SafeFileHandle handle = null;
                        bool stays = false;
                        try
                        {
                            if (eraseFile != null && !tree.IsDir(child))
                            {
                                eraseFile(child, name);
                                Went(child, name, tree.Size[child]);
                            }
                            else
                            {
                                handle = Open(tree, child, name, true, parent, leaf, out var info);
                                if (tree.IsDir(child) && !tree.Has(child, NodeFlags.Junction) && tree.ChildCount[child] > 0)
                                {
                                    (pending ??= new Stack<Folder>()).Push(new Folder(tree, child, name, handle, info));
                                    handle = null; // the stack owns this directory until its children finish
                                }
                                else stays = !Finish(child, handle, name, info);
                            }
                        }
                        catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException ||
                            ex is System.Security.Cryptography.CryptographicException)
                        {
                            result.Error(name, ShellRecycle.Failure(ex));
                            if (!tree.IsDir(child)) Interlocked.Increment(ref progress.Errors);
                            stays = true;
                        }
                        finally { handle?.Dispose(); }
                        if (stays) Stays();

                        while (true)
                        {
                            if (pending == null || pending.Count == 0) return all;
                            var folder = pending.Peek();
                            if (folder.Next < folder.End)
                            {
                                child = tree.ChildList[folder.Next++];
                                if (tree.Parent[child] != folder.Node) continue;
                                parent = folder.Handle;
                                parentPath = folder.Path;
                                break;
                            }
                            stays = folder.Stays || !Finish(folder.Node, folder.Handle, folder.Path, folder.Info);
                            pending.Pop().Handle.Dispose();
                            if (stays) Stays();
                        }
                    }
                }
                finally { if (pending != null) foreach (var folder in pending) folder.Handle.Dispose(); }
            }

            // A folder with more in it than one thread's share is opened first, and what is in it is shared out with the
            // rest: all of a project is often below a single folder.  It stays open until everything below it is done.
            void Contents(Folder top)
            {
                long Entries(int folder) => (long)tree.Files[folder] + tree.Dirs[folder];
                long share = threads > 1 ? Math.Max(64, Entries(top.Node) / (4 * threads)) : long.MaxValue;
                var open = new List<Folder> { top };
                var apart = new HashSet<int>();
                var starts = new List<int>();
                int count = 0;
                try
                {
                    for (int k = 0; k < open.Count; k++)
                    {
                        var folder = open[k];
                        starts.Add(count);
                        count += folder.End - folder.Next;
                        if (Entries(folder.Node) <= share) continue;
                        for (int i = folder.Next; i < folder.End; i++)
                        {
                            int child = tree.ChildList[i];
                            if (tree.Parent[child] != folder.Node || !tree.IsDir(child) || tree.Has(child, NodeFlags.Junction) ||
                                tree.ChildCount[child] == 0 || Entries(child) <= share) continue;
                            apart.Add(child);
                            WorkPause.Point(stop);
                            stop.ThrowIfCancellationRequested();
                            string leaf = tree.GetName(child), name = folder.Path.TrimEnd('\\') + "\\" + leaf;
                            try { open.Add(new Folder(tree, child, name, Open(tree, child, name, true, folder.Handle, leaf, out var info), info) { In = folder }); }
                            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException)
                            {
                                result.Error(name, ShellRecycle.Failure(ex));
                                folder.Stays = true;
                            }
                        }
                    }
                    void Child(int i)
                    {
                        int k = starts.BinarySearch(i);
                        if (k < 0) k = ~k - 1;
                        while (k + 1 < starts.Count && starts[k + 1] == i) k++;   // (one without contents starts where the next does)
                        var folder = open[k];
                        int child = tree.ChildList[folder.Next + i - starts[k]];
                        if (tree.Parent[child] == folder.Node && !apart.Contains(child) && !Branch(child, folder.Handle, folder.Path)) folder.Stays = true;
                    }
                    if (threads > 1 && count > 1)
                        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = stop }, Child);
                    else for (int i = 0; i < count; i++) Child(i);
                    for (int k = open.Count - 1; k > 0; k--)
                    {
                        var folder = open[k];
                        if (folder.Stays || !Finish(folder.Node, folder.Handle, folder.Path, folder.Info)) folder.In.Stays = true;
                        folder.Handle.Dispose();
                    }
                }
                finally { for (int k = open.Count - 1; k > 0; k--) open[k].Handle.Dispose(); }
            }

            try
            {
                stop.ThrowIfCancellationRequested();
                using var file = Open(tree, node, path, true, null, null, out var info, exactLocation: exactLocation);
                if (!reviewed.Matches(new Stamp(info))) throw new IOException(Changed);
                var top = new Folder(tree, node, path, file, info);
                if (tree.IsDir(node) && !tree.Has(node, NodeFlags.Junction)) Contents(top);
                result.RootRemoved = !top.Stays && Finish(node, file, path, info);
            }
            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException)
            { result.Error(path, ShellRecycle.Failure(ex)); }
            catch (OperationCanceledException) { result.Cancelled = true; }
            return result;
        }
    }
}
