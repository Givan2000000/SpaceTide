#include "Xxh3.h"

namespace {
__m256i Load(const void* p)
{
    return _mm256_loadu_si256(static_cast<const __m256i*>(p));
}

__forceinline __m256i Stripe(__m256i sum, Bytes data, Bytes secret)
{
    auto input = Load(data);
    auto x = _mm256_xor_si256(input, Load(secret));
    auto product = _mm256_mul_epu32(x, _mm256_srli_epi64(x, 32));
    return _mm256_add_epi64(sum, _mm256_add_epi64(product, _mm256_shuffle_epi32(input, 0x4e)));
}

__m256i Scramble(__m256i sum, Bytes secret)
{
    auto x = _mm256_xor_si256(Load(secret), _mm256_xor_si256(sum, _mm256_srli_epi64(sum, 47)));
    auto prime = _mm256_set1_epi32(0x9e3779b1);
    auto high = _mm256_mul_epu32(_mm256_srli_epi64(x, 32), prime);
    return _mm256_add_epi64(_mm256_mul_epu32(x, prime), _mm256_slli_epi64(high, 32));
}
}

// Keep the last 64 bytes together even when the final stripe overlaps an earlier stripe.
extern "C" Word Xxh3Avx2(Bytes data, int length, Word* state, Word total, int flags, const Word*)
{
    const Word* start = (flags & 1) ? Initial : state;
    auto a = Load(start), b = Load(start + 4);
    const auto secret = reinterpret_cast<Bytes>(Secret);
    const int blocks = (length - ((flags & 2) ? 1 : 0)) / 1024;
    for (int i = 0; i < blocks; ++i) {
        for (int offset = 0; offset < 128; offset += 8) {
            a = Stripe(a, data, secret + offset);
            b = Stripe(b, data + 32, secret + offset + 32);
            data += 64;
        }
        a = Scramble(a, secret + 128);
        b = Scramble(b, secret + 160);
    }
    if (!(flags & 2)) {
        _mm256_storeu_si256(reinterpret_cast<__m256i*>(state), a);
        _mm256_storeu_si256(reinterpret_cast<__m256i*>(state + 4), b);
        return 0;
    }
    const Bytes last = data + (length - blocks * 1024) - 64;
    for (int offset = 0; data < last; data += 64, offset += 8) {
        a = Stripe(a, data, secret + offset);
        b = Stripe(b, data + 32, secret + offset + 32);
    }
    Word sums[8];
    _mm256_storeu_si256(reinterpret_cast<__m256i*>(sums), Stripe(a, last, secret + 121));
    _mm256_storeu_si256(reinterpret_cast<__m256i*>(sums + 4), Stripe(b, last + 32, secret + 153));
    return Finish(sums, total);
}
