// Fast path for ordinary 1 KiB NTFS file records. The input stays intact so
// the general scanner can handle every other layout, including damaged records.
#include <cstdint>
#include <cstring>
#include <emmintrin.h>

namespace {
using Bytes = const uint8_t*;

template<class T> T Read(Bytes p)
{
    T value;
    std::memcpy(&value, p, sizeof(value));
    return value;
}

// Same layout as NtfsMftScanner.NativeBatch. All columns are based at record zero.
// No write index comes from the record or its parent reference.
struct Batch
{
    int* parent;
    uint16_t* parentSeq;
    uint16_t* seq;
    int* nameStart;
    uint16_t* nameLen;
    int64_t* size;
    int64_t* alloc;
    int64_t* modified;
    uint32_t* flags;
    uint8_t* names;
    int* other;
    uint64_t bytes;
    int capacity, used, files, directories;
};

bool Narrow(Bytes src, uint8_t* dst, int count)
{
    while (count >= 8) {
        const auto words = _mm_loadu_si128(reinterpret_cast<const __m128i*>(src));
        if (_mm_movemask_epi8(_mm_cmpeq_epi16(_mm_srli_epi16(words, 8), _mm_setzero_si128())) != 0xffff)
            return false;
        _mm_storel_epi64(reinterpret_cast<__m128i*>(dst), _mm_packus_epi16(words, words));
        src += 16;
        dst += 8;
        count -= 8;
    }
    for (int i = 0; i < count; ++i) {
        if (src[2 * i + 1]) return false;
        dst[i] = src[2 * i];
    }
    return true;
}

bool Record(Bytes rec, int r, Batch& out)
{
    // Standard header, both sector trailers intact. Only inspect fields before
    // byte 510 and an aligned end marker, so neither trailer needs patching.
    const unsigned flags = Read<uint16_t>(rec + 22);
    if (Read<uint64_t>(rec) != 0x00030030454c4946ULL || Read<uint16_t>(rec + 20) != 56 ||
        (flags != 1 && flags != 3) ||
        Read<uint64_t>(rec + 32) != 0 || r < 16) return false;
    const auto usn = Read<uint16_t>(rec + 48);
    if (Read<uint16_t>(rec + 510) != usn || Read<uint16_t>(rec + 1022) != usn) return false;

    const unsigned used = Read<uint32_t>(rec + 24);
    if (used > 1024 || used < 256 || (used & 7) || Read<uint32_t>(rec + used - 8) != 0xffffffff)
        return false;
    // Standard information, resident, with a 72-byte value at offset 24.
    Bytes si = rec + 56;
    if (Read<uint64_t>(si) != 0x0000006000000010ULL || Read<uint16_t>(si + 8) ||
        Read<uint32_t>(si + 16) != 72 || Read<uint16_t>(si + 20) != 24 ||
        (Read<uint32_t>(si + 56) & ~0xb0u)) return false; // archive, directory or normal only

    // One primary name and an optional DOS-only name, in either order.
    unsigned pos = 152;
    Bytes name = nullptr;
    for (int k = 0; k < 2; ++k) {
        Bytes a = rec + pos;
        if (Read<uint32_t>(a) != 0x30) break;
        const unsigned len = Read<uint32_t>(a + 4);
        if (len < 92 || len > 510 - pos || (len & 7) || Read<uint16_t>(a + 8) ||
            Read<uint16_t>(a + 20) != 24) return false;
        const unsigned value = Read<uint32_t>(a + 16);
        if (!a[88] || value < 66u + 2u * a[88] || value > len - 24) return false;
        if (a[89] != 2) {
            if (name) return false; // another hard link
            name = a + 24;
        }
        pos += len;
    }
    if (!name || pos + 64 > 510 || pos + 32 > used) return false;
    Bytes data = rec + pos;
    int64_t size = 0, alloc = 0;
    if (flags == 3) {
        // Directory with an index root and at most one index allocation.
        if (Read<uint32_t>(data) != 0x90 || data[8]) return false;
        const unsigned len = Read<uint32_t>(data + 4);
        if (len < 24 || len > used - 8 - pos || (len & 7)) return false;
        pos += len;
        if (pos != used - 8) {
            if (pos + 64 > 510 || pos + 72 > used) return false;
            Bytes index = rec + pos;
            if (Read<uint32_t>(index) != 0xa0 || Read<uint32_t>(index + 4) != used - 8 - pos ||
                index[8] != 1 || Read<uint64_t>(index + 16)) return false;
            alloc = Read<int64_t>(index + 40);
            if (alloc < 0) return false;
        }
    } else {
        if (Read<uint32_t>(data) != 0x80 || Read<uint32_t>(data + 4) != used - 8 - pos ||
            data[9] || Read<uint16_t>(data + 12)) return false;
        if (data[8] == 0) {
            size = Read<uint32_t>(data + 16);
            if (Read<uint16_t>(data + 20) != 24 || size > used - 8 - pos - 24) return false;
        } else {
            if (data[8] != 1 || pos + 72 > used || Read<uint64_t>(data + 16)) return false;
            alloc = Read<int64_t>(data + 40);
            size = Read<int64_t>(data + 48);
            if (alloc < 0 || size < 0) return false;
        }
    }

    const int length = name[64];
    if (length > out.capacity - out.used || !Narrow(name + 66, out.names + out.used, length)) return false;
    out.parent[r] = Read<int32_t>(name);
    out.parentSeq[r] = Read<uint16_t>(name + 6);
    out.seq[r] = Read<uint16_t>(rec + 16);
    out.nameStart[r] = out.used;
    out.nameLen[r] = static_cast<uint16_t>(length);
    out.used += length;
    out.size[r] = size;
    out.alloc[r] = alloc;
    out.modified[r] = Read<int64_t>(si + 32);
    out.flags[r] = flags; // NodeFlags.Exists and NodeFlags.Directory
    if (flags == 3) ++out.directories;
    else {
        ++out.files;
        out.bytes += alloc;
    }
    return true;
}
}

extern "C" int ParseMftFiles(Bytes records, int first, int count, Bytes bitmap, Batch* out)
{
    int other = 0;
    for (int i = 0; i < count; ++i, records += 1024) {
        const int r = first + i;
        if (bitmap && !(bitmap[r >> 3] & (1 << (r & 7)))) continue;
        if (i + 6 < count) {
            const auto ahead = reinterpret_cast<const char*>(records + 6 * 1024);
            _mm_prefetch(ahead, _MM_HINT_T0);
            _mm_prefetch(ahead + 152, _MM_HINT_T0);
            _mm_prefetch(ahead + 256, _MM_HINT_T0);
            _mm_prefetch(ahead + 1022, _MM_HINT_T0);
        }
        if (!Record(records, r, *out)) out->other[other++] = i;
    }
    return other;
}
