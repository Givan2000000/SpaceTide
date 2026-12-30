// SPDX-License-Identifier: GPL-3.0-only
// SpaceTide-setup.exe downloads the current SpaceTide Free installer. A buyer's copy has a license key in its
// filename. The server checks the key before sending the full installer.
//
// The signed downloader stays the same across releases. The server chooses the version at /api/setup.
// Before opening the installer, check its SHA-256, Windows signature, publisher and edition.
// See README.md for the build and test instructions.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <commctrl.h>
#include <shellapi.h>
#include <objbase.h>
#include <winhttp.h>
#include <bcrypt.h>
#include <softpub.h>
#include <wintrust.h>
#include <delayimp.h>
#include <process.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cwchar>
#include <cwctype>
#include "words.h"   // build.ps1 writes it from words.tsv

static constexpr wchar_t host[] = L"www.spacetide.app", path[] = L"/api/setup", publisher[] = L"Zitah LLC";
static constexpr LONG64 largest = 256ll << 20;

enum class Outcome { Ready, Stopped, Failed, Refused, Full, Cancelled };
constexpr UINT fetchedMessage = WM_APP + 1, endedMessage = WM_APP + 2;
constexpr UINT_PTR countTimer = 1, hideTimer = 2;
enum Control { Name = 100, Status, Bar, Main, Other };

static HWND window, controls[Other + 1];
static HWND& At(int id) { return controls[id]; }
static wchar_t key[17];                 // the license key's 16 signs, or empty: SpaceTide Free
static bool unreadable;                 // there was a key in the name once, and a part of it is missing
static const wchar_t* const* words;     // this language's texts, by Word
static bool fromRight;
static std::atomic<LONG64> got, whole;
static std::atomic<bool> stop;
static HANDLE worker;
static wchar_t folder[MAX_PATH + 1], file[MAX_PATH + 1];
static HANDLE held = INVALID_HANDLE_VALUE;   // the checked installer: others may read it, no one may change it
static HANDLE installer;                     // it runs
static bool failed;                          // the window says what went wrong
static int mainDoes, otherDoes;              // what its two buttons do: a Does, 0 while a button is not shown
enum Does { None, Stop, Again, Page, Close };

#ifdef STARTER_TESTS
#include "Tests.h"
#endif

static const wchar_t* Product() { return *key || unreadable ? L"SpaceTide" : L"SpaceTide Free"; }

// ---------------------------------------------------------------- the libraries, from Windows' own folder only

// Whatever lies beside this file, in a folder full of downloads for one, is never loaded as a part of Windows.
static HMODULE FromWindows(const char* name)
{
    wchar_t full[MAX_PATH + 40];
    UINT length = GetSystemDirectoryW(full, MAX_PATH);
    if (!length || length >= MAX_PATH) return nullptr;
    full[length++] = L'\\';
    for (const char* c = name; *c && length < ARRAYSIZE(full) - 1; c++) full[length++] = static_cast<wchar_t>(*c);
    full[length] = 0;
    return LoadLibraryExW(full, nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
}
static FARPROC WINAPI DelayLoaded(unsigned notice, DelayLoadInfo* info)
{
    return notice == dliNotePreLoadLibrary ? reinterpret_cast<FARPROC>(FromWindows(info->szDll)) : nullptr;
}
extern "C" const PfnDliHook __pfnDliNotifyHook2 = DelayLoaded;

static void OnlyFromWindows()
{
    SetDllDirectoryW(L"");
    using Set = BOOL (WINAPI*)(DWORD);
    // (Windows 7 has it with an update)
    if (auto set = reinterpret_cast<Set>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"kernel32.dll"), "SetDefaultDllDirectories"))))
        set(LOAD_LIBRARY_SEARCH_SYSTEM32);
}

// ---------------------------------------------------------------- the key

static bool IsSign(wchar_t c) { return c && std::wcschr(L"23456789ABCDEFGHJKLMNPQRSTUVWXYZ", c); }
static bool IsWordPart(wchar_t c) { return (c >= L'0' && c <= L'9') || (c >= L'A' && c <= L'Z'); }

// As the installer reads it (installer\Updates.iss: KeyInName): what a browser or a person puts after it, such as
// " (1)", does not matter, nor do small letters.
static void ReadKey(const wchar_t* name)
{
    wchar_t upper[MAX_PATH + 1];
    const wchar_t* last = std::wcsrchr(name, L'\\');
    lstrcpynW(upper, last ? last + 1 : name, ARRAYSIZE(upper));
    CharUpperW(upper);
    const wchar_t* at = std::wcsstr(upper, L"-SETUP-");
    if (!at) return;
    at += 7;
    int signs = 0, all = 0;
    while (IsSign(at[signs])) signs++;
    while (IsWordPart(at[all])) all++;
    if (signs == 16 && all == 16) lstrcpynW(key, at, 17);
    else unreadable = signs >= 8 || (all >= 15 && all <= 17);   // (one with an O or a 1 in it, typed by hand)
}

// ---------------------------------------------------------------- the download

struct Handle {
    HINTERNET it;
    explicit Handle(HINTERNET handle) : it(handle) {}
    ~Handle() { if (it) WinHttpCloseHandle(it); }
    Handle(const Handle&) = delete;
    Handle& operator=(const Handle&) = delete;
    operator HINTERNET() const { return it; }
};

static bool IsFull(DWORD error) { return error == ERROR_DISK_FULL || error == ERROR_HANDLE_DISK_FULL; }

static void Remove()
{
    if (held != INVALID_HANDLE_VALUE) CloseHandle(held);
    held = INVALID_HANDLE_VALUE;
    if (*file) DeleteFileW(file);
    if (*folder) RemoveDirectoryW(folder);
    *file = *folder = 0;
}

// A folder of its own, new each time, so that nothing else lies beside the installer when it starts.
static Outcome MakeFolder()
{
    wchar_t temp[MAX_PATH + 1];
    DWORD length = GetTempPathW(ARRAYSIZE(temp), temp);
    GUID id;
    if (!length || length > MAX_PATH - 90 || FAILED(CoCreateGuid(&id))) return Outcome::Failed;
    swprintf_s(folder, L"%sSpaceTide setup %08lx%04x%04x", temp, id.Data1, id.Data2, id.Data3);
    if (CreateDirectoryW(folder, nullptr)) return Outcome::Ready;
    DWORD error = GetLastError();
    *folder = 0;
    return IsFull(error) ? Outcome::Full : Outcome::Failed;
}

