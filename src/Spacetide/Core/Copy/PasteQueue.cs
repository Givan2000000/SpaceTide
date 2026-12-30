using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Spacetide.Core.Duplicates;

namespace Spacetide.Core.Copy
{
    // An Explorer invocation owns its selection and cancellation token. Only admission to
    // the drives is shared. A worker holds its turn until the engine has closed its files.
    internal sealed class PasteQueue : IDisposable
    {
        readonly Mutex single;
        readonly Mutex[] slots;
        readonly bool automatic;
        int held;
        internal volatile bool Waiting;
        volatile bool startNow;
        ManualResetEvent wake;   // made when a worker begins to wait, and set by Start now
        internal bool StartNow
        {
            get => startNow;
            set
            {
                startNow = value;
                if (value && single != null)
                    lock (single) wake?.Set();
            }
        }

        // Auto, the default, works as TeraCopy does: transfers that use the same physical drive wait for each
        // other, since on one disk they only slow each other down, and transfers on separate drives run together.
        // Several letters on one disk share its lane, and the shares and mapped drives of one server share that
        // server's: one that does not answer holds up no transfer with another. A drive Windows names no single disk
        // for, such as a volume spread over several, keeps a lane of its own letter. Asking takes a few microseconds
        // per letter, and no server is asked.
        internal static string Lane(string path) => Lane(path, null);

