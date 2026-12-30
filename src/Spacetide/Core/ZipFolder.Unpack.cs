using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Copy;

namespace Spacetide.Core
{
    internal sealed partial class ZipFolder
    {
        // What is read, unpacked and written at once.
        const int Block = 1 << 20;
        const int Together = 64;           // (files at most that one core takes at a time)

        internal override unsafe List<(string Name, string Why)> Unpack(string[] paths, string to, Action<long> wrote, CancellationToken token)
        {
            var entries = Of(paths, out int above);
            var files = Array.FindAll(entries, entry => (entry.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) == 0);
            var failed = MakeFolders(entries, above, to);
            // Files that follow each other in the ZIP file are read in one go.
            Array.Sort(files, (a, b) => a.At.CompareTo(b.At));
            var parts = new List<(int First, int Count, long Work)>();
            for (int i = 0; i < files.Length;)
            {
                int first = i;
                long start = files[i].At, work = 0;
                do work += files[i].Packed + files[i].Size + 65536;
                while (++i < files.Length && i - first < Together && files[i].At + files[i].Packed - start <= Block && work < 4 * Block);
                parts.Add((first, i - first, work));
            }
            // (the largest first, so no core waits for one at the end; but a hard disk reads them as they lie)
            if (VolumeInfo.ForPath(File).SeekPenalty != true) parts.Sort((a, b) => b.Work.CompareTo(a.Work));
            var mark = Mark(File, null);     // (where the ZIP file came from is said of what was in it too)
            // Windows makes files one after the other: many cores only get in each other's way there, and help where there is much to unpack.
            long each = Total(files.Where(entry => entry.Method != 0)) / Math.Max(1, files.Length);
            int next = -1, cores = Math.Min((int)Math.Min(16, 5 + each / 16384), Environment.ProcessorCount), workers = Math.Max(1, Math.Min(parts.Count, cores));
            void Work()
            {
                using var place = new OutFiles(to, mark);
                using var read = new Reader(this, workers < cores);
                for (int part; (part = Interlocked.Increment(ref next)) < parts.Count;)
                {
                    var (first, count, _) = parts[part];
                    read.Until = files[first + count - 1].At + files[first + count - 1].Packed + 4096;
                    for (int i = first; i < first + count; i++)
                    {
                        WorkPause.Point(token);
                        token.ThrowIfCancellationRequested();
                        ref var entry = ref files[i];
                        try { read.Unpack(entry, entry.Name.Substring(above), place, wrote, token); }
                        catch (Exception ex) when (ex is InvalidDataException || ex is IOException && !Full(ex) || ex is UnauthorizedAccessException)
                        {
                            lock (failed) failed.Add((FileTree.NameIn(entry.Name), ex is InvalidDataException ? "this file is damaged in the archive" : ex.Message));
                        }
                    }
                }
            }
            try { Parallel.For(0, workers, i => Work()); }
            catch (AggregateException all)
            {
                token.ThrowIfCancellationRequested();
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(all.Flatten().InnerExceptions[0]).Throw();
            }
            return failed;
        }

        internal static bool Full(Exception ex) => (ex.HResult & 0xFFFF) is 112 or 39;      // (the drive has no room: the others would fail too)

        // ------------------------------------------------------------------ the library for it, on 64-bit Windows

