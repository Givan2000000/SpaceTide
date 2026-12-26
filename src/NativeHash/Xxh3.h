#pragma once
// XXH3-64, seed zero, long inputs only. Constants from xxHash v0.8.3
// (Yann Collet, BSD-2-Clause, see THIRD-PARTY-NOTICES.txt).
#include <immintrin.h>
#include <intrin.h>
#include <stdint.h>
#include <cstring>

namespace {
using Word = uint64_t;
using Bytes = const unsigned char*;
constexpr Word Prime = 0x9e3779b185ebca87ULL;
constexpr Word Secret[] = {
    0xbe4ba423396cfeb8ULL, 0x1cad21f72c81017cULL,
    0xdb979083e96dd4deULL, 0x1f67b3b7a4a44072ULL,
    0x78e5c0cc4ee679cbULL, 0x2172ffcc7dd05a82ULL,
    0x8e2443f7744608b8ULL, 0x4c263a81e69035e0ULL,
    0xcb00c391bb52283cULL, 0xa32e531b8b65d088ULL,
    0x4ef90da297486471ULL, 0xd8acdea946ef1938ULL,
    0x3f349ce33f76faa8ULL, 0x1d4f0bc7c7bbdcf9ULL,
    0x3159b4cd4be0518aULL, 0x647378d9c97e9fc8ULL,
    0xc3ebd33483acc5eaULL, 0xeb6313faffa081c5ULL,
    0x49daf0b751dd0d17ULL, 0x9e68d429265516d3ULL,
    0xfca1477d58be162bULL, 0xce31d07ad1b8f88fULL,
    0x280416958f3acb45ULL, 0x7e404bbbcafbd7afULL,
};

constexpr Word Initial[] = { 0xc2b2ae3d, Prime, 0xc2b2ae3d27d4eb4fULL, 0x165667b19e3779f9ULL,
                                 0x85ebca77c2b2ae63ULL, 0x85ebca77, 0x27d4eb2f165667c5ULL, 0x9e3779b1 };

__forceinline Word Finish(const Word* sums, Word total)
{
    const auto secret = reinterpret_cast<Bytes>(Secret);
    Word h = total * Prime;
    Word masks[8];
    std::memcpy(masks, secret + 11, sizeof(masks));
    for (int i = 0; i < 8; i += 2) {
        Word high;
        Word low = _umul128(sums[i] ^ masks[i], sums[i + 1] ^ masks[i + 1], &high);
        h += low ^ high;
    }
    h = (h ^ (h >> 37)) * 0x165667919e3779f9ULL;
    return h ^ (h >> 32);
}
}
