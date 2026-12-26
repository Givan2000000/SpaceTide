using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Resources;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.UI
{
    /// <summary>
    /// The pages of the program people run, packed in small groups (Build\Trim.cs). The head of the resources names this class, and .NET
    /// asks it for a page when WPF opens one: it is made once to read the resources and once as the set of them.
    /// </summary>
    public sealed unsafe class PackedPages : ResourceSet, IResourceReader
    {
        readonly byte* _resources;
        readonly Dictionary<string, (Block Block, int Start, int Length)> _pages;

        // Neighbouring pages often open together. The bytes may be collected as
        // soon as the reader has copied out the last requested page.
        sealed class Block
        {
            internal int At, Packed, Length;
            volatile WeakReference<byte[]> _plain;

            internal byte[] Open(byte* resources)
            {
                var plain = _plain;
                if (plain != null && plain.TryGetTarget(out var cached)) return cached;
                var data = new byte[Length];
                using (var stream = new DeflateStream(new UnmanagedMemoryStream(resources + At, Packed), CompressionMode.Decompress))
                {
                    for (int n = 0; n < data.Length;)
                    {
                        int read = stream.Read(data, n, data.Length - n);
                        if (read == 0) throw new EndOfStreamException();
                        n += read;
                    }
                    if (stream.ReadByte() != -1) throw new InvalidDataException();
                }
                _plain = new WeakReference<byte[]>(data);
                return data;
            }
        }

        public PackedPages(Stream resources)
        {
            _resources = ((UnmanagedMemoryStream)resources).PositionPointer - resources.Position;
            var read = new BinaryReader(resources);
            read.ReadInt64();   // the mark of a resources file, and its version
            read.ReadBytes(read.ReadInt32());
            int count = read.ReadInt32();
            _pages = new Dictionary<string, (Block, int, int)>(count, StringComparer.Ordinal);
            while (count > 0)
            {
                var block = new Block();
                int pages = read.ReadInt32();
                if (pages <= 0 || pages > count) throw new InvalidDataException();
                count -= pages;
                for (int i = 0; i < pages; i++)
                {
                    string name = read.ReadString();
                    int length = read.ReadInt32();
                    if (length < 0) throw new InvalidDataException();
                    _pages.Add(name, (block, block.Length, length));
                    block.Length = checked(block.Length + length);
                }
                block.Packed = read.ReadInt32();
                if (block.Packed < 0 || block.Packed > resources.Length - resources.Position) throw new InvalidDataException();
                block.At = checked((int)resources.Position);
                resources.Position += block.Packed;
            }
        }

        public PackedPages(IResourceReader pages)
        {
            _resources = ((PackedPages)pages)._resources;
            _pages = ((PackedPages)pages)._pages;
        }

        public override object GetObject(string name)
        {
            if (!_pages.TryGetValue(name, out var at)) return null;
            var bytes = at.Block.Open(_resources);
            var page = new Page(at.Length);
            page.Write(bytes, at.Start, at.Length);
            page.Position = 0;
            return page;
        }

        public override object GetObject(string name, bool ignoreCase) => GetObject(ignoreCase ? name.ToLowerInvariant() : name);

        /// <summary>A page while WPF reads it.</summary>
        sealed class Page : UnmanagedMemoryStream
        {
            IntPtr _memory;

            internal Page(int length)
            {
                _memory = Marshal.AllocHGlobal(length);
                Initialize((byte*)_memory, length, length, FileAccess.ReadWrite);
            }

            ~Page() => Dispose(false);

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                Marshal.FreeHGlobal(Interlocked.Exchange(ref _memory, IntPtr.Zero));
            }
        }
    }
}
