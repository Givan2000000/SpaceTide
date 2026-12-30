using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Core.Copy
{
    // Items pasted again into a folder they are already on their way to are not sent there twice, as a copy queue takes
    // an item only once: every transfer of this program that waits for its turn, prepares or copies says what it takes
    // where (Publish) until it ends, and a paste that comes meanwhile takes off what is already going there (Rest). A
    // paste of nothing else adds no transfer at all; its window shows the one that takes them instead. Copy or move
    // alike: either way the items are on their way there. Once that transfer has ended, the same paste is an ordinary
    // paste again, and what is there decides. An item pasted into the folder it is in always counts: each such paste
    // makes a copy of its own beside it ("name - Copy"), as File Explorer does.
    //
    // What a transfer says lies in memory of its own, one of 64 places named after this program file, readable by its
    // other copies and gone with the transfer or the program: the folder, the picked items and the program's id and
    // window. A reader only ever takes items off its own paste with it: nothing read there is copied, moved or answered.
    internal sealed unsafe class OnTheirWay : IDisposable
    {
        const int Places = 64, Magic = 0x4F545721, Header = 24;
        // (a transfer of more than that says nothing, and a paste of the same items after it is ordinary)
        const long Largest = 64L << 20;
        static string scope;
        readonly object gate = new();
        IntPtr mapping, any;
        byte* view;

        // The transfer that takes items where a paste wants them: its program and, once it has one, its window.
        internal struct Going
        {
            internal int Program;
            internal IntPtr Window;
            internal bool Moves;
        }

        // This transfer takes `sources` into `target`, until Dispose. Null when it cannot say so (every place taken, or
        // too much to say): it is copied as before, and a paste of the same items meanwhile is an ordinary one.
        internal static OnTheirWay Publish(string[] sources, string target, IntPtr window = default, bool move = false)
        {
            if (sources == null || sources.Length == 0 || string.IsNullOrEmpty(target)) return null;
            long size = Header + 4 + 2L * target.Length;
            foreach (string source in sources) size += 4 + 2L * (source?.Length ?? 0);
            if (size > Largest) return null;
            string at = Scope();
            // (held while it says anything, so that a paste with nothing to look at sees so in a few microseconds)
            IntPtr any = CreateEventW(IntPtr.Zero, true, false, at + "Any");
            if (any == IntPtr.Zero) any = OpenEventW(Synchronize, false, at + "Any");   // (made by a transfer with administrator rights)
            if (any == IntPtr.Zero) return null;
            for (int i = 0; i < Places; i++)
            {
                IntPtr mapping = Native.CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, Native.PAGE_READWRITE, (uint)(size >> 32),
                    (uint)size, at + i.ToString(CultureInfo.InvariantCulture));
                if (mapping == IntPtr.Zero && Marshal.GetLastWin32Error() == AccessDenied) continue;   // (such a transfer's)
                if (mapping == IntPtr.Zero) break;
                if (Marshal.GetLastWin32Error() == AlreadyExists) { Native.CloseHandle(mapping); continue; }   // (another transfer's)
                var view = (byte*)Native.MapViewOfFile(mapping, Native.FILE_MAP_WRITE, 0, 0, (UIntPtr)(ulong)size);
                if (view == null) { Native.CloseHandle(mapping); break; }
                *(int*)(view + 4) = (int)GetCurrentProcessId();
                *(long*)(view + 8) = (long)window;
                *(int*)(view + 16) = sources.Length;
                *(int*)(view + 20) = move ? 1 : 0;
                byte* next = Put(view + Header, target);
                foreach (string source in sources) next = Put(next, source ?? "");
                // (last: a reader that comes before this reads nothing)
                Volatile.Write(ref *(int*)view, Magic);
                return new OnTheirWay { mapping = mapping, any = any, view = view };
            }
            Native.CloseHandle(any);
            return null;
        }

        static byte* Put(byte* at, string text)
        {
            *(int*)at = text.Length;
            fixed (char* chars = text) Buffer.MemoryCopy(chars, at + 4, 2L * text.Length, 2L * text.Length);
            return at + 4 + 2 * text.Length;
        }

        // The window that shows this transfer, once it has one.
        internal void Shown(IntPtr window)
        {
            lock (gate)
                if (view != null) Volatile.Write(ref *(long*)(view + 8), (long)window);
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (view != null) Native.UnmapViewOfFile((IntPtr)view);
                view = null;
                if (mapping != IntPtr.Zero) Native.CloseHandle(mapping);
                if (any != IntPtr.Zero) Native.CloseHandle(any);
                mapping = any = IntPtr.Zero;
            }
        }

        // Of the picked items, those no transfer of this program waiting or copying now already takes into the same
        // folder. `by` is the transfer that takes the most of the others (Program 0: none). A move (`move`) does not count
        // on a copy of this very program: that one leaves the items where they are, and the move waits for its turn after it.
        internal static string[] Rest(string[] sources, string target, out Going by, bool move = false)
        {
            by = default;
            if (sources == null || sources.Length == 0 || string.IsNullOrEmpty(target)) return sources;
            string at = Scope();
            IntPtr any = OpenEventW(Synchronize, false, at + "Any");
            if (any == IntPtr.Zero) return sources;   // (no transfer says anything: the usual case)
            Native.CloseHandle(any);
            string into = IgnoredPaths.Normalize(target);
            if (into == null) return sources;
            int most = 0;
            for (int i = 0; i < Places && sources.Length > 0; i++)
            {
                IntPtr mapping = OpenFileMappingW(Native.FILE_MAP_READ, false, at + i.ToString(CultureInfo.InvariantCulture));
                if (mapping == IntPtr.Zero) continue;
                var view = (byte*)Native.MapViewOfFile(mapping, Native.FILE_MAP_READ, 0, 0, UIntPtr.Zero);
                try
                {
                    if (view == null || !Read(view, into, out var going, out string[] taking)) continue;
                    if (move && !going.Moves && going.Program == (int)GetCurrentProcessId()) continue;
                    int before = sources.Length;
                    sources = Rest(sources, into, taking);
                    if (before - sources.Length > most)
                    {
                        most = before - sources.Length;
                        by = going;
                    }
                }
                finally
                {
                    if (view != null) Native.UnmapViewOfFile((IntPtr)view);
                    Native.CloseHandle(mapping);
                }
            }
            return sources;
        }

        // What one transfer says, when it takes items into the folder `into`: false for another folder, or for what is
        // not whole (written meanwhile, or not by this program).
        static bool Read(byte* view, string into, out Going going, out string[] taking)
        {
            going = default;
            taking = null;
            if (VirtualQuery((IntPtr)view, out var region, (UIntPtr)sizeof(Region)) == UIntPtr.Zero) return false;
            long length = (long)(ulong)region.RegionSize;
            if (length < Header + 4 || Volatile.Read(ref *(int*)view) != Magic) return false;
            int count = *(int*)(view + 16);
            if (count <= 0) return false;
            long at = Header;
            string target = Take(view, length, ref at);
            if (target == null || !string.Equals(IgnoredPaths.Normalize(target), into, StringComparison.OrdinalIgnoreCase)) return false;
            var items = new string[count];
            for (int i = 0; i < count; i++)
                if ((items[i] = Take(view, length, ref at)) == null) return false;
            going = new Going { Program = *(int*)(view + 4), Window = (IntPtr)(*(long*)(view + 8)), Moves = *(int*)(view + 20) != 0 };
            taking = items;
            return true;
        }

        static string Take(byte* view, long length, ref long at)
        {
            if (at + 4 > length) return null;
            int chars = *(int*)(view + at);
            if (chars < 0 || at + 4 + 2L * chars > length) return null;
            string text = new string((char*)(view + at + 4), 0, chars);
            at += 4 + 2L * chars;
            return text;
        }

        // Of the picked items, those not among `taking`, the items another transfer takes into the same folder `into`
        // (as IgnoredPaths.Normalize gives it). One in that folder itself stays: its paste makes a copy beside it.
        internal static string[] Rest(string[] sources, string into, string[] taking)
        {
            var going = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in taking)
                if (Key(item) is string key) going.Add(key);
            List<string> rest = null;
            for (int i = 0; i < sources.Length; i++)
            {
                string key = Key(sources[i]);
                bool gone = key != null && going.Contains(key) && !string.Equals(Folder(key), into, StringComparison.OrdinalIgnoreCase);
                if (gone && rest == null)
                {
                    rest = new List<string>(sources.Length);
                    for (int k = 0; k < i; k++) rest.Add(sources[k]);
                }
                else if (!gone) rest?.Add(sources[i]);
            }
            return rest == null ? sources : rest.ToArray();
        }

        // A picked item as both sides name it: a full path (ShellIntegration.TransferPath), without the long-path prefix
        // and with no separator at its end, compared without regard to case.
        static string Key(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) path = @"\\" + path.Substring(8);
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path.Substring(4);
            return path.Length > 3 ? path.TrimEnd('\\') : path;
        }

        static string Folder(string key)
        {
            int last = key.LastIndexOf('\\');
            if (last < 0) return null;
            // (an item at the top of a drive is in "C:\", as IgnoredPaths names the drive itself)
            return last == 2 && key.Length > 2 && key[1] == ':' ? key.Substring(0, 3) : key.Substring(0, last);
        }

        static string Scope()
        {
            if (scope != null) return scope;
            char* path = stackalloc char[1024];
            uint length = GetModuleFileNameW(IntPtr.Zero, path, 1024);
            string program = length > 0 && length < 1024 ? new string(path, 0, (int)length) : "";
            return scope = @"Local\SpaceTide.OnTheirWay.1." + CopyHistory.PathHash(program).ToString("x16", CultureInfo.InvariantCulture) + ".";
        }

        const int AlreadyExists = 183, AccessDenied = 5;
        const uint Synchronize = 0x00100000;

        [StructLayout(LayoutKind.Sequential)]
        struct Region
        {
            public IntPtr Base, AllocationBase;
            public uint AllocationProtect;
            public UIntPtr RegionSize;
            public uint State, Protect, Type;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateEventW(IntPtr security, bool manualReset, bool signaled, string name);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr OpenEventW(uint access, bool inherit, string name);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr OpenFileMappingW(uint access, bool inherit, string name);

        [DllImport("kernel32.dll")]
        static extern UIntPtr VirtualQuery(IntPtr address, out Region region, UIntPtr length);

        [DllImport("kernel32.dll")]
        static extern uint GetCurrentProcessId();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetModuleFileNameW(IntPtr module, char* path, uint size);
    }
}