static HINTERNET Open()
{
    constexpr wchar_t agent[] = L"SpaceTide setup/1.0";
    HINTERNET session = WinHttpOpen(agent, WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, nullptr, nullptr, 0);
    if (!session) {
        // before Windows 8.1: the proxy of the internet settings, where there is one
        session = WinHttpOpen(agent, WINHTTP_ACCESS_TYPE_DEFAULT_PROXY, nullptr, nullptr, 0);
        WINHTTP_CURRENT_USER_IE_PROXY_CONFIG mine{};
        if (session && WinHttpGetIEProxyConfigForCurrentUser(&mine)) {
            if (mine.lpszProxy && *mine.lpszProxy) {
                WINHTTP_PROXY_INFO proxy{ WINHTTP_ACCESS_TYPE_NAMED_PROXY, mine.lpszProxy, mine.lpszProxyBypass };
                WinHttpSetOption(session, WINHTTP_OPTION_PROXY, &proxy, sizeof(proxy));
            }
            for (wchar_t* text : { mine.lpszProxy, mine.lpszProxyBypass, mine.lpszAutoConfigUrl }) if (text) GlobalFree(text);
        }
    }
    if (!session) return nullptr;
    DWORD secure = WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_2 | WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_3;
    if (!WinHttpSetOption(session, WINHTTP_OPTION_SECURE_PROTOCOLS, &secure, sizeof(secure))) {
        secure = WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_2;
        WinHttpSetOption(session, WINHTTP_OPTION_SECURE_PROTOCOLS, &secure, sizeof(secure));
    }
    WinHttpSetTimeouts(session, 15000, 15000, 30000, 30000);
    return session;
}

static bool Header(HINTERNET request, const wchar_t* name, wchar_t* text, DWORD room)
{
    DWORD bytes = room * sizeof(wchar_t);
    return WinHttpQueryHeaders(request, WINHTTP_QUERY_CUSTOM, name, text, &bytes, WINHTTP_NO_HEADER_INDEX) != FALSE;
}

// "10.0.26100 x64": the shop hands out one installer for every Windows today. One day it may have to know, and copies of
// this file cannot learn to say it later.
static void ThisWindows(wchar_t (&text)[64])
{
    OSVERSIONINFOW version{};
    version.dwOSVersionInfoSize = sizeof(version);
    using Get = LONG (WINAPI*)(OSVERSIONINFOW*);
    if (auto get = reinterpret_cast<Get>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "RtlGetVersion")))) get(&version);
    USHORT program = 0, machine = 0;
    using Is = BOOL (WINAPI*)(HANDLE, USHORT*, USHORT*);
    auto is = reinterpret_cast<Is>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"kernel32.dll"), "IsWow64Process2")));
    if (!is || !is(GetCurrentProcess(), &program, &machine)) {
        SYSTEM_INFO system;
        GetNativeSystemInfo(&system);
        machine = system.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_AMD64 ? IMAGE_FILE_MACHINE_AMD64 : IMAGE_FILE_MACHINE_I386;
    }
    swprintf_s(text, L"%lu.%lu.%lu %s", version.dwMajorVersion, version.dwMinorVersion, version.dwBuildNumber,
        machine == IMAGE_FILE_MACHINE_ARM64 ? L"arm64" : machine == IMAGE_FILE_MACHINE_AMD64 ? L"x64" : L"x86");
}

// digest: the SHA-256 the server names, 64 digits in small letters.
static Outcome Download(wchar_t (&digest)[65])
{
    Handle session(Open());
    if (!session) return Outcome::Stopped;
#ifdef STARTER_TESTS
    const bool live = testPort == INTERNET_DEFAULT_HTTPS_PORT;   // (--port 443: the shop itself)
    Handle connection(WinHttpConnect(session, live ? host : L"127.0.0.1", testPort, 0));
    const DWORD secure = live ? WINHTTP_FLAG_SECURE : 0;
#else
    Handle connection(WinHttpConnect(session, host, INTERNET_DEFAULT_HTTPS_PORT, 0));
    constexpr DWORD secure = WINHTTP_FLAG_SECURE;
#endif
    if (!connection) return Outcome::Stopped;
    Handle request(WinHttpOpenRequest(connection, L"POST", path, nullptr, WINHTTP_NO_REFERER, WINHTTP_DEFAULT_ACCEPT_TYPES, secure));
    if (!request) return Outcome::Stopped;
    // (the key goes to this server and to no other it might name)
    DWORD without = WINHTTP_DISABLE_COOKIES | WINHTTP_DISABLE_REDIRECTS;
    if (!WinHttpSetOption(request, WINHTTP_OPTION_DISABLE_FEATURE, &without, sizeof(without))) return Outcome::Failed;

    wchar_t headers[160], about[64];
    ThisWindows(about);
    swprintf_s(headers, L"Content-Type: text/plain\r\nX-SpaceTide-Windows: %s", about);
    char body[32] = "";
    DWORD length = 0;
    if (*key) {
        for (const char* c = "license1."; *c; c++) body[length++] = *c;
        for (const wchar_t* c = key; *c; c++) body[length++] = static_cast<char>(*c);
    }
    if (!WinHttpSendRequest(request, headers, static_cast<DWORD>(-1), body, length, length, 0) || stop ||
        !WinHttpReceiveResponse(request, nullptr) || stop) return Outcome::Stopped;

    DWORD status = 0, size = sizeof(status);
    if (!WinHttpQueryHeaders(request, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, WINHTTP_HEADER_NAME_BY_INDEX, &status, &size,
        WINHTTP_NO_HEADER_INDEX)) return Outcome::Stopped;
    wchar_t version[24], long_[24];
    // (a company's filter or a wall in front of the server also says 403: only the shop itself says this of a key)
    if (status == 403 && *key && Header(request, L"X-SpaceTide-Key", version, ARRAYSIZE(version)) && !_wcsicmp(version, L"refused")) return Outcome::Refused;
    if (status == 408 || status == 429 || status >= 500) return Outcome::Stopped;
    if (status != 200) return Outcome::Failed;   // (also what tells a copy of this file one day that it is too old: 410)

    if (!Header(request, L"X-SpaceTide-SHA256", digest, ARRAYSIZE(digest)) || std::wcslen(digest) != 64) return Outcome::Failed;
    if (!Header(request, L"X-SpaceTide-Version", version, ARRAYSIZE(version)) || !*version ||
        std::wcsspn(version, L"0123456789.") != std::wcslen(version)) return Outcome::Failed;
    // (the length is lost where something on the way passes the file on in pieces, so the shop says it once more)
    LONG64 expected = Header(request, L"X-SpaceTide-Size", long_, ARRAYSIZE(long_)) || Header(request, L"Content-Length", long_, ARRAYSIZE(long_)) ? _wtoi64(long_) : 0;
    if (expected < 0 || expected > largest) return Outcome::Failed;
    whole = expected;

    // Setup keeps the key it finds in its own name, for the app's updates.
    swprintf_s(file, *key ? L"%s\\SpaceTide-%s-setup-%s.exe" : L"%s\\SpaceTide-Free-%s-setup.exe", folder, version, key);
    HANDLE out = CreateFileW(file, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_DELETE, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (out == INVALID_HANDLE_VALUE) {
        DWORD error = GetLastError();
        *file = 0;
        return IsFull(error) ? Outcome::Full : Outcome::Failed;
    }
    static BYTE part[1 << 16];
    Outcome outcome = Outcome::Ready;
    LONG64 all = 0;
    for (;;) {
        DWORD read = 0, written = 0;
        if (stop || !WinHttpReadData(request, part, sizeof(part), &read)) { outcome = Outcome::Stopped; break; }
        if (!read) break;
        if ((all += read) > largest) { outcome = Outcome::Failed; break; }
        if (!WriteFile(out, part, read, &written, nullptr) || written != read) {
            outcome = IsFull(GetLastError()) ? Outcome::Full : Outcome::Failed;
            break;
        }
        got = all;
    }
    CloseHandle(out);
    if (outcome == Outcome::Ready && (!all || (expected && all != expected))) outcome = Outcome::Stopped;
    return outcome;
}

// ---------------------------------------------------------------- the checks

static bool SameDigest(HANDLE in, const wchar_t* digest)
{
    BCRYPT_ALG_HANDLE algorithm = nullptr;
    BCRYPT_HASH_HANDLE hash = nullptr;
    bool same = false;
    if (BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, nullptr, 0) >= 0 &&
        BCryptCreateHash(algorithm, &hash, nullptr, 0, nullptr, 0, 0) >= 0) {
        static BYTE part[1 << 16];
        DWORD read = 0;
        bool good = true;
        while ((good = ReadFile(in, part, sizeof(part), &read, nullptr) != FALSE) && read)
            if (BCryptHashData(hash, part, read, 0) < 0) { good = false; break; }
        BYTE made[32];
        if (good && BCryptFinishHash(hash, made, sizeof(made), 0) >= 0) {
            wchar_t text[65];
            for (int i = 0; i < 32; i++) swprintf_s(text + i * 2, 3, L"%02x", made[i]);
            same = _wcsicmp(text, digest) == 0;
        }
    }
    if (hash) BCryptDestroyHash(hash);
    if (algorithm) BCryptCloseAlgorithmProvider(algorithm, 0);
    return same;
}

