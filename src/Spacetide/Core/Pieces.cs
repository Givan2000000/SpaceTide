using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// Room for a large file that is written piece by piece.  With <see cref="Behind"/> another core writes the last piece while the next
    /// one is put into <see cref="Here"/>.
    /// </summary>
    internal sealed unsafe class Pieces : IDisposable
    {
        internal const int Size = 1 << 20;
        /// <summary>This much of the end of the last piece is always there in front of <see cref="Here"/>.</summary>
        internal const int Kept = 1 << 16;

        IntPtr _this = Marshal.AllocHGlobal(Kept + Size), _other;
        Task<int> _writing;
        internal bool Behind;

        internal byte* Here => (byte*)_this + Kept;

        /// <param name="also">Done with the piece on the core that writes it.</param>
        internal void Write(IntPtr file, int count, Action<IntPtr, int> also)
        {
            Wait();
            byte* bytes = Here;
            var piece = (IntPtr)bytes;
            int kept = Math.Min(Kept, count);
            if (!Behind)
            {
                int status = OutFiles.Write(file, bytes, count);
                if (status != 0) throw OutFiles.Refused(status);
                also(piece, count);
                Buffer.MemoryCopy(bytes + count - kept, bytes - kept, kept, kept);
                return;
            }
            _writing = Task.Run(() =>
            {
                int status = OutFiles.Write(file, (byte*)piece, count);
                also(piece, count);
                return status;
            });
            if (_other == IntPtr.Zero) _other = Marshal.AllocHGlobal(Kept + Size);
            (_this, _other) = (_other, _this);
            Buffer.MemoryCopy(bytes + count - kept, Here - kept, kept, kept);
        }

        /// <summary>Returns once the last piece is written.</summary>
        internal void Wait()
        {
            int status = _writing?.Result ?? 0;
            _writing = null;
            if (status != 0) throw OutFiles.Refused(status);
        }

        /// <summary>The same where it does not matter anymore whether it was.</summary>
        internal void Rest()
        {
            _writing?.Wait();
            _writing = null;
        }

        public void Dispose()
        {
            Rest();
            Marshal.FreeHGlobal(_this);
            Marshal.FreeHGlobal(_other);
            (_this, _other) = (IntPtr.Zero, IntPtr.Zero);
        }
    }
}
