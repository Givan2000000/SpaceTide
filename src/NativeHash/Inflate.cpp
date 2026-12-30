// Unpacks what a ZIP file has packed (deflate, RFC 1951), and the check number that goes with it.
// It can stop wherever the input or the room for the output ends, and goes on from there. The input is
// untrusted: every code, length and distance is checked before it is used, and nothing is read or written
// outside of what the caller gave.
#include <cstdint>
#include <cstring>
#include <emmintrin.h>
#include <intrin.h>
#include <wmmintrin.h>

namespace {
// ---- what a code stands for, 32 bits: the bits it takes are the low byte, those of the code itself bits 8 to 11
constexpr uint32_t Literal = 0x80000000;   // the byte is bits 16 to 23
constexpr uint32_t Special = 0x8000;       // neither a byte nor a length: with Longer or End, else no code at all
constexpr uint32_t Longer = 0x4000;        // the rest of the code is looked up in another table, whose place is the upper half
constexpr uint32_t End = 0x2000;           // the block ends
constexpr int LiteralBits = 11, DistanceBits = 8, LongestCode = 15;
constexpr int LiteralRoom = 2400, DistanceRoom = 480, LengthRoom = 128;   // (the most any set of codes needs: 2342 and 402)
constexpr int Window = 32768, LongestMatch = 258;

enum Mode : int32_t { Header, Stored, Codes, Done };
enum Said : int { Damaged = -1, NeedsInput, NeedsRoom, Finished };

struct State
{
    uint64_t bits;
    int32_t count, mode, last;
    uint32_t left;                  // of a block that is stored as it is
    uint32_t length, distance;      // a match there was no room for
    int32_t literalMask, distanceMask;
    uint32_t literals[LiteralRoom], distances[DistanceRoom], codes[LengthRoom];
    uint8_t lengths[320 + 16], most[1 << LiteralBits];
};
static_assert(sizeof(State) <= 16384, "the caller has 16 KB for it");

#define E(base, extra) ((uint32_t)(base) << 16 | (extra))
constexpr uint32_t LengthOf[31] = {
    Special | End, E(3, 0), E(4, 0), E(5, 0), E(6, 0), E(7, 0), E(8, 0), E(9, 0), E(10, 0), E(11, 1), E(13, 1), E(15, 1), E(17, 1), E(19, 2), E(23, 2), E(27, 2),
    E(31, 2), E(35, 3), E(43, 3), E(51, 3), E(59, 3), E(67, 4), E(83, 4), E(99, 4), E(115, 4), E(131, 5), E(163, 5), E(195, 5), E(227, 5), E(258, 0), Special
};
constexpr uint32_t DistanceOf[31] = {
    E(1, 0), E(2, 0), E(3, 0), E(4, 0), E(5, 1), E(7, 1), E(9, 2), E(13, 2), E(17, 3), E(25, 3), E(33, 4), E(49, 4), E(65, 5), E(97, 5), E(129, 6), E(193, 6),
    E(257, 7), E(385, 7), E(513, 8), E(769, 8), E(1025, 9), E(1537, 9), E(2049, 10), E(3073, 10), E(4097, 11), E(6145, 11), E(8193, 12), E(12289, 12), E(16385, 13), E(24577, 13), Special
};
#undef E

enum Kind { Literals, Distances, CodeLengths };

template<Kind kind> __forceinline uint32_t MeaningOf(int symbol)
{
    if (kind == CodeLengths) return (uint32_t)symbol << 16;
    if (kind == Distances) return DistanceOf[symbol > 30 ? 30 : symbol];
    return symbol < 256 ? Literal | (uint32_t)symbol << 16 : LengthOf[symbol > 286 ? 30 : symbol - 256];
}

__forceinline uint32_t Turned(uint32_t code, int length)
{
    code = (code & 0x5555) << 1 | (code >> 1 & 0x5555);
    code = (code & 0x3333) << 2 | (code >> 2 & 0x3333);
    code = (code & 0x0F0F) << 4 | (code >> 4 & 0x0F0F);
    code = (code & 0x00FF) << 8 | (code >> 8 & 0x00FF);
    return code >> (16 - length);
}

// The table for codes of these lengths. False where no such set of codes can be.
template<Kind kind> __declspec(safebuffers) bool Build(uint32_t* table, int32_t& mask, int bits, const int room, const uint8_t* lengths, int symbols, uint8_t* most)
{
    uint32_t counts[LongestCode + 1], next[LongestCode + 1];
    for (int i = 0; i <= LongestCode; i++) counts[i] = 0;
    for (int i = 0; i < symbols; i++) counts[lengths[i]]++;
    int longest = LongestCode;
    while (longest > 0 && counts[longest] == 0) longest--;
    int64_t free = 1;
    uint32_t code = 0;
    counts[0] = 0;
    for (int i = 1; i <= LongestCode; i++) {
        free = free * 2 - counts[i];
        if (free < 0) return false;
        code = (code + counts[i - 1]) << 1;
        next[i] = code;
    }
    // (one code alone, or none, leaves some that mean nothing: they are refused where one is met)
    if (free > 0 && (longest > 1 || kind == CodeLengths)) return false;
    if (bits > longest) bits = longest > 0 ? longest : 1;
    const uint32_t size = 1u << bits;
    mask = (int32_t)(size - 1);
    if (free > 0 || longest == 0) for (uint32_t i = 0; i < size; i++) table[i] = Special | 1;
    if (longest > bits) {
        __stosb(most, 0, size);
        uint32_t codes[LongestCode + 1];
        for (int i = 0; i <= LongestCode; i++) codes[i] = next[i];
        for (int i = 0; i < symbols; i++) {
            const int length = lengths[i];
            if (length == 0) continue;
            const uint32_t turned = Turned(codes[length]++, length);
            if (length > bits && most[turned & mask] < length) most[turned & mask] = (uint8_t)length;
        }
        uint32_t used = size;
        for (uint32_t i = 0; i < size; i++) {
            if (most[i] == 0) continue;
            const int more = most[i] - bits;
            if (used + (1u << more) > (uint32_t)room) return false;
            table[i] = used << 16 | Special | Longer | more << 8 | bits;
            used += 1u << more;
        }
    }
    for (int i = 0; i < symbols; i++) {
        const int length = lengths[i];
        if (length == 0) continue;
        const uint32_t turned = Turned(next[length]++, length), meaning = MeaningOf<kind>(i);
        if (length <= bits) {
            const uint32_t entry = meaning + length * 0x101;
            for (uint32_t at = turned; at < size; at += 1u << length) table[at] = entry;
        } else {
            const uint32_t to = table[turned & mask], start = to >> 16, end = 1u << (to >> 8 & 15), entry = meaning + (length - bits) * 0x101;
            for (uint32_t at = turned >> bits; at < end; at += 1u << (length - bits)) table[start + at] = entry;
        }
    }
    return true;
}

template<class T> __forceinline T Load(const uint8_t* p)
{
    T value;
    std::memcpy(&value, p, sizeof(value));
    return value;
}

__forceinline uint64_t Low(uint64_t bits, uint32_t count) { return bits & ((1ull << (count & 63)) - 1); }

// Repeats what is `distance` before. May write up to 31 bytes past the end.
__forceinline void Repeat(uint8_t* to, uint32_t distance, uint32_t length)
{
    const uint8_t* from = to - distance;
    uint8_t* const end = to + length;
    if (distance >= 16) {
        do {
            _mm_storeu_si128(reinterpret_cast<__m128i*>(to), _mm_loadu_si128(reinterpret_cast<const __m128i*>(from)));
            to += 16;
            from += 16;
        } while (to < end);
    } else if (distance == 1) {
        const __m128i same = _mm_set1_epi8((char)*from);
        do {
            _mm_storeu_si128(reinterpret_cast<__m128i*>(to), same);
            to += 16;
        } while (to < end);
    } else {
        // (whole repeats until 8 bytes can be taken at once)
        while (distance < 8) {
            const uint64_t part = Load<uint64_t>(from);
            std::memcpy(to, &part, 8);
            to += distance;
            distance *= 2;
            if (to >= end) return;
        }
        from = to - distance;
        do {
            const uint64_t part = Load<uint64_t>(from);
            std::memcpy(to, &part, 8);
            to += 8;
            from += 8;
        } while (to < end);
    }
}
}