// Whether Windows trusts the file's signature, and it is Zitah LLC's.
static bool Signed(HANDLE in)
{
#ifdef STARTER_TESTS
    if (testAnySigner) return true;
#endif
    WINTRUST_FILE_INFO about{ sizeof(about), file, in, nullptr };
    WINTRUST_DATA data{};
    data.cbStruct = sizeof(data);
    data.dwUIChoice = WTD_UI_NONE;
    data.fdwRevocationChecks = WTD_REVOKE_NONE;
    data.dwUnionChoice = WTD_CHOICE_FILE;
    data.pFile = &about;
    data.dwStateAction = WTD_STATEACTION_VERIFY;
    data.dwProvFlags = WTD_REVOCATION_CHECK_NONE;
    GUID action = WINTRUST_ACTION_GENERIC_VERIFY_V2;
    const auto nobody = static_cast<HWND>(INVALID_HANDLE_VALUE);
    bool ours = false;
    if (WinVerifyTrust(nobody, &action, &data) == ERROR_SUCCESS) {
        CRYPT_PROVIDER_DATA* found = WTHelperProvDataFromStateData(data.hWVTStateData);
        CRYPT_PROVIDER_SGNR* signer = found ? WTHelperGetProvSignerFromChain(found, 0, FALSE, 0) : nullptr;
        CRYPT_PROVIDER_CERT* certificate = signer ? WTHelperGetProvCertFromChain(signer, 0) : nullptr;
        // (as its name or as the company in it, in small letters or capitals: whoever issues the next one may write it so)
        for (const char* where : { szOID_COMMON_NAME, szOID_ORGANIZATION_NAME }) {
            wchar_t name[128];
            ours = ours || (certificate && certificate->pCert &&
                CertGetNameStringW(certificate->pCert, CERT_NAME_ATTR_TYPE, 0, const_cast<char*>(where), name, ARRAYSIZE(name)) > 1 &&
                CompareStringOrdinal(name, -1, publisher, -1, TRUE) == CSTR_EQUAL);
        }
    }
    data.dwStateAction = WTD_STATEACTION_CLOSE;
    WinVerifyTrust(nobody, &action, &data);
    return ours;
}

// Never the other edition: a key gets the full app, and no key only SpaceTide Free.
static bool RightProduct()
{
    DWORD none, size = GetFileVersionInfoSizeW(file, &none);
    if (!size || size > 1 << 20) return false;
    void* info = HeapAlloc(GetProcessHeap(), 0, size);
    bool right = false;
    struct { WORD language, page; } *said = nullptr;
    UINT bytes = 0;
    if (info && GetFileVersionInfoW(file, 0, size, info) &&
        VerQueryValueW(info, L"\\VarFileInfo\\Translation", reinterpret_cast<void**>(&said), &bytes) && bytes >= sizeof(*said)) {
        wchar_t query[64], *name = nullptr;
        swprintf_s(query, L"\\StringFileInfo\\%04x%04x\\ProductName", said->language, said->page);
        if (VerQueryValueW(info, query, reinterpret_cast<void**>(&name), &bytes) && name && bytes) {
            // (Setup pads it with spaces)
            size_t length = wcsnlen(name, bytes);
            while (length && name[length - 1] == L' ') length--;
            right = length == std::wcslen(Product()) && !std::wcsncmp(name, Product(), length);
        }
    }
    if (info) HeapFree(GetProcessHeap(), 0, info);
    return right;
}