        [UnmanagedFunctionPointer(CallingConvention.Cdecl), System.Security.SuppressUnmanagedCodeSecurity] internal unsafe delegate int Inflate(byte* state, ref byte* input, byte* inputEnd, byte* start, ref byte* output, byte* outputEnd, int last);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl), System.Security.SuppressUnmanagedCodeSecurity] unsafe delegate uint Crc(uint start, byte* bytes, UIntPtr count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Has();
#if TESTS
        internal static Inflate _inflate = NativeAcceleration.Export<Inflate>("Inflate");
#else
        static readonly Inflate _inflate = NativeAcceleration.Export<Inflate>("Inflate");
#endif
        static readonly Crc _crc = NativeAcceleration.Export<Has>("HasCrc32")?.Invoke() == 1 ? NativeAcceleration.Export<Crc>("Crc32") : null;
        [DllImport("ntdll.dll")] static extern unsafe uint RtlComputeCrc32(uint start, byte* bytes, int count);

        /// <summary>The check number of a ZIP file, going on from that of what came before.</summary>
        /// <summary>Whether the processor itself works out <see cref="Check"/>.</summary>
        internal static bool FastCheck => _crc != null;
        internal static unsafe uint Check(uint before, byte* bytes, int count) => _crc != null ? _crc(before, bytes, (UIntPtr)(uint)count) : RtlComputeCrc32(before, bytes, count);

        /// <summary>Reads and unpacks for one thread.</summary>
        sealed unsafe class Reader : IDisposable
        {
            const int State = 16384;
            readonly string File;
            readonly FileStream _file;
            readonly IntPtr _handle;
            readonly long _length;
            readonly bool _behind;                  // (a core is free to write while this one unpacks)
            IntPtr _memory;
            Pieces _pieces;                         // of large files
            long _at;                               // where in the ZIP file what is in _in begins
            int _got;
            internal long Until;                    // what is read ahead ends here

            internal Reader(ZipFolder zip, bool behind)
            {
                (File, _behind) = (zip.File, behind);
                _file = Read(File, 1);
                _handle = _file.SafeFileHandle.DangerousGetHandle();
                _length = _file.Length;
                _memory = Marshal.AllocHGlobal(State + 2 * Block);
            }

            byte* _state => (byte*)_memory;
            byte* _in => (byte*)_memory + State;
            byte* _out => (byte*)_memory + State + Block;

            int ReadAt(long at, byte* to, int count)
            {
                int got = 0;
                while (got < count)
                {
                    long from = at + got;
                    int status = CopyNative.NtReadFile(_handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, to + got, (uint)(count - got), &from, IntPtr.Zero);
                    if (status == CopyNative.STATUS_END_OF_FILE) break;
                    if (status != 0) throw OutFiles.Refused(status);
                    if ((int)io.Information == 0) break;
                    got += (int)io.Information;
                }
                return got;
            }

            /// <summary>This much of the ZIP file, with as much of what follows as is needed soon.</summary>
            byte* Have(long at, int count)
            {
                if (at < _at || at + count > _at + _got)
                {
                    _got = 0;
                    _at = at;
                    _got = ReadAt(at, _in, (int)Math.Max(count, Math.Min(Block, Until - at)));
                    if (_got < count) throw new InvalidDataException();
                }
                return _in + (at - _at);
            }

            internal void Unpack(in Entry entry, string name, OutFiles to, Action<long> wrote, CancellationToken token)
            {
                if (entry.Locked) throw new IOException("this file needs a password: open the archive in the app that created it");
                if (entry.Method is not (0 or 8)) throw new IOException("this file uses a compression method SpaceTide does not support");
                // (a table that was tampered with can name any place: only what lies in the file is read)
                if (entry.Packed < 0 || entry.At > _length - 30 || entry.Packed > _length - 30 - entry.At) throw new InvalidDataException();
                byte* head = Have(entry.At, 30);
                if (*(uint*)head != 0x04034b50) throw new InvalidDataException();
                long at = entry.At + 30 + *(ushort*)(head + 26) + *(ushort*)(head + 28);
                bool stored = entry.Method == 0;
                if (stored && entry.Size != entry.Packed) throw new InvalidDataException();
                if (entry.Size > Block || entry.Packed > Block || !stored && _inflate == null && entry.Size > 0)
                {
                    Long(entry, at, name, to, wrote, token);
                    return;
                }
                int size = (int)entry.Size;
                byte* bytes = _out;
                if (size > 0)
                {
                    byte* from = Have(at, (int)entry.Packed);
                    if (stored) bytes = from;
                    else
                    {
                        byte* written = _out;
                        Clear();
                        _inflate(_state, ref from, from + entry.Packed, _out, ref written, _out + size, 1);
                        if (written != _out + size) throw new InvalidDataException();
                    }
                }
                if (Check(0, bytes, size) != entry.Check) throw new InvalidDataException();
                to.Put(name, bytes, size, entry.Modified, entry.Attributes);
                wrote(size);
            }

            // (the rest of it is filled as it is needed)
            void Clear() { for (int i = 0; i < 8; i++) ((long*)_state)[i] = 0; }

            /// <summary>One that is unpacked piece by piece.</summary>
            void Long(in Entry entry, long at, string name, OutFiles to, Action<long> wrote, CancellationToken token)
            {
                _pieces ??= new Pieces();
                _pieces.Behind = _behind && entry.Size >= 8 * Block;
                uint check = 0;
                void Also(IntPtr bytes, int count)
                {
                    check = Check(check, (byte*)bytes, count);
                    wrote(count);
                }
                using var slow = entry.Method == 8 && _inflate == null ? new Slow(File, at) : null;
                var file = to.Create(name, entry.Size, entry.Attributes);
                try
                {
                    long end = at + entry.Packed, left = entry.Size;
                    byte* from = _in, fromEnd = _in;
                    _got = 0;                       // (what was read ahead is written over)
                    if (slow == null) Clear();
                    for (int before = 0, count; left > 0; left -= count, before = Math.Min(Pieces.Kept, count))
                    {
                        WorkPause.Point(token);
                        token.ThrowIfCancellationRequested();
                        count = (int)Math.Min(left, Block);
                        byte* here = _pieces.Here;
                        if (slow != null || entry.Method == 0)
                        {
                            if ((slow != null ? slow.Read(here, count) : ReadAt(at, here, count)) < count) throw new InvalidDataException();
                            at += count;
                        }
                        else
                        {
                            byte* written = here;
                            while (written < here + count)
                            {
                                if (at < end && fromEnd - from < 2048)
                                {
                                    int kept = (int)(fromEnd - from);
                                    for (int i = 0; i < kept; i++) _in[i] = from[i];
                                    int more = ReadAt(at, _in + kept, (int)Math.Min(end - at, Block - kept));
                                    if (more == 0) throw new InvalidDataException();
                                    at += more;
                                    from = _in;
                                    fromEnd = _in + kept + more;
                                }
                                int said = _inflate(_state, ref from, fromEnd, here - before, ref written, here + count, at == end ? 1 : 0);
                                if (said is < 0 or 2 && written < here + count) throw new InvalidDataException();
                            }
                        }
                        _pieces.Write(file, count, Also);
                    }
                    _pieces.Wait();
                    if (check != entry.Check) throw new InvalidDataException();
                    to.Finish(ref file, name, entry.Modified);
                }
                finally
                {
                    _pieces.Rest();
                    OutFiles.Drop(ref file);
                }
            }

            public void Dispose()
            {
                _file.Dispose();
                _pieces?.Dispose();
                Marshal.FreeHGlobal(_memory);
                _memory = IntPtr.Zero;
            }
        }

        /// <summary>Unpacks with what .NET has, where the library is missing.</summary>
        sealed unsafe class Slow : IDisposable
        {
            readonly DeflateStream _from;
            readonly byte[] _bytes = new byte[1 << 16];

            internal Slow(string zip, long at)
            {
                var file = ZipFolder.Read(zip, 1 << 16);
                file.Position = at;
                _from = new DeflateStream(file, CompressionMode.Decompress);
            }

            internal int Read(byte* to, int count)
            {
                int got = 0;
                for (int more; got < count && (more = _from.Read(_bytes, 0, Math.Min(count - got, _bytes.Length))) > 0; got += more) Marshal.Copy(_bytes, 0, (IntPtr)(to + got), more);
                return got;
            }

            public void Dispose() => _from.Dispose();
        }

        /// <summary>What Windows keeps beside a file about where it came from: read, or written to a file from there.</summary>
        internal static byte[] Mark(string file, byte[] mark)
        {
            using var handle = Native.CreateFileW(Organize.Organizer.Long(file) + ":Zone.Identifier", mark == null ? 0x80000000 : 0x40000000, 7, IntPtr.Zero, mark == null ? 3u : 2u, 0, IntPtr.Zero);
            if (handle.IsInvalid) return null;
            using var stream = new FileStream(handle, mark == null ? FileAccess.Read : FileAccess.Write, 1);
            if (mark != null) stream.Write(mark, 0, mark.Length);
            else mark = Bytes(stream, 0, (int)Math.Min(stream.Length, 65536));
            return mark;
        }
    }
}