/// in, out: moved on by what was read and written. start: where the output begins that a match may repeat, at least the last 32 KB of it.
/// last: no input follows this one. The state is 16 KB, its first 64 bytes zero before the first call.
extern "C" __declspec(safebuffers) int Inflate(State* state, const uint8_t** input, const uint8_t* inputEnd, const uint8_t* start, uint8_t** output, uint8_t* outputEnd, int last)
{
    const uint8_t* in = *input;
    uint8_t* out = *output;
    uint64_t bits = state->bits;
    uint32_t count = (uint32_t)state->count;
    int said = Damaged;

    // (at least 56 bits, and never all 64: the loop below counts on it)
    const auto fill = [&]() { while (count < 56 && in < inputEnd) { bits |= (uint64_t)*in++ << count; count += 8; } };
    const auto take = [&](uint32_t n) { const uint32_t value = (uint32_t)Low(bits, n); bits >>= n; count -= n; return value; };

    for (;;) {
        if (state->mode == Done) { said = Finished; break; }
        if (state->mode == Header) {
            // (the longest head of a block is 570 bytes)
            if (!last && inputEnd - in < 1024) { said = NeedsInput; break; }
            fill();
            if (count < 3) break;
            state->last = (int32_t)take(1);
            const uint32_t kind = take(2);
            if (kind == 3) break;
            if (kind == 0) {
                take(count & 7);
                fill();
                if (count < 32) break;
                const uint32_t size = take(16), other = take(16);
                if ((size ^ other) != 0xFFFF) break;
                state->left = size;
                state->mode = Stored;
                continue;
            }
            uint8_t* const lengths = state->lengths;
            int literals = 288, distances = 32;
            if (kind == 1) {
                __stosb(lengths, 8, 144);
                __stosb(lengths + 144, 9, 112);
                __stosb(lengths + 256, 7, 24);
                __stosb(lengths + 280, 8, 8);
                __stosb(lengths + 288, 5, 32);
            } else {
                if (count < 14) break;
                literals = (int)take(5) + 257;
                distances = (int)take(5) + 1;
                const int codes = (int)take(4) + 4;
                if (literals > 286 || distances > 30) break;
                static const uint8_t Order[19] = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };
                __stosb(lengths, 0, 19);
                bool cut = false;
                for (int i = 0; i < codes; i++) {
                    fill();
                    if (count < 3) { cut = true; break; }
                    lengths[Order[i]] = (uint8_t)take(3);
                }
                int32_t mask;
                if (cut || !Build<CodeLengths>(state->codes, mask, 7, LengthRoom, lengths, 19, nullptr)) break;
                int at = 0;
                const int all = literals + distances;
                while (at < all) {
                    fill();
                    const uint32_t entry = state->codes[bits & (uint32_t)mask], symbol = entry >> 16, more = symbol < 16 ? 0 : symbol == 16 ? 2 : symbol == 17 ? 3 : 7;
                    if (count < (entry & 0xFF) + more) break;
                    take(entry & 0xFF);
                    if (symbol < 16) { lengths[at++] = (uint8_t)symbol; continue; }
                    if (symbol == 16 && at == 0) break;
                    const uint8_t value = symbol == 16 ? lengths[at - 1] : (uint8_t)0;
                    const int times = (symbol == 18 ? 11 : 3) + (int)take(more);
                    if (at + times > all) break;
                    __stosb(lengths + at, value, (size_t)times);
                    at += times;
                }
                if (at < all || lengths[256] == 0) break;
            }
            if (!Build<Distances>(state->distances, state->distanceMask, DistanceBits, DistanceRoom, lengths + literals, distances, state->most) ||
                !Build<Literals>(state->literals, state->literalMask, LiteralBits, LiteralRoom, lengths, literals, state->most)) break;
            state->mode = Codes;
        }

        if (state->mode == Stored) {
            while (state->left > 0 && count >= 8 && out < outputEnd) { *out++ = (uint8_t)take(8); state->left--; }
            if (state->left > 0 && count < 8) {
                size_t size = state->left;
                if (size > (size_t)(inputEnd - in)) size = (size_t)(inputEnd - in);
                if (size > (size_t)(outputEnd - out)) size = (size_t)(outputEnd - out);
                __movsb(out, in, size);
                in += size;
                out += size;
                state->left -= (uint32_t)size;
            }
            if (state->left == 0) { state->mode = state->last ? Done : Header; continue; }
            if (out == outputEnd) { said = NeedsRoom; break; }
            if (last) break;
            said = NeedsInput;
            break;
        }

        // ---- codes
        while (state->length > 0 && out < outputEnd) { *out = *(out - state->distance); out++; state->length--; }
        if (state->length > 0) { said = NeedsRoom; break; }

        const uint32_t* const literals = state->literals;
        const uint32_t* const distances = state->distances;
        const uint64_t literalMask = (uint32_t)state->literalMask, distanceMask = (uint32_t)state->distanceMask;
        bool ended = false, damaged = false;

        // As long as there is plenty of both, nothing has to be asked for each code: one takes up to 48 bits, and writes up to 258 bytes and 31 past them.
        if (inputEnd - in >= 32 && outputEnd - out >= 3 * LongestMatch) {
            const uint8_t* const inputSafe = inputEnd - 32;
            uint8_t* const outputSafe = outputEnd - (LongestMatch + 40);
            #define REFILL bits |= Load<uint64_t>(in) << count; in += (63 - count) >> 3; count |= 56
            while (in <= inputSafe && out <= outputSafe) {
                REFILL;
                uint32_t entry = literals[bits & literalMask];
                if (entry & Literal) {
                    bits >>= entry & 63; count -= entry & 0xFF; *out++ = (uint8_t)(entry >> 16);
                    entry = literals[bits & literalMask];
                    if (entry & Literal) {
                        bits >>= entry & 63; count -= entry & 0xFF; *out++ = (uint8_t)(entry >> 16);
                        entry = literals[bits & literalMask];
                        if (entry & Literal) {
                            bits >>= entry & 63; count -= entry & 0xFF; *out++ = (uint8_t)(entry >> 16);
                            continue;
                        }
                    }
                    REFILL;
                }
                if (entry & Special) {
                    bits >>= entry & 63; count -= entry & 0xFF;
                    if (entry & End) { ended = true; break; }
                    if (!(entry & Longer)) { damaged = true; break; }
                    entry = literals[(entry >> 16) + (uint32_t)Low(bits, entry >> 8 & 15)];
                    if (entry & Literal) { bits >>= entry & 63; count -= entry & 0xFF; *out++ = (uint8_t)(entry >> 16); continue; }
                    if (entry & Special) {
                        bits >>= entry & 63; count -= entry & 0xFF;
                        if (entry & End) ended = true; else damaged = true;
                        break;
                    }
                }
                const uint32_t length = (entry >> 16) + (uint32_t)(Low(bits, entry & 0xFF) >> (entry >> 8 & 15));
                bits >>= entry & 63; count -= entry & 0xFF;
                entry = distances[bits & distanceMask];
                if (entry & Special) {
                    if (!(entry & Longer)) { damaged = true; break; }
                    bits >>= entry & 63; count -= entry & 0xFF;
                    entry = distances[(entry >> 16) + (uint32_t)Low(bits, entry >> 8 & 15)];
                    if (entry & Special) { damaged = true; break; }
                }
                const uint32_t distance = (entry >> 16) + (uint32_t)(Low(bits, entry & 0xFF) >> (entry >> 8 & 15));
                bits >>= entry & 63; count -= entry & 0xFF;
                if (distance > (size_t)(out - start)) { damaged = true; break; }
                Repeat(out, distance, length);
                out += length;
            }
            #undef REFILL
            bits = Low(bits, count);     // (what was read ahead of the count is read again)
        }

        // Near the end of either one, each code is taken only when all of it is there.
        while (!ended && !damaged) {
            fill();
            uint64_t rest = bits;
            uint32_t used = 0, entry = literals[rest & literalMask];
            if ((entry & (Literal | Special | Longer)) == (Special | Longer)) {
                used = entry & 0xFF;
                rest >>= used;
                entry = literals[(entry >> 16) + (uint32_t)Low(rest, entry >> 8 & 15)];
            }
            used += entry & 0xFF;
            if (used > count) { said = last ? Damaged : NeedsInput; break; }
            if (entry & Literal) {
                if (out == outputEnd) { said = NeedsRoom; break; }
                *out++ = (uint8_t)(entry >> 16);
                bits >>= used;
                count -= used;
                continue;
            }
            if (entry & Special) {
                bits >>= used;
                count -= used;
                if (entry & End) ended = true; else damaged = true;
                break;
            }
            const uint32_t length = (entry >> 16) + (uint32_t)(Low(rest, entry & 0xFF) >> (entry >> 8 & 15));
            rest >>= entry & 63;
            entry = distances[rest & distanceMask];
            if ((entry & (Special | Longer)) == (Special | Longer)) {
                used += entry & 0xFF;
                rest >>= entry & 63;
                entry = distances[(entry >> 16) + (uint32_t)Low(rest, entry >> 8 & 15)];
            }
            used += entry & 0xFF;
            if (used > count) { said = last ? Damaged : NeedsInput; break; }
            if (entry & Special) { damaged = true; break; }
            const uint32_t distance = (entry >> 16) + (uint32_t)(Low(rest, entry & 0xFF) >> (entry >> 8 & 15));
            if (distance > (size_t)(out - start)) { damaged = true; break; }
            bits >>= used;
            count -= used;
            state->length = length;
            state->distance = distance;
            while (state->length > 0 && out < outputEnd) { *out = *(out - distance); out++; state->length--; }
            if (state->length > 0) { said = NeedsRoom; break; }
        }
        if (damaged) { said = Damaged; break; }
        if (!ended) break;
        state->mode = state->last ? Done : Header;
    }

    state->bits = bits;
    state->count = (int32_t)count;
    *input = in;
    *output = out;
    return said;
}

