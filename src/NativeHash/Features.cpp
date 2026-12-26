// Baseline x64. Don't let the compiler use either vector instruction set in this file.
#include <intrin.h>

extern "C" int HashWidth()
{
    int cpu[4];
    __cpuid(cpu, 0);
    if (cpu[0] < 7) return 0;
    __cpuid(cpu, 1);
    const unsigned features = cpu[2];
    constexpr unsigned avx = (1u << 27) | (1u << 28); // OSXSAVE, AVX
    if ((features & avx) != avx) return 0;
    const auto enabled = _xgetbv(0);
    if ((enabled & 6) != 6) return 0;
    __cpuidex(cpu, 7, 0);
    if (!(cpu[1] & (1 << 5))) return 0;
    // AVX-512F, DQ, CD, BW, VL and both carry-less multiply instructions.
    constexpr unsigned wide = 0xc0030000u | (1u << 28);
    return (enabled & 0xe0) == 0xe0 && (cpu[1] & wide) == wide &&
           (features & 2) && (cpu[2] & (1 << 10)) ? 512 : 256;
}