static unsigned __stdcall Fetch(void*)
{
    wchar_t digest[65] = L"";
    Outcome outcome = unreadable ? Outcome::Refused : MakeFolder();
#ifdef STARTER_TESTS
    if (testOutcome >= 0) outcome = static_cast<Outcome>(testOutcome);
#endif
    if (outcome == Outcome::Ready) outcome = Download(digest);
    if (outcome == Outcome::Ready) {
        // From here until the installer is done no one can change the file, or put another in its place.
        held = CreateFileW(file, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (held == INVALID_HANDLE_VALUE || !SameDigest(held, digest) || !Signed(held) || !RightProduct()) outcome = Outcome::Failed;
    }
    if (stop) outcome = Outcome::Cancelled;
    if (outcome != Outcome::Ready) Remove();
    PostMessageW(window, fetchedMessage, static_cast<WPARAM>(outcome), 0);
    return 0;
}

// ---------------------------------------------------------------- the window

static int dpi = 96;
static int Scale(int px) { return MulDiv(px, dpi, 96); }
static HFONT textFont, nameFont;
static HWND hotButton;
static bool plain;   // high contrast: Windows' own colors, square corners with a line around them
static int bandNow;  // the height of the band the buttons lie on: more with Windows' larger text
static bool later;   // it has to be arranged once it is no longer minimized
// The installer's colors, which opens after it (installer\Spacetide.iss), and those of the app's own dark look.
static COLORREF ground = RGB(0x13, 0x18, 0x1E), band = RGB(0x1B, 0x23, 0x2C), rule = RGB(0x04, 0x06, 0x08), ink = RGB(0xF1, 0xF5, 0xF9),
    softInk = RGB(0xC5, 0xCF, 0xDA), track = RGB(0x32, 0x3A, 0x43), filled = RGB(0x2B, 0x79, 0xB9), mainFill = RGB(0x24, 0x68, 0xA6),
    mainInk = RGB(0xFF, 0xFF, 0xFF), otherFill = RGB(0x32, 0x3A, 0x43), accent = RGB(0x6F, 0xB0, 0xE6);
constexpr int width = 480, side = 24, picture = 48, textLeft = side + picture + 16, bandHeight = 56,
    buttonHeight = 32, ruleHeight = 2;

static COLORREF Mix(COLORREF a, COLORREF b, int share)
{
    auto part = [&](int shift) { return static_cast<COLORREF>(((a >> shift & 255) * (255 - share) + (b >> shift & 255) * share) / 255) << shift; };
    return part(0) | part(8) | part(16);
}

static void Fill(HDC dc, const RECT& r, COLORREF color)
{
    SetDCBrushColor(dc, color);
    FillRect(dc, &r, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
}

// A box with round corners that are smooth: each point is mixed from what lies outside and inside, by how much it has of each.
static void Rounded(HDC dc, const RECT& r, int radius, COLORREF outside, COLORREF inside)
{
    Fill(dc, r, inside);
    const int n = plain ? 0 : std::min<int>(radius, std::min(r.right - r.left, r.bottom - r.top) / 2);
    for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++) {
            const double dx = n - x - 0.5, dy = n - y - 0.5;
            const double in = std::clamp(n - std::sqrt(dx * dx + dy * dy) + 0.5, 0.0, 1.0);
            if (in >= 1) break;
            const COLORREF point = Mix(outside, inside, static_cast<int>(in * 255 + 0.5));
            for (int corner = 0; corner < 4; corner++)
                SetPixelV(dc, corner & 1 ? r.right - 1 - x : r.left + x, corner & 2 ? r.bottom - 1 - y : r.top + y, point);
        }
}

// Drawn aside and brought on screen in one go.
template <class Paint> static void AtOnce(HDC dc, const RECT& r, Paint paint)
{
    HDC aside = CreateCompatibleDC(dc);
    HBITMAP made = aside ? CreateCompatibleBitmap(dc, r.right, r.bottom) : nullptr;
    if (made) {
        auto old = SelectObject(aside, made);
        paint(aside);
        BitBlt(dc, 0, 0, r.right, r.bottom, aside, 0, 0, SRCCOPY);
        SelectObject(aside, old);
        DeleteObject(made);
    }
    else paint(dc);
    if (aside) DeleteDC(aside);
}

static void Write(HDC dc, const wchar_t* text, RECT r, HFONT font, COLORREF color, UINT how)
{
    auto old = SelectObject(dc, font);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, color);
    DrawTextW(dc, text, -1, &r, how | DT_NOPREFIX);   // (a window that is the other way round reads its texts from right to left by itself)
    SelectObject(dc, old);
}

static SIZE Measure(const wchar_t* text, HFONT font, int within)
{
    RECT r{ 0, 0, within, 0 };
    HDC dc = GetDC(window);
    auto old = SelectObject(dc, font);
    DrawTextW(dc, text, -1, &r, DT_CALCRECT | DT_NOPREFIX | (within ? DT_WORDBREAK : DT_SINGLELINE));
    SelectObject(dc, old);
    ReleaseDC(window, dc);
    return { r.right, r.bottom };
}

static void Fonts()
{
    if (textFont) DeleteObject(textFont);
    if (nameFont) DeleteObject(nameFont);
    HDC dc = GetDC(nullptr);
    const int screen = GetDeviceCaps(dc, LOGPIXELSY);
    ReleaseDC(nullptr, dc);
    NONCLIENTMETRICSW metrics{};
    metrics.cbSize = sizeof(metrics);
    SystemParametersInfoW(SPI_GETNONCLIENTMETRICS, sizeof(metrics), &metrics, 0);
    LOGFONTW font = metrics.lfMessageFont;
    font.lfHeight = MulDiv(font.lfHeight, dpi, screen);
#ifdef STARTER_TESTS
    if (testTextSize) font.lfHeight = MulDiv(font.lfHeight, testTextSize, 100);
#endif
    textFont = CreateFontIndirectW(&font);
    font.lfHeight = MulDiv(font.lfHeight, 17, 12);
    font.lfWeight = FW_SEMIBOLD;
    nameFont = CreateFontIndirectW(&font);
}

static const wchar_t* TextOf(int id, wchar_t (&text)[400])
{
    GetWindowTextW(At(id), text, ARRAYSIZE(text));
    return text;
}

