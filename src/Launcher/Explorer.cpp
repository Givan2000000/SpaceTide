// Explorer asks drag/drop extensions for the default command when it pastes
// filesystem items. Keep the chooser, preferences and transfer work out of Explorer.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define UNICODE
#define _UNICODE
#include <windows.h>
#include <shlobj.h>
#include <process.h>
#include <new>
#include <cwchar>
#include <memory>

extern "C" IMAGE_DOS_HEADER __ImageBase;

// Explorer keeps this library loaded, so it does without the C runtime, which was most of it: nothing here needs that to be
// started. Memory comes from the heap of the process.
void* operator new(size_t size, const std::nothrow_t&) noexcept { return HeapAlloc(GetProcessHeap(), 0, size); }
void* operator new[](size_t size, const std::nothrow_t&) noexcept { return HeapAlloc(GetProcessHeap(), 0, size); }
void operator delete(void* memory) noexcept { if (memory) HeapFree(GetProcessHeap(), 0, memory); }
void operator delete(void* memory, size_t) noexcept { operator delete(memory); }
void operator delete[](void* memory) noexcept { operator delete(memory); }

namespace {
constexpr CLSID PasteClass = {0x9d87c608,0x50e3,0x49d8,{0xb7,0xdd,0xb3,0x4e,0x9f,0x7b,0x56,0xe1}};
constexpr auto Registration = L"Software\\Classes\\CLSID\\{9D87C608-50E3-49D8-B7DD-B34E9F7B56E1}\\InprocServer32";
LONG objects;
constexpr DWORD limit = 32768;
constexpr DWORD startup = 2500, handoff = 3000; // milliseconds File Explorer waits for a helper that starts, and for its answer

struct Handle {
    HANDLE value;
    ~Handle() { if (value) CloseHandle(value); }
};

bool StandardUser(HANDLE token) noexcept
{
    struct Level { TOKEN_MANDATORY_LABEL info; BYTE bytes[SECURITY_MAX_SID_SIZE]; } level{};
    DWORD n;
    if (!GetTokenInformation(token, TokenIntegrityLevel, &level, sizeof(level), &n)) return false;
    PSID sid = level.info.Label.Sid;
    DWORD integrity = *GetSidSubAuthority(sid, *GetSidSubAuthorityCount(sid) - 1);
    return integrity >= SECURITY_MANDATORY_MEDIUM_RID && integrity < SECURITY_MANDATORY_HIGH_RID;
}

bool Sibling(wchar_t* dll) noexcept
{
    wchar_t* leaf = wcsrchr(dll, L'\\');
    constexpr wchar_t program[] = L"SpaceTide.exe";
    if (!leaf || static_cast<size_t>(leaf + 1 - dll) > limit - ARRAYSIZE(program)) return false;
    memcpy(leaf + 1, program, sizeof(program));
    return true;
}

// A message-only window title is public. Only the standard-user helper beside
// this module should receive the destination or foreground activation rights.
bool Helper(DWORD pid) noexcept
{
    Handle process{OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid)}, token{}, self{};
    if (!process.value || !OpenProcessToken(process.value, TOKEN_QUERY, &token.value) ||
        !OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &self.value)) return false;
    struct User { TOKEN_USER info; BYTE bytes[SECURITY_MAX_SID_SIZE]; } user{}, ours{};
    DWORD n;
    if (!GetTokenInformation(token.value, TokenUser, &user, sizeof(user), &n) ||
        !GetTokenInformation(self.value, TokenUser, &ours, sizeof(ours), &n) ||
        !EqualSid(user.info.User.Sid, ours.info.User.Sid) || !StandardUser(token.value)) return false;
    std::unique_ptr<wchar_t[]> path(new(std::nothrow) wchar_t[2 * limit]);
    if (!path) return false;
    wchar_t* dll = path.get();
    wchar_t* exe = dll + limit;
    n = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), dll, limit);
    if (!n || n >= limit || !Sibling(dll)) return false;
    n = limit;
    return QueryFullProcessImageNameW(process.value, 0, exe, &n) &&
        CompareStringOrdinal(exe, -1, dll, -1, TRUE) == CSTR_EQUAL;
}

bool InExplorer() noexcept
{
    // System paste runs the standard folder verb outside Explorer. Never take
    // that operation back, even if an Explorer frame is in the foreground.
    wchar_t exe[MAX_PATH], expected[MAX_PATH];
    constexpr wchar_t shell[] = L"\\explorer.exe";
    DWORD n = GetWindowsDirectoryW(expected, MAX_PATH);
    if (!n || n > MAX_PATH - ARRAYSIZE(shell)) return false;
    memcpy(expected + n, shell, sizeof(shell));
    n = GetModuleFileNameW(nullptr, exe, MAX_PATH);
    return n && n < MAX_PATH && CompareStringOrdinal(exe, -1, expected, -1, TRUE) == CSTR_EQUAL;
}

