using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Spacetide.Core.Duplicates
{
    internal enum HashChoice { Auto, XXH64, XXH3, ChainHash }

    // Only for in-process comparisons. Saved indexes, scan IDs and recovery proofs have stable formats.
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal sealed unsafe class ContentHash
    {
        internal static volatile HashChoice Preference;
        const int KeyWords = 39, PreparedWords = KeyWords + 10;
        delegate void Prepare(byte* key);
        const int Minimum = 1024;
        const int First = 1, Last = 2;
        internal delegate ulong Compute(byte* bytes, int count, ulong* state, ulong total, int flags, byte* key);

        // Resolve once per process, including the random key. A new choice applies only to new jobs.
        static class Vectors
        {
            internal static readonly Compute Xxh3, Chain;
            internal static readonly byte[] Key;
            internal static readonly Prepare PrepareKey;

            static Vectors()
            {
                try
                {
#if NATIVE_PASTE
                    int width = Hardware.Width;
                    if (width >= 512) Xxh3 = Xxh3Avx512;
                    else if (width >= 256) Xxh3 = Xxh3Avx2;
                    if (width < 512) return;
                    PrepareKey = PrepareChain;
                    Compute chain = Chain512;
#else
                    int width = NativeAcceleration.Width;
                    if (width >= 512) Xxh3 = NativeAcceleration.Export<Compute>("Xxh3Avx512");
                    if (width >= 256 && Xxh3 == null) Xxh3 = NativeAcceleration.Export<Compute>("Xxh3Avx2");
                    if (width < 512) return;
                    PrepareKey = NativeAcceleration.Export<Prepare>("PrepareChain");
                    var chain = NativeAcceleration.Export<Compute>("Chain512");
                    if (chain == null || PrepareKey == null) return;
#endif
                    // 39 independent words in physical lane order, then cached powers for the fold.
                    Key = new byte[PreparedWords * sizeof(ulong)];
                    using var random = RandomNumberGenerator.Create();
                    random.GetBytes(Key);
                    fixed (byte* p = Key) PrepareKey(p);
                    Chain = chain;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                    ex is CryptographicException || ex is ArgumentException || ex is System.Security.SecurityException)
                {
                    // Standalone desktop, an older helper, or unavailable entropy. Keep the supported path.
                }
            }
        }

#if NATIVE_PASTE
        // The native probe checks CPUID and the processor state enabled by Windows.
        internal static class Hardware
        {
            internal static readonly int Width = HashWidth();
        }

        [DllImport("PasteWindow", ExactSpelling = true)]
        static extern int HashWidth();
        [DllImport("PasteWindow", ExactSpelling = true)]
        static extern ulong Xxh3Avx2(byte* bytes, int count, ulong* state, ulong total, int flags, byte* key);
        [DllImport("PasteWindow", ExactSpelling = true)]
        static extern ulong Xxh3Avx512(byte* bytes, int count, ulong* state, ulong total, int flags, byte* key);
        [DllImport("PasteWindow", ExactSpelling = true)]
        static extern void PrepareChain(byte* key);
        [DllImport("PasteWindow", ExactSpelling = true)]
        static extern ulong Chain512(byte* bytes, int count, ulong* state, ulong total, int flags, byte* key);
#endif

        // The wide XXH3 loop wins on small, cache-resident inputs. Prefer
        // ChainHash for larger streams. The picker shows the large-block choice.
        internal static HashChoice Resolve(HashChoice choice, long length = long.MaxValue)
        {
            if (length < Minimum || choice == HashChoice.XXH64) return HashChoice.XXH64;
            if (choice == HashChoice.Auto && length <= (1 << 20)) choice = HashChoice.XXH3;
            if (choice != HashChoice.XXH3 && Vectors.Chain != null) return HashChoice.ChainHash;
            return Vectors.Xxh3 != null ? HashChoice.XXH3 : HashChoice.XXH64;
        }

        static Compute Routine(HashChoice choice) => choice == HashChoice.ChainHash ? Vectors.Chain :
            choice == HashChoice.XXH3 ? Vectors.Xxh3 : null;

#if TESTS
        internal static ulong TestVector(HashChoice choice, byte* data, int count, byte* key)
        {
            if (count < Minimum) throw new ArgumentOutOfRangeException(nameof(count));
            byte* prepared = stackalloc byte[PreparedWords * sizeof(ulong)];
            if (choice == HashChoice.ChainHash)
            {
                Buffer.MemoryCopy(key, prepared, PreparedWords * sizeof(ulong), KeyWords * sizeof(ulong));
                Vectors.PrepareKey(prepared);
                key = prepared;
            }
            return Routine(choice)(data, count, null, (ulong)count, First | Last, key);
        }
#endif

        internal static ulong Hash(byte* bytes, int count, HashChoice choice)
        {
            var compute = Routine(Resolve(choice, count));
            if (compute == null) return XxHash64.Hash(bytes, count);
            fixed (byte* key = Vectors.Key) return compute(bytes, count, null, (ulong)count, First | Last, key);
        }

        // One stream per reader. Full 1 KiB regions go straight to the native loop. Buffer only
        // split regions and keep XXH3's last (possibly overlapping) 64-byte stripe together.
        readonly HashChoice _choice;
        Compute _compute;
        XxHash64 _plain;
        ulong[] _state;
        byte[] _pending;
        long _length, _sent;
        int _held;
        ulong _digest;

        internal ContentHash(HashChoice choice) => _choice = choice;
        internal HashChoice Algorithm(long length) => Resolve(_choice, length);
        internal ulong Hash(byte* bytes, int count) => Hash(bytes, count, _choice);

        internal void Reset(long length)
        {
            _length = length;
            _sent = _held = 0;
            _compute = Routine(Algorithm(length));
            if (_compute == null) (_plain ??= new XxHash64()).Reset();
            else _state ??= new ulong[8];
        }

        internal void Update(byte* data, int count)
        {
            if (count < 0 || count > _length - _sent - _held) throw new InvalidDataException();
            if (_compute == null)
            {
                _plain.Update(data, count);
                _sent += count;
                return;
            }
            fixed (ulong* state = _state)
            fixed (byte* key = Vectors.Key)
            while (count > 0)
            {
                long left = _length - _sent;
                int take = left == count && _held == 0 ? count :
                    (int)(Math.Min(left - 64, count) & ~1023L);
                if (_held == 0 && take > 0)
                {
                    _digest = _compute(data, take, state, (ulong)_length, (_sent == 0 ? First : 0) | (take == left ? Last : 0), key);
                    _sent += take;
                }
                else
                {
                    int region = left < 1088 ? (int)left : 1024;
                    take = Math.Min(count, region - _held);
                    _pending ??= new byte[1087];
                    fixed (byte* buffer = _pending)
                    {
                        Buffer.MemoryCopy(data, buffer + _held, region - _held, take);
                        _held += take;
                        if (_held == region)
                        {
                            _digest = _compute(buffer, region, state, (ulong)_length, (_sent == 0 ? First : 0) | (region == left ? Last : 0), key);
                            _sent += region;
                            _held = 0;
                        }
                    }
                }
                data += take;
                count -= take;
            }
        }

        internal ulong Digest()
        {
            if (_sent != _length) throw new InvalidDataException();
            return _compute == null ? _plain.Digest() : _digest;
        }
    }
}
