using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Copy
{
    // Warm only files explicitly placed in a copy prompt. Never walk a
    // directory, watch the clipboard or feed these hints to verification as evidence of a match.
    internal sealed class CopyReadAhead
    {
        internal const int MaxFiles = 8;

        // Each selection owns its cancellation and progress. A late completion from an
        // old request cannot mark the next selection ready.
        sealed class Request
        {
            internal readonly CancellationTokenSource Cancel = new CancellationTokenSource();
            internal string[] Files;
            internal int Started;
        }

        Request _pending;

        // The prompt or the planning worker can stop a request. Use the cache only
        // after Windows has accepted a hint for every selected file.
        internal bool Stop()
        {
            var request = Interlocked.Exchange(ref _pending, null);
            if (request == null) return false;
            request.Cancel.Cancel();
            request.Cancel.Dispose();
            return Volatile.Read(ref request.Started) == request.Files.Length;
        }

#if TESTS
        /// <summary>Waits until Windows has a hint for every file of the pending request, or the time is up.</summary>
        internal bool Wait(int milliseconds)
        {
            var request = Volatile.Read(ref _pending);
            if (request == null) return false;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (Volatile.Read(ref request.Started) != request.Files.Length)
            {
                if (watch.ElapsedMilliseconds >= milliseconds) return false;
                Thread.Yield();
            }
            return true;
        }
#endif

        internal void Schedule(string[] files, string target, bool paste = false, VolumeAhead ahead = null)
        {
            if (files.Length == 0 || files.Length > MaxFiles) { Stop(); return; }
            if (!string.IsNullOrWhiteSpace(target))
                foreach (string path in files)
                    if (target.Length < 3 || path.Length < 3 || string.Compare(path, 0, target, 0, 3, StringComparison.OrdinalIgnoreCase) != 0)
                    {
                        Stop();
                        return;
                    }
            var current = Volatile.Read(ref _pending);
            if (current != null && current.Files.Length == files.Length)
            {
                int i = 0;
                while (i < files.Length && current.Files[i] == files[i]) i++;
                if (i == files.Length) return;
            }
            Stop();
            // Paste already has a fixed FileDrop selection and a destination. The main
            // queue can change several times while the user is selecting files.
            var request = new Request { Files = files };
            var token = request.Cancel.Token;
            Volatile.Write(ref _pending, request);
            _ = Task.Run(() => Prepare(request, paste, token, ahead));
        }

        static async Task Prepare(Request request, bool paste, CancellationToken ct, VolumeAhead ahead)
        {
            try
            {
                if (!paste) await Task.Delay(200, ct).ConfigureAwait(false);
                Warm(request.Files, ct, () => Interlocked.Increment(ref request.Started), ahead);
            }
            catch (OperationCanceledException) { }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Memory
        {
            internal uint Length, Load;
            internal ulong Total, Free, PageFile, FreePageFile, Virtual, FreeVirtual, Extended;
        }

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref Memory status);

        [DllImport("kernel32.dll")]
        static extern unsafe bool PrefetchVirtualMemory(IntPtr process, UIntPtr count, IntPtr* ranges, uint flags);

        internal static bool HasHeadroom() => Budget() >= (256L << 20);

        internal static long Budget()
        {
            var status = new Memory { Length = (uint)Marshal.SizeOf<Memory>() };
            if (!GlobalMemoryStatusEx(ref status) || status.Load >= 80 || status.Free < (2UL << 30)) return 0;
            return Math.Min(2L << 30, (long)status.Free / 12);
        }

        // Open and map each file once, then issue 8 MiB prefetch slices with a cancellation check between hints.
        internal static long Warm(string[] files, CancellationToken ct, Action firstRange = null, VolumeAhead ahead = null)
        {
            if (ct.IsCancellationRequested || files.Length == 0 || files.Length > MaxFiles || OsVersion.Build < 9200) return 0;
            long limit = Budget() / files.Length, total = 0;
            if (IntPtr.Size == 4) limit = Math.Min(limit, 64L << 20);
            if (limit < CopyRun.LargeFrom) return 0;
            const long slice = 8L << 20;
            // Share the device probe only within this request. Eligibility, exclusions and
            // cancellation still apply independently to each selected path.
            string firstRoot = files.Length > 1 && files[0].Length >= 3 ? files[0].Substring(0, 3) : null;
            var shared = firstRoot == null ? null : new Lazy<VolumeInfo>(() => VolumeInfo.Query(firstRoot));
            void WarmFile(string path)
            {
                if (ct.IsCancellationRequested) return;
                try
                {
                    if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 ||
                        IgnoredPaths.Current.Hides(path)) return;
                    string root = path.Substring(0, 3);
                    if (Native.GetDriveTypeW(root) != 3 || AppData.IsHeld(root)) return;
                    var drive = ahead?.ReadyForRoot(root) ??
                        (string.Equals(root, firstRoot, StringComparison.OrdinalIgnoreCase) ? shared.Value : VolumeInfo.Query(root));
                    if (!drive.IsNtfs || drive.BusType != "NVMe" || drive.SeekPenalty != false) return;
                    // Reject junctions and cloud placeholders before opening anything for data.
                    const FileAttributes skip = (FileAttributes)(Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_OFFLINE |
                        Native.FILE_ATTRIBUTE_RECALL_ON_OPEN | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | Native.FILE_ATTRIBUTE_ENCRYPTED |
                        Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_COMPRESSED);
                    for (int i = path.IndexOf('\\', 3); i >= 0; i = path.IndexOf('\\', i + 1))
                        if ((File.GetAttributes(path.Substring(0, i)) & skip) != 0) return;
                    var info = new FileInfo(path);
                    if ((info.Attributes & (skip | FileAttributes.Directory)) != 0 || info.Length < CopyRun.LargeFrom) return;
                    long end = Math.Min(limit, info.Length);
                    using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess);
                    if (file.Length < end) end = file.Length;
                    if (end < CopyRun.LargeFrom) return;
                    using var map = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, true);
                    // Keep one read-only view per selected file. Each hint stays bounded and
                    // cancelable without asking Windows to build and retire a view for every slice.
                    using var view = map.CreateViewAccessor(0, end, MemoryMappedFileAccess.Read);
                    for (long at = 0; at < end && !ct.IsCancellationRequested; at += slice)
                    {
                        if (Budget() == 0 || IgnoredPaths.Current.Hides(path)) return;
                        long length = Math.Min(end - at, slice);
                        if (!Hint(view, at, length)) return;
                        Interlocked.Add(ref total, length);
                        if (at == 0) firstRange?.Invoke();
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                    ex is NotSupportedException || ex is EntryPointNotFoundException || ex is System.Security.SecurityException) { }
            }
            if (files.Length == 1) WarmFile(files[0]);
            else Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 2 }, i => WarmFile(files[i]));
            return total;
        }

        static unsafe bool Hint(MemoryMappedViewAccessor view, long offset, long length)
        {
            byte* data = null;
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref data);
            try
            {
                IntPtr* range = stackalloc IntPtr[2];
                range[0] = (IntPtr)(data + offset);
                range[1] = (IntPtr)length;
                return PrefetchVirtualMemory(new IntPtr(-1), (UIntPtr)1, range, 0);
            }
            finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
        }
    }
}