HWND Wake() noexcept;

HWND Listener(bool recover = false) noexcept
{
    wchar_t title[96];
    DWORD bytes = sizeof(title);
    if (RegGetValueW(HKEY_CURRENT_USER, Registration, L"Listener", RRF_RT_REG_SZ,
        nullptr, title, &bytes) != ERROR_SUCCESS || wcsncmp(title, L"SpaceTidePaste.", 15)) return nullptr;
    HWND window = nullptr;
    while ((window = FindWindowExW(HWND_MESSAGE, window, L"SpaceTide.PasteListener", title))) {
        DWORD pid = 0;
        if (GetWindowThreadProcessId(window, &pid) && Helper(pid)) return window;
    }
    return recover ? Wake() : nullptr;
}

// Only recover an existing opt-in for this installation. Never run a registry
// command or pass file names through the command line. Match ExplorerPaste.CanWake.
// The switch in Windows Startup apps is about sign-in only: a paste still starts the helper.
bool CanWake(wchar_t* path, wchar_t* value) noexcept
{
    constexpr auto run = L"Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    constexpr auto name = L"SpaceTidePaste";
    DWORD n = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), path, limit);
    DWORD bytes = limit * sizeof(wchar_t);
    if (!n || n >= limit || RegGetValueW(HKEY_CURRENT_USER, Registration, nullptr, RRF_RT_REG_SZ,
        nullptr, value, &bytes) != ERROR_SUCCESS || bytes != (n + 1) * sizeof(wchar_t) ||
        CompareStringOrdinal(path, -1, value, -1, TRUE) != CSTR_EQUAL || !Sibling(path)) return false;
    bytes = limit * sizeof(wchar_t);
    if (RegGetValueW(HKEY_CURRENT_USER, run, name, RRF_RT_REG_SZ, nullptr, value, &bytes) != ERROR_SUCCESS) return false;
    n = static_cast<DWORD>(wcslen(path));
    if (bytes < (n + 3) * sizeof(wchar_t) || bytes != (wcslen(value) + 1) * sizeof(wchar_t) ||
        value[0] != L'"' || CompareStringOrdinal(value + 1, n, path, n, TRUE) != CSTR_EQUAL) return false;
    auto tail = value + n + 1;
    return CompareStringOrdinal(tail, -1, L"\" --explorer-paste-keys", -1, TRUE) == CSTR_EQUAL ||
        CompareStringOrdinal(tail, -1, L"\" --explorer-paste-keys --default", -1, TRUE) == CSTR_EQUAL;
}

HWND Wake() noexcept
{
    Handle token{};
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token.value) || !StandardUser(token.value)) return nullptr;
    std::unique_ptr<wchar_t[]> path(new(std::nothrow) wchar_t[2 * limit]);
    if (!path || !CanWake(path.get(), path.get() + limit)) return nullptr;
    wchar_t command[] = L"SpaceTide.exe --wake-explorer-paste";
    STARTUPINFOW info{};
    info.cb = sizeof(info);
    PROCESS_INFORMATION child{};
    const ULONGLONG until = GetTickCount64() + startup;
    if (!CreateProcessW(path.get(), command, nullptr, nullptr, FALSE, 0, nullptr, nullptr, &info, &child)) return nullptr;
    Handle process{child.hProcess};
    CloseHandle(child.hThread);
    // The message loop normally becomes idle just after it creates the listener.
    // Wake at that point rather than waiting out another scheduler tick. A different
    // thread can go idle first, so still find and validate the actual listener.
    WaitForInputIdle(process.value, 50);
    // It takes some 30 ms, and much longer only when nothing of it is in memory yet, as in the first paste after Windows
    // started. Show the busy pointer then. Leave this paste entirely to Windows if the helper ends or takes too long. The
    // listener receives no request until Explorer invokes the command.
    HCURSOR pointer = nullptr;
    HWND ready = nullptr;
    do {
        if (HWND window = Listener()) {
            const ULONGLONG now = GetTickCount64();
            if (SendMessageTimeoutW(window, WM_NULL, 0, 0, SMTO_ABORTIFHUNG | SMTO_BLOCK,
                now + 50 < until ? static_cast<DWORD>(until - now) : 50, nullptr)) ready = window;
            break;
        }
        if (!pointer) pointer = SetCursor(LoadCursorW(nullptr, IDC_WAIT));
    } while (GetTickCount64() < until && WaitForSingleObject(process.value, 10) == WAIT_TIMEOUT);
    if (pointer) SetCursor(pointer);
    return ready;
}

