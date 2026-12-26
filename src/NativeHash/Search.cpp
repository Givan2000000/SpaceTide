// Search the compact name pool in place. SSE2 is part of the Windows x64 baseline.
#include <cstdint>
#include <intrin.h>
#include <emmintrin.h>

namespace {
using Bytes = const uint8_t*;

// Layout shared with NameSearch.NativeRange. There is at most one output per node.
struct Range
{
    const int* starts;
    Bytes lengths;
    const uint16_t* flags;
    Bytes names;
    Bytes reachable;
    const uint16_t* pattern;
    int bytes, root, mask, required, length, whole, mode, rankShift;
};

constexpr int Miss = -1, Managed = -2;
// Same modes as NativeSearch.For. Zero searches for a ranked word.
constexpr int Prefix = 1, Suffix = 2, Pattern = 3, Contains = 4;
bool Upper(unsigned c) { return c - 'A' < 26; }
bool Lower(unsigned c) { return c - 'a' < 26; }
bool Digit(unsigned c) { return c - '0' < 10; }
unsigned Fold(unsigned c) { return Lower(c) ? c - 32 : c; }

bool Boundary(unsigned a, unsigned b)
{
    if (Digit(a) || Digit(b)) return Digit(a) != Digit(b);
    return !(Lower(a) || Upper(a)) || !(Lower(b) || Upper(b)) || (Lower(a) && Upper(b));
}

// Find a literal in 16 candidate positions at once. The last load may cross
// a name boundary inside the pool. Mask out all positions past the final start.
int Word(const Range& q, Bytes s, int n, __m128i first, __m128i other)
{
    int best = Miss;
    const int positions = n - q.length + 1;
    for (int i = 0; i < positions; i += 16) {
        if (q.bytes - (s + i - q.names) < 16) return Managed;
        const auto block = _mm_loadu_si128(reinterpret_cast<const __m128i*>(s + i));
        const auto match = _mm_or_si128(_mm_cmpeq_epi8(block, first), _mm_cmpeq_epi8(block, other));
        const unsigned mask = positions - i >= 16 ? 0xffffu : (1u << (positions - i)) - 1;
        // Latin-1 letters outside ASCII never fold to an ASCII pattern. Only
        // ranking a match beside one needs .NET's Unicode word boundaries.
        unsigned hits = _mm_movemask_epi8(match) & mask;
        while (hits) {
            unsigned long bit;
            _BitScanForward(&bit, hits);
            hits &= hits - 1;
            int at = i + bit, j = 1;
            for (; j < q.length; ++j) {
                unsigned c = s[at + j];
                if (Fold(c) != q.pattern[j]) break;
            }
            if (j != q.length) continue;
            if (q.mode == Contains) return q.rankShift ? 3 : 0;
            if (!q.rankShift) return 0;
            if (at == 0) return n == q.whole ? 0 : 1;
            if (s[at - 1] >= 128) return Managed;
            if (Boundary(s[at - 1], s[at])) return 2;
            best = 3; // A later occurrence may start a word.
        }
    }
    return best;
}

// Same whole-name match as NameSearch.Glob. Test a fixed tail first for
// patterns like *report*.pdf, so most misses need just one comparison.
int Glob(const Range& q, Bytes s, int n)
{
    const auto p = q.pattern;
    if (p[0] == '*') {
        int at = n;
        for (int j = q.length - 1; j > 0 && p[j] != '*'; --j) {
            if (--at < 0 || (p[j] != '?' && p[j] != Fold(s[at]))) return Miss;
        }
    }
    int i = 0, j = 0, star = -1, end = 0;
    while (i < n) {
        // The pattern's star is a wildcard even when the name itself contains a star.
        if (j < q.length && p[j] == '*') {
            star = j++;
            end = i;
        } else if (j < q.length && (p[j] == '?' || p[j] == Fold(s[i]))) {
            ++i;
            ++j;
        } else if (star >= 0) {
            j = star + 1;
            i = ++end;
        } else return Miss;
    }
    while (j < q.length && p[j] == '*') ++j;
    return j == q.length ? (q.rankShift ? 3 : 0) : Miss;
}

int Anchored(const Range& q, Bytes s, int n)
{
    const bool suffix = q.mode == Suffix;
    for (int i = 0; i < q.length; ++i) {
        const int j = suffix ? q.length - 1 - i : i;
        const unsigned c = s[(suffix ? n - q.length : 0) + j];
        if (q.pattern[j] != '?' && Fold(c) != q.pattern[j]) return Miss;
    }
    return q.rankShift ? 3 : 0;
}
}

extern "C" int SearchScopedNames(const Range* input, int begin, int end, int* output, const uint32_t* bits)
{
    const auto& q = *input;
    const auto initial = q.pattern[0];
    const auto first = _mm_set1_epi8(static_cast<char>(initial));
    const auto other = _mm_set1_epi8(static_cast<char>(Upper(initial) ? initial + 32 : initial));
    int count = 0;
    for (int node = begin; node < end; ++node) {
        if (bits && !(bits[node >> 5] & (1u << (node & 31)))) continue;
        if ((q.flags[node] & q.mask) != q.required || node == q.root || (q.reachable && !q.reachable[node])) continue;
        int start = q.starts[node], length = q.lengths[node];
        if (length == 255 || start < 0 || start > q.bytes - length) {
            output[count++] = ~node; // long or wide name
            continue;
        }
        if (q.mode != Pattern && length < q.length) continue;
        int rank = q.mode == Pattern ? Glob(q, q.names + start, length) :
            q.mode == Prefix || q.mode == Suffix ? Anchored(q, q.names + start, length) :
            Word(q, q.names + start, length, first, other);
        if (rank != Miss) output[count++] = rank == Managed ? ~node : node | (rank << q.rankShift);
    }
    return count;
}

extern "C" int SearchNames(const Range* input, int begin, int end, int* output)
{
    return SearchScopedNames(input, begin, end, output, nullptr);
}
