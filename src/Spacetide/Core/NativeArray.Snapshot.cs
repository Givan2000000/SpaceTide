using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Spacetide.Core
{
    public sealed unsafe partial class NativeArray<T> where T : unmanaged
    {
        const int Page = 4096;
        volatile HashSet<int> _private;
        volatile int _last = -1;
        internal bool Shared => _private != null;

        // Each snapshot has its own contiguous view. Protect just the edited pages on BOTH
        // sides, so old selections, open reports and a cancelled update keep their own data.
        // Mapping the whole view with FILE_MAP_COPY would commit another complete index.
        internal NativeArray<T> Snapshot(int length)
        {
            long bytes = (long)Length * sizeof(T), need = (long)length * sizeof(T);
            if (need < bytes) throw new ArgumentOutOfRangeException(nameof(length));
            if (bytes >= Page && Owner.FileBacked && ((long)Ptr & (Page - 1)) == 0)
            {
                lock (this)
                {
                    var view = Owner.View((byte*)Ptr - Owner.Base, need, out long start);
                    if (view != null)
                    {
                        _private ??= new HashSet<int>();
                        var copy = view.Slice<T>(start, length);
                        copy._private = new HashSet<int>();
                        foreach (int page in _private)
                        {
                            long at = (long)page * Page;
                            copy.Protect(page, page);
                            CopyMemory((byte*)Ptr + at, (byte*)copy.Ptr + at, Math.Min(Page, bytes - at));
                        }
                        // The additional space may overlap another column in the backing
                        // file. Make it private and clear it before inspecting any bits.
                        if (length > Length)
                        {
                            copy.Writable(Length, length - Length);
                            for (int i = Length; i < length; i++) copy.Ptr[i] = default;
                        }
                        return copy;
                    }
                }
            }
            // Small, unmapped or outgrown columns are independent of the other columns.
            var result = Allocate(length);
            if (bytes != 0) CopyMemory(Ptr, result.Ptr, bytes);
            return result;
        }

        // Raw-pointer writers must cover their range before writing.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Writable(int index, int count = 1)
        {
            if (_private == null || count <= 0) return;
            int first = (int)((long)index * sizeof(T) / Page);
            int last = (int)((((long)index + count) * sizeof(T) - 1) / Page);
            if (first != last || _last != first) Protect(first, last);
        }

        void Protect(int first, int last)
        {
            const uint WriteCopy = 8;
            lock (this)
            {
                for (int i = first; i <= last; i++)
                {
                    if (_private.Contains(i)) continue;
                    int end = i;
                    while (end < last && !_private.Contains(end + 1)) end++;
                    if (!Native.VirtualProtect((IntPtr)((byte*)Ptr + (long)i * Page),
                        (UIntPtr)((ulong)(end - i + 1) * Page), WriteCopy, out _))
                        throw new OutOfMemoryException("Could not isolate the changed scan pages.");
                    for (; i < end; i++) _private.Add(i);
                    _private.Add(end);
                }
                _last = last;
            }
        }
    }
}
