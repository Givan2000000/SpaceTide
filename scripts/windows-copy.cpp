// Windows' own copy, the one File Explorer runs, without its progress window: a program for
// benchmark-copy.ps1 to time beside the others.
//
//     WindowsCopy.exe copy|move "*<list>" "<folder>"
//
// The list is a text file in UTF-8 with the full path of one file or folder on each line.
// Build it in x64 Developer PowerShell from the repository root. Keep both
// compiler outputs with the run, away from the files being measured.
//
//     $run = (New-Item -ItemType Directory -Path ("build\windows-copy-" + [guid]::NewGuid())).FullName
//     cl.exe /nologo /O2 /std:c++17 /W4 /WX /MT /utf-8 scripts\windows-copy.cpp "/Fo$run\windows-copy.obj" "/Fe$run\WindowsCopy.exe" /link /subsystem:windows ole32.lib shell32.lib
#define UNICODE
#define _UNICODE
#include <windows.h>
#include <shellapi.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <string>
#include <vector>

// Every line of the list. Empty when the file cannot be read.
static std::vector<std::wstring> Lines(const wchar_t* path)
{
    std::vector<std::wstring> lines;
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return lines;
    LARGE_INTEGER size{};
    std::string bytes;
    if (GetFileSizeEx(file, &size) && size.QuadPart > 0 && size.QuadPart < 1ll << 30) {
        bytes.resize(static_cast<size_t>(size.QuadPart));
        DWORD read = 0;
        if (!ReadFile(file, &bytes[0], static_cast<DWORD>(bytes.size()), &read, nullptr) || read != bytes.size()) bytes.clear();
    }
    CloseHandle(file);
    size_t at = bytes.compare(0, 3, "\xEF\xBB\xBF") == 0 ? 3 : 0;
    while (at < bytes.size()) {
        size_t end = bytes.find('\n', at);
        if (end == std::string::npos) end = bytes.size();
        size_t length = end - at;
        if (length && bytes[at + length - 1] == '\r') length--;
        if (length) {
            int count = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, &bytes[at], static_cast<int>(length), nullptr, 0);
            if (count <= 0) return {};
            std::wstring line(count, L'\0');
            MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, &bytes[at], static_cast<int>(length), &line[0], count);
            lines.push_back(line);
        }
        at = end + 1;
    }
    return lines;
}

// 0 when Windows copied or moved every item.
static int Transfer(bool move, const wchar_t* list, const wchar_t* target)
{
    std::vector<std::wstring> paths = Lines(list);
    if (paths.empty()) return 3;
    std::vector<PIDLIST_ABSOLUTE> ids;
    for (const std::wstring& path : paths) {
        PIDLIST_ABSOLUTE id = nullptr;
        if (FAILED(SHParseDisplayName(path.c_str(), nullptr, &id, 0, nullptr))) return 4;
        ids.push_back(id);
    }
    IShellItemArray* items = nullptr;
    IShellItem* folder = nullptr;
    IFileOperation* work = nullptr;
    if (FAILED(SHCreateShellItemArrayFromIDLists(static_cast<UINT>(ids.size()),
            const_cast<PCIDLIST_ABSOLUTE_ARRAY>(ids.data()), &items)) ||
        FAILED(SHCreateItemFromParsingName(target, nullptr, IID_PPV_ARGS(&folder))) ||
        FAILED(CoCreateInstance(CLSID_FileOperation, nullptr, CLSCTX_ALL, IID_PPV_ARGS(&work)))) return 5;
    // No window and no question: the folder is empty, and a window would only cost Windows time.
    if (FAILED(work->SetOperationFlags(FOF_NO_UI)) ||
        FAILED(move ? work->MoveItems(items, folder) : work->CopyItems(items, folder))) return 6;
    BOOL stopped = FALSE;
    if (FAILED(work->PerformOperations()) || FAILED(work->GetAnyOperationsAborted(&stopped)) || stopped) return 1;
    return 0;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int)
{
    int count = 0;
    PWSTR* word = CommandLineToArgvW(GetCommandLineW(), &count);
    if (!word || count != 4 || word[2][0] != L'*') return 2;
    bool move = lstrcmpiW(word[1], L"move") == 0;
    if (!move && lstrcmpiW(word[1], L"copy") != 0) return 2;
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE))) return 2;
    // The copy is over when Windows returns. What File Explorer would keep loaded is not unloaded here either.
    ExitProcess(static_cast<UINT>(Transfer(move, word[2] + 1, word[3])));
}
