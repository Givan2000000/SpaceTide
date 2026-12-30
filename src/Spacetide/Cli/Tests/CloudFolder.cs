using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Cli
{
    /// <summary>
    /// A cloud service of the tests' own, in one folder: OneDrive, Dropbox and Box keep their files through the same part of
    /// Windows (the Cloud Files API, Windows 10 1709 and later).  Files are really there, only in the "cloud" (in memory), or
    /// brought here again, and every download that something starts is counted.  Nothing leaves this PC.
    /// </summary>
    sealed unsafe class CloudFolder : IDisposable
    {
        internal readonly string Path;
        readonly List<byte[]> _contents = new List<byte[]>();
        readonly Callback _fetch, _deleted;
        long _connection;
        int _downloads;
        long _bytes;

        /// <summary>How often content was asked for, and how much was handed out.</summary>
        internal int Downloads => Volatile.Read(ref _downloads);
        internal long Downloaded => Interlocked.Read(ref _bytes);

        internal static bool Works => Environment.OSVersion.Version.Build >= 16299 && File.Exists(System.IO.Path.Combine(Environment.SystemDirectory, "cldapi.dll"));

        internal CloudFolder(string path)
        {
            Path = path;
            Directory.CreateDirectory(path);
            byte* identity = stackalloc byte[4];
            fixed (char* name = "SpaceTide tests", version = "1")
            {
                var about = new Registration { StructSize = (uint)sizeof(Registration), Name = name, Version = version, Identity = identity, IdentityLength = 4,
                    Provider = new Guid("7d1f6f0e-6a59-4f0c-9d43-5a1f3f1c0b77") };
                // full: a download fetches the whole file.  always full: the folders say all that is in them.
                var how = new Policies { StructSize = (uint)sizeof(Policies), Hydration = 2, Population = 3, InSync = 0 };
                Must(CfRegisterSyncRoot(path, about, how, 1 | 2 | 4));
            }
            _fetch = Fetch;
            _deleted = (info, parameters) => { };
            var table = stackalloc CallbackEntry[3];
            table[0] = new CallbackEntry { Type = 0, Function = Marshal.GetFunctionPointerForDelegate(_fetch) };
            table[1] = new CallbackEntry { Type = 10, Function = Marshal.GetFunctionPointerForDelegate(_deleted) };
            table[2] = new CallbackEntry { Type = 0xFFFFFFFF };
            Must(CfConnectSyncRoot(path, table, IntPtr.Zero, 0, out _connection));
        }

        /// <summary>A file that is only in the cloud.</summary>
        internal string Online(string name, byte[] content, DateTime? changed = null)
        {
            string file = System.IO.Path.Combine(Path, name), folder = System.IO.Path.GetDirectoryName(file);
            Directory.CreateDirectory(folder);
            long when = (changed ?? new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)).ToFileTimeUtc();
            int id = Keep(content);
            fixed (char* leaf = System.IO.Path.GetFileName(file))
            {
                var info = new PlaceholderInfo { Name = leaf, Created = when, Accessed = when, Written = when, Changed = when, Attributes = 0x80, Size = content.Length, Identity = &id, IdentityLength = 4, Flags = 2 };
                Must(CfCreatePlaceholders(folder, &info, 1, 1, out _));
                Must(info.Result);
            }
            return file;
        }

        /// <summary>A file of the service whose content is on this PC.</summary>
        internal string Local(string name, byte[] content)
        {
            string file = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
            File.WriteAllBytes(file, content);
            int id = Keep(content);
            using var h = Open(file);
            Must(CfConvertToPlaceholder(h, &id, 4, 1, null, IntPtr.Zero));
            return file;
        }

        /// <summary>Its content leaves this PC, as with "Free up space".</summary>
        internal void FreeUp(string file)
        {
            using var h = Open(file);
            Must(CfDehydratePlaceholder(h, 0, -1, 0, IntPtr.Zero));
        }

        internal void Bring(string file)
        {
            using var h = Open(file);
            Must(CfHydratePlaceholder(h, 0, -1, 0, IntPtr.Zero));
        }

        int Keep(byte[] content)
        {
            lock (_contents) { _contents.Add(content); return _contents.Count - 1; }
        }

        static SafeFileHandle Open(string file)
        {
            var h = CreateFileW(@"\\?\" + file, 0x80000000 | 0x40000000, 7, IntPtr.Zero, 3, 0x00200000 /* the placeholder itself */, IntPtr.Zero);
            return h.IsInvalid ? throw new System.ComponentModel.Win32Exception() : h;
        }

        void Fetch(IntPtr info, IntPtr parameters)
        {
            var about = (CallbackInfo*)info;
            var wanted = (FetchParameters*)parameters;
            byte[] content;
            lock (_contents) content = _contents[*(int*)about->Identity];
            Interlocked.Increment(ref _downloads);
            const int Step = 1 << 20;
            fixed (byte* from = content)
                for (long at = wanted->Offset, end = Math.Min(content.Length, wanted->Offset + wanted->Length); at < end; at += Step)
                {
                    long count = Math.Min(Step, end - at);
                    var to = new OperationInfo { StructSize = (uint)sizeof(OperationInfo), Type = 0, Connection = about->Connection, Transfer = about->Transfer, Request = about->Request };
                    var data = new TransferParameters { ParamSize = (uint)sizeof(TransferParameters), Buffer = from + at, Offset = at, Length = count };
                    if (CfExecute(&to, &data) < 0) return;
                    Interlocked.Add(ref _bytes, count);
                }
        }

        public void Dispose()
        {
            if (_connection != 0) CfDisconnectSyncRoot(_connection);
            _connection = 0;
            CfUnregisterSyncRoot(Path);
            GC.KeepAlive(_fetch);
            GC.KeepAlive(_deleted);
        }

        static void Must(int result) { if (result < 0) Marshal.ThrowExceptionForHR(result); }

        // ---------------------------------------------------------------- cfapi.h, 64 bit

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void Callback(IntPtr info, IntPtr parameters);

        [StructLayout(LayoutKind.Sequential)]
        struct Registration { internal uint StructSize; internal char* Name, Version; internal void* Identity; internal uint IdentityLength; internal void* File; internal uint FileLength; internal Guid Provider; }
        [StructLayout(LayoutKind.Sequential)]
        struct Policies { internal uint StructSize; internal ushort Hydration, HydrationMore, Population, PopulationMore; internal uint InSync, HardLink, Management; }
        [StructLayout(LayoutKind.Sequential)]
        struct CallbackEntry { internal uint Type; internal IntPtr Function; }
        [StructLayout(LayoutKind.Sequential)]
        struct PlaceholderInfo { internal char* Name; internal long Created, Accessed, Written, Changed; internal uint Attributes; internal long Size; internal void* Identity; internal uint IdentityLength, Flags; internal int Result; internal long Usn; }
        [StructLayout(LayoutKind.Sequential)]
        struct CallbackInfo { internal uint StructSize; internal long Connection; internal IntPtr Context; internal char* VolumeGuid, VolumeDos; internal uint Serial; internal long RootId; internal void* RootIdentity; internal uint RootIdentityLength;
            internal long FileId, FileSize; internal void* Identity; internal uint IdentityLength; internal char* Path; internal long Transfer; internal byte Priority; internal IntPtr Vector, Process; internal long Request; }
        [StructLayout(LayoutKind.Sequential)]
        struct FetchParameters { internal uint ParamSize; internal long Flags, Offset, Length; }
        [StructLayout(LayoutKind.Sequential)]
        struct OperationInfo { internal uint StructSize, Type; internal long Connection, Transfer; internal IntPtr Vector, Status; internal long Request; }
        [StructLayout(LayoutKind.Sequential)]
        struct TransferParameters { internal uint ParamSize; internal long FlagsAndStatus; internal byte* Buffer; internal long Offset, Length; }

        // ---------------------------------------------------------------- in a process of its own

        /// <summary>Content told by its size and a number, so that both sides can make it.</summary>
        internal static byte[] Data(int size, int seed)
        {
            var data = new byte[size];
            new Random(seed).NextBytes(data);
            return data;
        }

        /// <summary>The service, told what to do line by line until its input ends.</summary>
        internal static bool Serve(string path, TextReader orders, TextWriter answers)
        {
            using var cloud = new CloudFolder(path);
            answers.WriteLine("ready");
            answers.Flush();
            for (string line; (line = orders.ReadLine()) != null;)
            {
                string[] part = line.Split('\t');
                string said = "";
                try
                {
                    if (part[0] == "online") cloud.Online(part[1], Data(int.Parse(part[2]), int.Parse(part[3])));
                    else if (part[0] == "local") cloud.Local(part[1], Data(int.Parse(part[2]), int.Parse(part[3])));
                    else if (part[0] == "free") cloud.FreeUp(System.IO.Path.Combine(path, part[1]));
                    else if (part[0] == "bring") cloud.Bring(System.IO.Path.Combine(path, part[1]));
                    else if (part[0] != "count") said = "unknown order";
                }
                catch (Exception ex) { said = ex.Message.Replace("\r", " ").Replace("\n", " "); }
                answers.WriteLine(cloud.Downloads + "\t" + said);
                answers.Flush();
            }
            return true;
        }

        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)] static extern int CfRegisterSyncRoot(string path, in Registration registration, in Policies policies, uint flags);
        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)] static extern int CfUnregisterSyncRoot(string path);
        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)] static extern int CfConnectSyncRoot(string path, CallbackEntry* table, IntPtr context, uint flags, out long key);
        [DllImport("cldapi.dll")] static extern int CfDisconnectSyncRoot(long key);
        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)] static extern int CfCreatePlaceholders(string folder, PlaceholderInfo* infos, uint count, uint flags, out uint done);
        [DllImport("cldapi.dll")] static extern int CfConvertToPlaceholder(SafeFileHandle file, void* identity, uint length, uint flags, long* usn, IntPtr overlapped);
        [DllImport("cldapi.dll")] static extern int CfDehydratePlaceholder(SafeFileHandle file, long start, long length, uint flags, IntPtr overlapped);
        [DllImport("cldapi.dll")] static extern int CfHydratePlaceholder(SafeFileHandle file, long start, long length, uint flags, IntPtr overlapped);
        [DllImport("cldapi.dll")] static extern int CfExecute(OperationInfo* info, void* parameters);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
    }
}