HWND ExplorerFrame() noexcept
{
    HWND frame = GetForegroundWindow();
    DWORD pid = 0;
    wchar_t name[64];
    if (!GetWindowThreadProcessId(frame, &pid) || pid != GetCurrentProcessId() ||
        !GetClassNameW(frame, name, ARRAYSIZE(name))) return nullptr;
    return !wcscmp(name, L"CabinetWClass") || !wcscmp(name, L"ExploreWClass") ||
           !wcscmp(name, L"Progman") || !wcscmp(name, L"WorkerW") ? frame : nullptr;
}

// Once our command is the default, Explorer will not try its own paste on
// failure. Report it in the Windows language and never replay an uncertain move.
HRESULT FailedPaste(HWND owner, DWORD error) noexcept
{
    wchar_t message[512];
    if (FormatMessageW(FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_IGNORE_INSERTS,
        nullptr, error, 0, message, ARRAYSIZE(message), nullptr))
        MessageBoxW(owner, message, L"SpaceTide", MB_OK | MB_ICONWARNING);
    return HRESULT_FROM_WIN32(ERROR_CANCELLED);
}

// Drop handles from two providers can have different headers and padding.
// Require the same complete, double-terminated Unicode name list in both.
struct Drop {
    HGLOBAL handle;
    const DROPFILES* data;
    explicit Drop(HGLOBAL h) noexcept : handle(h), data(h ? static_cast<const DROPFILES*>(GlobalLock(h)) : nullptr) {}
    ~Drop() { if (data) GlobalUnlock(handle); }

    const wchar_t* Names(size_t& count) const noexcept
    {
        if (!data) return nullptr;
        size_t size = GlobalSize(handle);
        if (size < sizeof(DROPFILES) || !data->fWide || data->pFiles < sizeof(DROPFILES) ||
            data->pFiles >= size || data->pFiles % 2) return nullptr;
        auto start = reinterpret_cast<const wchar_t*>(reinterpret_cast<const BYTE*>(data) + data->pFiles);
        size_t length = (size - data->pFiles) / sizeof(wchar_t);
        if (length < 3 || !start[0]) return nullptr;
        for (size_t i = 1; i < length; ++i)
            if (!start[i] && !start[i-1]) {
                count = i + 1;
                for (++i; i < length; ++i) if (start[i]) return nullptr;
                return start;
            }
        return nullptr;
    }
};

DWORD Selection(IDataObject* source, UINT action) noexcept
{
    if (!IsClipboardFormatAvailable(CF_HDROP)) return 0;
    // A separate drag can contain the same files as an earlier Copy. Only
    // consider selections that also advertise a preferred copy/cut effect.
    UINT cf = RegisterClipboardFormatW(CFSTR_PREFERREDDROPEFFECT);
    FORMATETC format = {static_cast<CLIPFORMAT>(cf), nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL};
    if (!cf || source->QueryGetData(&format) != S_OK) return 0;
    format.cfFormat = CF_HDROP;
    STGMEDIUM medium{};
    if (FAILED(source->GetData(&format, &medium))) return 0;
    DWORD generation = 0;
    if (medium.tymed == TYMED_HGLOBAL && OpenClipboard(nullptr)) {
        {
            Drop offered(medium.hGlobal), clipboard(GetClipboardData(CF_HDROP));
            size_t left = 0, right = 0;
            auto a = offered.Names(left);
            auto b = clipboard.Names(right);
            if (a && b && left == right && !memcmp(a, b, left * sizeof(wchar_t))) {
                HANDLE h = GetClipboardData(cf);
                auto effect = h && GlobalSize(h) >= sizeof(DWORD) ? static_cast<DWORD*>(GlobalLock(h)) : nullptr;
                if (effect) {
                    if ((*effect == DROPEFFECT_MOVE && action == 2) ||
                        ((*effect == DROPEFFECT_COPY || *effect == (DROPEFFECT_COPY | DROPEFFECT_LINK)) && action == 1))
                        generation = GetClipboardSequenceNumber();
                    GlobalUnlock(h);
                }
            }
        }
        CloseClipboard();
    }
    ReleaseStgMedium(&medium);
    return generation;
}