// The text with {0} and {1} filled in. In a text from right to left, a mark on both sides of each keeps "3.1 MB" and "C:"
// in their own order.
static void Put(const wchar_t* text, const wchar_t* first, const wchar_t* second, wchar_t (&made)[400])
{
    size_t length = 0;
    const auto add = [&](const wchar_t* some, size_t count) {
        for (; count && *some && length < ARRAYSIZE(made) - 1; count--) made[length++] = *some++;
    };
    for (const wchar_t* c = text; *c; c++) {
        const wchar_t* in = !std::wcsncmp(c, L"{0}", 3) ? first : !std::wcsncmp(c, L"{1}", 3) ? second : nullptr;
        if (!in) { add(c, 1); continue; }
        if (fromRight) add(L"\x200E", 1);
        add(in, 32);
        if (fromRight) add(L"\x200E", 1);
        c += 2;
    }
    made[length] = 0;
}

// Everything in its place, for what the window says now. It keeps its middle when its size changes, and is as wide as its
// buttons and its longest word need: with Windows' larger text that can be more than usual.
static void Arrange()
{
    later = IsIconic(window) != FALSE;   // (minimized, it has no size to go by)
    if (later) return;
    wchar_t text[400];
    const SIZE name = Measure(TextOf(Name, text), nameFont, 0);
    const int sides = Scale(textLeft) + Scale(side), buttonTall = std::max<int>(Scale(buttonHeight), Measure(L"X", textFont, 0).cy + Scale(12));
    bandNow = buttonTall + Scale(bandHeight - buttonHeight);
    int across[2]{}, all = 2 * Scale(side) - Scale(8);
    for (int id : { Main, Other }) if (id == Main ? mainDoes : otherDoes) {
        across[id - Main] = std::max<int>(Scale(92), Measure(TextOf(id, text), textFont, 0).cx + 2 * Scale(18));
        all += across[id - Main] + Scale(8);
    }
    int wide = std::max<int>({ Scale(width), all, sides + static_cast<int>(name.cx) });
    TextOf(Status, text);
    wide = std::max<int>(wide, sides + Measure(text, textFont, wide - sides).cx);
    if (!failed) {
        // (what it counts stays on one line, however large the numbers get)
        wchar_t counted[400];
        Put(words[DownloadingWord], L"888.8 MB", L"888.8 MB", counted);
        wide = std::max<int>(wide, sides + Measure(counted, textFont, 0).cx);
    }
    const int statusHeight = Measure(text, textFont, wide - sides).cy;
    const int nameTop = Scale(side) - Scale(4), statusTop = nameTop + name.cy + Scale(5) - Scale(2);
    int bottom = statusTop + statusHeight;
    if (!failed) bottom += Scale(12) + Scale(8);
    const int body = std::max(bottom, Scale(side + picture)) + Scale(side), high = body + bandNow;
    RECT now, frame;
    GetWindowRect(window, &now);
    GetClientRect(window, &frame);
    if (wide != frame.right || high != frame.bottom) {
        const int moreWide = wide - frame.right, moreHigh = high - frame.bottom;
        SetWindowPos(window, nullptr, now.left - moreWide / 2, now.top - moreHigh / 2, now.right - now.left + moreWide, now.bottom - now.top + moreHigh,
            SWP_NOZORDER | SWP_NOACTIVATE);
    }
    SetWindowPos(At(Name), nullptr, Scale(textLeft), nameTop, wide - sides, name.cy, SWP_NOZORDER | SWP_NOACTIVATE);
    SetWindowPos(At(Status), nullptr, Scale(textLeft), statusTop, wide - sides, statusHeight, SWP_NOZORDER | SWP_NOACTIVATE);
    SetWindowPos(At(Bar), nullptr, Scale(textLeft), statusTop + statusHeight + Scale(12), wide - sides, Scale(8), SWP_NOZORDER | SWP_NOACTIVATE);
    int right = wide - Scale(side);
    for (int id : { Other, Main }) if (across[id - Main]) {
        right -= across[id - Main];
        SetWindowPos(At(id), nullptr, right, body + (bandNow + Scale(ruleHeight) - buttonTall) / 2, across[id - Main], buttonTall, SWP_NOZORDER | SWP_NOACTIVATE);
        right -= Scale(8);
    }
    InvalidateRect(window, nullptr, TRUE);
}

static const wchar_t* WordOf(int does)
{
    return words[does == Stop ? CancelWord : does == Again ? AgainWord : does == Page ? PageWord : CloseWord];
}

static void Buttons(int main, int other)
{
    mainDoes = main;
    otherDoes = other;
    for (int id : { Main, Other }) {
        const int does = id == Main ? main : other;
        if (does) SetWindowTextW(At(id), WordOf(does));
        ShowWindow(At(id), does ? SW_SHOWNA : SW_HIDE);
    }
    if ((main || other) && GetActiveWindow() == window) SetFocus(At(main ? Main : Other));
}

static void Say(const wchar_t* text)
{
    wchar_t now[400];
    if (std::wcscmp(TextOf(Status, now), text)) SetWindowTextW(At(Status), text);
}

static void Megabytes(LONG64 bytes, wchar_t (&text)[32])
{
    wchar_t point[8] = L".";
    GetLocaleInfoW(LOCALE_USER_DEFAULT, LOCALE_SDECIMAL, point, ARRAYSIZE(point));
    const int tenths = static_cast<int>((bytes * 10 + (1 << 19)) >> 20);
    swprintf_s(text, L"%d%s%d MB", tenths / 10, point, tenths % 10);
}

static void Count()
{
    const LONG64 all = whole, now = got;
    if (all <= 0) return;
    wchar_t first[32], second[32], text[400];
    Megabytes(now, first);
    Megabytes(all, second);
    Put(words[DownloadingWord], first, second, text);
    Say(text);
    SendMessageW(At(Bar), PBM_SETPOS, static_cast<WPARAM>(now * 1000 / all), 0);
}

static void Begin()
{
    if (worker) CloseHandle(worker);
    got = whole = 0;
    failed = false;
    Say(words[StartingWord]);
    SendMessageW(At(Bar), PBM_SETPOS, 0, 0);
    ShowWindow(At(Bar), SW_SHOWNA);
    Buttons(None, Stop);
    Arrange();
    SetTimer(window, countTimer, 100, nullptr);
    worker = reinterpret_cast<HANDLE>(_beginthreadex(nullptr, 0, Fetch, nullptr, 0, nullptr));
    if (!worker) PostMessageW(window, fetchedMessage, static_cast<WPARAM>(Outcome::Failed), 0);
}

