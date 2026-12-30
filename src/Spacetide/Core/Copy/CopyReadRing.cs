using System;
using System.Runtime.InteropServices;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    // One producer owns this ring. Split only complete, aligned pieces, so the writer and
    // verifier always see the same 4 MiB blocks as in the synchronous path.
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal sealed unsafe class CopyReadRing : IDisposable
    {
        const string Api = "api-ms-win-core-ioring-l1-1-0.dll";
        IntPtr _ring, _source;
        readonly IntPtr[] _buffers;
        readonly int _chunk;
        CopyReadRing(IntPtr[] buffers, int chunk) { _buffers = buffers; _chunk = chunk; }

        // Windows SDK ioringapi.h. On 64-bit Windows both reference unions start at byte eight.
        [StructLayout(LayoutKind.Sequential)]
        struct Reference { internal int Kind; internal IntPtr Value; }
        [StructLayout(LayoutKind.Sequential)]
        struct Buffer { internal IntPtr Address; internal uint Length; }
        [StructLayout(LayoutKind.Sequential)]
        struct Completion { internal UIntPtr Tag; internal int Status; internal UIntPtr Bytes; }

        [DllImport(Api)] static extern int CreateIoRing(int version, ulong flags, uint requests, uint completions, out IntPtr ring);
        [DllImport(Api)] static extern int BuildIoRingRegisterBuffers(IntPtr ring, uint count, Buffer* buffers, UIntPtr tag);
        [DllImport(Api)] static extern int BuildIoRingReadFile(IntPtr ring, Reference file, Reference data, uint length, long at, UIntPtr tag, uint flags);
        [DllImport(Api)] static extern int SubmitIoRing(IntPtr ring, uint waitFor, uint milliseconds, out uint submitted);
        [DllImport(Api)] static extern int PopIoRingCompletion(IntPtr ring, out Completion completion);
        [DllImport(Api)] static extern int CloseIoRing(IntPtr ring);

        internal static CopyReadRing Open(IntPtr source, IntPtr[] buffers, int count, bool cached, int chunk = CopyRun.LargeChunk)
        {
            if (IntPtr.Size != 8 || OsVersion.Build < 22000) return null;
            var reader = new CopyReadRing(buffers, chunk);
            bool ready = false;
            try
            {
                if (CreateIoRing(1, 0, 8, 16, out reader._ring) != 0) return null;
                // An independent asynchronous handle to the same file object, never a second path lookup.
                if (Create(source, "", FILE_READ_DATA, Native.FILE_SHARE_ALL, FILE_OPEN,
                    FILE_NON_DIRECTORY_FILE | (cached ? FILE_SEQUENTIAL_ONLY : FILE_NO_INTERMEDIATE_BUFFERING),
                    0, 0, out reader._source) != 0) return null;
                Buffer* views = stackalloc Buffer[count];
                for (int i = 0; i < count; i++)
                    views[i] = new Buffer { Address = buffers[i], Length = (uint)chunk };
                if (BuildIoRingRegisterBuffers(reader._ring, (uint)count, views, UIntPtr.Zero) != 0 ||
                    SubmitIoRing(reader._ring, 1, uint.MaxValue, out _) != 0 ||
                    PopIoRingCompletion(reader._ring, out var op) != 0 || op.Status != 0) return null;
                ready = true;
                return reader;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { return null; }
            finally { if (!ready) reader.Dispose(); }
        }

        internal bool Read(IntPtr destination, long offset, int depth)
        {
            int index = Array.IndexOf(_buffers, destination);
            if (index < 0) return false;
            var file = new Reference { Value = _source };
            uint bytes = (uint)(_chunk / depth);
            for (uint i = 0; i < depth; i++)
            {
                var data = new Reference { Kind = 1, Value = new IntPtr(((long)(bytes * i) << 32) | (uint)index) };
                if (BuildIoRingReadFile(_ring, file, data, bytes, offset + i * bytes, (UIntPtr)i, 0) != 0) return false;
            }

            // No timeouts. Wait for the whole batch before allowing a buffer to be used again.
            // A failed individual read still has a completion, and completions can be out of order.
            if (SubmitIoRing(_ring, (uint)depth, uint.MaxValue, out uint sent) != 0) return false;
            int complete = 0;
            for (int i = 0; i < sent; i++)
            {
                if (PopIoRingCompletion(_ring, out var op) != 0) return false;
                if (op.Status == 0 && op.Bytes.ToUInt64() == bytes && op.Tag.ToUInt64() < (uint)depth)
                    complete |= 1 << (int)op.Tag.ToUInt32();
            }
            return complete == (1 << depth) - 1;
        }

        public void Dispose()
        {
            if (_ring != IntPtr.Zero) { CloseIoRing(_ring); _ring = IntPtr.Zero; }
            if (_source != IntPtr.Zero) { Native.NtClose(_source); _source = IntPtr.Zero; }
        }
    }
}