class Handler final : public IShellExtInit, public IContextMenu {
    LONG refs = 1;
    IDataObject* selection = nullptr;
    PWSTR destination = nullptr;
    HWND listener = nullptr;
    HWND frame = nullptr;
    DWORD generation = 0;
public:
    Handler() { InterlockedIncrement(&objects); }
    ~Handler()
    {
        if (selection) selection->Release();
        CoTaskMemFree(destination);
        InterlockedDecrement(&objects);
    }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** object) override
    {
        if (!object) return E_POINTER;
        *object = nullptr;
        if (iid == IID_IUnknown || iid == IID_IShellExtInit) *object = static_cast<IShellExtInit*>(this);
        else if (iid == IID_IContextMenu) *object = static_cast<IContextMenu*>(this);
        else return E_NOINTERFACE;
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&refs); }
    ULONG STDMETHODCALLTYPE Release() override
    {
        LONG n = InterlockedDecrement(&refs);
        if (!n) delete this;
        return n;
    }
    HRESULT STDMETHODCALLTYPE Initialize(PCIDLIST_ABSOLUTE folder, IDataObject* data, HKEY) override
    {
        if (!folder || !data || selection || !InExplorer()) return E_FAIL;
        if (FAILED(SHGetNameFromIDList(folder, SIGDN_FILESYSPATH, &destination))) return E_FAIL;
        selection = data;
        data->AddRef();
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE QueryContextMenu(HMENU menu, UINT position, UINT first, UINT last, UINT flags) override
    {
        if (!selection || generation || first > last || flags & CMF_DEFAULTONLY) return S_OK;
        // The shell's filesystem drop menu uses 1 for Copy and 2 for Move.
        // Leave links, drag menus and another extension's default untouched.
        UINT action = GetMenuDefaultItem(menu, FALSE, 0);
        if (action != 1 && action != 2) return S_OK;
        frame = ExplorerFrame();
        if (!frame) return S_OK;
        if ((GetAsyncKeyState(VK_LBUTTON) | GetAsyncKeyState(VK_RBUTTON)) & 0x8000) return S_OK;
        DWORD sequence = Selection(selection, action);
        if (!sequence) return S_OK;
        listener = Listener(true);
        if (!listener || frame != ExplorerFrame() || sequence != GetClipboardSequenceNumber() ||
            GetMenuDefaultItem(menu, FALSE, 0) != action || !InsertMenuW(menu, position, MF_BYPOSITION | MF_STRING, first, L"SpaceTide…")) return S_OK;
        if (!SetMenuDefaultItem(menu, first, FALSE)) {
            RemoveMenu(menu, position, MF_BYPOSITION);
            return S_OK;
        }
        generation = sequence;
        return MAKE_HRESULT(SEVERITY_SUCCESS, 0, 1);
    }
    HRESULT STDMETHODCALLTYPE GetCommandString(UINT_PTR, UINT, UINT*, LPSTR, UINT) override { return E_NOTIMPL; }
    HRESULT STDMETHODCALLTYPE InvokeCommand(LPCMINVOKECOMMANDINFO info) override
    {
        if (!info || info->lpVerb != nullptr || !generation) return E_INVALIDARG;
        DWORD sequence = generation;
        generation = 0;
        DWORD pid = 0;
        GetWindowThreadProcessId(listener, &pid);
        if (!pid || listener != Listener() || frame != ExplorerFrame() || sequence != GetClipboardSequenceNumber())
            return FailedPaste(nullptr, ERROR_RETRY);
        AllowSetForegroundWindow(pid);
        COPYDATASTRUCT packet{(0x53545053ULL << 32) | sequence,
            static_cast<DWORD>(wcslen(destination) * sizeof(wchar_t)), destination};
        DWORD_PTR accepted = 0;
        if (!SendMessageTimeoutW(listener, WM_COPYDATA, reinterpret_cast<WPARAM>(frame),
            reinterpret_cast<LPARAM>(&packet), SMTO_ABORTIFHUNG | SMTO_BLOCK, handoff, &accepted))
            return FailedPaste(frame, ERROR_TIMEOUT);
        if (!accepted) return FailedPaste(frame, ERROR_RETRY);
        return S_OK;
    }
};

class Factory final : public IClassFactory {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** object) override
    {
        if (!object) return E_POINTER;
        *object = nullptr;
        if (iid != IID_IUnknown && iid != IID_IClassFactory) return E_NOINTERFACE;
        *object = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { InterlockedIncrement(&objects); return 2; }
    ULONG STDMETHODCALLTYPE Release() override { InterlockedDecrement(&objects); return 1; }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) override { if (lock) AddRef(); else Release(); return S_OK; }
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** object) override
    {
        if (outer) return CLASS_E_NOAGGREGATION;
        auto item = new(std::nothrow) Handler;
        if (!item) return E_OUTOFMEMORY;
        HRESULT result = item->QueryInterface(iid, object);
        item->Release();
        return result;
    }
} factory;
}

STDAPI DllGetClassObject(REFCLSID id, REFIID iid, void** object)
{
    return id == PasteClass ? factory.QueryInterface(iid, object) : CLASS_E_CLASSNOTAVAILABLE;
}
STDAPI DllCanUnloadNow()
{
    return InterlockedCompareExchange(&objects, 0, 0) == 0 ? S_OK : S_FALSE;
}

// The stack's guard value is all that has to be made before anything else runs.
extern "C" BOOL WINAPI Start(HINSTANCE library, DWORD reason, void*)
{
    if (reason == DLL_PROCESS_ATTACH) {
        __security_init_cookie();
        DisableThreadLibraryCalls(library);
    }
    return TRUE;
}