static void Failure(Outcome outcome)
{
    failed = true;
    wchar_t text[400], drive[3] = L"C:";
    if (GetTempPathW(ARRAYSIZE(text), text) && text[1] == L':') *drive = text[0];
    Put(words[outcome == Outcome::Stopped ? StoppedWord : outcome == Outcome::Refused ? RefusedWord : outcome == Outcome::Full ? FullWord : FailedWord],
        drive, L"", text);
    Say(text);
    ShowWindow(At(Bar), SW_HIDE);
    if (outcome == Outcome::Stopped) Buttons(Again, Page);
    else if (outcome == Outcome::Full) Buttons(Again, Close);
    else Buttons(Page, Close);
    Arrange();
    ShowWindow(window, SW_SHOWNA);
    NotifyWinEvent(EVENT_SYSTEM_ALERT, At(Status), OBJID_CLIENT, CHILDID_SELF);
}

static unsigned __stdcall Await(void*)
{
    WaitForSingleObject(installer, INFINITE);
    PostMessageW(window, endedMessage, 0, 0);
    return 0;
}

static void Start()
{
    SendMessageW(At(Bar), PBM_SETPOS, 1000, 0);
    Say(words[StartingWord]);
    EnableWindow(At(Other), FALSE);
#ifdef STARTER_TESTS
    if (testDoNotStart) {
        Report("would start");
        SetTimer(window, endTimer, 1000, nullptr);
        return;
    }
#endif
    SHELLEXECUTEINFOW info{};
    info.cbSize = sizeof(info);
    info.fMask = SEE_MASK_NOCLOSEPROCESS | SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI;
    info.hwnd = window;
    info.lpFile = file;
    info.lpDirectory = folder;
    info.nShow = SW_SHOWNORMAL;
    const bool started = ShellExecuteExW(&info) != FALSE;
    const DWORD error = started ? 0 : GetLastError();
#ifdef STARTER_TESTS
    Report(started ? "started" : "not started");
#endif
    if (!started) {
        EnableWindow(At(Other), TRUE);
        Remove();
        if (error == ERROR_CANCELLED) DestroyWindow(window);   // (asked by Windows, the person said no)
        else Failure(Outcome::Failed);
        return;
    }
    installer = info.hProcess;
    HANDLE waits = installer ? reinterpret_cast<HANDLE>(_beginthreadex(nullptr, 0, Await, nullptr, 0, nullptr)) : nullptr;
    if (!waits) { DestroyWindow(window); return; }
    CloseHandle(waits);
    // It goes as the installer's own window comes (WM_ACTIVATE). A slow PC takes a while for that, with its virus scanner.
    SetTimer(window, hideTimer, 15000, nullptr);
}

static void Do(int does)
{
    if (does == Again) Begin();
    else if (does == Page) {
        ShellExecuteW(window, L"open", *key || unreadable ? L"https://www.spacetide.app/download" : L"https://www.spacetide.app/get", nullptr, nullptr, SW_SHOWNORMAL);
        DestroyWindow(window);
    }
    else if (does == Stop || does == Close) SendMessageW(window, WM_CLOSE, 0, 0);
}

static LRESULT CALLBACK ButtonProc(HWND button, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    if (message == WM_MOUSEMOVE && hotButton != button) {
        hotButton = button;
        TRACKMOUSEEVENT leave{ sizeof(leave), TME_LEAVE, button, 0 };
        TrackMouseEvent(&leave);
        InvalidateRect(button, nullptr, FALSE);
    }
    else if (message == WM_MOUSELEAVE && hotButton == button) {
        hotButton = nullptr;
        InvalidateRect(button, nullptr, FALSE);
    }
    else if (message == WM_ERASEBKGND) return 1;
    return DefSubclassProc(button, message, w, l);
}

// Windows' own progress bar, for those who have it read to them, in the app's look.
static LRESULT CALLBACK BarProc(HWND bar, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    if (message == WM_ERASEBKGND) return 1;
    if (message == WM_PAINT || message == WM_PRINTCLIENT) {
        PAINTSTRUCT paint;
        HDC dc = message == WM_PAINT ? BeginPaint(bar, &paint) : reinterpret_cast<HDC>(w);
        RECT r;
        GetClientRect(bar, &r);
        AtOnce(dc, r, [&](HDC to) {
            if (plain) {
                // (the finished part shows against the window's color, with a line around the whole)
                const int line = std::max(1, Scale(1));
                RECT in = r;
                Fill(to, in, ink);
                InflateRect(&in, -line, -line);
                Fill(to, in, ground);
                in.right = in.left + MulDiv(in.right - in.left, static_cast<int>(SendMessageW(bar, PBM_GETPOS, 0, 0)), 1000);
                Fill(to, in, filled);
                return;
            }
            Rounded(to, r, r.bottom / 2, ground, track);
            RECT done = r;
            done.right = MulDiv(r.right, static_cast<int>(SendMessageW(bar, PBM_GETPOS, 0, 0)), 1000);
            if (done.right) {
                done.right = std::max(done.right, r.bottom);
                Rounded(to, done, r.bottom / 2, track, filled);
                // (its left end lies on the end of the track, which has the window behind it)
                for (int y = 0; y < r.bottom; y++) for (int x = 0; x < r.bottom / 2; x++) {
                    const double n = r.bottom / 2.0, dx = n - x - 0.5, dy = n - y - 0.5;
                    const double in = std::clamp(n - std::sqrt(dx * dx + dy * dy) + 0.5, 0.0, 1.0);
                    if (in < 1) SetPixelV(to, x, y, Mix(ground, filled, static_cast<int>(in * 255 + 0.5)));
                }
            }
        });
        if (message == WM_PAINT) EndPaint(bar, &paint);
        return 0;
    }
    return DefSubclassProc(bar, message, w, l);
}