extern "C" int HasCrc32()
{
    int cpu[4];
    __cpuid(cpu, 1);
    return cpu[2] >> 1 & 1;
}

/// CRC-32 as ZIP files have it, by carry-less multiplication: only where HasCrc32 says so.
/// After V. Gopal and others, "Fast CRC Computation for Generic Polynomials Using PCLMULQDQ Instruction".
extern "C" uint32_t Crc32(uint32_t check, const uint8_t* bytes, size_t size)
{
    check = ~check;
    if (size >= 64) {
        const auto load = [&](size_t at) { return _mm_loadu_si128(reinterpret_cast<const __m128i*>(bytes + at)); };
        const auto fold = [](__m128i a, __m128i by, __m128i next) {
            return _mm_xor_si128(_mm_xor_si128(_mm_clmulepi64_si128(a, by, 0x00), _mm_clmulepi64_si128(a, by, 0x11)), next);
        };
        __m128i a = _mm_xor_si128(load(0), _mm_cvtsi32_si128((int)check)), b = load(16), c = load(32), d = load(48);
        bytes += 64;
        size -= 64;
        const __m128i by64 = _mm_set_epi64x(0x1c6e41596, 0x154442bd4), by16 = _mm_set_epi64x(0xccaa009e, 0x1751997d0);
        for (; size >= 64; bytes += 64, size -= 64) {
            a = fold(a, by64, load(0));
            b = fold(b, by64, load(16));
            c = fold(c, by64, load(32));
            d = fold(d, by64, load(48));
        }
        a = fold(fold(fold(a, by16, b), by16, c), by16, d);
        for (; size >= 16; bytes += 16, size -= 16) a = fold(a, by16, load(0));
        // 128 bits to 64, and those to 32
        const __m128i low = _mm_set_epi32(0, ~0, 0, ~0);
        a = _mm_xor_si128(_mm_srli_si128(a, 8), _mm_clmulepi64_si128(a, by16, 0x10));
        a = _mm_xor_si128(_mm_srli_si128(a, 4), _mm_clmulepi64_si128(_mm_and_si128(a, low), _mm_set_epi64x(0, 0x163cd6124), 0x00));
        const __m128i by = _mm_set_epi64x(0x1f7011641, 0x1db710641);
        __m128i q = _mm_clmulepi64_si128(_mm_and_si128(a, low), by, 0x10);
        q = _mm_clmulepi64_si128(_mm_and_si128(q, low), by, 0x00);
        check = (uint32_t)_mm_cvtsi128_si32(_mm_srli_si128(_mm_xor_si128(a, q), 4));
    }
    for (; size > 0; size--) {
        check ^= *bytes++;
        for (int i = 0; i < 8; i++) check = check >> 1 ^ (0xEDB88320 & (0u - (check & 1)));
    }
    return ~check;
}
