// Compiled separately. The baseline dispatcher must be able to run on any Windows x64 CPU.
#include <immintrin.h>

extern "C" int PasteEqual512(const unsigned char* a, const unsigned char* b, int length)
{
    while (length >= 256) {
        const __m512i d0 = _mm512_xor_si512(_mm512_loadu_si512(a), _mm512_loadu_si512(b));
        const __m512i d1 = _mm512_xor_si512(_mm512_loadu_si512(a + 64), _mm512_loadu_si512(b + 64));
        const __m512i d2 = _mm512_xor_si512(_mm512_loadu_si512(a + 128), _mm512_loadu_si512(b + 128));
        const __m512i d3 = _mm512_xor_si512(_mm512_loadu_si512(a + 192), _mm512_loadu_si512(b + 192));
        const __m512i diff = _mm512_or_si512(_mm512_or_si512(d0, d1), _mm512_or_si512(d2, d3));
        if (_mm512_test_epi64_mask(diff, diff)) return 0;
        a += 256;
        b += 256;
        length -= 256;
    }
    while (length >= 64) {
        if (_mm512_cmpneq_epi8_mask(_mm512_loadu_si512(a), _mm512_loadu_si512(b))) return 0;
        a += 64;
        b += 64;
        length -= 64;
    }
    if (!length) return 1;
    // Do not touch the next page when the final bytes end at a page boundary.
    const auto mask = (1ULL << length) - 1;
    return !_mm512_cmpneq_epi8_mask(_mm512_maskz_loadu_epi8(mask, a), _mm512_maskz_loadu_epi8(mask, b));
}