        static string Lane(string path, string[] known)
        {
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return Server(path, 8);
            int start = path.StartsWith(@"\\?\", StringComparison.Ordinal) ? 4 : 0;
            int letter = path.Length < start + 2 || path[start + 1] != ':' ? -1 : (path[start] | 32) - 'a';
            if (letter < 0 || letter >= 26) return Server(path, path.StartsWith(@"\\", StringComparison.Ordinal) ? 2 : path.Length);
            if (known?[letter] != null) return known[letter];
            string lane = Disk((char)('A' + letter));
            if (known != null) known[letter] = lane;
            return lane;
        }

        // "Net" and the name of the server, which begins at a place of the path.
        static string Server(string path, int start)
        {
            int end = path.IndexOf('\\', start);
            return "Net" + path.Substring(start, (end < 0 ? path.Length : end) - start).ToUpperInvariant();
        }

        // What a mapped letter stands for: \Device\LanmanRedirector\;Z:000000000001f3a2\server\share
        internal static string Mapped(string device)
        {
            int at = device.IndexOf(';');
            while (at >= 0 && (at + 2 >= device.Length || device[at + 2] != ':')) at = device.IndexOf(';', at + 1);
            at = at < 0 ? -1 : device.IndexOf('\\', at);
            return Server(device, at < 0 ? device.Length : at + 1);
        }

        /// <summary>The disk a path is on: two letters can be on the same one.</summary>
        internal static string DiskOf(string path) => path.Length > 1 && path[1] == ':' ? Disk(char.ToUpperInvariant(path[0])) : Lane(path, new string[26]);

        static unsafe string Disk(char letter)
        {
            uint type = Native.GetDriveTypeW(letter + @":\");
            if (type == 4) return Mapped(VolumeInfo.DeviceName(letter));   // DRIVE_REMOTE
            if (type >= 2)
                using (var volume = Native.CreateFileW(@"\\.\" + letter + ":", 0, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    uint* number = stackalloc uint[3];   // STORAGE_DEVICE_NUMBER: device type, number, partition
                    if (!volume.IsInvalid && Native.DeviceIoControl(volume, 0x2D1080 /* IOCTL_STORAGE_GET_DEVICE_NUMBER */,
                            null, 0, number, 12, out uint got, IntPtr.Zero) && got >= 8 && number[0] == 7 /* FILE_DEVICE_DISK */)
                        return "Disk" + number[1].ToString(CultureInfo.InvariantCulture);
                }
            return "Drive" + letter;
        }

        internal PasteQueue(string[] sources, string target, int limit)
        {
            automatic = limit == 0;
            var lanes = new System.Collections.Generic.List<string>(4);
            if (automatic)
            {
                var known = new string[26];
                lanes.Add(Lane(target, known));
                foreach (string source in sources)
                {
                    string lane = Lane(source, known);
                    // (as many as one wait takes, and as the bits of what is held)
                    if (!lanes.Contains(lane) && lanes.Count < 30) lanes.Add(lane);
                }
            }
            else if (limit == 1 || limit == 2 || limit == 4)
                for (int i = 0; i < limit; i++) lanes.Add(((char)('A' + i)).ToString());
            else throw new ArgumentOutOfRangeException(nameof(limit));
            string scope = @"Local\SpaceTide.Paste." + CopyHistory.PathHash(AppData.Dir).ToString("x16", CultureInfo.InvariantCulture)
                + (automatic ? ".Lane." : ".Slot.");
            // Publish the reservation atomically. A second paste still sees this job,
            // even when the first one finishes before a window is needed.
            if (lanes.Count == 1)
            {
                single = Elevation.SharedLock(true, scope + lanes[0], out bool created);
                if (created) held = 1;
                return;
            }
            slots = new Mutex[lanes.Count];
            try
            {
                for (int i = 0; i < slots.Length; i++) slots[i] = Elevation.SharedLock(false, scope + lanes[i], out _);
            }
            catch { Dispose(); throw; }
        }

        // Windows grants all requested drives together, or any one fixed slot.
        // A release wakes the next worker immediately. The timeout only checks Stop and Start now.
        internal bool TryEnter(int timeout)
        {
            int index = 0;
            try
            {
                if (single != null)
                {
                    if (!single.WaitOne(timeout)) return false;
                }
                else if (automatic)
                {
                    if (!WaitHandle.WaitAll(slots, timeout)) return false;
                }
                else
                {
                    index = WaitHandle.WaitAny(slots, timeout);
                    if (index == WaitHandle.WaitTimeout) return false;
                }
            }
            catch (AbandonedMutexException ex)
            {
                // An interrupted process released its locks. Windows granted this wait.
                if (!automatic && single == null) index = ex.MutexIndex;
            }
            held = automatic && single == null ? (1 << slots.Length) - 1 : 1 << index;
            return true;
        }

        // A cut item can have been replaced while waiting. Check the selected roots and
        // destination again before planning. Never keep handles open across the wait.
        static (uint, ulong) Identity(string path)
        {
            using var file = Native.CreateFileW(RawFiles.LongPath(path), 0, Native.FILE_SHARE_ALL, IntPtr.Zero,
                Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            return RawFiles.Identity(file) ?? throw new IOException("Cannot confirm the queued location. Check it and try again: " + path);
        }

        internal void Enter(string[] sources, string target, bool move, CancellationToken token)
        {
            if (held != 0 || TryEnter(0)) return;
            try
            {
                // A folder that is yet to be made has nothing to compare: the transfer makes it when it begins.
                (uint, ulong)? folder = Directory.Exists(target) ? Identity(target) : null;
                var originals = move ? new (uint, ulong)[sources.Length] : null;
                if (move)
                    for (int i = 0; i < sources.Length; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        originals[i] = Identity(sources[i]);
                    }
                if (single != null)
                    lock (single) wake = new ManualResetEvent(startNow);
                Waiting = true;
                if (single != null)
                {
                    // One wait from start to end keeps a lane's workers in the order they came: Windows wakes the
                    // one that has waited longest. Asking again every moment let a later paste overtake an earlier one.
                    try { if (WaitHandle.WaitAny(new WaitHandle[] { single, wake, token.WaitHandle }) == 0) held = 1; }
                    catch (AbandonedMutexException) { held = 1; }   // (an interrupted process released its lock)
                }
                else while (!StartNow && !TryEnter(40)) token.ThrowIfCancellationRequested();
                token.ThrowIfCancellationRequested();
                if (folder is { } seen && seen != Identity(target)) throw new IOException("The destination changed while waiting. Choose it again.");
                if (move)
                    for (int i = 0; i < sources.Length; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        if (originals[i] != Identity(sources[i]))
                            throw new IOException("A selected item changed while waiting. Select it again: " + sources[i]);
                    }
            }
            finally
            {
                Waiting = false;
                // A click can already be on its way when the drive becomes free.
                if (single != null)
                    lock (single)
                    {
                        wake?.Dispose();
                        wake = null;
                    }
            }
        }

        public void Dispose()
        {
            if (single != null)
            {
                if (held != 0) single.ReleaseMutex();
                single.Dispose();
            }
            else
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if ((held & (1 << i)) != 0) slots[i].ReleaseMutex();
                    slots[i]?.Dispose();
                }
            }
            held = 0;
        }
    }
}
