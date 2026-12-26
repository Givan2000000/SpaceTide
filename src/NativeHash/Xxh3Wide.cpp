#include "Xxh3.h"

namespace {
__forceinline __m512i Step(Bytes data, Bytes secret)
{
    const auto input = _mm512_loadu_si512(data);
    const auto x = _mm512_xor_si512(input, _mm512_loadu_si512(secret));
    return _mm512_add_epi64(_mm512_mul_epu32(x, _mm512_srli_epi64(x, 32)), _mm512_shuffle_epi32(input, static_cast<_MM_PERM_ENUM>(0x4e)));
}
}
// Keep the last 64 bytes together even when the final stripe overlaps an earlier stripe.
extern "C" Word Xxh3Avx512(Bytes data, int length, Word* state, Word total, int flags, const Word*)
{
    const Word* start = (flags & 1) ? Initial : state;
    auto a = _mm512_loadu_si512(start);
    const auto secret = reinterpret_cast<Bytes>(Secret);
    const int blocks = (length - ((flags & 2) ? 1 : 0)) / 1024;
    for (int i = 0; i < blocks; ++i) {
        // Sum alternate stripes independently until the block scramble.
        auto partial = _mm512_setzero_si512();
        for (int offset = 0; offset < 128; offset += 16) {
            a = _mm512_add_epi64(a, Step(data, secret + offset));
            partial = _mm512_add_epi64(partial, Step(data + 64, secret + offset + 8));
            data += 128;
        }
        a = _mm512_add_epi64(a, partial);
        a = _mm512_ternarylogic_epi64(a, _mm512_srli_epi64(a, 47), _mm512_loadu_si512(secret + 128), 0x96);
        a = _mm512_mullo_epi64(a, _mm512_set1_epi64(0x9e3779b1));
    }
    if (!(flags & 2)) {
        _mm512_storeu_si512(state, a);
        return 0;
    }
    const Bytes last = data + (length - blocks * 1024) - 64;
    for (int offset = 0; data < last; data += 64, offset += 8) {
        a = _mm512_add_epi64(a, Step(data, secret + offset));
    }
    Word sums[8];
    _mm512_storeu_si512(sums, _mm512_add_epi64(a, Step(last, secret + 121)));
    return Finish(sums, total);
}
