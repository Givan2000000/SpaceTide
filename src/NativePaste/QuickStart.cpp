// What the runtime asks of Windows before a copy starts, answered without the libraries behind it.
//
// Every .NET program starts COM on two threads and seeds its hash tables from bcrypt.dll. Loading those
// libraries, and the ones they need, takes longer than copying a few small files, and a copy uses neither.
// COM itself starts with the first caller that uses it (the folder picker), with the same state as before.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <intrin.h>

template<typename T>
static T Resolve(HMODULE dll, const char* name) noexcept
{
    return dll ? reinterpret_cast<T>(reinterpret_cast<void*>(GetProcAddress(dll, name))) : nullptr;
}

static HMODULE volatile combase;

// The real COM. The runtime's threads were told that they belong to the multithreaded apartment: now they do.
static HMODULE Com() noexcept
{
    if (HMODULE ready = combase) return ready;
    HMODULE dll = LoadLibraryExW(L"combase.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (auto keep = Resolve<HRESULT(WINAPI*)(void**)>(dll, "CoIncrementMTAUsage")) {
        void* cookie = nullptr;
        keep(&cookie);
    }
    combase = dll;
    return dll;
}

extern "C" HRESULT WINAPI CoInitializeEx(void* reserved, DWORD how) noexcept
{
    // Only the runtime asks for the multithreaded apartment (0), on each thread it starts.
    if (!how && !combase) return S_OK;
    auto real = Resolve<HRESULT(WINAPI*)(void*, DWORD)>(Com(), "CoInitializeEx");
    return real ? real(reserved, how) : E_FAIL;
}

extern "C" void WINAPI CoUninitialize() noexcept
{
    if (auto real = Resolve<void(WINAPI*)()>(combase, "CoUninitialize")) real();
}

extern "C" HRESULT WINAPI CoGetApartmentType(int* type, int* qualifier) noexcept
{
    if (auto real = Resolve<HRESULT(WINAPI*)(int*, int*)>(combase, "CoGetApartmentType")) return real(type, qualifier);
    *type = 1;          // APTTYPE_MTA
    *qualifier = 0;     // APTTYPEQUALIFIER_NONE
    return S_OK;
}

extern "C" HRESULT WINAPI CoCreateInstance(REFCLSID id, void* outer, DWORD context, REFIID wanted, void** made) noexcept
{
    auto real = Resolve<HRESULT(WINAPI*)(REFCLSID, void*, DWORD, REFIID, void**)>(Com(), "CoCreateInstance");
    return real ? real(id, outer, context, wanted, made) : E_FAIL;
}

// The seeds of hash tables and the names of unfinished files. Nothing here protects a secret.
extern "C" LONG WINAPI BCryptGenRandom(void* algorithm, UCHAR* bytes, ULONG count, ULONG flags) noexcept
{
    if (!algorithm && count <= 64 && IsProcessorFeaturePresent(PF_RDRAND_INSTRUCTION_AVAILABLE)) {
        ULONG done = 0;
        while (done < count) {
            unsigned __int64 value = 0;
            int tries = 10;
            while (!_rdrand64_step(&value) && --tries) {}
            // Some processors answer all ones, as a success, after waking up.
            if (!tries || !value || value == ~0ull) break;
            ULONG part = count - done < sizeof(value) ? count - done : static_cast<ULONG>(sizeof(value));
            CopyMemory(bytes + done, &value, part);
            done += part;
        }
        if (done == count) return 0;
    }
    HMODULE dll = LoadLibraryExW(L"bcrypt.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    auto real = Resolve<LONG(WINAPI*)(void*, UCHAR*, ULONG, ULONG)>(dll, "BCryptGenRandom");
    return real ? real(algorithm, bytes, count, flags) : static_cast<LONG>(0xC0000001);
}

extern "C" HRESULT WINAPI CoCreateGuid(GUID* id) noexcept
{
    if (BCryptGenRandom(nullptr, reinterpret_cast<UCHAR*>(id), sizeof(*id), 2)) return E_FAIL;
    id->Data3 = static_cast<USHORT>((id->Data3 & 0x0FFF) | 0x4000);         // version 4: random
    id->Data4[0] = static_cast<UCHAR>((id->Data4[0] & 0x3F) | 0x80);
    return S_OK;
}

// The names as an import would give them.
extern "C" {
decltype(&CoInitializeEx) __imp_CoInitializeEx = CoInitializeEx;
decltype(&CoUninitialize) __imp_CoUninitialize = CoUninitialize;
decltype(&CoGetApartmentType) __imp_CoGetApartmentType = CoGetApartmentType;
decltype(&CoCreateInstance) __imp_CoCreateInstance = CoCreateInstance;
decltype(&CoCreateGuid) __imp_CoCreateGuid = CoCreateGuid;
decltype(&BCryptGenRandom) __imp_BCryptGenRandom = BCryptGenRandom;
}
