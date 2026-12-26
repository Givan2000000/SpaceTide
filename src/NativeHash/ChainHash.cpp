// ChainHash-64, the 39 independent word key schedule. See THIRD-PARTY-NOTICES.txt
// and https://github.com/thomasahle/chainhash/blob/main/docs/SPEC.md.
// Compiled separately from the baseline feature check.
#include <immintrin.h>
#include <stdint.h>

namespace {
using Word = uint64_t;
using Bytes = const unsigned char*;

Word Reduce(__m128i product)
{
    // X^64 = X^4 + X^3 + X + 1. Fold the high word and its four possible carry bits.
    const auto poly = _mm_cvtsi64_si128(27);
    const auto high = _mm_clmulepi64_si128(product, poly, 1);
    const auto carry = _mm_clmulepi64_si128(high, poly, 1);
    return _mm_cvtsi128_si64(_mm_xor_si128(product, _mm_xor_si128(high, carry)));
}

Word Multiply(Word a, Word b)
{
    return Reduce(_mm_clmulepi64_si128(_mm_cvtsi64_si128(a), _mm_cvtsi64_si128(b), 0));
}

__m512i Mask(const Word* pair)
{
    return _mm512_broadcast_i32x4(_mm_loadu_si128(reinterpret_cast<const __m128i*>(pair)));
}

__forceinline __m512i Chunk(Bytes p, __m512i left, __m512i right)
{
    const auto a = _mm512_xor_si512(_mm512_loadu_si512(p), left);
    const auto b = _mm512_xor_si512(_mm512_loadu_si512(p + 64), right);
    return _mm512_xor_si512(_mm512_clmulepi64_epi128(a, b, 0), _mm512_clmulepi64_epi128(a, b, 0x11));
}

// The last partial chunk can end at a page boundary. Zero missing bytes, omit
// pairs with no first word, and use only the key when the second word is absent.
Word Tail(Word value, Bytes p, int n, const Word* key)
{
    const Word y = key[32];
    const int count = n >= 64 ? 4 : (n + 15) / 16;
    auto sum = _mm512_setzero_si512();
    for (; n >= 128; n -= 128, p += 128, key += 4)
        sum = _mm512_xor_si512(sum, Chunk(p, Mask(key), Mask(key + 2)));
    if (n) {
        auto a = Mask(key), b = Mask(key + 2);
        if (n < 64) {
            const auto words = static_cast<__mmask8>((1u << ((n + 7) / 8)) - 1);
            a = _mm512_maskz_mov_epi64(words, _mm512_xor_si512(a, _mm512_maskz_loadu_epi8((1ULL << n) - 1, p)));
        } else {
            a = _mm512_xor_si512(a, _mm512_loadu_si512(p));
            if (n > 64) b = _mm512_xor_si512(b, _mm512_maskz_loadu_epi8((1ULL << (n - 64)) - 1, p + 64));
        }
        sum = _mm512_ternarylogic_epi64(sum, _mm512_clmulepi64_epi128(a, b, 0),
                                        _mm512_clmulepi64_epi128(a, b, 0x11), 0x96);
    }
    __m128i parts[4];
    _mm512_storeu_si512(parts, sum);
    for (int i = 0; i < count; i++) value = Multiply(value, y) ^ Reduce(parts[i]);
    return value;
}
}

// The same independent key is used throughout a process. Append two words
// for advancing the lanes by four blocks and four pairs for the final fold.
extern "C" void PrepareChain(Word* key)
{
    const Word y = key[32], y2 = Multiply(y, y);
    const Word powers[] = { Multiply(y2, y2), Multiply(y2, y), y2, y, 1 };
    for (int i = 0; i < 5; i++) {
        key[39 + 2 * i] = powers[i];
        key[40 + 2 * i] = Multiply(27, powers[i]);
    }
}

// The caller supplies complete 1 KiB regions until the final call. Each of four
// lanes carries one independent polynomial across reads. Only the last call folds them.
extern "C" Word Chain512(Bytes data, int length, Word* state, Word total, int flags, const Word* key)
{
    auto lanes = (flags & 1) ? _mm512_set_epi64(0, total, 0, 0, 0, 0, 0, 0) : _mm512_loadu_si512(state);
    const auto factor = Mask(key + 39);
    const auto a0 = Mask(key), a1 = Mask(key + 4), a2 = Mask(key + 8), a3 = Mask(key + 12);
    const auto a4 = Mask(key + 16), a5 = Mask(key + 20), a6 = Mask(key + 24), a7 = Mask(key + 28);
    const auto b0 = Mask(key + 2), b1 = Mask(key + 6), b2 = Mask(key + 10), b3 = Mask(key + 14);
    const auto b4 = Mask(key + 18), b5 = Mask(key + 22), b6 = Mask(key + 26), b7 = Mask(key + 30);
    while (length >= 1024) {
        auto x = _mm512_xor_si512(Chunk(data, a0, b0), Chunk(data + 128, a1, b1));
        auto y = _mm512_xor_si512(Chunk(data + 256, a2, b2), Chunk(data + 384, a3, b3));
        auto z = _mm512_xor_si512(Chunk(data + 512, a4, b4), Chunk(data + 640, a5, b5));
        auto w = _mm512_xor_si512(Chunk(data + 768, a6, b6), Chunk(data + 896, a7, b7));
        auto next = _mm512_xor_si512(_mm512_clmulepi64_epi128(lanes, factor, 0),
                                     _mm512_clmulepi64_epi128(lanes, factor, 0x11));
        lanes = _mm512_ternarylogic_epi64(next, _mm512_ternarylogic_epi64(x, y, z, 0x96), w, 0x96);
        data += 1024;
        length -= 1024;
    }
    if (!(flags & 2)) {
        _mm512_storeu_si512(state, lanes);
        return 0;
    }
    // Evaluate lanes[0]*y^3 + lanes[1]*y^2 + lanes[2]*y + lanes[3]
    // in parallel. The high halves have a further factor X^64 = 27.
    const auto weights = _mm512_loadu_si512(key + 41);
    const auto terms = _mm512_xor_si512(_mm512_clmulepi64_epi128(lanes, weights, 0),
                                        _mm512_clmulepi64_epi128(lanes, weights, 0x11));
    const auto halves = _mm256_xor_si256(_mm512_castsi512_si256(terms), _mm512_extracti64x4_epi64(terms, 1));
    Word v = Reduce(_mm_xor_si128(_mm256_castsi256_si128(halves), _mm256_extracti128_si256(halves, 1)));
    if (length) v = Tail(v, data, length, key);
    v += key[38];
    const Word square = Multiply(v, v);
    const Word mixed = Multiply(square ^ key[33], v ^ square ^ key[34]);
    return Multiply(v ^ key[35], mixed ^ key[36]) ^ key[37];
}
