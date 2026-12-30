using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Core
{
    // Explorer reports the result of each queued item. A cancelled batch can still have recycled some paths.
    internal static class ShellRecycle
    {
        [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
        class FileOperation { }

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage(IntPtr text);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item, IntPtr name, IntPtr sink);
            void RenameItems(IntPtr items, IntPtr name);
            void MoveItem(IntPtr item, IntPtr dest, IntPtr name, IntPtr sink);
            void MoveItems(IntPtr items, IntPtr dest);
            void CopyItem(IntPtr item, IntPtr dest, IntPtr name, IntPtr sink);
            void CopyItems(IntPtr items, IntPtr dest);
            void DeleteItem(IntPtr item, IProgressSink sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr dest, uint attr, IntPtr name, IntPtr template, IntPtr sink);
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }

        [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IProgressSink
        {
            void StartOperations();
            void FinishOperations(int result);
            void PreRenameItem(uint flags, IntPtr item, IntPtr name);
            void PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created);
            void PreMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name);
            void PostMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created);
            void PreCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name);
            void PostCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created);
            [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
            void PostDeleteItem(uint flags, IntPtr item, int result, IntPtr recycledItem);
            void PreNewItem(uint flags, IntPtr dest, IntPtr name);
            void PostNewItem(uint flags, IntPtr dest, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created);
            void UpdateProgress(uint total, uint done);
            void ResetTimer();
            void PauseTimer();
            void ResumeTimer();
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        sealed class Sink : IProgressSink
        {
            readonly string _path;
            readonly Action<string, bool> _completed;
            readonly Func<string, bool, bool> _allowed;
            readonly Action<string, string> _failed;
            bool _refused;

            internal Sink(string path, Action<string, bool> completed, Func<string, bool, bool> allowed, Action<string, string> failed)
            {
                _path = path;
                _completed = completed;
                _allowed = allowed;
                _failed = failed;
            }

            public void PostDeleteItem(uint flags, IntPtr item, int result, IntPtr recycledItem)
            {
                const uint asksAgain = 0x00270003;   // COPYENGINE_S_USER_RETRY: the bin did not take it, PreDeleteItem comes again
                if (_refused || (uint)result == asksAgain) return;
                // Explorer may return COPYENGINE_S_DONT_PROCESS_CHILDREN after moving the whole item into the bin.
                if (result >= 0 && recycledItem != IntPtr.Zero) _completed?.Invoke(_path, true);
                else if (result == 0) _completed?.Invoke(_path, false);
                else _failed(_path, Failure(result, _path));
            }
            public void StartOperations() { }
            public void FinishOperations(int result) { }
            public void PreRenameItem(uint flags, IntPtr item, IntPtr name) { }
            public void PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created) { }
            public void PreMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name) { }
            public void PostMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created) { }
            public void PreCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name) { }
            public void PostCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created) { }
            // A refused item stops this shell batch before Windows touches it (any answer that lets the batch go on
            // lets Windows delete the item too).
            public int PreDeleteItem(uint flags, IntPtr item)
            {
                const uint recycles = 0x80;   // TSF_DELETE_RECYCLE_IF_POSSIBLE; without it Windows would delete the item for good
                _refused = !_allowed(_path, (flags & recycles) != 0);
                return _refused ? unchecked((int)0x800704C7) : 0;
            }
            public void PreNewItem(uint flags, IntPtr dest, IntPtr name) { }
            public void PostNewItem(uint flags, IntPtr dest, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created) { }
            public void UpdateProgress(uint total, uint done) { }
            public void ResetTimer() { }
            public void PauseTimer() { }
            public void ResumeTimer() { }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid iid, out IntPtr item);

        /// <summary>
        /// True when Windows would read the path as another one.  A name that ends in a dot or a space (made in Linux, on
        /// a Mac share, or by a program that writes \\?\ paths) loses them when the shell parses it, so "notes." would be
        /// "notes": another file, when there is one.  Such an item is never handed to the shell; it can be deleted
        /// permanently instead, which opens the exact name.
        /// </summary>
        internal static bool NormalizesAway(string path)
        {
            string plain = path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path.Substring(4) : path;
            foreach (string part in plain.Split('\\'))
                if (part.Length > 0 && part != "." && part != ".." &&
                    (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal)))
                    return true;
            return false;
        }

        internal const string InUse = "This item is in use. Close the program using it and try again.";
        internal const string NoBin = "Windows can't move this item to the Recycle Bin. It may be too large for it, or the drive has none. You can delete it permanently instead.";

        internal const string TooLong = "Windows can't move this item to the Recycle Bin. Its path is too long for it. You can delete it permanently instead.";
        internal const string Skipped = "Windows did not move it to the Recycle Bin and gave no reason. You can delete it permanently instead.";

        internal const string OddName = "Windows can't move this item to the Recycle Bin. Its name ends in a dot or a space. You can delete it permanently instead.";
        internal const string OddInside = "Windows can't move this folder to the Recycle Bin. Something in it has a very long path, or a name that ends in a dot or a space. You can delete it permanently instead.";

        /// <summary>The Recycle Bin does not take the item, however often it is asked: it can only be deleted permanently.</summary>
        internal static bool OnlyForGood(string reason) => reason is NoBin or TooLong or Skipped or OddName or OddInside;

        const int Longest = 259;   // the longest path the bin takes

        static bool IsFixed(string root) => Native.GetDriveTypeW(root) == 3;

        /// <summary>Why Windows was about to delete the item instead: as far as the item itself tells.</summary>
        static string Why(string path, string root)
        {
            if (path.Length > Longest) return TooLong;
            if (!IsFixed(root)) return NoBin;
            const int enough = 100_000;
            const string plain = @"\\?\";   // (names are read as they are)
            try
            {
                if (Directory.Exists(path) && new DirectoryInfo(plain + path).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Take(enough)
                        .Any(item => item.FullName.Length > plain.Length + Longest || NormalizesAway(item.Name))) return OddInside;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            return NoBin;
        }

        internal static string Failure(Exception ex) =>
            (ex is Win32Exception win && win.NativeErrorCode is 32 or 33) ||
            (uint)ex.HResult is 0x80070020 or 0x80070021 ? InUse : ex is COMException ? Failure(ex.HResult, null) : ex.Message;

        // The shell's answers (COPYENGINE_E_ in sherrors.h) in words.
        static string Failure(int result, string path) => (uint)result switch
        {
            0x80070020 or 0x80070021 or 0x80270027 or 0x80270028 => InUse,
            < 0x80000000 => Skipped,
            0x80270035 or 0x80270036 or 0x80270037 or 0x8027003A => NoBin,
            0x800704B0 => Skipped,   // a file called "nul" or "aux", which the shell takes for a device
            0x8007007A => TooLong,   // a name as long as names get
            // The folder is there, so what the shell did not find is in it.
            0x80070002 or 0x80070003 or 0x800700CE or 0x8027001D or 0x8027001E or 0x80270023 or 0x80270024 or 0x80270038
                when path != null && Directory.Exists(path) => OddInside,
            0x80270002 or 0x80270021 or 0x80270022 or 0x8027003F => new Win32Exception(5).Message,
            0x80270023 or 0x80270024 => new Win32Exception(2).Message,
            >= 0x80070000 and <= 0x8007FFFF => new Win32Exception(result & 0xFFFF).Message,
            _ => $"Windows answered 0x{result:X8}"
        };

        /// <summary>What the bin of one drive turned down: after a few, items like them are not asked about one by one.</summary>
        sealed class Refusals
        {
            const int Enough = 3;
            const long Small = 1 << 20;   // (no bin is too small for these)
            int _any, _large;
            long _smallest = long.MaxValue;   // of the large ones
            internal bool Took;               // it has a bin

            /// <summary>On a fixed drive only files count, and large ones only for others at least as large: anything else can be turned
            /// down for itself, and a drive mounted in a folder is not the one its path begins with.</summary>
            internal void Add(string path, string kind)
            {
                if (path.Length > Longest || !IsFixed(kind)) { _any++; return; }
                if (Size(path) is not (>= 0 and long size) || !string.Equals(VolumeInfo.GetVolumeRoot(path), kind, StringComparison.OrdinalIgnoreCase)) return;
                if (size < Small) { _any++; return; }
                _large++;
                _smallest = Math.Min(_smallest, size);
            }

            internal bool Covers(string path) => !Took && _any >= Enough || _large >= Enough && Size(path) >= _smallest;

            static long Size(string path)
            {
                try { return new FileInfo(path) is { Exists: true } file ? file.Length : -1; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return -1; }
            }
        }

        internal static string Run(string[] paths, IntPtr owner, Action<string, bool> completed, Func<string, bool> verify = null,
            Action<string, string> failed = null, CancellationToken stop = default)
        {
            string error = null;
            var turnedDown = new Dictionary<string, Refusals>(StringComparer.OrdinalIgnoreCase);
            void RunOnSta()
            {
                if (failed == null) { Batch(paths, null); return; }
                const int most = 128;
                var ordered = paths.OrderBy(path => path.Length > Longest).ToArray();   // those too long for the bin do not hold up the others
                for (int first = 0; first < ordered.Length; first += most)
                    Take(new ArraySegment<string>(ordered, first, Math.Min(most, ordered.Length - first)));
            }

            // A failed PreDeleteItem cancels every outstanding operation. Resume only after our own
            // validation refused an item, never after Stop or a cancellation from the Windows dialog.
            // One item the bin cannot take has Windows delete its whole batch for good, so the rest is halved until it is alone.
            void Take(IEnumerable<string> items)
            {
                if (error != null || stop.IsCancellationRequested) return;
                var batch = new List<string>();
                var pending = new HashSet<string>(StringComparer.Ordinal);
                foreach (string path in items)
                    if (turnedDown.TryGetValue(Kind(path), out var before) && before.Covers(path)) failed(path, path.Length > Longest ? TooLong : NoBin);
                    else if (pending.Add(path)) batch.Add(path);
                if (batch.Count == 0 || !Batch(batch, pending)) return;
                var left = batch.FindAll(pending.Contains);
                int half = left.Count / 2;
                if (half > 0) Take(left.GetRange(0, half));
                if (left.Count > 0) Take(left.GetRange(half, left.Count - half));
            }

            // Its drive or share, and apart from the others a path too long for the bin.  (Not Path.GetPathRoot: it fails on some names.)
            static string Kind(string path)
            {
                int end = path.StartsWith(@"\\", StringComparison.Ordinal) ? path.IndexOf('\\', path.IndexOf('\\', 2) + 1) : path.IndexOf('\\');
                return (path.Length > Longest ? "long " : "") + path.Substring(0, end + 1);
            }

            Refusals Of(string path)
            {
                string kind = Kind(path);
                if (!turnedDown.TryGetValue(kind, out var its)) turnedDown[kind] = its = new Refusals();
                return its;
            }

            bool Batch(ICollection<string> batch, HashSet<string> pending)
            {
                bool rejected = false, itemError = false;
                string offered = null;   // the last one Windows was going to put into the bin
                void Fail(string path, string reason)
                {
                    if (pending == null) { error ??= path + "\n" + reason; return; }
                    if (!pending.Remove(path) || stop.IsCancellationRequested) return;
                    itemError = true;
                    failed(path, reason);
                }
                bool Check(string path, bool recycles)
                {
                    if (stop.IsCancellationRequested || rejected) return false;
                    if (!recycles)
                    {
                        rejected = true;
                        // Windows decides for the whole batch, so any of them can be the reason; or for one it has just tried
                        if (batch.Count > 1 && path != offered && pending != null) return false;
                        Of(path).Add(path, Kind(path));
                        Fail(path, Why(path, Kind(path)));
                        return false;
                    }
                    offered = path;
                    try { return (verify == null || verify(path)) && !stop.IsCancellationRequested; }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { return false; }
                    catch (Exception ex)
                    {
                        Fail(path, Failure(ex));
                        rejected = true;
                        return false;
                    }
                }
                void Done(string path, bool recycled)
                {
                    pending?.Remove(path);
                    if (recycled) Of(path).Took = true;
                    completed?.Invoke(path, recycled);
                }
                IFileOperation operation = null;
                try
                {
                    operation = (IFileOperation)new FileOperation();
                    operation.SetOwnerWindow(owner);
                    // Only into the bin, and without HTML companion folders. Windows need not ask about deleting
                    // for good (0x4000): that is never done here.
                    // With our own error report, let Windows continue past each sharing violation.
                    const uint noErrorUi = 0x400, silent = 4;
                    operation.SetOperationFlags(0x40 | 0x10 | 0x2000 | 0x80000 | (failed == null ? 0 : noErrorUi | silent));
                    var iid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                    foreach (string path in batch)
                    {
                        if (NormalizesAway(path))
                        {
                            Fail(path, OddName);
                            continue;
                        }
                        try
                        {
                            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out IntPtr item);
                            try
                            {
                                operation.DeleteItem(item, new Sink(path, Done, Check, Fail));
                            }
                            finally { Marshal.Release(item); }
                        }
                        catch (Exception ex) { Fail(path, Failure(ex.HResult, path)); }
                    }
                    if (pending?.Count == 0 || stop.IsCancellationRequested) return false;
                    operation.PerformOperations();
                    operation.GetAnyOperationsAborted(out bool aborted);
                    if (!rejected && !stop.IsCancellationRequested)
                    {
                        if (aborted && !(itemError && pending.Count == 0)) error ??= "The operation was canceled.";
                        else if (pending != null)
                            foreach (string path in new List<string>(pending)) Fail(path, "Windows did not confirm this item was recycled.");
                    }
                }
                catch (Exception ex) { if (!rejected && !stop.IsCancellationRequested) error ??= Failure(ex); }
                finally { if (operation != null) Marshal.ReleaseComObject(operation); }
                return rejected && !stop.IsCancellationRequested;
            }

            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) RunOnSta();
            else
            {
                var worker = new Thread(RunOnSta);
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
                worker.Join();
            }
            return error;
        }
    }
}
