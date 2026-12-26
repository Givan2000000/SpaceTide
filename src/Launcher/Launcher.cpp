// Select the transfer or desktop runtime before either one starts.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <metahost.h>
#include <objbase.h>
#include <process.h>

// Use static storage so long paths do not require a large committed stack or a heap.
static wchar_t path[32768];

template<typename T>
static T Resolve(HMODULE dll, const char* name)
{
    FARPROC address = GetProcAddress(dll, name);
    T proc;
    CopyMemory(&proc, &address, sizeof(proc));
    return proc;
}

static HRESULT Desktop(const wchar_t* assembly, DWORD& code)
{
    ICLRMetaHost* meta = nullptr;
    ICLRRuntimeInfo* info = nullptr;
    ICLRRuntimeHost* runtime = nullptr;
    // Do not load the desktop runtime shim on a transfer. Use the absolute
    // system path even on Windows 7 without the DLL search update.
    static wchar_t shim[MAX_PATH];
    UINT n = GetSystemDirectoryW(shim, ARRAYSIZE(shim));
    if (!n || n > ARRAYSIZE(shim) - ARRAYSIZE(L"\\mscoree.dll")) return E_FAIL;
    CopyMemory(shim + n, L"\\mscoree.dll", sizeof(L"\\mscoree.dll"));
    HMODULE module = LoadLibraryW(shim);
    if (!module) return HRESULT_FROM_WIN32(GetLastError());
    auto create = Resolve<decltype(&CLRCreateInstance)>(module, "CLRCreateInstance");
    if (!create) return E_NOINTERFACE;

    // WPF needs an STA. Initialize it before the CLR claims this thread so
    // the application can run here without waiting for a second thread.
    CopyMemory(shim + n, L"\\ole32.dll", sizeof(L"\\ole32.dll"));
    HMODULE ole = LoadLibraryW(shim);
    if (!ole) return HRESULT_FROM_WIN32(GetLastError());
    auto init = Resolve<decltype(&CoInitializeEx)>(ole, "CoInitializeEx");
    auto uninit = Resolve<decltype(&CoUninitialize)>(ole, "CoUninitialize");
    if (!init || !uninit) return E_NOINTERFACE;
    HRESULT hr = init(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(hr)) return hr;

    hr = create(CLSID_CLRMetaHost, IID_PPV_ARGS(&meta));
    if (SUCCEEDED(hr)) hr = meta->GetRuntime(L"v4.0.30319", IID_PPV_ARGS(&info));
    if (SUCCEEDED(hr)) hr = info->GetInterface(CLSID_CLRRuntimeHost, IID_PPV_ARGS(&runtime));
    if (SUCCEEDED(hr)) hr = runtime->Start();
    if (SUCCEEDED(hr)) hr = runtime->ExecuteInDefaultAppDomain(assembly, L"Spacetide.Hosted", L"Run", L"", &code);
    if (runtime) runtime->Release();
    if (info) info->Release();
    if (meta) meta->Release();
    uninit();
    return hr;
}

// Identify the first argument only. The selected runtime parses all arguments from
// the original command line, including quotes, lists, Unicode and trailing slashes.
static bool Verb(const wchar_t* p, const wchar_t* word)
{
    bool quoted = false;
    for (; *p && (quoted || (*p != L' ' && *p != L'\t')); ++p) {
        if (*p == L'"') { quoted = !quoted; continue; }
        wchar_t c = *p;
        if (c >= 'A' && c <= 'Z') c += 'a' - 'A';
        if (c != *word++) return false;
    }
    return !*word;
}

// Match the standalone helper's Windows floor. Older Explorer Paste
// requests stay on the .NET Framework path.
static bool CanTransfer()
{
    static OSVERSIONINFOEXW windows{};
    windows.dwOSVersionInfoSize = sizeof(windows);
    windows.dwMajorVersion = 10;
    windows.dwBuildNumber = 19041;
    DWORDLONG mask = VerSetConditionMask(0, VER_MAJORVERSION, VER_GREATER_EQUAL);
    mask = VerSetConditionMask(mask, VER_MINORVERSION, VER_GREATER_EQUAL);
    mask = VerSetConditionMask(mask, VER_BUILDNUMBER, VER_GREATER_EQUAL);
    return VerifyVersionInfoW(&windows, VER_MAJORVERSION | VER_MINORVERSION | VER_BUILDNUMBER, mask) != FALSE;
}

static DWORD Run()
{
    DWORD n = GetModuleFileNameW(nullptr, path, ARRAYSIZE(path));
    if (!n || n >= ARRAYSIZE(path)) return ERROR_BAD_PATHNAME;
    while (n && path[n - 1] != L'\\') --n;
    if (!n || n + ARRAYSIZE(L"SpaceTide.Transfer.dll") > ARRAYSIZE(path)) return ERROR_BAD_PATHNAME;

    const wchar_t* p = GetCommandLineW();
    bool quoted = false;
    while (*p && (quoted || (*p != L' ' && *p != L'\t'))) {
        if (*p == L'"') quoted = !quoted;
        ++p;
    }
    while (*p == L' ' || *p == L'\t') ++p;

    const bool cli = Verb(p, L"copy") || Verb(p, L"move");
    if ((cli || Verb(p, L"--explorer-paste") || Verb(p, L"--explorer-paste-all")) && CanTransfer()) {
        CopyMemory(path + n, L"SpaceTide.Transfer.dll", sizeof(L"SpaceTide.Transfer.dll"));
        HMODULE dll = LoadLibraryExW(path, nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (dll) {
            using Entry = int (*)();
            auto transfer = Resolve<Entry>(dll, "TransferMain");
            return transfer ? transfer() : ERROR_PROC_NOT_FOUND;
        }
        if (cli) return GetLastError();
    }
    if (cli) return ERROR_OLD_WIN_VERSION;
    CopyMemory(path + n, L"SpaceTide.dll", sizeof(L"SpaceTide.dll"));
    DWORD code = 1;
    HRESULT hr = Desktop(path, code);
    return FAILED(hr) ? static_cast<DWORD>(hr) : code;
}

// No command-line CRT startup or C++ global constructors. Initialize the
// stack security cookie before entering any protected function.
extern "C" void WINAPI Start()
{
    __security_init_cookie();
    ExitProcess(Run());
}