static void DrawButton(const DRAWITEMSTRUCT& item)
{
    const bool primary = item.CtlID == Main, off = (item.itemState & ODS_DISABLED) != 0, pressed = (item.itemState & ODS_SELECTED) != 0;
    const bool keys = (item.itemState & (ODS_FOCUS | ODS_NOFOCUSRECT)) == ODS_FOCUS;
    COLORREF fill = primary ? mainFill : otherFill, tone = primary ? mainInk : ink;
    if (off) { fill = plain ? band : Mix(fill, band, 128); tone = plain ? GetSysColor(COLOR_GRAYTEXT) : Mix(tone, band, 128); }
    else if (pressed) fill = Mix(fill, ink, 48);
    else if (item.hwndItem == hotButton) fill = Mix(fill, ink, 26);
    AtOnce(item.hDC, item.rcItem, [&](HDC dc) {
        RECT r = item.rcItem;
        Rounded(dc, r, Scale(6), band, !plain ? fill : off ? tone : ink);
        if (plain) {
            InflateRect(&r, -std::max(1, Scale(1)), -std::max(1, Scale(1)));
            Fill(dc, r, fill);
        }
        if (keys) {
            InflateRect(&r, -Scale(2), -Scale(2));
            Rounded(dc, r, Scale(5), fill, primary ? mainInk : accent);
            InflateRect(&r, -std::max(1, Scale(1)), -std::max(1, Scale(1)));
            Rounded(dc, r, Scale(4), primary ? mainInk : accent, fill);
        }
        wchar_t text[400];
        GetWindowTextW(item.hwndItem, text, ARRAYSIZE(text));
        Write(dc, text, item.rcItem, textFont, tone, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    });
}

static void DrawWords(const DRAWITEMSTRUCT& item)
{
    AtOnce(item.hDC, item.rcItem, [&](HDC dc) {
        Fill(dc, item.rcItem, ground);
        wchar_t text[400];
        GetWindowTextW(item.hwndItem, text, ARRAYSIZE(text));
        if (item.CtlID == Name) Write(dc, text, item.rcItem, nameFont, ink, DT_SINGLELINE);
        else Write(dc, text, item.rcItem, textFont, softInk, DT_WORDBREAK);
    });
}

static void Paint(HDC dc)
{
    RECT r;
    GetClientRect(window, &r);
    AtOnce(dc, r, [&](HDC to) {
        Fill(to, r, ground);
        RECT foot{ 0, r.bottom - bandNow, r.right, r.bottom };
        Fill(to, foot, band);
        foot.bottom = foot.top + Scale(ruleHeight);
        Fill(to, foot, rule);
        // (the sign is the same way round in every language)
        const DWORD layout = GetLayout(to);
        if (layout != GDI_ERROR) SetLayout(to, layout | LAYOUT_BITMAPORIENTATIONPRESERVED);
        const int size = Scale(picture);
        if (auto icon = static_cast<HICON>(LoadImageW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(1), IMAGE_ICON, size, size, 0))) {
            DrawIconEx(to, Scale(side), Scale(side), icon, size, size, 0, nullptr, DI_NORMAL);
            DestroyIcon(icon);
        }
        if (layout != GDI_ERROR) SetLayout(to, layout);
    });
}

// A dark title bar, where Windows has one, in the window's own color.
static void Compose()
{
    HMODULE module = FromWindows("dwmapi.dll");
    using Set = HRESULT (WINAPI*)(HWND, DWORD, const void*, DWORD);
    auto set = module ? reinterpret_cast<Set>(reinterpret_cast<void*>(GetProcAddress(module, "DwmSetWindowAttribute"))) : nullptr;
    if (!set || plain) return;
    const DWORD dark = 1;
    if (FAILED(set(window, 20, &dark, sizeof(dark)))) set(window, 19, &dark, sizeof(dark));
    set(window, 35, &ground, sizeof(ground));
}

static LRESULT CALLBACK WindowProc(HWND hwnd, UINT message, WPARAM w, LPARAM l)
{
    switch (message) {
    case WM_CREATE: {
        window = hwnd;
        const auto instance = GetModuleHandleW(nullptr);
        struct { int id; const wchar_t* type; DWORD style; const wchar_t* text; } const all[] = {
            { Name, L"STATIC", SS_OWNERDRAW | WS_VISIBLE, Product() }, { Status, L"STATIC", SS_OWNERDRAW | WS_VISIBLE, L"" },
            { Bar, PROGRESS_CLASSW, WS_VISIBLE, L"" }, { Main, L"BUTTON", BS_OWNERDRAW | WS_TABSTOP, L"" },
            { Other, L"BUTTON", BS_OWNERDRAW | WS_TABSTOP, L"" } };
        for (const auto& one : all) {
            At(one.id) = CreateWindowExW(0, one.type, one.text, WS_CHILD | one.style, 0, 0, 10, 10, hwnd,
                reinterpret_cast<HMENU>(static_cast<INT_PTR>(one.id)), instance, nullptr);
            if (!At(one.id)) return -1;
        }
        SetWindowSubclass(At(Bar), BarProc, 1, 0);
        SetWindowSubclass(At(Main), ButtonProc, 1, 0);
        SetWindowSubclass(At(Other), ButtonProc, 1, 0);
        SendMessageW(At(Bar), PBM_SETRANGE32, 0, 1000);
        Fonts();
        // (the line around the button Enter presses shows once the keyboard is in use)
        SendMessageW(hwnd, WM_CHANGEUISTATE, MAKEWPARAM(UIS_INITIALIZE, 0), 0);
        return 0;
    }
    case WM_ERASEBKGND:
        Paint(reinterpret_cast<HDC>(w));   // (Windows asks for this while it shows the window: without it the window is white until it is drawn)
        return 1;
    case WM_PAINT: {
        PAINTSTRUCT paint;
        Paint(BeginPaint(hwnd, &paint));
        EndPaint(hwnd, &paint);
        return 0;
    }
    case WM_DRAWITEM: {
        const auto& item = *reinterpret_cast<DRAWITEMSTRUCT*>(l);
        if (item.CtlType == ODT_STATIC) DrawWords(item); else DrawButton(item);
        return TRUE;
    }
    case WM_SIZE:
        if (later && w != SIZE_MINIMIZED) Arrange();
        return 0;
    case WM_DPICHANGED: {
        dpi = LOWORD(w);
        const RECT& to = *reinterpret_cast<RECT*>(l);
        SetWindowPos(hwnd, nullptr, to.left, to.top, to.right - to.left, to.bottom - to.top, SWP_NOZORDER | SWP_NOACTIVATE);
        Fonts();
        Arrange();
        return 0;
    }
    case WM_TIMER:
#ifdef STARTER_TESTS
        if (TestTimer(w)) return 0;
#endif
        if (w == countTimer) Count();
        else { KillTimer(hwnd, w); ShowWindow(hwnd, SW_HIDE); }
        return 0;
    case WM_ACTIVATE:
        if (LOWORD(w) == WA_INACTIVE && installer) ShowWindow(hwnd, SW_HIDE);
        break;   // (the focus goes back to the button that had it: below)
    case WM_SETFOCUS:
        if (mainDoes || otherDoes) SetFocus(At(mainDoes ? Main : Other));
        return 0;
    case DM_GETDEFID: {
        const HWND focus = GetFocus();
        return MAKELRESULT(focus == At(Main) || focus == At(Other) ? GetDlgCtrlID(focus) : mainDoes ? Main : Other, DC_HASDEFID);
    }
    case WM_COMMAND:
        if (LOWORD(w) == IDCANCEL) SendMessageW(hwnd, WM_CLOSE, 0, 0);
        else if (HIWORD(w) == BN_CLICKED && LOWORD(w) == Main) Do(mainDoes);
        else if (HIWORD(w) == BN_CLICKED && LOWORD(w) == Other) Do(otherDoes);
        return 0;
    case fetchedMessage: {
        KillTimer(hwnd, countTimer);
        const auto outcome = static_cast<Outcome>(w);
        if (outcome == Outcome::Ready) Start();
        else if (outcome != Outcome::Cancelled) Failure(outcome);
#ifdef STARTER_TESTS
        TestFetched(outcome);
#endif
        return 0;
    }
    case endedMessage:
        DestroyWindow(hwnd);
        return 0;
    case WM_CLOSE:
        // (it stays, out of sight, until the installer is done with its file)
        if (installer) ShowWindow(hwnd, SW_HIDE);
        else DestroyWindow(hwnd);
        return 0;
    case WM_DESTROY:
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(hwnd, message, w, l);
}

// The first of the languages the person reads that there are texts in, or English.
static void ChooseLanguage()
{
    wchar_t mine[512] = L"";
    ULONG count = 0, size = ARRAYSIZE(mine);
    int chosen = 0;
#ifdef STARTER_TESTS
    if (*testLanguage) { lstrcpynW(mine, testLanguage, ARRAYSIZE(mine) - 1); mine[std::wcslen(mine) + 1] = 0; } else
#endif
    if (!GetUserPreferredUILanguages(MUI_LANGUAGE_NAME, &count, mine, &size)) *mine = 0;
    for (const wchar_t* one = mine; *one && !chosen; one += std::wcslen(one) + 1) {
        if (!_wcsnicmp(one, L"en", 2)) break;
        for (int i = 1; i < ARRAYSIZE(languages) && !chosen; i++)
            if (!_wcsnicmp(one, languages[i].name, 2) && (!one[2] || one[2] == L'-')) chosen = i;
    }
    words = languages[chosen].words;
    fromRight = !std::wcscmp(languages[chosen].name, L"ar") || !std::wcscmp(languages[chosen].name, L"fa") || !std::wcscmp(languages[chosen].name, L"ur");
}

int WINAPI wWinMain(_In_ HINSTANCE instance, _In_opt_ HINSTANCE, _In_ PWSTR, _In_ int)
{
    OnlyFromWindows();
    HeapSetInformation(nullptr, HeapEnableTerminationOnCorruption, nullptr, 0);
    wchar_t self[MAX_PATH + 1] = L"";
    GetModuleFileNameW(nullptr, self, MAX_PATH);
    GetLongPathNameW(self, self, ARRAYSIZE(self));   // (opened by its short name, SPACET~1.EXE, it still finds its key)
    ReadKey(self);
#ifdef STARTER_TESTS
    if (!ReadTestOptions()) return 2;
#endif
    ChooseLanguage();
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE))) return 1;
    INITCOMMONCONTROLSEX common{ sizeof(common), ICC_PROGRESS_CLASS | ICC_STANDARD_CLASSES };
    InitCommonControlsEx(&common);

    HIGHCONTRASTW contrast{};
    contrast.cbSize = sizeof(contrast);
    plain = SystemParametersInfoW(SPI_GETHIGHCONTRAST, sizeof(contrast), &contrast, 0) && (contrast.dwFlags & HCF_HIGHCONTRASTON);
