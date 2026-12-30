// The copy test.mjs runs (build.ps1 -Tests): it asks a server on this PC, stays off the screen, writes down what it did
// and can save a picture of its window. None of this is in the file that is handed out.
#include <cstdio>

static INTERNET_PORT testPort;
static wchar_t testLanguage[16], testReport[MAX_PATH], testPicture[MAX_PATH];
static int testDpi, testPictureAfter, testPress, testCancelAfter, testTextSize, testOutcome = -1;
static bool testAnySigner, testDoNotStart, testContrast, testMinimized;

static bool ReadTestOptions()
{
    int count = 0;
    wchar_t** all = CommandLineToArgvW(GetCommandLineW(), &count);
    for (int i = 1; all && i < count; i++) {
        const wchar_t* next = i + 1 < count ? all[i + 1] : L"";
        if (!std::wcscmp(all[i], L"--any-signer")) testAnySigner = true;
        else if (!std::wcscmp(all[i], L"--do-not-start")) testDoNotStart = true;
        else if (!std::wcscmp(all[i], L"--contrast")) testContrast = true;                                   // as in high contrast, with this PC's colors
        else if (!std::wcscmp(all[i], L"--minimized")) testMinimized = true;                                 // until the picture is taken
        else if (!std::wcscmp(all[i], L"--text-size")) testTextSize = _wtoi(next), i++;                      // as Windows' setting for it, in percent
        else if (!std::wcscmp(all[i], L"--port")) testPort = static_cast<INTERNET_PORT>(_wtoi(next)), i++;
        else if (!std::wcscmp(all[i], L"--dpi")) testDpi = _wtoi(next), i++;
        else if (!std::wcscmp(all[i], L"--picture-after")) testPictureAfter = _wtoi(next), i++;
        else if (!std::wcscmp(all[i], L"--press")) testPress = _wtoi(next), i++;             // the first button, after each of so many failures
        else if (!std::wcscmp(all[i], L"--outcome")) testOutcome = _wtoi(next), i++;         // as if the download had ended so (an Outcome)
        else if (!std::wcscmp(all[i], L"--cancel-after")) testCancelAfter = _wtoi(next), i++;
        else if (!std::wcscmp(all[i], L"--language")) lstrcpynW(testLanguage, next, ARRAYSIZE(testLanguage)), i++;
        else if (!std::wcscmp(all[i], L"--report")) lstrcpynW(testReport, next, ARRAYSIZE(testReport)), i++;
        else if (!std::wcscmp(all[i], L"--picture")) lstrcpynW(testPicture, next, ARRAYSIZE(testPicture)), i++;
        else return false;
    }
    LocalFree(all);
    return testPort != 0;
}

static void Report(const char* what)
{
    if (!*testReport) return;
    HANDLE out = CreateFileW(testReport, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, 0, nullptr);
    if (out == INVALID_HANDLE_VALUE) return;
    char line[1200];
    wchar_t status[400] = L"";
    GetWindowTextW(controls[101], status, ARRAYSIZE(status));
    char path_[800] = "", said[1600] = "";
    WideCharToMultiByte(CP_UTF8, 0, file, -1, path_, sizeof(path_), nullptr, nullptr);
    WideCharToMultiByte(CP_UTF8, 0, status, -1, said, sizeof(said), nullptr, nullptr);
    DWORD length = static_cast<DWORD>(sprintf_s(line, "%s\t%s\t%.300s\r\n", what, path_, said)), written;
    WriteFile(out, line, length, &written, nullptr);
    CloseHandle(out);
}

static void SavePicture()
{
    RECT r;
    GetWindowRect(window, &r);
    const int wide = r.right - r.left, high = r.bottom - r.top;
    HDC screen = GetDC(nullptr), dc = CreateCompatibleDC(screen);
    BITMAPINFO info{};
    info.bmiHeader = { sizeof(info.bmiHeader), wide, -high, 1, 32, BI_RGB, 0, 0, 0, 0, 0 };
    void* points = nullptr;
    HBITMAP made = CreateDIBSection(dc, &info, DIB_RGB_COLORS, &points, nullptr, 0);
    if (made) {
        auto old = SelectObject(dc, made);
        PrintWindow(window, dc, 2);   // PW_RENDERFULLCONTENT: with its title bar
        GdiFlush();
        const DWORD bytes = static_cast<DWORD>(wide * high * 4);
        BITMAPFILEHEADER head{ 0x4D42, static_cast<DWORD>(sizeof(head) + sizeof(info.bmiHeader)) + bytes, 0, 0, sizeof(head) + sizeof(info.bmiHeader) };
        HANDLE out = CreateFileW(testPicture, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
        DWORD written;
        if (out != INVALID_HANDLE_VALUE) {
            WriteFile(out, &head, sizeof(head), &written, nullptr);
            WriteFile(out, &info.bmiHeader, sizeof(info.bmiHeader), &written, nullptr);
            WriteFile(out, points, bytes, &written, nullptr);
            CloseHandle(out);
        }
        SelectObject(dc, old);
        DeleteObject(made);
    }
    DeleteDC(dc);
    ReleaseDC(nullptr, screen);
}

constexpr UINT_PTR pictureTimer = 10, pressTimer = 11, cancelTimer = 12, endTimer = 13;

static void TestBegins()
{
    if (testMinimized) ShowWindow(window, SW_SHOWMINNOACTIVE);
    if (testPictureAfter) SetTimer(window, pictureTimer, static_cast<UINT>(testPictureAfter), nullptr);
    if (testCancelAfter) SetTimer(window, cancelTimer, static_cast<UINT>(testCancelAfter), nullptr);
}

static void TestFetched(Outcome outcome)
{
    static const char* const names[] = { "ready", "stopped", "failed", "refused", "full", "cancelled" };
    Report(names[static_cast<int>(outcome)]);
    if (outcome == Outcome::Ready) return;
    if (testPress) { testPress--; SetTimer(window, pressTimer, 100, nullptr); }
    else SetTimer(window, *testPicture ? pictureTimer : endTimer, 300, nullptr);
}

static bool TestTimer(UINT_PTR timer)
{
    if (timer < pictureTimer) return false;
    KillTimer(window, timer);
    if (timer == pictureTimer && testMinimized) {
        // (Windows has the picture of a window that comes back only after a moment)
        testMinimized = false;
        ShowWindow(window, SW_SHOWNOACTIVATE);
        SetTimer(window, pictureTimer, 500, nullptr);
    }
    else if (timer == pressTimer) SendMessageW(window, WM_COMMAND, 103, reinterpret_cast<LPARAM>(controls[103]));   // (BM_CLICK needs a window in front)
    else if (timer == cancelTimer) SendMessageW(window, WM_COMMAND, 104, reinterpret_cast<LPARAM>(controls[104]));
    else {
        if (timer == pictureTimer) SavePicture();
        DestroyWindow(window);
    }
    return true;
}