#ifdef STARTER_TESTS
    plain = plain || testContrast;
#endif
    if (plain) {
        ground = band = GetSysColor(COLOR_WINDOW);
        rule = ink = softInk = accent = GetSysColor(COLOR_WINDOWTEXT);
        filled = mainFill = GetSysColor(COLOR_HIGHLIGHT);
        mainInk = GetSysColor(COLOR_HIGHLIGHTTEXT);
        otherFill = GetSysColor(COLOR_WINDOW);
    }

    WNDCLASSEXW type{};
    type.cbSize = sizeof(type);
    type.lpfnWndProc = WindowProc;
    type.hInstance = instance;
    type.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(1));
    type.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    type.lpszClassName = L"SpaceTideSetup";
    if (!RegisterClassExW(&type)) return 1;

    // In the middle of the screen the person is at.
    POINT mouse{};
    GetCursorPos(&mouse);
    MONITORINFO screen{};
    screen.cbSize = sizeof(screen);
    GetMonitorInfoW(MonitorFromPoint(mouse, MONITOR_DEFAULTTOPRIMARY), &screen);
    const RECT& work = screen.rcWork;
    DWORD more = fromRight ? WS_EX_LAYOUTRTL : 0;
#ifdef STARTER_TESTS
    more |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
#endif
    if (!CreateWindowExW(more, type.lpszClassName, Product(), WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_CLIPCHILDREN,
        (work.left + work.right - width) / 2, (work.top + work.bottom - 220) / 2, width, 220, nullptr, nullptr, instance, nullptr)) return 1;
    using DpiOf = UINT (WINAPI*)(HWND);
    if (auto of = reinterpret_cast<DpiOf>(reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"user32.dll"), "GetDpiForWindow")))) dpi = static_cast<int>(of(window));
    else {
        HDC dc = GetDC(window);
        dpi = GetDeviceCaps(dc, LOGPIXELSY);
        ReleaseDC(window, dc);
    }
#ifdef STARTER_TESTS
    if (testDpi) dpi = testDpi;
#endif
    Fonts();
    Compose();
    Begin();
#ifdef STARTER_TESTS
    SetWindowPos(window, nullptr, -20000, -20000, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    ShowWindow(window, SW_SHOWNA);
    RedrawWindow(window, nullptr, nullptr, RDW_UPDATENOW | RDW_ALLCHILDREN);
    TestBegins();
#else
    ShowWindow(window, SW_SHOWNORMAL);
    RedrawWindow(window, nullptr, nullptr, RDW_UPDATENOW | RDW_ALLCHILDREN);
    SetForegroundWindow(window);
#endif

    MSG message;
    while (GetMessageW(&message, nullptr, 0, 0) > 0)
        if (!IsDialogMessageW(window, &message)) {
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }
    stop = true;
    // (a server that does not answer is not waited for: what little there is of the file stays in the temporary folder)
    if (worker) WaitForSingleObject(worker, 2000);
    Remove();
    ExitProcess(0);
}
