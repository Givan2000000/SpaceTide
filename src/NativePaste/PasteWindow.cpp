// Native controls only. Path policy, exclusions, copying, verification and removal live in the shared engine.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <commctrl.h>
#include <shlobj.h>
#include <cwchar>
#include <shobjidl.h>
#include <memory>
#include <new>
#include <cstring>
#include <algorithm>
#include <atomic>
#include <cmath>

using Dispatch = int (*)(int, int, const wchar_t*);
// SkipRow: the file of a row of the list of files (or -1: the one being copied) is skipped. FilesShown: that list is shown or put away.
enum Event { Init, Start, Stop, Pause, Tick, Completed, Changed, Closed, KeepOpen, Soon, DarkTheme, DetailsChanged, StartNow, VerifyAfter, PasteInFront,
             SkipRow, FilesShown,
             // A colour of SpaceTide's own look (flags: a LookPart, and 256 for its dark look), or -1: the window's own.
             Look,
             // Verify, on a copy that is done and was not checked (Recheck): its copies are checked now, in this window.
             CheckNow,
             // The window's words are read from right to left.
             FromRight,
             // Auto verify: kept for every copy from now on.
             AutoVerify };
// The colours a look is sent in (Settings.Transfer.cs: AppLook).
enum LookPart { LookBg, LookPanel, LookCard, LookCardHover, LookElevated, LookBorder, LookLine, LookText, LookText2, LookMuted,
                LookAccent, LookAccentHover, LookPrimaryA, LookPrimaryB, LookPrimaryInk, LookButtonFill, LookButtonInk,
                LookButtonBack, LookButtonLine, LookFieldLine, LookTrack, LookWarning, LookDanger, LookDangerText, LookSuccess,
                LookSelection, LookOnPick, LookOnPickSoft, LookBar, LookWell,
                LookShape,   // no color: the shape of its buttons (a Plate) and its largest corner
                LookSection,
                LookParts };
enum Control { Title, Go, Cancel, Hold, Label, Target, Browse, Verify, Fast, Skip, Heading, Source,
               ErrorText, Count, Speed, Estimate, Report, Warning, Picker, Bar, Percent, Keep, FastQuestion, Details, Destination, JobName, JobTarget, After,
               FileRows = After + 2, // After + 1 is the separate list of transfer jobs.
               // While it copies: Show activity (and Hide activity), the graph of its speed, the button that skips a file, and
               // (text only) the words for what became of a file (FileList). From 32, the numbers the program sends
               // their texts to (30 and 31 were the words of a finished transfer's button, now always OK).
               Files = 32, Graph, SkipFile, States,
               // (text only) the question of the window's X while transfers are under way, its words one a tab
               Closing,
               // (text only) the word of Verify, offered once a copy that was not checked is done; empty while it is not
               Recheck,
               // How long it has taken, beside the program's sign for that.
               Clock,
               // Under the list of transfers: Pause all (or Resume all), and Clear finished.
               AllHold, AllClear,
               // (text only) the words of that list, one a tab: {0} running, {0} paused, {0} waiting, {0} done, Pause all, Resume all, Clear finished
               Queue,
               // Auto verify: every copy is checked once it is done, this one and the next ones (After: this one only).
               Auto, Controls };
constexpr UINT doneMessage = WM_APP + 1;
constexpr UINT readyMessage = WM_APP + 2;
constexpr UINT askMessage = WM_APP + 3;
constexpr UINT focusMessage = WM_APP + 6;   // (4 and 5 are the list of transfers')
// To each window of the list of transfers, from the one whose X was pressed: it stops as its own Stop stops it, and goes.
constexpr UINT closeAll = WM_APP + 10;
// To each window of the list of transfers, from the one whose Auto verify was clicked: on (w) or off.
constexpr UINT autoMessage = WM_APP + 11;
// The button of that question that stops them all.
constexpr int stopAllButton = 0x7001;
#ifdef PASTE_TESTS
constexpr UINT reportPicture = WM_APP + 7;
// (the tip of a row in the list of transfers, shown for a test, and its picture)
constexpr UINT listPicture = WM_APP + 8;
#endif
static Dispatch dispatch;
static HWND window, controls[Controls];
// largeFont: how far a transfer is. bold: a heading. smallFont: the speeds and times of the graph's scale.
static HFONT normal, bold, largeFont, mediumFont, smallFont;
// The height of a line of text, and how far down in one its letters stand, in each of the fonts a line mixes.
static int lineHeight, normalRise, boldRise, largeRise;
static int phase, testing, windowDpi;
static int Scale(int px) { return MulDiv(px, windowDpi, 96); }
// The window's own part (the list of transfers comes beside it), the room at its sides, and the band of buttons at its foot.
// (clockSign: from the sign for time to the time. The band and the line with the count and the time begin with the hard line
// between two sections, ruleHeight.)
constexpr int clockSign = 19, panelWidth = 550, margin = 20, textWidth = panelWidth - 2 * margin, ruleHeight = 2, bandHeight = 54, footHeight = 30;
// expanded: the report's details are shown. filesShown: the list of files is, while it copies.
static bool moving, initializing, expanded, filesShown;
constexpr int pickerHeight = 394, progressHeight = 228;
// The window stays when the copy is done, with its report, also after a copy that did all it was asked.
// offerFast: Fast copy is offered (4096) only to those who chose in Settings to wait for the drive; every other copy
// finishes early already.
static bool keepOpen, verifyDefault, offerFast;
// Auto verify, and whether it was that which chose to check this copy: only then does turning it off leave the check out.
static bool autoVerify, autoChose;
// A control could not be made. At the start that ends the window; later its text is told another way.
static bool incomplete;
// A paste that began with the click: the window opens beside the running copy and starts at its progress.
static bool started;
// Its words are read from right to left, and Windows mirrors it (WS_EX_LAYOUTRTL): places, sizes and the mouse count from
// its right edge, and "left" in this program means where a line begins.
static bool fromRight;
// The copy can finish before the window exists. Whichever of the two comes last posts the message.
static std::atomic<bool> completed;
static std::atomic<HWND> listening;
static HANDLE dialogThread, openNow, listens;
static int dialogResult;
using Text = std::unique_ptr<wchar_t[]>;
static Text pickerTitle;
// The text of a control that does not exist yet. A control is made when it is first shown.
static Text waiting[Controls];

using AddPath = int (*)(const wchar_t*, int);

#ifdef PASTE_TESTS
// Stage times for the developer launcher, in a section it creates. Off unless the
// command line asks for a trace, so paired timings run without it.
struct Marks { volatile LONG64 t[64]; };
static LONG64 Timestamp() noexcept
{
    FILETIME now;
    GetSystemTimePreciseAsFileTime(&now);
    return (static_cast<LONG64>(now.dwHighDateTime) << 32) | now.dwLowDateTime;
}

// Only the startup thread sets this up. Keep the view until process exit.
static Marks* OpenMarks() noexcept
{
    const auto entry = Timestamp();
    if (!std::wcsstr(GetCommandLineW(), L"--paste-trace")) return nullptr;
    HANDLE section = OpenFileMappingW(FILE_MAP_WRITE, FALSE, L"Local\\SpaceTidePasteMarks");
    if (!section) return nullptr;
    auto* view = static_cast<Marks*>(MapViewOfFile(section, FILE_MAP_WRITE, 0, 0, sizeof(Marks)));
    CloseHandle(section);
    if (view) InterlockedExchange64(&view->t[0], entry);
    return view;
}
static Marks* const marks = OpenMarks();

extern "C" void PasteMark(int id) noexcept
{
    if (!marks || id <= 0 || id >= 64) return;
    // A worker can be preempted between reading the clock and updating a
    // shared stage. Keep the earliest timestamp, or the latest for 32 and up.
    const auto now = Timestamp();
    auto* slot = &marks->t[id];
    auto seen = InterlockedCompareExchange64(slot, now, 0);
    while (seen && (id < 32 ? now < seen : now > seen)) {
        const auto previous = InterlockedCompareExchange64(slot, now, seen);
        if (previous == seen) break;
        seen = previous;
    }
}

// When the controls' library is asked for and when it is there (marks 21 and 22). With ST_DELAY
// naming a file, also what asked for it.
#include <delayimp.h>
static FARPROC WINAPI LateLibrary(unsigned note, PDelayLoadInfo info)
{
    if (note == dliNotePreLoadLibrary) PasteMark(21);
    if (note == dliNoteEndProcessing) PasteMark(22);
    if (note == dliNotePreLoadLibrary || note == dliNotePreGetProcAddress) {
        wchar_t path[MAX_PATH];
        if (GetEnvironmentVariableW(L"ST_DELAY", path, MAX_PATH)) {
            HANDLE h = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, 0, nullptr);
            if (h != INVALID_HANDLE_VALUE) {
                char line[300];
                int n = _snprintf_s(line, _TRUNCATE, "%lu %s %s %s\r\n", GetCurrentThreadId(), note == dliNotePreLoadLibrary ? "load" : "proc", info->szDll,
                    note == dliNotePreGetProcAddress && info->dlp.fImportByName ? info->dlp.szProcName : "");
                DWORD done;
                if (n > 0) WriteFile(h, line, n, &done, nullptr);
                CloseHandle(h);
            }
        }
    }
    return nullptr;
}
extern "C" const PfnDliHook __pfnDliNotifyHook2 = LateLibrary;
#else
#define PasteMark(id)
#endif

// CF_HDROP holds a DROPFILES header and a double-null-terminated list. Walk it
// once, with explicit bounds even for the final path. No callback starts work.
extern "C" int PasteDrop(const void* memory, size_t size, AddPath add) noexcept
{
    if (!memory || size < sizeof(DROPFILES)) return 0;
    DROPFILES header{};
    std::memcpy(&header, memory, sizeof header);
    if (header.pFiles < sizeof header || header.pFiles >= size) return 0;
    const auto* start = static_cast<const char*>(memory) + header.pFiles;
    size_t left = size - header.pFiles;
    // Reject a second name list hidden after an early end marker. Allow zero padding.
    const auto finished = [&](const void* tail) {
        return std::all_of(static_cast<const char*>(tail), static_cast<const char*>(memory) + size,
            [](char c) { return c == 0; });
    };
    constexpr int limit = 32767;
    if (header.fWide) {
        if (header.pFiles % alignof(wchar_t)) return 0;
        const auto* path = reinterpret_cast<const wchar_t*>(start);
        left /= sizeof(wchar_t);
        while (left && *path) {
            const auto* end = std::wmemchr(path, 0, std::min<size_t>(left, limit + 1));
            if (!end || !add(path, static_cast<int>(end - path))) return 0;
            left -= end - path + 1;
            path = end + 1;
            if (left && !*path) return finished(path) ? 1 : 0;
        }
        return 0;
    }

    // Older producers supply ANSI names. Invalid input must never
    // silently change a character in a path to be moved.
    const int capacity = static_cast<int>(std::min<size_t>(left, limit));
    Text wide(new (std::nothrow) wchar_t[capacity]);
    if (!wide) return -1;
    const char* path = start;
    while (left && *path) {
        const auto* end = static_cast<const char*>(std::memchr(path, 0, left));
        if (!end || end - path > INT_MAX) return 0;
        int bytes = static_cast<int>(end - path);
        int length = MultiByteToWideChar(CP_ACP, MB_ERR_INVALID_CHARS, path,
            bytes, wide.get(), capacity);
        if (!length || !add(wide.get(), length)) return 0;
        left -= end - path + 1;
        path = end + 1;
        if (left && !*path) return finished(path) ? 1 : 0;
    }
    return 0;
}

// Read the file drop and its effect under one OpenClipboard. Only the exact MOVE value is a cut.
extern "C" int PasteClipboard(AddPath add) noexcept
{
    // Match the desktop reader's bounded wait for clipboard history and sync clients.
    for (int attempt = 0; !OpenClipboard(nullptr); ++attempt) {
        if (attempt == 10) return -1;
        Sleep(20);
    }
    struct Close { ~Close() { CloseClipboard(); } } close;
    HGLOBAL files = GetClipboardData(CF_HDROP);
    if (!files) return 0;
    const void* data = GlobalLock(files);
    if (!data) return -1;
    int result = PasteDrop(data, GlobalSize(files), add);
    GlobalUnlock(files);
    if (result != 1) return result;

    UINT effect = RegisterClipboardFormatW(L"Preferred DropEffect");
    HGLOBAL value = effect ? GetClipboardData(effect) : nullptr;
    if (value && GlobalSize(value) >= sizeof(DWORD)) {
        const auto* action = static_cast<const DWORD*>(GlobalLock(value));
        if (action) {
            bool move = *action == DROPEFFECT_MOVE;
            GlobalUnlock(value);
            if (move) return 2;
        }
    }
    return 1;
}

// Which of the picked items are folders, from File Explorer's own list of them on the clipboard ("Shell IDList
// Array"), handed to count as it is: nothing is read from the drive. -1 when there is no such list.
extern "C" int PasteKinds(int (*count)(const BYTE*, size_t, int), int items) noexcept
{
    UINT format = RegisterClipboardFormatW(L"Shell IDList Array");
    if (!format) return -1;
    for (int attempt = 0; !OpenClipboard(nullptr); ++attempt) {
        if (attempt == 10) return -1;
        Sleep(20);
    }
    struct Close { ~Close() { CloseClipboard(); } } close;
    HGLOBAL list = GetClipboardData(format);
    const auto* data = list ? static_cast<const BYTE*>(GlobalLock(list)) : nullptr;
    if (!data) return -1;
    int folders = count(data, GlobalSize(list), items);
    GlobalUnlock(list);
    return folders;
}


// Created on the dialog thread only. A quick, silent paste never loads theme libraries.
// The colors are those the desktop program starts with (Theme.cs: "Calm" and "Mist"), or, in Same as SpaceTide, those of
// the look it shows (Settings.Transfer.cs: AppLook), so that a transfer's window and the program it belongs to are one
// thing to the eye.
static HBRUSH background, input;
static COLORREF ink, softInk, muted, accent, warning, surface, field, primaryFill, primaryInk, edge;
// What the graph stands on, the band of buttons at the foot, a tip, a line between two parts, the line around a box to
// type in, the rest of a progress bar, a veil for what the mouse is over, and the tick on a filled check box.
static COLORREF groundFill, bandFill, raisedFill, partLine, fieldLine, trackFill, veil, tickInk;
// The hard line where one section of the window ends and the next begins.
static COLORREF sectionLine;
// What is chosen in a list: its ground, its letters and the quieter ones.
static COLORREF pickFill, onPick, onPickSoft;
// Buttons (but the main one), and their edge: none where it is the same.
static COLORREF buttonFill, buttonLine;
// The ends of what is done on the bar (the app's AccentGradientH, left to right), and the crumb its chomper bites.
static COLORREF barFrom, barTo, crumbFill;
// The green of what went well: a transfer done as asked, and a file whose copy was checked.
static COLORREF success, successFill;
// The shapes a look has for its buttons (Theme.cs: ButtonShape), this look's, and its largest corner.
enum Plate { PlainPlate, SolidPlate, PillPlate, BevelPlate, FramePlate };
static int plate, largestCorner = 5;
// Square corners everywhere, as SpaceTide's classic layout has them (8192).
static bool squareCorners;
static bool darkLook;
static COLORREF look[LookParts];
static COLORREF Mix(COLORREF a, COLORREF b, int t);

// How Windows puts a window on screen (DwmSetWindowAttribute; a version of Windows without the attribute leaves it).
static void Compose(HWND hwnd, DWORD attribute, DWORD value)
{
    using Attribute = HRESULT (WINAPI*)(HWND, DWORD, const void*, DWORD);
    static Attribute set;
    static bool sought;
    if (!sought) {
        sought = true;
        if (HMODULE module = LoadLibraryExW(L"dwmapi.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32)) {
            auto address = GetProcAddress(module, "DwmSetWindowAttribute");
            std::memcpy(&set, &address, sizeof(set));
        }
    }
    if (set) set(hwnd, attribute, &value, sizeof(value));
}

// Windows 11's title bar in the window's colors. Earlier versions keep their standard caption.
static void TitleColors(HWND hwnd)
{
    Compose(hwnd, 20, darkLook);
    Compose(hwnd, 34, edge);
    Compose(hwnd, 35, groundFill);
    Compose(hwnd, 36, ink);
}

// The window comes on screen with everything in it, not one part after the other: until it is painted Windows holds it back.
static void ShowPainted(HWND hwnd, int how)
{
    Compose(hwnd, 13, TRUE);
    ShowWindow(hwnd, how);
    RedrawWindow(hwnd, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_UPDATENOW | RDW_ALLCHILDREN);
    Compose(hwnd, 13, FALSE);
}

// Drawn aside and brought on screen in one go: no button, box or row is ever seen half drawn.
template <class Paint> static void AtOnce(HDC dc, const RECT& r, Paint paint)
{
    const int width = r.right - r.left, height = r.bottom - r.top;
    HDC aside = width > 0 && height > 0 ? CreateCompatibleDC(dc) : nullptr;
    HBITMAP picture = aside ? CreateCompatibleBitmap(dc, width, height) : nullptr;
    if (picture) {
        auto old = SelectObject(aside, picture);
        paint(aside, RECT{ 0, 0, width, height });
        BitBlt(dc, r.left, r.top, width, height, aside, 0, 0, SRCCOPY);
        SelectObject(aside, old);
        DeleteObject(picture);
    }
    else paint(dc, r);
    if (aside) DeleteDC(aside);
}

static void Palette(HWND hwnd)
{
    HIGHCONTRASTW contrast{};
    contrast.cbSize = sizeof(contrast);
    if (!SystemParametersInfoW(SPI_GETHIGHCONTRAST, sizeof(contrast), &contrast, 0) ||
        (contrast.dwFlags & HCF_HIGHCONTRASTON)) return;
    darkLook = dispatch(DarkTheme, 0, nullptr) != 0;
    // 0xRRGGBB, in the order of LookPart
    static constexpr DWORD own[2][LookParts] = {
        { 0xE3E8EB, 0xE1E7EB, 0xF3F6F7, 0xE6EBEE, 0xD9E0E5, 0xB9C5CE, 0xBDC6CC, 0x13202A, 0x2F3C48, 0x3A4652, 0x0F5C96, 0x0D5184, 0x0F5C96,
          0x155EB0, 0xFFFFFF, 0x0F5C96, 0xFFFFFF, 0xD7DCDE, 0xD7DCDE, 0x727F88, 0xDFE3E5, 0x8E520E, 0xC4301C, 0xAF271B, 0x05695C,
          0x0C4A78, 0xFFFFFF, 0xC9D7E1, 0xEBEFF1, 0xF3F6F7, 0x000107, 0xA8B4BE },
        { 0x0B0F13, 0x1B232C, 0x1B232C, 0x202A34, 0x25303B, 0x44515F, 0x36424F, 0xF1F5F9, 0xC5CFDA, 0xA9B5C1, 0x6FB0E6, 0x9AC8EE, 0x2B79B9,
          0x2B79B9, 0xFFFFFF, 0x2468A6, 0xFFFFFF, 0x323A43, 0x323A43, 0x626E7A, 0x0B0F13, 0xF6B55A, 0xF0666F, 0xFB7E88, 0x8AD7B7,
          0x1D4A76, 0xFFFFFF, 0xCDD7E0, 0x1B232C, 0x0B0F13, 0x000107, 0x040608 } };
    for (int i = 0; i < LookParts; i++) {
        DWORD c = own[darkLook][i];
        look[i] = RGB(c >> 16 & 255, c >> 8 & 255, c & 255);
    }
    int got = 0;
    for (int part; got < LookParts && (part = dispatch(Look, (darkLook ? 256 : 0) | got, nullptr)) >= 0; got++)
        look[got] = static_cast<COLORREF>(part);
    // (what a look saved by an earlier version does not say is worked out from what it does, or stays the window's own)
    if (got && got <= LookBar) {
        look[LookBar] = Mix(look[darkLook ? LookPanel : LookBg], look[darkLook ? LookElevated : LookCard], 128);
        look[LookWell] = darkLook ? Mix(look[LookBg], RGB(0, 0, 0), 51) : look[LookCard];
    }
    if (got && got <= LookSection) look[LookSection] = darkLook ? Mix(look[LookBg], RGB(0, 0, 0), 154) : look[LookBorder];
    surface = look[LookCard];
    groundFill = look[LookBg];
    bandFill = look[LookBar];
    field = darkLook ? look[LookWell] : Mix(look[LookCard], look[LookText], 20);
    raisedFill = look[LookElevated];
    edge = look[LookBorder];
    partLine = look[darkLook ? LookLine : LookBorder];
    sectionLine = look[LookSection];
    fieldLine = look[LookFieldLine];
    trackFill = look[LookTrack];
    buttonFill = look[LookButtonBack];
    buttonLine = look[LookButtonLine];
    primaryFill = look[LookButtonFill];
    primaryInk = look[LookButtonInk];
    ink = look[LookText];
    softInk = look[LookText2];
    muted = look[LookMuted];
    accent = look[LookAccent];
    warning = look[LookWarning];
    success = look[LookSuccess];
    successFill = darkLook ? RGB(0x2A, 0x83, 0x67) : success;   // (Theme.SuccessFill)
    pickFill = look[LookSelection];
    onPick = look[LookOnPick];
    onPickSoft = look[LookOnPickSoft];
    veil = ink;
    tickInk = look[LookPanel];
    barFrom = look[LookPrimaryA];
    barTo = look[LookPrimaryB];
    crumbFill = look[LookAccentHover];
    plate = GetGValue(look[LookShape]);
    largestCorner = GetBValue(look[LookShape]);
    background = CreateSolidBrush(surface);
    input = CreateSolidBrush(field);
    if (!background || !input) {
        if (input) DeleteObject(input);
        if (background) DeleteObject(background);
        background = input = nullptr;
        return;
    }
    TitleColors(hwnd);
}

// a toward b, by t parts of 256
static COLORREF Mix(COLORREF a, COLORREF b, int t)
{
    auto part = [&](int shift) {
        int from = (a >> shift) & 255, to = (b >> shift) & 255;
        return static_cast<COLORREF>((from * (256 - t) + to * t) >> 8) << shift;
    };
    return part(0) | part(8) | part(16);
}

// A picture drawn out of sight that looks the same in a mirrored window: its signs and its graph run from left to right.
// Windows mirrors a picture on its way into such a window, but for one that is mirrored itself. So it is drawn plainly
// (begin), and has the window's own layout by the time it goes on screen.
static void Upright(HDC picture, HDC target, bool begin)
{
    SetLayout(picture, begin ? 0 : GetLayout(target));
}

// A box with round corners that are smooth, which those of GDI's RoundRect are not. Each point of a corner
// is mixed from what lies outside the box, the line around it and its inside, by how much of the point each
// of them has. line == fill: no line. which: the corners that are round (1 top left, 2 top right, 4 bottom
// left, 8 bottom right). body false: the inside is drawn already, and only what rounds it off is painted.
static void Rounded(HDC dc, const RECT& r, int radius, COLORREF outside, COLORREF fill, COLORREF line, int which = 15, bool body = true)
{
    int width = r.right - r.left, height = r.bottom - r.top;
    if (width <= 0 || height <= 0) return;
    radius = squareCorners ? 0 : std::min(radius, Scale(plate == PillPlate ? 16 : largestCorner));
    auto brush = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
    COLORREF before = SetDCBrushColor(dc, fill);
    if (body) FillRect(dc, &r, brush);
    if (line != fill) {
        SetDCBrushColor(dc, line);
        const RECT sides[] = { { r.left, r.top, r.right, r.top + 1 }, { r.left, r.bottom - 1, r.right, r.bottom },
                               { r.left, r.top, r.left + 1, r.bottom }, { r.right - 1, r.top, r.right, r.bottom } };
        for (const RECT& one : sides) FillRect(dc, &one, brush);
    }
    SetDCBrushColor(dc, before);
    constexpr int most = 32;
    int n = std::min(std::min(radius, most), std::min(width, height) / 2);
    if (n < 2) return;
    // (into a mirrored window Windows puts a picture where it belongs, but as it is: it has to be the corner of the other side)
    const bool turned = body && fromRight && (GetLayout(dc) & LAYOUT_RTL);
    DWORD points[most * most];
    BITMAPINFO info{};
    info.bmiHeader.biSize = sizeof(info.bmiHeader);
    info.bmiHeader.biWidth = n;
    info.bmiHeader.biHeight = -n;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    for (int corner = 0; corner < 4; corner++) {
        if (!(which & (1 << corner))) continue;
        bool right = (corner & 1) != 0, bottom = (corner & 2) != 0;
        int left = right ? r.right - n : r.left, top = bottom ? r.bottom - n : r.top;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++) {
                // (from the middle of the corner's circle, which lies n in from both edges)
                double dx = n - (right != turned ? n - 1 - x : x) - 0.5, dy = n - (bottom ? n - 1 - y : y) - 0.5;
                double away = std::sqrt(dx * dx + dy * dy);
                double in = std::clamp(n - away + 0.5, 0.0, 1.0);
                double core = line == fill ? in : std::clamp(n - 1 - away + 0.5, 0.0, 1.0);
                auto part = [&](int shift) {
                    return static_cast<DWORD>(((outside >> shift) & 255) * (1 - in) + ((line >> shift) & 255) * (in - core) +
                        ((fill >> shift) & 255) * core + 0.5);
                };
                // (a picture's points keep blue first, a color red)
                if (body) points[y * n + x] = (part(0) << 16) | (part(8) << 8) | part(16);
                else if (core < 0.995) SetPixelV(dc, left + x, top + y, part(0) | (part(8) << 8) | (part(16) << 16));
            }
        if (body) SetDIBitsToDevice(dc, left, top, n, n, 0, 0, 0, n, points, &info, DIB_RGB_COLORS);
    }
}

// A small sign, drawn four times as large and brought down to size, so that its edges are smooth:
// 0 pause, 1 start, 2 a cross, 3 a tick, 4 a dash (skipped), 5 an arrowhead down, 6 one up, 7 a tick cut out of a disc
// (checked), 8 a square (stop), 9 a stopwatch (how long it took). under is the color it stands on, and fills the box.
static void Sign(HDC dc, const RECT& box, int kind, COLORREF color, COLORREF under)
{
    constexpr int times = 4;
    int width = (box.right - box.left) * times, height = (box.bottom - box.top) * times;
    HDC large = width > 0 && height > 0 ? CreateCompatibleDC(dc) : nullptr;
    HBITMAP picture = large ? CreateCompatibleBitmap(dc, width, height) : nullptr;
    if (picture) {
        auto old = SelectObject(large, picture);
        if (fromRight) Upright(large, dc, true);
        RECT all{ 0, 0, width, height };
        auto brush = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
        SetDCBrushColor(large, under);
        FillRect(large, &all, brush);
        // (h: half a point of the window, in the large picture)
        int h = MulDiv(times, windowDpi, 192), x = width / 2, y = height / 2;
        constexpr int widths[] = { 4, 3, 3, 4, 4, 3, 3, 3, 3, 3 };
        LOGBRUSH solid{ BS_SOLID, color, 0 };
        HPEN pen = ExtCreatePen(PS_GEOMETRIC | PS_SOLID | PS_ENDCAP_ROUND | PS_JOIN_ROUND, widths[kind] * h, &solid, 0, nullptr);
        if (pen) {
            auto oldPen = SelectObject(large, pen);
            auto oldBrush = SelectObject(large, brush);
            SetDCBrushColor(large, color);
            if (kind == 0) {
                for (int bar = 0; bar < 2; bar++) {
                    int at = x + (bar ? 5 : -5) * h;
                    MoveToEx(large, at, y - 8 * h, nullptr);
                    LineTo(large, at, y + 8 * h);
                }
            } else if (kind == 1) {
                POINT corners[] = { { x - 6 * h, y - 9 * h }, { x + 9 * h, y }, { x - 6 * h, y + 9 * h } };
                Polygon(large, corners, 3);
            } else if (kind == 2) {
                MoveToEx(large, x - 8 * h, y - 8 * h, nullptr);
                LineTo(large, x + 8 * h, y + 8 * h);
                MoveToEx(large, x + 8 * h, y - 8 * h, nullptr);
                LineTo(large, x - 8 * h, y + 8 * h);
            } else if (kind == 4) {
                MoveToEx(large, x - 8 * h, y, nullptr);
                LineTo(large, x + 8 * h, y);
            } else if (kind == 7) {
                SelectObject(large, GetStockObject(NULL_PEN));
                Ellipse(large, x - 13 * h, y - 13 * h, x + 13 * h + 1, y + 13 * h + 1);
                LOGBRUSH cut{ BS_SOLID, under, 0 };
                if (HPEN inner = ExtCreatePen(PS_GEOMETRIC | PS_SOLID | PS_ENDCAP_ROUND | PS_JOIN_ROUND, 3 * h, &cut, 0, nullptr)) {
                    SelectObject(large, inner);
                    POINT corners[] = { { x - 6 * h, y }, { x - 2 * h, y + 4 * h }, { x + 6 * h, y - 5 * h } };
                    Polyline(large, corners, 3);
                    SelectObject(large, pen);
                    DeleteObject(inner);
                }
            } else if (kind == 8) {
                SelectObject(large, GetStockObject(NULL_BRUSH));
                Rectangle(large, x - 8 * h, y - 8 * h, x + 8 * h + 1, y + 8 * h + 1);
            } else if (kind == 9) {
                SelectObject(large, GetStockObject(NULL_BRUSH));
                Ellipse(large, x - 9 * h, y - 7 * h, x + 9 * h + 1, y + 11 * h + 1);
                MoveToEx(large, x - 3 * h, y - 12 * h, nullptr);
                LineTo(large, x + 3 * h, y - 12 * h);
                MoveToEx(large, x, y + 2 * h, nullptr);
                LineTo(large, x, y - 2 * h);
            } else if (kind == 5 || kind == 6) {
                int turn = kind == 5 ? 1 : -1;
                POINT corners[] = { { x - 8 * h, y - 4 * h * turn }, { x, y + 4 * h * turn }, { x + 8 * h, y - 4 * h * turn } };
                Polyline(large, corners, 3);
            } else {
                POINT corners[] = { { x - 9 * h, y }, { x - 3 * h, y + 6 * h }, { x + 8 * h, y - 6 * h } };
                Polyline(large, corners, 3);
            }
            SelectObject(large, oldBrush);
            SelectObject(large, oldPen);
            DeleteObject(pen);
        }
        if (fromRight) Upright(large, dc, false);
        int mode = SetStretchBltMode(dc, HALFTONE);
        POINT origin{};
        SetBrushOrgEx(dc, 0, 0, &origin);
        StretchBlt(dc, box.left, box.top, box.right - box.left, box.bottom - box.top, large, 0, 0, width, height, SRCCOPY);
        SetBrushOrgEx(dc, origin.x, origin.y, nullptr);
        SetStretchBltMode(dc, mode);
        SelectObject(large, old);
        DeleteObject(picture);
    }
    if (large) DeleteDC(large);
}

// The button under the mouse shows it, as the desktop program's buttons do.
static HWND hotButton;
static LRESULT CALLBACK Hover(HWND hwnd, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    if (message == WM_NCDESTROY) {
        RemoveWindowSubclass(hwnd, Hover, 3);
        if (hotButton == hwnd) hotButton = nullptr;
    }
    else if (message == WM_ERASEBKGND) return TRUE;   // (drawn over all of it at once: DrawAction, CheckPaint)
    else if (message == WM_MOUSEMOVE && hotButton != hwnd) {
        TRACKMOUSEEVENT leave{ sizeof(leave), TME_LEAVE, hwnd, 0 };
        if (TrackMouseEvent(&leave)) {
            HWND before = hotButton;
            hotButton = hwnd;
            if (before) InvalidateRect(before, nullptr, FALSE);
            InvalidateRect(hwnd, nullptr, FALSE);
        }
    }
    else if (message == WM_MOUSELEAVE) {
        if (hotButton == hwnd) hotButton = nullptr;
        InvalidateRect(hwnd, nullptr, FALSE);
    }
    return DefSubclassProc(hwnd, message, w, l);
}

// The sign before a button's words (a kind of Sign), or -1.
static bool barPaused;
static int SignOf(int id)
{
    if (id == Hold) return phase == 4 ? 3 : phase == 5 || barPaused ? 1 : 0;
    return id == Cancel && phase != 0 && phase != 4 ? 8 : -1;
}

// How far below its top the middle of the capitals of a line of text is, in the font chosen in dc.
static int Middle(HDC dc)
{
    TEXTMETRICW metrics{};
    GetTextMetricsW(dc, &metrics);
    return metrics.tmAscent - metrics.tmAscent * 3 / 8;
}

static void PaintAction(const DRAWITEMSTRUCT& item, HDC dc, const RECT& r)
{
    const bool pressed = (item.itemState & ODS_SELECTED) != 0, off = (item.itemState & ODS_DISABLED) != 0;
    const bool hot = item.hwndItem == hotButton, keys = (item.itemState & (ODS_FOCUS | ODS_NOFOCUSRECT)) == ODS_FOCUS;
    const int id = static_cast<int>(item.CtlID);
    const bool asked = GetParent(item.hwndItem) != window;   // (the question of the window's X)
    const COLORREF behind = !asked && (id == SkipFile || id == Browse) ? surface : bandFill;
    wchar_t caption[256]{};
    int length = GetWindowTextW(item.hwndItem, caption, 256);
    auto old = SelectObject(dc, normal);
    SIZE size{};
    GetTextExtentPoint32W(dc, caption, length, &size);
    const int middle = Middle(dc);
    SetBkMode(dc, TRANSPARENT);
    if (id == SkipFile || id == Files || id == Details || id == AllHold || id == AllClear) {
        // Words without a button's plate, as the app's: a veil under the mouse. Show activity has an arrowhead.
        const bool folds = id == Files || id == Details;
        COLORREF fill = off ? behind : pressed ? Mix(behind, veil, 48) : hot ? Mix(behind, veil, 26) : behind;
        Rounded(dc, r, Scale(7), behind, fill, keys ? accent : fill);
        COLORREF tone = off ? Mix(muted, behind, 110) : ink;
        SetTextColor(dc, tone);
        int left = r.left + Scale(8), top = (r.top + r.bottom - size.cy) / 2;
        TextOutW(dc, left, top, caption, length);
        if (folds) {
            RECT arrow{ left + size.cx + Scale(6), top + middle - Scale(6), left + size.cx + Scale(18), top + middle + Scale(6) };
            Sign(dc, arrow, (id == Files ? filesShown : expanded) ? 6 : 5, tone, fill);
        }
        SelectObject(dc, old);
        return;
    }
    // Only the button that starts a transfer is filled, and the one that keeps them going in the question of the window's X:
    // Pause, Stop and OK stay quiet. A light veil lies on the one under the mouse, a stronger one on the one pressed.
    const bool primary = id == Go || (asked && id == IDCANCEL);
    COLORREF fill = primary ? primaryFill : buttonFill;
    if (off) fill = Mix(fill, behind, 150);
    else if (pressed) fill = Mix(fill, veil, 48);
    else if (hot) fill = Mix(fill, veil, 26);
    COLORREF line = primary || buttonLine == buttonFill ? fill : off ? Mix(buttonLine, behind, 150) : buttonLine;
    Rounded(dc, r, Scale(plate == PillPlate ? 16 : 7), behind, fill, line);
    if (plate == BevelPlate) {
        // (light from above, as on the app's own plates of that look)
        COLORREF light = Mix(fill, RGB(255, 255, 255), 107), dark = Mix(fill, RGB(0, 0, 0), 153);
        const RECT sides[] = { { r.left, r.top, r.right, r.top + 1 }, { r.left, r.top, r.left + 1, r.bottom },
                               { r.left, r.bottom - 1, r.right, r.bottom }, { r.right - 1, r.top, r.right, r.bottom } };
        for (int i = 0; i < 4; i++) {
            SetDCBrushColor(dc, (i < 2) != pressed ? light : dark);
            FillRect(dc, &sides[i], static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        }
    }
    COLORREF tone = off ? muted : primary ? primaryInk : ink;
    // (the keyboard's mark, once the keyboard is in use, as everywhere in Windows: a line inside the button)
    if (keys) {
        RECT mark = r;
        InflateRect(&mark, -Scale(3), -Scale(3));
        Rounded(dc, mark, Scale(5), fill, fill, primary ? primaryInk : accent);
    }
    const int sign = asked ? -1 : SignOf(id), beside = sign < 0 ? 0 : Scale(20);
    int left = (r.left + r.right - size.cx - beside) / 2, top = (r.top + r.bottom - size.cy) / 2;
    if (sign >= 0) {
        RECT box{ left, top + middle - Scale(6), left + Scale(12), top + middle + Scale(6) };
        Sign(dc, box, sign, tone, fill);
    }
    SetTextColor(dc, tone);
    TextOutW(dc, left + beside, top, caption, length);
    SelectObject(dc, old);
}

static INT_PTR DrawAction(const DRAWITEMSTRUCT& item)
{
    AtOnce(item.hDC, item.rcItem, [&](HDC dc, const RECT& r) { PaintAction(item, dc, r); });
    return TRUE;
}

// How long it has taken, at the right end of the count's line, beside the sign the program has for that.
static void PaintClock(HWND clock, HDC dc, const RECT& r)
{
    FillRect(dc, &r, background ? background : GetSysColorBrush(COLOR_3DFACE));
    wchar_t text[64]{};
    int length = GetWindowTextW(clock, text, 64);
    if (!length) return;
    COLORREF tone = background ? softInk : GetSysColor(COLOR_WINDOWTEXT);
    auto old = SelectObject(dc, normal);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, tone);
    TextOutW(dc, r.left + Scale(clockSign), r.top, text, length);
    int middle = r.top + Middle(dc);
    RECT box{ r.left, middle - Scale(7), r.left + Scale(14), middle + Scale(7) };
    Sign(dc, box, 9, tone, background ? surface : GetSysColor(COLOR_3DFACE));
    SelectObject(dc, old);
}

static void PaintCheck(HWND hwnd, HDC dc, const RECT& r, bool inBand)
{
    if (SaveDC(dc)) {
        const auto state = SendMessageW(hwnd, BM_GETSTATE, 0, 0);
        const bool enabled = IsWindowEnabled(hwnd), checked = (state & BST_CHECKED) != 0;
        const int size = Scale(18);
        const COLORREF under = inBand ? bandFill : surface;
        SetDCBrushColor(dc, under);
        FillRect(dc, &r, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        wchar_t text[512]{};
        GetWindowTextW(hwnd, text, ARRAYSIZE(text));
        SelectObject(dc, normal);
        SetTextColor(dc, enabled ? ink : muted);
        SetBkMode(dc, TRANSPARENT);
        RECT label = r;
        label.left = Scale(27);
        UINT style = DT_NOPREFIX | (GetWindowLongPtrW(hwnd, GWL_STYLE) & BS_MULTILINE ? DT_WORDBREAK : DT_SINGLELINE);
        int height = DrawTextW(dc, text, -1, &label, style | DT_CALCRECT);
        int width = label.right - label.left;
        label.top = std::max<int>(0, (r.bottom - height) / 2);
        label.right = r.right;
        label.bottom = r.bottom;
        // The box stands by the middle of the capitals of a label of one line, as the window's other signs by their
        // words; one beside a longer label, by the middle of all of it.
        TEXTMETRICW metrics{};
        GetTextMetricsW(dc, &metrics);
        int top = (r.bottom - size) / 2;
        if (metrics.tmHeight && height <= metrics.tmHeight)
            top = std::clamp<int>(label.top + metrics.tmAscent - metrics.tmAscent * 3 / 8 - size / 2, 0,
                std::max<int>(0, r.bottom - size));
        // The desktop program's check box: an outlined square on the dark ground, filled with the letters' color once it is
        // ticked; under the mouse its outline is as bright as they are.
        const bool hot = enabled && hwnd == hotButton;
        COLORREF fill = checked ? hot ? softInk : ink : hot ? Mix(under, veil, 48) : trackFill, line = checked ? fill : hot || (state & BST_PUSHED) ? ink : fieldLine;
        if (!enabled) {
            fill = Mix(fill, under, 140);
            line = Mix(line, under, 140);
        }
        RECT box{ 0, top, size, top + size };
        Rounded(dc, box, Scale(4), under, line, line);
        if (checked) {
            InflateRect(&box, -Scale(2), -Scale(2));
            Sign(dc, box, 3, enabled ? tickInk : under, fill);
        } else {
            const int thick = std::max(1, MulDiv(3, windowDpi, 192));
            InflateRect(&box, -thick, -thick);
            Rounded(dc, box, Scale(3), line, fill, fill);
        }
        DrawTextW(dc, text, -1, &label, style);
        // (the keyboard's mark, once the keyboard is in use: a line around the words)
        if ((state & BST_FOCUS) && !(SendMessageW(hwnd, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS)) {
            RECT mark{ label.left - Scale(4), std::max<int>(0, label.top - Scale(2)), std::min<int>(r.right, label.left + width + Scale(4)),
                std::min<int>(r.bottom, label.top + height + Scale(2)) };
            Rounded(dc, mark, Scale(4), under, under, accent, 15, false);
        }
        RestoreDC(dc, -1);
    }
}

// Keep the real checkbox for its keyboard and accessibility behavior. The classic
// disabled button paints two offset copies of the label, which clash on dark backgrounds.
static LRESULT CALLBACK CheckPaint(HWND hwnd, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR inBand)
{
    if (message == WM_NCDESTROY) RemoveWindowSubclass(hwnd, CheckPaint, 1);
    if (message == WM_ERASEBKGND) return TRUE;
    if (message != WM_PAINT && message != WM_PRINTCLIENT) return DefSubclassProc(hwnd, message, w, l);
    PAINTSTRUCT paint{};
    HDC dc = message == WM_PAINT ? BeginPaint(hwnd, &paint) : reinterpret_cast<HDC>(w);
    RECT all{};
    if (dc && GetClientRect(hwnd, &all))
        AtOnce(dc, all, [&](HDC aside, const RECT& r) { PaintCheck(hwnd, aside, r, inBand != 0); });
    if (message == WM_PAINT) EndPaint(hwnd, &paint);
    return 0;
}

// Keep the standard progress control for accessibility. In the window's own colors the bar is drawn here, as SpaceTide
// draws its own Progress bars (ProgressBar.h); the Windows style leaves its painting to Windows.
enum BarStyle { WindowsBar, StaticBar, SweepBar, BlocksBar, ChomperBar };
static int barStyle;
static bool customBar;
// The report has something to review: files left, an error. stoppedEnd: the transfer was stopped.
static bool problem, stoppedEnd;
// The window showed the transfer's progress. Then it keeps its progress when the transfer ends, and only its words and
// buttons change (Arrange): one window from the first file to the report.
static bool progressed;
// Its Verify was clicked: it checks the finished copy's files, from then to its new end, and offers no choice of how to
// copy (only Pause and Stop). recheckClicked: a test clicked it once (test bit 32).
static bool rechecking, recheckClicked;
// Verify is offered: a copy that was not checked is done.
static bool Recheckable() { return waiting[Recheck] && waiting[Recheck][0]; }
// While it copies, and once it is done in that same window: what that window shows.
static bool Running() { return (phase >= 1 && phase <= 3) || phase == 5; }
static bool Copying() { return phase == 2 || phase == 3 || (phase == 4 && progressed); }
static int barValue = -1;
// The bar's timer (2) runs at this pace, in milliseconds, while something on it moves; 0 while nothing does.
static UINT animating;
#include "ProgressBar.h"
static LRESULT CALLBACK ProgressPaint(HWND hwnd, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    if (message == WM_NCDESTROY) {
        RemoveWindowSubclass(hwnd, ProgressPaint, 1);
        ProgressBar::Free();
    }
    if (message == WM_ERASEBKGND) return TRUE;
    if (message != WM_PAINT && message != WM_PRINTCLIENT) return DefSubclassProc(hwnd, message, w, l);
    PAINTSTRUCT paint{};
    HDC dc = message == WM_PAINT ? BeginPaint(hwnd, &paint) : reinterpret_cast<HDC>(w);
    RECT r{};
    // (done: in green, or in the care colour with something to review; a stopped transfer's as far as it got)
    bool done = phase == 4 && progressed && !stoppedEnd;
    if (dc && GetClientRect(hwnd, &r))
        ProgressBar::Draw(dc, r.right, r.bottom, barStyle, barValue, barPaused || done, animating != 0, GetTickCount64(), windowDpi,
            surface, trackFill, done && !problem ? successFill : warning);
    if (message == WM_PAINT) EndPaint(hwnd, &paint);
    return 0;
}

// The bar moves only while it can be seen and its transfer runs: never while the window is minimized or put away (another
// transfer of the list is on screen), paused, waiting, stopping or done, and never in the Static style. A sweep or the
// chomper moves at about sixty pictures a second, the slow pulse of a bar that fills at thirty, as in the app.
static void Animate()
{
    UINT pace = 0;
    if (window && background && customBar && barStyle != StaticBar && !barPaused && (phase == 1 || phase == 2) &&
        controls[Bar] && IsWindowVisible(controls[Bar]) && !IsIconic(window) && (barValue != 0 || barStyle == ChomperBar))
        pace = barStyle == ChomperBar || barValue < 0 ? 16 : 33;
    if (pace == animating) return;
    animating = pace;
    if (pace) SetTimer(window, 2, pace, nullptr);
    else KillTimer(window, 2);
    if (controls[Bar]) InvalidateRect(controls[Bar], nullptr, FALSE);
}

// In the order of the keyboard and of a screen reader. A control made later takes its place in it.
struct Place { int id; const wchar_t* type; DWORD style; short x, y, w, h; };
constexpr DWORD plain = SS_NOPREFIX | SS_EDITCONTROL;
constexpr DWORD readOnly = WS_TABSTOP | ES_READONLY | ES_MULTILINE | ES_AUTOVSCROLL;
// File names and the folder: shown, not worked with (see ShownText).
constexpr DWORD shownText = ES_READONLY | ES_MULTILINE | ES_AUTOVSCROLL;
static const Place places[] = {
    { JobName, L"STATIC", plain, 0, 0, 0, 0 },
    { JobTarget, L"STATIC", plain, 0, 0, 0, 0 },
    { Percent, L"STATIC", plain, 0, 0, 0, 0 },
    { Heading, L"STATIC", plain | SS_ENDELLIPSIS, margin, 13, textWidth, 28 },
    { Estimate, L"STATIC", plain | SS_ENDELLIPSIS, 0, 0, 0, 0 },
    { Speed, L"STATIC", plain, 0, 0, 0, 0 },
    { Source, L"EDIT", shownText, margin, 46, textWidth, 72 },
    { Label, L"STATIC", plain, margin, 127, textWidth, 22 },
    { Target, L"EDIT", WS_BORDER | WS_TABSTOP | ES_AUTOHSCROLL, margin, 151, textWidth - 119, 27 },
    { Browse, L"BUTTON", WS_TABSTOP, panelWidth - margin - 111, 149, 111, 32 },
    { Verify, L"BUTTON", BS_AUTOCHECKBOX | WS_TABSTOP, margin, 190, textWidth, 24 },
    { Fast, L"BUTTON", BS_AUTOCHECKBOX | WS_TABSTOP, margin, 218, textWidth, 24 },
    { Skip, L"STATIC", plain, margin, 247, textWidth, 25 },
    { Warning, L"STATIC", plain, margin, 271, textWidth, 40 },
    { ErrorText, L"EDIT", readOnly, margin, 307, textWidth, 36 },
    { Bar, PROGRESS_CLASSW, PBS_SMOOTH, margin, 54, textWidth, 11 },
    { Count, L"STATIC", plain | SS_ENDELLIPSIS, 0, 0, 0, 0 },
    { Clock, L"STATIC", SS_OWNERDRAW, 0, 0, 0, 0 },
    { Destination, L"EDIT", shownText, margin, 97, textWidth, 20 },
    { SkipFile, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
    { Report, L"EDIT", readOnly, margin, 130, textWidth, 20 },
    // (when the files are shown: FileList)
    { Graph, L"STATIC", SS_OWNERDRAW, 0, 0, 0, 0 },
    { FileRows, WC_LISTVIEWW, WS_TABSTOP | LVS_REPORT | LVS_NOCOLUMNHEADER | LVS_OWNERDATA | LVS_OWNERDRAWFIXED | LVS_SHOWSELALWAYS |
        LVS_SINGLESEL, 0, 0, 0, 0 },
    { After, L"BUTTON", BS_AUTOCHECKBOX | WS_TABSTOP, 0, 0, 0, 0 },
    { Auto, L"BUTTON", BS_AUTOCHECKBOX | WS_TABSTOP, 0, 0, 0, 0 },
    { Keep, L"BUTTON", BS_AUTOCHECKBOX | WS_TABSTOP, 0, 0, 0, 0 },
    // The band at the foot (Band)
    { Files, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
    { Details, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
    { Hold, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
    { Go, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
    { Cancel, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
    { AllHold, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
    { AllClear, L"BUTTON", WS_TABSTOP, 0, 0, 0, 0 },
};

// File names and the folder are shown, not edited. The box that holds them stays a read-only text box, for
// its line breaks, its scrolling and a screen reader, but nothing in it can be marked: it takes no click,
// no caret and no place in the Tab order, and the mouse keeps its arrow over it.
static LRESULT CALLBACK ShownText(HWND hwnd, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    switch (message) {
    case WM_NCDESTROY:
        RemoveWindowSubclass(hwnd, ShownText, 2);
        break;
    case WM_LBUTTONDOWN:
    case WM_LBUTTONDBLCLK:
    case WM_MBUTTONDOWN:
    case WM_RBUTTONDOWN:
    case WM_RBUTTONUP:
    case WM_CONTEXTMENU:
        return 0;
    case WM_SETCURSOR:
        SetCursor(LoadCursorW(nullptr, IDC_ARROW));
        return TRUE;
    case WM_GETDLGCODE:
        return DefSubclassProc(hwnd, message, w, l) & ~static_cast<LRESULT>(DLGC_HASSETSEL);
    }
    return DefSubclassProc(hwnd, message, w, l);
}

// Between the words of a language read from right to left, a report's names and figures stand in marks that keep each in
// one piece (TextRuns.Embedded), and a piece that goes on in the next line has its marks end and begin again there
// (TextScroll::Turns). What is copied out of it is the text alone: a path with such a mark in it leads nowhere.
constexpr wchar_t push = 0x202A, pop = 0x202C, turn[] = L"\r\n\u202C\u202A\u200E";
constexpr int turnLength = ARRAYSIZE(turn) - 1;
// How long such a turn is at this place of a text (0: there is none), and the spaces of the text itself in it.
static int TurnAt(const wchar_t* text, int& spaces)
{
    if (*text != pop) return 0;
    spaces = static_cast<int>(std::wcsspn(text + 1, L" "));
    return std::wcsncmp(text + 1 + spaces, turn, turnLength) ? 0 : 1 + spaces + turnLength;
}

static LRESULT CALLBACK CopiedText(HWND hwnd, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    if (message == WM_NCDESTROY) RemoveWindowSubclass(hwnd, CopiedText, 4);
    if (message != WM_COPY) return DefSubclassProc(hwnd, message, w, l);
    DWORD from = 0, to = 0;
    SendMessageW(hwnd, EM_GETSEL, reinterpret_cast<WPARAM>(&from), reinterpret_cast<LPARAM>(&to));
    int length = GetWindowTextLengthW(hwnd);
    Text all(new (std::nothrow) wchar_t[static_cast<size_t>(length) + 1]);
    if (!all || to <= from || static_cast<DWORD>(GetWindowTextW(hwnd, all.get(), length + 1)) < to) return 0;
    HGLOBAL block = GlobalAlloc(GMEM_MOVEABLE, (static_cast<size_t>(to - from) + 1) * sizeof(wchar_t));
    auto* at = block ? static_cast<wchar_t*>(GlobalLock(block)) : nullptr;
    if (at) {
        for (DWORD i = from; i < to; i++) {
            int spaces = 0;
            if (int skip = TurnAt(&all[i], spaces)) {
                at = std::fill_n(at, spaces, L' ');
                i += static_cast<DWORD>(skip) - 1;
            }
            else if (!std::wcschr(L"\u200E\u200F\u202A\u202C", all[i])) *at++ = all[i];
        }
        *at = 0;
        GlobalUnlock(block);
        if (OpenClipboard(hwnd)) {
            EmptyClipboard();
            if (SetClipboardData(CF_UNICODETEXT, block)) block = nullptr;   // (it is the clipboard's from here on)
            CloseClipboard();
        }
    }
    if (block) GlobalFree(block);
    return 0;
}

// Real system controls with accessible names, tab order and native keyboard navigation, each made when
// the window first shows it: the question never needs the progress or the report, and a paste that
// began at once never needs the question.
// A text or a list painted anew comes on screen in one go: Windows wipes it first and writes it then, which flickers.
static LRESULT CALLBACK Whole(HWND hwnd, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    switch (message) {
    case WM_NCDESTROY:
        RemoveWindowSubclass(hwnd, Whole, 5);
        break;
    case WM_ERASEBKGND:
        return TRUE;
    case WM_SETTEXT: {
        // (a text on screen is written there at once, without WM_PAINT)
        if (!(GetWindowLongPtrW(hwnd, GWL_STYLE) & WS_VISIBLE)) break;
        DefSubclassProc(hwnd, WM_SETREDRAW, FALSE, 0);
        LRESULT result = DefSubclassProc(hwnd, message, w, l);
        DefSubclassProc(hwnd, WM_SETREDRAW, TRUE, 0);
        InvalidateRect(hwnd, nullptr, FALSE);
        return result;
    }
    case WM_PAINT: {
        PAINTSTRUCT paint{};
        RECT all{};
        HDC dc = BeginPaint(hwnd, &paint);
        if (dc && GetClientRect(hwnd, &all))
            AtOnce(dc, all, [&](HDC aside, const RECT& r) {
                FillRect(aside, &r, background);
                DefSubclassProc(hwnd, WM_PRINTCLIENT, reinterpret_cast<WPARAM>(aside), PRF_CLIENT);
            });
        EndPaint(hwnd, &paint);
        return 0;
    }
    }
    return DefSubclassProc(hwnd, message, w, l);
}

static HWND Make(int id)
{
    if (controls[id]) return controls[id];
    const Place* at = nullptr;
    HWND before = nullptr;
    for (const Place& place : places) {
        if (place.id == id) { at = &place; break; }
        if (controls[place.id]) before = controls[place.id];
    }
    if (!at) return nullptr;
    bool action = background && (id == Cancel || id == Go || id == Hold || id == Details || id == Browse || id == Files ||
        id == SkipFile || id == AllHold || id == AllClear);
    DWORD style = WS_CHILD | at->style | (action ? BS_OWNERDRAW : 0);
    int x = at->x, y = at->y, w = at->w, h = at->h;
    // In the window's own colors the box to type in stands in a frame the window draws around it (see
    // WM_ERASEBKGND). Every bar has the same middle: the chomper's is as high as the chomper, Windows' as Windows has it.
    if (id == Target && background) { style &= ~static_cast<DWORD>(WS_BORDER); x += 9; y += 6; w -= 18; h = 20; }
    if (id == Bar && !(background && customBar)) { y -= 1; h = 13; }
    else if (id == Bar && barStyle == ChomperBar) { y -= 2; h = 16; }
    // (Windows gives a text box in a mirrored window the other reading. The folder to type is a path, from left to right
    // in every language: the style that says "the other reading" gives it back.)
    HWND child = CreateWindowExW(fromRight && id == Target ? WS_EX_RTLREADING : 0, at->type, waiting[id] ? waiting[id].get() : L"", style,
        Scale(x), Scale(y), Scale(w), Scale(h), window, reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),
        GetModuleHandleW(nullptr), nullptr);
    if (!child) { incomplete = true; return nullptr; }
    controls[id] = child;
    const bool inBand = id == After || id == Auto || id == Keep, choice = background && (id == Fast || id == Verify || inBand);
    if (action || choice) SetWindowSubclass(child, Hover, 3, 0);
    // (the choices while it copies stand in the band)
    if (choice) SetWindowSubclass(child, CheckPaint, 1, inBand);
    waiting[id].reset();
    SendMessageW(child, WM_SETFONT, reinterpret_cast<WPARAM>(id == Percent ? largeFont : id == Heading ? bold : normal), FALSE);
    SetWindowPos(child, before ? before : HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    if (id == Target) SendMessageW(child, EM_SETLIMITTEXT, 32767, 0);
    if (at->style & ES_READONLY) SendMessageW(child, EM_SETMARGINS, fromRight ? EC_RIGHTMARGIN : EC_LEFTMARGIN, 0);
    if (background && (at->style == shownText || !std::wcscmp(at->type, L"STATIC"))) SetWindowSubclass(child, Whole, 5, 0);
    if (at->style == shownText) SetWindowSubclass(child, ShownText, 2, 0);
    if (at->style == readOnly && fromRight) SetWindowSubclass(child, CopiedText, 4, 0);
    if (id == Bar && background && customBar && !SetWindowSubclass(child, ProgressPaint, 1, 0))
        customBar = false;
    if ((id == Keep && keepOpen) || (id == Auto && autoVerify)) SendMessageW(child, BM_SETCHECK, BST_CHECKED, 0);
    if (id == Verify) {
        if (verifyDefault || (testing & 2)) SendMessageW(child, BM_SETCHECK, BST_CHECKED, 0);
        if (moving) EnableWindow(child, FALSE);
    }
    return child;
}

static bool Shown(int id) { return controls[id] && (GetWindowLongPtrW(controls[id], GWL_STYLE) & WS_VISIBLE); }

static void Show(int id, bool on)
{
    if (on == Shown(id)) return;
    if (!on) ShowWindow(controls[id], SW_HIDE);
    else if (HWND control = Make(id)) ShowWindow(control, SW_SHOWNA);
}

// How wide what a control says is.
static int Width(int id, HFONT font = nullptr)
{
    wchar_t text[256]{};
    int length = controls[id] ? GetWindowTextW(controls[id], text, ARRAYSIZE(text)) : 0;
    SIZE size{};
    if (HDC dc = length ? GetDC(window) : nullptr) {
        auto old = SelectObject(dc, font ? font : normal);
        GetTextExtentPoint32W(dc, text, length, &size);
        SelectObject(dc, old);
        ReleaseDC(window, dc);
    }
    return size.cx;
}

// (points of the screen, not of the drawing; a control that is there already is left alone)
static void Put(int id, int x, int y, int width, int height)
{
    HWND control = controls[id];
    RECT now{};
    if (!control || !GetWindowRect(control, &now)) return;
    MapWindowPoints(nullptr, window, reinterpret_cast<POINT*>(&now), 2);
    if (now.left != x || now.top != y || now.right - now.left != width || now.bottom - now.top != height)
        // (drawn anew as a whole: a number that grew by a digit was drawn in its old width first, and would keep the gap)
        SetWindowPos(control, nullptr, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOCOPYBITS);
}

static void FitTop();
static void FitCount();
static void Band();
static void Rule(HDC dc, int left, int right, int top);

extern "C" void PasteText(int id, const wchar_t* text)
{
    if (id == JobName || id == JobTarget) Make(id);
    if (id != Picker && controls[id]) {
        // (the numbers come several times a second, and most of them say what they said)
        wchar_t before[256];
        int length = GetWindowTextW(controls[id], before, ARRAYSIZE(before));
        if (length < ARRAYSIZE(before) - 1 && !std::wcscmp(before, text)) return;
        SetWindowTextW(controls[id], text);
        if (id == Clock) InvalidateRect(controls[id], nullptr, FALSE);
        if (id == Percent || id == Heading || id == Estimate || id == Speed) FitTop();
        else if (id == Count || id == Clock) FitCount();
        else if (id == Hold || id == Cancel || id == Files || id == Details) Band();
        return;
    }
    size_t length = std::wcslen(text) + 1;
    Text& later = id == Picker ? pickerTitle : waiting[id];
    later.reset(new (std::nothrow) wchar_t[length]);
    if (later) std::wmemcpy(later.get(), text, length);
}

// Windows' message boxes with a text of the window's own. (One the program asks with says its direction itself: TextRuns.Boxed.)
static UINT BoxDirection() { return fromRight ? MB_RTLREADING | MB_RIGHT : 0; }

// A report or an error whose control could not be made is still told.
static void Tell(int id)
{
    if (controls[id] || !waiting[id] || testing) return;
    wchar_t title[160]{};
    GetWindowTextW(controls[Heading] ? controls[Heading] : window, title, 160);
    MessageBoxW(window, waiting[id].get(), title, MB_OK | MB_ICONINFORMATION | BoxDirection());
}

// The window closes for good. The engine may end the program here and now (see Quit in Program.cs) -
// unless the folder picker was open: it brings other programs' parts into this one, which end in order.
static HFONT CreatePasteFont(int scale, int px, int weight);
#include "TransferList.h"

// A paste whose every item is already on its way to the same folder adds no transfer (OnTheirWay in Program.cs): the
// transfer that takes them, of the program `owner`, is picked in the list instead, as a click on its row picks it, and
// comes to the front when the paste may (front). 1 when that transfer's window is in the list.
extern "C" int PasteTakeOver(DWORD owner, int front)
{
    TransferList::Group group{};
    if (!owner || !EnumWindows(TransferList::Collect, reinterpret_cast<LPARAM>(&group)) || group.overflow) return 0;
    HWND taking = nullptr;
    // (and the one on screen, as Update finds it: the one chosen last, else the oldest)
    const TransferList::Job* shown = nullptr;
    for (int i = 0; i < group.count; i++) {
        const auto& job = group.items[i];
        DWORD program = 0;
        GetWindowThreadProcessId(job.panel, &program);
        if (program == owner) taking = job.panel;
        if (!shown || job.chosen > shown->chosen || (job.chosen == shown->chosen && job.created < shown->created)) shown = &job;
    }
    if (!taking) return 0;
    if (front) AllowSetForegroundWindow(owner);
    return PostMessageW(taking, TransferList::selectJob, reinterpret_cast<WPARAM>(shown->panel), front ? 1 : 0) ? 1 : 0;
}

static bool picked;
// (once: a transfer that ends while the window goes need not send it off again)
static bool windowGone, closingAll;
static void Leave(HWND hwnd)
{
    if (windowGone) return;
    windowGone = true;
    TransferList::Detach(true);
    PasteMark(18);
    dispatch(Closed, picked ? 1 : 0, nullptr);
    EndDialog(hwnd, 0);
}

#ifdef PASTE_TESTS
// The desktop of these checks: one for all of them, open until PasteDesktopEnd. Making many slows the whole PC.
static HDESK testDesk;
static HDESK TestDesk(const wchar_t* name)
{
    if (!testDesk) testDesk = CreateDesktopW(name, nullptr, nullptr, 0, GENERIC_ALL, nullptr);
    return testDesk;
}
extern "C" int PasteDesktopEnd()
{
    HDESK desk = testDesk;
    testDesk = nullptr;
    return desk && CloseDesktop(desk);
}

// Exercise a real launch on a private desktop. A normal message box would take
// keyboard focus even though no transfer or progress window has started.
extern "C" int PasteStartupCheck(const wchar_t* exe, wchar_t* command, wchar_t* name)
{
    if (!exe || !*exe) return 0;
    HDESK desk = TestDesk(name);
    if (!desk) return 0;
    // GUI thread information is restricted to the caller's desktop.
    HDESK previous = GetThreadDesktop(GetCurrentThreadId());
    if (!previous || !SetThreadDesktop(desk)) return 0;
    STARTUPINFOW start{};
    start.cb = sizeof start;
    start.lpDesktop = name;
    PROCESS_INFORMATION child{};
    bool passed = false;
    if (CreateProcessW(exe, command, nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &start, &child)) {
        struct Probe { DWORD pid; HWND dialog; } probe{ child.dwProcessId, nullptr };
        const auto began = GetTickCount64();
        int samples = 0;
        while (samples < 3 && WaitForSingleObject(child.hProcess, 20) == WAIT_TIMEOUT) {
            if (GetTickCount64() - began > 8000) break;
            probe.dialog = nullptr;
            EnumDesktopWindows(desk, [](HWND w, LPARAM context) -> BOOL {
                auto& p = *reinterpret_cast<Probe*>(context);
                DWORD pid = 0;
                GetWindowThreadProcessId(w, &pid);
                if (pid == p.pid && IsWindowVisible(w)) p.dialog = w;
                return TRUE;
            }, reinterpret_cast<LPARAM>(&probe));
            if (!probe.dialog) continue;
            GUITHREADINFO info{};
            info.cbSize = sizeof info;
            DWORD_PTR length = 0;
            DWORD thread = GetWindowThreadProcessId(probe.dialog, nullptr);
            HWND message = GetDlgItem(probe.dialog, Report);
            if (!thread || !GetGUIThreadInfo(thread, &info) || info.hwndActive || info.hwndFocus ||
                !IsWindowVisible(message) || IsWindowVisible(GetDlgItem(probe.dialog, Details)) ||
                !SendMessageTimeoutW(message, WM_GETTEXTLENGTH, 0, 0,
                    SMTO_ABORTIFHUNG, 500, &length) || !length) break;
            ++samples;
        }
        if (probe.dialog) PostMessageW(probe.dialog, WM_CLOSE, 0, 0);
        DWORD code = 0;
        if (WaitForSingleObject(child.hProcess, 3000) == WAIT_OBJECT_0)
            passed = samples == 3 && GetExitCodeProcess(child.hProcess, &code) && code == 1;
        else if (TerminateProcess(child.hProcess, 2)) WaitForSingleObject(child.hProcess, 3000);
        CloseHandle(child.hThread);
        CloseHandle(child.hProcess);
    }
    if (!SetThreadDesktop(previous)) passed = false;
    return passed;
}

// Two pastes of the same items, for real (OnTheirWay in Program.cs): `command` starts the first, a slow copy whose
// window joins the list of transfers on the desktop `name`, and this thread goes to that desktop to see it. step(1, its
// program) runs while it copies, step(2, ...) once it shows its report; then its window is closed. 1 when both steps
// passed and that program has ended.
extern "C" int PasteAlreadyCheck(const wchar_t* exe, wchar_t* command, wchar_t* name, int (*step)(int, int))
{
    if (!exe || !*exe || !step) return 0;
    HDESK desk = TestDesk(name);
    if (!desk) return 0;
    HDESK previous = GetThreadDesktop(GetCurrentThreadId());
    if (!previous || !SetThreadDesktop(desk)) return 0;
    STARTUPINFOW start{};
    start.cb = sizeof start;
    start.lpDesktop = name;
    PROCESS_INFORMATION child{};
    bool passed = false;
    if (CreateProcessW(exe, command, nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &start, &child)) {
        struct Probe { DWORD pid; HWND panel; } probe{ child.dwProcessId, nullptr };
        int next = 1;
        const auto began = GetTickCount64();
        while (next <= 2 && GetTickCount64() - began < 60000 && WaitForSingleObject(child.hProcess, 20) == WAIT_TIMEOUT) {
            probe.panel = nullptr;
            EnumDesktopWindows(desk, [](HWND w, LPARAM context) -> BOOL {
                auto& p = *reinterpret_cast<Probe*>(context);
                DWORD pid = 0;
                GetWindowThreadProcessId(w, &pid);
                if (pid == p.pid && GetPropW(w, TransferList::member)) p.panel = w;
                return TRUE;
            }, reinterpret_cast<LPARAM>(&probe));
            if (!probe.panel) continue;
            // (what it does, as its row in the list says it: phase + 1, so 3 while it copies and 5 at its report)
            auto at = reinterpret_cast<UINT_PTR>(GetPropW(probe.panel, TransferList::stage));
            if ((next == 1 && at == 3) || (next == 2 && at == 5)) {
                if (!step(next, static_cast<int>(child.dwProcessId))) break;
                ++next;
            }
        }
        if (probe.panel) PostMessageW(probe.panel, WM_CLOSE, 0, 0);
        if (WaitForSingleObject(child.hProcess, 5000) == WAIT_OBJECT_0) passed = next == 3;
        else if (TerminateProcess(child.hProcess, 2)) WaitForSingleObject(child.hProcess, 3000);
        CloseHandle(child.hThread);
        CloseHandle(child.hProcess);
    }
    if (!SetThreadDesktop(previous)) passed = false;
    return passed;
}

// A paste for real on the desktop `name`, where no window it may come to show is seen (StaysQuick in Tests.cs). Its exit
// code, or -1 when it did not start or not end.
extern "C" int PasteAloneCheck(wchar_t* command, wchar_t* name)
{
    HDESK desk = TestDesk(name);
    if (!desk) return -1;
    STARTUPINFOW start{};
    start.cb = sizeof start;
    start.lpDesktop = name;
    PROCESS_INFORMATION child{};
    DWORD code = static_cast<DWORD>(-1);
    if (CreateProcessW(nullptr, command, nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &start, &child)) {
        if (WaitForSingleObject(child.hProcess, 20000) == WAIT_OBJECT_0) GetExitCodeProcess(child.hProcess, &code);
        else if (TerminateProcess(child.hProcess, 2)) WaitForSingleObject(child.hProcess, 3000);
        CloseHandle(child.hThread);
        CloseHandle(child.hProcess);
    }
    return static_cast<int>(code);
}

// Several transfers in one list, for real (PickingRows and ClosingAll in Tests.cs): the commands, one a line, start them
// on the desktop `name`, each once the one before shows the stage stages[i] in the list (its phase + 1: 3 copying, 5 its
// report, 6 waiting for its turn). Then step(their windows, programs and processes, count) runs on this thread, on that
// desktop, and its answer is this one's; at the end what still runs is ended.
static wchar_t listMissing[200];
extern "C" const wchar_t* PasteListMissing() { return listMissing; }
extern "C" int PasteListCheck(const wchar_t* exe, wchar_t* commands, const int* stages, int count, wchar_t* name,
    int (*step)(const HWND*, const DWORD*, const HANDLE*, int))
{
    listMissing[0] = 0;
    if (!exe || !*exe || !commands || !stages || !step || count < 1 || count > 8) return 0;
    HDESK desk = TestDesk(name);
    if (!desk) return 0;
    HDESK previous = GetThreadDesktop(GetCurrentThreadId());
    if (!previous || !SetThreadDesktop(desk)) return 0;
    PROCESS_INFORMATION children[8]{};
    HWND panels[8]{};
    DWORD programs[8]{};
    HANDLE processes[8]{};
    int begun = 0;
    bool there = true;
    wchar_t* next = nullptr;
    wchar_t* command = wcstok_s(commands, L"\n", &next);
    for (int i = 0; i < count && command && there; i++, command = wcstok_s(nullptr, L"\n", &next)) {
        STARTUPINFOW start{};
        start.cb = sizeof start;
        start.lpDesktop = name;
        if (!CreateProcessW(exe, command, nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &start, &children[i])) break;
        begun++;
        programs[i] = children[i].dwProcessId;
        processes[i] = children[i].hProcess;
        struct Probe { DWORD pid; HWND panel; } probe{ programs[i], nullptr };
        const auto began = GetTickCount64();
        there = false;
        while (!there && GetTickCount64() - began < 30000 && WaitForSingleObject(children[i].hProcess, 20) == WAIT_TIMEOUT) {
            probe.panel = nullptr;
            EnumDesktopWindows(desk, [](HWND w, LPARAM context) -> BOOL {
                auto& p = *reinterpret_cast<Probe*>(context);
                DWORD pid = 0;
                GetWindowThreadProcessId(w, &pid);
                if (pid == p.pid && GetPropW(w, TransferList::member)) { p.panel = w; return FALSE; }
                return TRUE;
            }, reinterpret_cast<LPARAM>(&probe));
            panels[i] = probe.panel;
            there = probe.panel && reinterpret_cast<UINT_PTR>(GetPropW(probe.panel, TransferList::stage)) == static_cast<UINT_PTR>(stages[i]);
        }
    }
    if (!there || begun != count) {
        DWORD code = 0;
        const int last = std::max(begun - 1, 0);
        if (begun) GetExitCodeProcess(processes[last], &code);
        swprintf_s(listMissing, L"; %d of %d started; transfer %d: %ls, stage %d instead of %d, %ls %lu", begun, count, last + 1,
            panels[last] ? L"in the list" : L"never in the list",
            panels[last] ? static_cast<int>(reinterpret_cast<INT_PTR>(GetPropW(panels[last], TransferList::stage))) : 0, stages[last],
            code == STILL_ACTIVE ? L"runs" : L"ended with", code);
    }
    int answer = there && begun == count ? step(panels, programs, processes, count) : 0;
    for (int i = 0; i < begun; i++) {
        if (WaitForSingleObject(children[i].hProcess, 0) == WAIT_TIMEOUT && TerminateProcess(children[i].hProcess, 3))
            WaitForSingleObject(children[i].hProcess, 5000);
        CloseHandle(children[i].hThread);
        CloseHandle(children[i].hProcess);
    }
    if (!SetThreadDesktop(previous)) {
        swprintf_s(listMissing, L"; the desktop could not be set back (error %lu)", GetLastError());
        answer = 0;
    }
    return answer;
}

// The window's controls from first to last, as the keyboard and a screen reader meet them: one
// character per control, 'A' + its number. The developer build checks the order with it.
extern "C" int PasteOrder(wchar_t* order, int capacity)
{
    int n = 0;
    for (HWND child = GetWindow(window, GW_CHILD); child && n < capacity; child = GetWindow(child, GW_HWNDNEXT))
        order[n++] = static_cast<wchar_t>(L'A' + GetDlgCtrlID(child));
    return n;
}
#endif

static bool Checked(int id)
{
    return SendMessageW(controls[id], BM_GETCHECK, 0, 0) == BST_CHECKED;
}

#include "TextScroll.h"
#include "FileList.h"

// The first line: how far, then what the transfer does (not while it plainly copies: the time left says that), how long
// still, and at the right how fast. All of it stands on one line, whatever the size of its letters.
static void FitTop()
{
    if (!controls[Heading] || !(Running() || (phase == 4 && progressed))) return;
    const int top = Scale(14), base = top + largeRise, right = Scale(margin + textWidth);
    int x = Scale(margin), percent = Width(Percent, largeFont);
    Put(Percent, x, top, percent, base - top + Scale(8));
    if (percent) x += percent + Scale(14);
    wchar_t state[160]{};
    GetWindowTextW(controls[Heading], state, ARRAYSIZE(state));
    const wchar_t* copying = FileList::Word(1);
    const bool plainly = *copying && !std::wcscmp(state, copying);
    if (plainly) TransferList::Say(TransferList::plainly, 1);
    else TransferList::Unsay(TransferList::plainly);
    const int speed = Width(Speed), left = Width(Estimate), end = right - speed - (speed ? Scale(14) : 0);
    Put(Speed, right - speed, base - normalRise, speed, lineHeight);
    const bool said = !(plainly && (left || percent));
    Show(Heading, said);
    if (said) {
        // (a heading where no number stands before it, and beside one a word like the others on the line)
        HFONT font = percent ? normal : bold;
        if (reinterpret_cast<HFONT>(SendMessageW(controls[Heading], WM_GETFONT, 0, 0)) != font)
            SendMessageW(controls[Heading], WM_SETFONT, reinterpret_cast<WPARAM>(font), TRUE);
        const int width = std::min(Width(Heading, font), std::max(0, end - x));
        Put(Heading, x, base - (percent ? normalRise : boldRise), width, percent ? lineHeight : Scale(28));
        x += width + Scale(14);
    }
    Put(Estimate, x, base - normalRise, std::clamp(left, 0, std::max(0, end - x)), lineHeight);
}

// Where the line with the count (0: there is none) and the band begin, in points of the screen from the window's top.
static int footTop, bandTop;

// In the line over the band how much is done, and at its right end how long it has taken: where every list of the app says it.
static void FitCount()
{
    if (!controls[Count] || !footTop) return;
    int took = Width(Clock);
    if (took) took += Scale(clockSign);
    const int middle = normalRise - normalRise * 3 / 8, right = Scale(margin + textWidth);
    const int y = footTop + Scale(ruleHeight) + Scale(footHeight - ruleHeight) / 2 - middle;
    Put(Clock, right - took, y, took, lineHeight);
    Put(Count, Scale(margin), y, right - took - (took ? Scale(14) : 0) - Scale(margin), lineHeight);
}

// A hard line from one edge to the other, where a section begins.
static void Rule(HDC dc, int left, int right, int top)
{
    RECT line{ left, top, right, top + Scale(ruleHeight) };
    SetDCBrushColor(dc, sectionLine);
    FillRect(dc, &line, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
}

// The window's ground: sections from edge to edge, as the app's, each begun by a hard line.
static void Ground(HDC dc, const RECT& all, int foot, int band)
{
    FillRect(dc, &all, background);
    RECT low = all;
    low.top = band;
    SetDCBrushColor(dc, bandFill);
    FillRect(dc, &low, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
    for (int top : { 0, foot, band }) Rule(dc, all.left, all.right, top);
}

// The choices in the band, over its buttons: beside each other as far as their words allow it, the next one under them.
// Returns the room they take; at places them.
static int Choices(int at = -1)
{
    int x = 0, rows = 0;
    for (int id : { After, Auto, Keep }) {
        if (!Shown(id)) continue;
        const int wide = std::min(Width(id) + Scale(32), Scale(textWidth));
        if (!rows || x + wide > Scale(textWidth)) { x = 0; rows++; }
        if (at >= 0) Put(id, Scale(margin) + x, at + Scale(28 * (rows - 1)), wide, Scale(24));
        x += wide + Scale(20);
    }
    return rows ? Scale(28 * rows + 4) : 0;
}

// The band at the window's foot: the choices, and under them at its left Show activity, at its right what can be done with
// this transfer, the last of it at the edge; and under the list of transfers what can be done with all of them.
static void Band()
{
    if (!lineHeight) return;
    RECT all{};
    GetClientRect(window, &all);
    const int band = all.bottom - Scale(bandHeight) - Choices(), foot = Running() || (phase == 4 && progressed) ? band - Scale(footHeight) : 0;
    if (band != bandTop || foot != footTop) InvalidateRect(window, nullptr, TRUE);
    bandTop = band;
    footTop = foot;
    FitCount();
    Choices(band + Scale(ruleHeight + 10));
    const int top = all.bottom - Scale(bandHeight - ruleHeight - 10), height = Scale(32);
    int x = Scale(panelWidth - 12);
    for (int id : { Go, Cancel, Hold }) {
        if (!Shown(id)) continue;
        const int width = std::max(Width(id) + Scale(SignOf(id) < 0 ? 32 : 52), Scale(82));
        x -= width;
        Put(id, x, top, width, height);
        x -= Scale(8);
    }
    // (their words begin where the texts above them do)
    const int left = Scale(margin - 8);
    for (int id : { Files, Details })
        if (Shown(id)) Put(id, left, top, std::min(Width(id) + Scale(8 + 6 + 12 + 8), x - left), height);
    if (Shown(AllHold)) Put(AllHold, Scale(panelWidth + 6), top, Width(AllHold) + Scale(16), height);
    if (Shown(AllClear)) {
        const int width = Width(AllClear) + Scale(16);
        Put(AllClear, all.right - Scale(6) - width, top, width, height);
    }
}

// The places of everything under the first two lines, from the top down, and the window's height with them: while it
// copies, waits or checks, and once it is done, in the same window or in one that showed no progress. Show activity
// opens between the file and the count: the full paths, the speed so far and the files.
static void Arrange()
{
    const bool ended = phase == 4;
    int y = Scale(48);
    if (progressed) {
        FitTop();
        const bool files = filesShown && Copying() && FileList::count > 0 && FileList::Make();
        for (int id : { Graph, FileRows }) Show(id, files);
        Show(SkipFile, files && !ended);
        // The file copied right now, and once it is done the item that was picked, when it was one; at the end of that
        // line, Skip this file.
        y = Scale(80);
        const int right = Scale(margin + textWidth), link = files && !ended ? Width(SkipFile) : 0;
        Put(SkipFile, right - link - Scale(8), y + lineHeight / 2 - Scale(14), link ? link + Scale(16) : 0, Scale(28));
        Put(Destination, Scale(margin), y, right - Scale(margin) - (link ? link + Scale(14) : 0), lineHeight);
        // (the file's line keeps its room while it has nothing to say: nothing moves once it does)
        if (!ended || GetWindowTextLengthW(controls[Destination])) y += lineHeight + Scale(9);
        if (ended) y += TextScroll::Fit(controls[Report], y, 9, lineHeight) + Scale(9);
        // (a transfer without files has no activity: its paths come with Show activity details)
        const bool paths = files || (ended && !FileList::count && expanded && Shown(Details));
        Show(Source, paths);
        if (paths) y += TextScroll::Fit(controls[Source], y, 7, lineHeight) + Scale(9);
        y += Scale(5);
        if (files) {
            y = FileList::Place(y);
            FileList::Follow();
            FileList::Enable();
        }
        y += Scale(footHeight) + Choices();
        // (with little to read, as tall as it was while it copied)
        y = std::max(y, Scale(progressHeight - bandHeight));
    } else {
        // Only what was picked and where it went folds away. Always show errors, warnings and the result.
        const bool selection = waiting[Destination] || controls[Destination] || waiting[Details];
        const bool paths = expanded || !controls[Details] || !controls[Destination];
        Put(Heading, Scale(margin), Scale(15), Scale(textWidth), Scale(28));
        Show(Source, selection && paths);
        Show(Destination, selection && !paths);
        y += TextScroll::Fit(controls[Report], y, 9, lineHeight) + Scale(12);
        if (selection) y += TextScroll::Fit(controls[paths ? Source : Destination], y, paths ? 7 : 4, lineHeight) + Scale(16);
        y += Choices();
    }
    // (its top left corner stays where it is: the window grows or shrinks at the bottom)
    TransferList::Need((y * 96 + windowDpi - 1) / windowDpi + bandHeight);
    Band();
    RedrawWindow(window, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
}

// A modal review runs on the transfer window's thread, including when the job
// list stays open. A standalone review has no such window or palette to borrow.
extern "C" int PasteReviewControl(HWND control, int lines)
{
    HWND host = listening.load();
    UINT dpi = GetDpiForWindow(control);
#ifdef PASTE_TESTS
    // (pictures at another size: ST_DPI sizes the question as it sizes the window, see PasteConflict.Layout)
    wchar_t forced[8];
    if (GetEnvironmentVariableW(L"ST_DPI", forced, 8)) dpi = static_cast<UINT>(windowDpi);
#endif
    if (!host || GetWindowThreadProcessId(host, nullptr) != GetCurrentThreadId() || !background ||
        dpi != static_cast<UINT>(windowDpi)) return 0;
    // (lines: how many an edit shows; 0 a check box, -1 one in the band)
    if (lines > 0) return TextScroll::Attach(control, lines);
    return SetWindowSubclass(control, Hover, 3, 0) && SetWindowSubclass(control, CheckPaint, 1, lines < 0);
}

// The look of the paste window, for its question about a file that is there already, so that the two are one: its colors
// as GDI takes them, in the order of LookPart. 0 where it has none of its own.
extern "C" int PasteReviewLook(COLORREF* into, int count)
{
    HWND host = listening.load();
    if (!into || count != LookParts || !host || GetWindowThreadProcessId(host, nullptr) != GetCurrentThreadId() || !background)
        return 0;
    std::copy(look, look + LookParts, into);
    return 1;
}

// All of the window anew, its controls included.
static void Repaint()
{
    RedrawWindow(window, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
}

// Size the question around the actual selection and any warning. Keep full lines
// of the error together with the path, even at fractional display scales.
static void FitPicker(bool error)
{
    if (!lineHeight) return;
    SendMessageW(controls[Heading], WM_SETFONT, reinterpret_cast<WPARAM>(bold), FALSE);
    Put(Heading, Scale(margin), Scale(15), Scale(textWidth), Scale(28));
    int y = Scale(48);
    Show(Source, true);
    y += TextScroll::Fit(controls[Source], y, 5, lineHeight) + Scale(16);
    auto place = [&](int id, int x, int offset = 0) {
        SetWindowPos(controls[id], nullptr, Scale(x), y + Scale(offset), 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER);
    };
    place(Label, margin);
    y += Scale(24);
    place(Target, background ? margin + 9 : margin, background ? 6 : 2);
    place(Browse, panelWidth - margin - 111);
    y += Scale(43);
    place(Verify, margin);
    y += Scale(28);
    if (!moving && offerFast && !Checked(Verify)) { place(Fast, margin); y += Scale(28); }
    place(Skip, margin, 3);
    y += Scale(27);
    if (!moving && offerFast && !Checked(Verify) && Checked(Fast)) { place(Warning, margin); y += Scale(42); }
    if (error && controls[ErrorText]) {
        y += Scale(7);
        y += TextScroll::Fit(controls[ErrorText], y, 4, lineHeight);
    }
    y += Scale(14 + bandHeight);
    RECT bounds{}, inside{};
    GetWindowRect(window, &bounds);
    GetClientRect(window, &inside);
    int delta = y - inside.bottom;
    SetWindowPos(window, nullptr, bounds.left, bounds.top - (initializing ? delta / 2 : 0),
        bounds.right - bounds.left, bounds.bottom - bounds.top + delta, SWP_NOZORDER | SWP_NOACTIVATE);
    Band();
    Repaint();
}

static void Input(Event action)
{
    int length = GetWindowTextLengthW(controls[Target]);
    if (length < 0 || length == INT_MAX) return;
    wchar_t local[MAX_PATH]{};
    Text longer;
    if (length >= MAX_PATH) {
        longer.reset(new (std::nothrow) wchar_t[length + 1]);
        if (!longer) return;
    }
    wchar_t* text = longer ? longer.get() : local;
    if (GetWindowTextW(controls[Target], text, length + 1) != length) return;
    int options = Checked(Verify) ? 1 : (!moving && offerFast && Checked(Fast) ? 2 : 0);
    if (action == Changed) {
        bool resize = IsWindowVisible(controls[ErrorText]) || IsWindowVisible(controls[Warning]) != (options == 2) ||
            IsWindowVisible(controls[Fast]) != (!moving && offerFast && options != 1);
        Show(Fast, !moving && offerFast && options != 1);
        Show(Warning, options == 2);
        Show(ErrorText, false);
        if (resize) FitPicker(false);
        EnableWindow(controls[Go], std::wcsspn(text, L" \r\n\t") < static_cast<size_t>(length));
    }
    dispatch(action, options, text);
}

// Said before the report is shown (dialog thread): 1 it has something to review, 2 the transfer was stopped.
extern "C" void PasteProblem(int on)
{
    problem = on == 1;
    stoppedEnd = on == 2;
}

// Called from the copying thread. The dialog thread owns every control.
extern "C" void PasteCompleted()
{
    completed.store(true);
    if (openNow) SetEvent(openNow);
    if (HWND target = listening.load()) PostMessageW(target, doneMessage, 0, 0);
}

// Where the keyboard starts. While it copies that is Pause, which Resume undoes, and for a transfer that
// waits it is Start now: a Space or an Enter meant for another window never stops a transfer. A control the
// user moved to keeps the keyboard.
static HWND placed;
static void Focus()
{
    HWND focus = GetFocus();
    // (before the window placed the keyboard once, only the list of transfers can have been chosen: the
    // window's own start is its first control, a file name)
    // (nor did the user leave a control that went away under the keyboard: Windows moved on from it)
    bool left = placed && (GetWindowLongPtrW(placed, GWL_STYLE) & (WS_VISIBLE | WS_DISABLED)) == WS_VISIBLE;
    if (focus && focus != placed && focus != window && IsChild(window, focus) && IsWindowVisible(focus) &&
        IsWindowEnabled(focus) && (left || GetDlgCtrlID(focus) == After + 1)) return;
    HWND next = (phase == 2 || phase == 5) && controls[Hold] ? controls[Hold] : controls[Cancel];
    if (next && (GetWindowLongPtrW(next, GWL_STYLE) & WS_VISIBLE) && IsWindowEnabled(next)) SetFocus(placed = next);
}

#ifdef PASTE_TESTS
extern "C" int PastePicture(const wchar_t* name);
#endif

// share: the percentage as the region writes it.
extern "C" void PastePhase(int next, int percent, const wchar_t* share)
{
    if (next != phase || next == 0) {
        bool wasQueued = phase == 5;
        phase = next;
        bool choosing = phase == 0;
        if (choosing || phase == 4) rechecking = false;
        bool running = Running();
        if (running) progressed = true;
        else if (choosing) progressed = false;
        // (done in the window that showed its progress)
        bool ended = phase == 4 && progressed;
        if (phase == 4) barPaused = false;
        if (choosing && TransferList::joined) {
            TransferList::Detach();
            ShowPainted(window, SW_SHOWNOACTIVATE);
        }
        if (phase != 2) {
            TransferList::Unsay(TransferList::paused);
            PasteText(Percent, L"");
        }
        if (phase == 4 && problem) TransferList::Say(TransferList::troubled, 1);
        else TransferList::Unsay(TransferList::troubled);
        // (what its row in the list of transfers says and offers)
        TransferList::Say(TransferList::stage, phase + 1);
        for (int id : { Label, Target, Browse, Verify, Skip, Go }) Show(id, choosing);
        Show(Fast, choosing && !moving && offerFast && !Checked(Verify));
        Show(Warning, choosing && !moving && offerFast && !Checked(Verify) && Checked(Fast));
        Show(ErrorText, choosing && !initializing);
        for (int id : { Bar, Count, Percent }) Show(id, running || ended);
        for (int id : { Speed, Estimate, Clock }) Show(id, Copying());
        Show(Report, phase == 4);
        // (while it stops they stay, to be read, not used: nothing moves then)
        Show(After, running && !rechecking);
        // (these also on the window that stayed open for Keep, or it could not be turned off when it is in the way)
        const bool lasting = (running && !rechecking) || (phase == 4 && !problem && keepOpen);
        Show(Auto, lasting && !moving);
        Show(Keep, lasting);
        for (int id : { After, Auto, Keep })
            if (controls[id] && (phase == 3 || (phase == 4 && id != After))) EnableWindow(controls[id], phase == 4);
        if (phase == 1 && controls[After] && !wasQueued) {
            bool verifying = controls[Verify] ? Checked(Verify) : verifyDefault;
            autoChose = verifying && autoVerify;
            SendMessageW(controls[After], BM_SETCHECK, verifying ? BST_CHECKED : BST_UNCHECKED, 0);
            EnableWindow(controls[After], !moving);
#ifdef PASTE_TESTS
            if (testing & 128) PostMessageW(controls[After], BM_CLICK, 0, 0);
#endif
        }
        // (done: Verify in its place, on a copy that was not checked)
        bool recheck = ended && Recheckable();
        Show(Hold, phase == 2 || phase == 5 || recheck);
        if (recheck && controls[Hold]) SetWindowTextW(controls[Hold], waiting[Recheck].get());
        // Show activity once it copies and the engine has its files (PasteFiles).
        Show(Files, Copying() && FileList::count > 0);
        if (choosing)
            for (int id : { Graph, FileRows, SkipFile }) Show(id, false);
        // A startup error has no paths. Only offer details when the caller supplied them.
        bool selection = phase == 4 && (controls[Destination] || waiting[Destination] || waiting[Details]);
        // (a transfer that showed its files has its paths in its activity: Show activity)
        bool activity = ended && FileList::count > 0;
        Show(Details, selection && !activity);
        if (selection && !activity && (expanded || !controls[Details] || !controls[Destination])) dispatch(DetailsChanged, 1, nullptr);
        if (choosing) {
            Show(Destination, false);
            FitPicker(!initializing);
        } else {
            // Under the count the file copied right now. What was picked stays out of the way: the activity and the
            // report show it again.
            if (running || ended) Show(Destination, true);
            Arrange();
        }
        if (phase == 1 && !initializing) TransferList::Join(GetForegroundWindow() == window);
        if (phase == 4) Tell(Report);
        else if (choosing && !initializing) Tell(ErrorText);
        EnableWindow(controls[Cancel], phase != 3);
        Animate();
        if (running) SetTimer(window, 1, 120, nullptr);
        else KillTimer(window, 1);
        // Changing the focused child can activate a background transfer: only a window that is the active one
        // places the keyboard.
        if ((initializing && !started) || GetActiveWindow() == window) {
            if (choosing) SetFocus(placed = controls[Target]);
            else if (phase != 3) Focus();
        }
        if (!initializing && testing && !running) {
            bool leave = true;
#ifdef PASTE_TESTS
            // (with ST_PICTURES, a test run pictures its report once it is laid out, and then leaves: --report --wait-window)
            wchar_t pictures[8];
            // (test bit 32: Verify is clicked once on the finished copy, a moment later (pictured first as "unchecked"),
            // and the window leaves once the check is done)
            if (phase == 4 && (testing & 32) && !recheckClicked && Recheckable() && controls[Hold]) {
                recheckClicked = true;
                leave = !SetTimer(window, 10, 300, nullptr);
            }
            else if (phase == 4 && GetEnvironmentVariableW(L"ST_PICTURES", pictures, 8)) leave = !PostMessageW(window, reportPicture, 0, 0);
#endif
            if (leave) {
                PasteMark(17);
                Leave(window);
            }
        }
    }
    if (next == 2 || next == 1) {
        if (HWND bar = controls[Bar]) {
            auto style = GetWindowLongPtrW(bar, GWL_STYLE);
            barValue = percent;
            if (background && customBar) {
                InvalidateRect(bar, nullptr, FALSE);
                Animate();
            }
            else if ((percent < 0) != ((style & PBS_MARQUEE) != 0)) {
                SetWindowLongPtrW(bar, GWL_STYLE, style ^ PBS_MARQUEE);
                SendMessageW(bar, PBM_SETMARQUEE, percent < 0, 40);
            }
            if (percent >= 0) SendMessageW(bar, PBM_SETPOS, percent, 0);
        }
        PasteText(Percent, share);
    }
    else if (next == 4 && progressed) {
        // Done: the bar as far as the transfer got, still, and how far in words; in green once it did all it was asked.
        barValue = std::clamp(percent, 0, 100);
        if (HWND bar = controls[Bar]) {
            auto style = GetWindowLongPtrW(bar, GWL_STYLE);
            if (style & PBS_MARQUEE) {
                SendMessageW(bar, PBM_SETMARQUEE, FALSE, 0);
                SetWindowLongPtrW(bar, GWL_STYLE, style & ~PBS_MARQUEE);
            }
            SendMessageW(bar, PBM_SETPOS, barValue, 0);
            SendMessageW(bar, PBM_SETSTATE, problem || stoppedEnd ? PBST_PAUSED : PBST_NORMAL, 0);
            InvalidateRect(bar, nullptr, FALSE);
        }
        PasteText(Percent, share);
    }
    else if (next == 5 && barValue != 0) {
        // A job that waits has done nothing yet: an empty bar, in every style, and none that moves.
        barValue = 0;
        if (HWND bar = controls[Bar]) {
            auto style = GetWindowLongPtrW(bar, GWL_STYLE);
            if (style & PBS_MARQUEE) {
                SendMessageW(bar, PBM_SETMARQUEE, FALSE, 0);
                SetWindowLongPtrW(bar, GWL_STYLE, style & ~PBS_MARQUEE);
            }
            SendMessageW(bar, PBM_SETPOS, 0, 0);
            InvalidateRect(bar, nullptr, FALSE);
        }
    }
}

static void ChooseFolder()
{
    picked = true;
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return;
    struct Apartment { ~Apartment() { CoUninitialize(); } } apartment;
    IFileOpenDialog* dialog = nullptr;
    if (FAILED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&dialog)))) return;
    DWORD options = 0;
    if (pickerTitle) dialog->SetTitle(pickerTitle.get());
    if (SUCCEEDED(dialog->GetOptions(&options)) &&
        SUCCEEDED(dialog->SetOptions(options | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST | FOS_DONTADDTORECENT)) &&
        SUCCEEDED(dialog->Show(window))) {
        IShellItem* item = nullptr;
        if (SUCCEEDED(dialog->GetResult(&item))) {
            PWSTR path = nullptr;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path))) {
                PasteText(Target, path);
                CoTaskMemFree(path);
            }
            item->Release();
        }
    }
    dialog->Release();
}

#ifdef PASTE_TESTS
static DWORD WINAPI MakePicker(void* step)
{
    *static_cast<int*>(step) = 2;
    if (FAILED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED))) return 0;
    IFileOpenDialog* dialog = nullptr;
    DWORD options = 0;
    if (SUCCEEDED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&dialog)))) {
        if (SUCCEEDED(dialog->GetOptions(&options)) && SUCCEEDED(dialog->SetOptions(options | FOS_PICKFOLDERS))) *static_cast<int*>(step) = 0;
        dialog->Release();
    }
    CoUninitialize();
    return 0;
}

// The folder picker's own steps short of showing it. 1, or minus the step that failed. Called on a thread of the runtime.
extern "C" int PasteComCheck()
{
    int type = -1, how = -1, step = 0;
    for (int round = 0; round < 2; ++round) {
        if (CoGetApartmentType(reinterpret_cast<APTTYPE*>(&type), reinterpret_cast<APTTYPEQUALIFIER*>(&how)) != S_OK || type != APTTYPE_MTA) return -1 - round * 2;
        HANDLE thread = CreateThread(nullptr, 0, MakePicker, &step, 0, nullptr);
        if (!thread) return -5;
        WaitForSingleObject(thread, INFINITE);
        CloseHandle(thread);
        if (step) return -step - round * 2;
    }
    return 1;
}
#endif

static HFONT CreatePasteFont(int scale, int px, int weight)
{
    return CreateFontW(-MulDiv(px, scale, 96), 0, 0, 0, weight, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
        CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
}

// Let GDI prepare the first text layout while the dialog creates its controls.
// No window, selection, or GDI object is shared with the dialog thread.
static void CALLBACK PrepareText(PTP_CALLBACK_INSTANCE, void*, PTP_WORK)
{
    HDC dc = CreateCompatibleDC(nullptr);
    if (!dc) return;
    HFONT font = CreatePasteFont(static_cast<int>(GetDpiForSystem()), 14, FW_NORMAL);
    if (font) {
        HGDIOBJ previous = SelectObject(dc, font);
        if (previous) {
            RECT bounds{};
            DrawTextW(dc, L"SpaceTide", -1, &bounds, DT_NOPREFIX | DT_CALCRECT);
            SelectObject(dc, previous);
        }
        DeleteObject(font);
    }
    DeleteDC(dc);
}

// The window's size and fonts, and the three controls every phase shows.
static bool Layout()
{
    windowDpi = static_cast<int>(GetDpiForWindow(window));
#ifdef PASTE_TESTS
    // (the developer build's pictures at twice the size, to check what lines up: ST_DPI=192)
    wchar_t forced[8];
    if (GetEnvironmentVariableW(L"ST_DPI", forced, 8)) windowDpi = std::clamp(_wtoi(forced), 96, 384);
#endif
    RECT bounds = { 0, 0, Scale(panelWidth), Scale(started ? progressHeight : pickerHeight) };
    AdjustWindowRectExForDpi(&bounds, static_cast<DWORD>(GetWindowLongPtrW(window, GWL_STYLE)), FALSE, 0, windowDpi);
    int width = bounds.right - bounds.left, height = bounds.bottom - bounds.top;
    RECT screen{};
    SystemParametersInfoW(SPI_GETWORKAREA, 0, &screen, 0);
    SetWindowPos(window, nullptr, (screen.left + screen.right - width) / 2, (screen.top + screen.bottom - height) / 2,
        width, height, SWP_NOZORDER | SWP_NOACTIVATE);
    // On the screen the paste was made on, when that screen shows things at this one's size.
    MONITORINFO pasted{};
    pasted.cbSize = sizeof(pasted);
    HMONITOR there = MonitorFromWindow(GetForegroundWindow(), MONITOR_DEFAULTTOPRIMARY);
    if (there != MonitorFromWindow(window, MONITOR_DEFAULTTOPRIMARY) && GetMonitorInfoW(there, &pasted)) {
        const RECT& area = pasted.rcWork;
        SetWindowPos(window, nullptr, (area.left + area.right - width) / 2, (area.top + area.bottom - height) / 2,
            width, height, SWP_NOZORDER | SWP_NOACTIVATE);
        if (static_cast<int>(GetDpiForWindow(window)) != windowDpi)
            SetWindowPos(window, nullptr, (screen.left + screen.right - width) / 2, (screen.top + screen.bottom - height) / 2,
                width, height, SWP_NOZORDER | SWP_NOACTIVATE);
    }
    normal = CreatePasteFont(windowDpi, 14, FW_NORMAL);
    bold = CreatePasteFont(windowDpi, 19, FW_SEMIBOLD);
    mediumFont = CreatePasteFont(windowDpi, 14, FW_SEMIBOLD);
    smallFont = CreatePasteFont(windowDpi, 12, FW_NORMAL);
    largeFont = CreatePasteFont(windowDpi, 24, FW_SEMIBOLD);
    if (!normal || !bold || !largeFont) return false;
    if (HDC dc = GetDC(window)) {
        HGDIOBJ before = SelectObject(dc, normal);
        TEXTMETRICW metrics{};
        GetTextMetricsW(dc, &metrics);
        lineHeight = metrics.tmHeight;
        normalRise = metrics.tmAscent;
        SelectObject(dc, bold);
        GetTextMetricsW(dc, &metrics);
        boldRise = metrics.tmAscent;
        SelectObject(dc, largeFont);
        GetTextMetricsW(dc, &metrics);
        largeRise = metrics.tmAscent;
        SelectObject(dc, before);
        ReleaseDC(window, dc);
    }
    for (int id : { Heading, Source, Cancel }) Show(id, true);
    return !incomplete;
}

static void FirstPaint(HWND hwnd)
{
    static bool painted;
    if (painted) return;
    painted = true;
    PasteMark(9);
    ShowPainted(hwnd, SW_SHOWNOACTIVATE);
    PasteMark(10);
}

#ifdef PASTE_TESTS
// The developer build's pictures of the window: what it shows now, as <name>.bmp (32 bits a point) in the folder
// ST_PICTURES names. Nothing is written without that folder. (ST_DPI draws the window at another size: see Layout.)
static int Picture(HWND of, const wchar_t* name, bool printed = false)
{
    wchar_t folder[MAX_PATH], path[MAX_PATH + 64];
    if (!of || !name || !GetEnvironmentVariableW(L"ST_PICTURES", folder, MAX_PATH)) return 0;
    _snwprintf_s(path, _TRUNCATE, L"%s\\%s.bmp", folder, name);
    RECT r{};
    GetClientRect(of, &r);
    int width = r.right, height = r.bottom;
    if (width <= 0 || height <= 0) return 0;
    BITMAPINFO info{};
    info.bmiHeader.biSize = sizeof(info.bmiHeader);
    info.bmiHeader.biWidth = width;
    info.bmiHeader.biHeight = -height;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    void* bits = nullptr;
    HDC screen = GetDC(of);
    HDC dc = screen ? CreateCompatibleDC(screen) : nullptr;
    HBITMAP picture = dc ? CreateDIBSection(screen, &info, DIB_RGB_COLORS, &bits, nullptr, 0) : nullptr;
    bool ok = false;
    if (picture && bits) {
        if (!printed) RedrawWindow(of, nullptr, nullptr, RDW_INVALIDATE | RDW_UPDATENOW | RDW_ALLCHILDREN);
        auto old = SelectObject(dc, picture);
        size_t points = static_cast<size_t>(width) * height;
        auto* point = static_cast<const DWORD*>(bits);
        // (a window that prints itself, then each of its controls in its place, the lowest first: all of it, in one go)
        if (printed) {
            std::memset(bits, 0, points * 4);
            SendMessageW(of, WM_PRINT, reinterpret_cast<WPARAM>(dc), PRF_CLIENT | PRF_ERASEBKGND);
            for (HWND child = GetWindow(GetWindow(of, GW_CHILD), GW_HWNDLAST); child; child = GetWindow(child, GW_HWNDPREV)) {
                RECT at{};
                if (!IsWindowVisible(child) || !GetWindowRect(child, &at)) continue;
                MapWindowPoints(nullptr, of, reinterpret_cast<POINT*>(&at), 2);
                int saved = SaveDC(dc);
                // (a text box in a mirrored window is not mirrored itself: it is drawn at its place from the left)
                bool upright = GetLayout(dc) && !(GetWindowLongPtrW(child, GWL_EXSTYLE) & WS_EX_LAYOUTRTL);
                if (upright) {
                    SetLayout(dc, 0);
                    at = { width - at.right, at.top, width - at.left, at.bottom };
                }
                IntersectClipRect(dc, at.left, at.top, at.right, at.bottom);
                SetViewportOrgEx(dc, at.left, at.top, nullptr);
                SendMessageW(child, WM_PRINT, reinterpret_cast<WPARAM>(dc), PRF_NONCLIENT | PRF_CLIENT | PRF_ERASEBKGND | PRF_CHILDREN);
                if (upright) SetLayout(dc, LAYOUT_RTL);
                RestoreDC(dc, saved);
            }
            GdiFlush();
            ok = std::any_of(point, point + points, [](DWORD p) { return (p & 0xFFFFFF) != 0; });
        }
        // (what Windows composes, or where it composes nothing on this desktop, what the of prints itself)
        for (UINT flags : { static_cast<UINT>(PW_CLIENTONLY | PW_RENDERFULLCONTENT), static_cast<UINT>(PW_CLIENTONLY) }) {
            if (printed) break;
            std::memset(bits, 0, points * 4);
            if (!PrintWindow(of, dc, flags)) continue;
            GdiFlush();
            if (!std::any_of(point, point + points, [](DWORD p) { return (p & 0xFFFFFF) != 0; })) continue;
            // (what Windows composed of a mirrored window comes as its mirror image)
            if ((flags & PW_RENDERFULLCONTENT) && (GetLayout(screen) & LAYOUT_RTL))
                for (int y = 0; y < height; y++) std::reverse(static_cast<DWORD*>(bits) + static_cast<size_t>(y) * width, static_cast<DWORD*>(bits) + static_cast<size_t>(y + 1) * width);
            ok = true;
            break;
        }
        SelectObject(dc, old);
        if (ok) {
            BITMAPFILEHEADER file{};
            file.bfType = 0x4D42;
            file.bfOffBits = sizeof(file) + sizeof(info.bmiHeader);
            file.bfSize = static_cast<DWORD>(file.bfOffBits + points * 4);
            HANDLE out = CreateFileW(path, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
            DWORD done = 0;
            ok = out != INVALID_HANDLE_VALUE && WriteFile(out, &file, sizeof(file), &done, nullptr) &&
                WriteFile(out, &info.bmiHeader, sizeof(info.bmiHeader), &done, nullptr) &&
                WriteFile(out, bits, static_cast<DWORD>(points * 4), &done, nullptr);
            if (out != INVALID_HANDLE_VALUE) CloseHandle(out);
        }
    }
    if (picture) DeleteObject(picture);
    if (dc) DeleteDC(dc);
    if (screen) ReleaseDC(of, screen);
    return ok ? 1 : 0;
}

extern "C" int PastePicture(const wchar_t* name)
{
    return Picture(window, name);
}

// A test's picture of another of the helper's windows: the question about a file that is there already. It draws a
// control at a time, so what Windows composes of it can be caught half drawn: it prints itself instead.
extern "C" int PastePictureOf(HWND of, const wchar_t* name)
{
    return Picture(of, name, true);
}
#endif

using Review = int (*)(HWND, void*);
struct Asked { const wchar_t* text; const wchar_t* title; Review review; void* state; };
// The window of a paste that began at once, on a thread of its own (see PasteOpen).
struct Opening { Dispatch callback; int cut, test, wait; };
static Opening opening;
// 0 while the window waits for its turn, 1 while it is built, 2 when it never shows, 3 once it is on screen.
static std::atomic<int> opened;
static std::atomic<const Asked*> pendingQuestion;

// The question of the window's X while a transfer copies, is paused or waits: one for the whole list of transfers, in the
// window's own look, as the desktop program asks before it stops what cannot be undone. Keep going is the answer that
// Enter and Esc give. 1: stop them all.
#ifdef PASTE_TESTS
// (a test presses the window's X while it copies: its question is pictured as close-question.bmp, then answered Keep going)
static bool pictureQuestion;
extern "C" void PasteAskClose()
{
    pictureQuestion = true;
    PostMessageW(window, WM_SYSCOMMAND, SC_CLOSE, 0);
}
#endif

static INT_PTR CALLBACK CloseQuestion(HWND hwnd, UINT message, WPARAM w, LPARAM l)
{
    switch (message) {
    case WM_INITDIALOG: {
        auto words = reinterpret_cast<const wchar_t* const*>(l);
        HINSTANCE module = GetModuleHandleW(nullptr);
        auto make = [&](const wchar_t* kind, const wchar_t* text, DWORD style, int id) {
            HWND control = CreateWindowExW(0, kind, text, WS_CHILD | WS_VISIBLE | style, 0, 0, 0, 0, hwnd,
                reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)), module, nullptr);
            if (control) SendMessageW(control, WM_SETFONT, reinterpret_cast<WPARAM>(id == 101 ? bold : normal), FALSE);
            return control;
        };
        DWORD drawn = background ? BS_OWNERDRAW : 0;
        HWND title = make(L"STATIC", words[0], SS_NOPREFIX, 101), text = make(L"STATIC", words[1], SS_NOPREFIX, 102);
        HWND keep = make(L"BUTTON", words[3], WS_TABSTOP | (drawn ? drawn : BS_DEFPUSHBUTTON), IDCANCEL);
        HWND stop = make(L"BUTTON", words[2], WS_TABSTOP | drawn, stopAllButton);
        if (!title || !text || !keep || !stop) { EndDialog(hwnd, 0); return TRUE; }
        // Its size from its words: the heading, the sentence under it, and the two buttons at the right, Stop all last.
        int width = Scale(440), inner = width - 2 * Scale(margin), titleHeight = 0, textHeight = 0, keepWidth = Scale(82), stopWidth = Scale(82);
        if (HDC dc = GetDC(hwnd)) {
            auto old = SelectObject(dc, bold);
            RECT box{ 0, 0, inner, 0 };
            DrawTextW(dc, words[0], -1, &box, DT_CALCRECT | DT_WORDBREAK | DT_NOPREFIX);
            titleHeight = box.bottom;
            SelectObject(dc, normal);
            box = { 0, 0, inner, 0 };
            DrawTextW(dc, words[1], -1, &box, DT_CALCRECT | DT_WORDBREAK | DT_NOPREFIX);
            textHeight = box.bottom;
            SIZE size{};
            if (GetTextExtentPoint32W(dc, words[3], lstrlenW(words[3]), &size)) keepWidth = std::max<int>(keepWidth, size.cx + Scale(32));
            if (GetTextExtentPoint32W(dc, words[2], lstrlenW(words[2]), &size)) stopWidth = std::max<int>(stopWidth, size.cx + Scale(32));
            SelectObject(dc, old);
            ReleaseDC(hwnd, dc);
        }
        int y = Scale(16);
        MoveWindow(title, Scale(margin), y, inner, titleHeight, FALSE);
        y += titleHeight + Scale(8);
        MoveWindow(text, Scale(margin), y, inner, textHeight, FALSE);
        y += textHeight + Scale(20);
        // (in the band at its foot, as the buttons of the window it asks for)
        const int right = width - Scale(12), foot = y + Scale(ruleHeight + 10);
        MoveWindow(stop, right - stopWidth, foot, stopWidth, Scale(32), FALSE);
        MoveWindow(keep, right - stopWidth - Scale(8) - keepWidth, foot, keepWidth, Scale(32), FALSE);
        RECT frame{ 0, 0, width, y + Scale(bandHeight) };
        AdjustWindowRectExForDpi(&frame, static_cast<DWORD>(GetWindowLongPtrW(hwnd, GWL_STYLE)), FALSE,
            static_cast<DWORD>(GetWindowLongPtrW(hwnd, GWL_EXSTYLE)), windowDpi);
        // Over the middle of the window it asks for, on its screen.
        int full = frame.right - frame.left, tall = frame.bottom - frame.top;
        HWND owner = GetWindow(hwnd, GW_OWNER);
        MONITORINFO monitor{};
        monitor.cbSize = sizeof(monitor);
        RECT around{};
        bool screen = GetMonitorInfoW(MonitorFromWindow(owner ? owner : hwnd, MONITOR_DEFAULTTONEAREST), &monitor) != FALSE;
        if (!owner || IsIconic(owner) || !GetWindowRect(owner, &around)) around = monitor.rcWork;
        int left = (around.left + around.right - full) / 2, top = (around.top + around.bottom - tall) / 2;
        if (screen) {
            left = std::max<int>(monitor.rcWork.left, std::min<int>(left, monitor.rcWork.right - full));
            top = std::max<int>(monitor.rcWork.top, std::min<int>(top, monitor.rcWork.bottom - tall));
        }
        SetWindowPos(hwnd, nullptr, left, top, full, tall, SWP_NOZORDER | SWP_NOACTIVATE);
        wchar_t caption[160]{};
        if (owner) GetWindowTextW(owner, caption, ARRAYSIZE(caption));
        SetWindowTextW(hwnd, caption);
        if (background) {
            TitleColors(hwnd);
            for (HWND button : { keep, stop }) SetWindowSubclass(button, Hover, 3, 0);
        }
        SendMessageW(hwnd, DM_SETDEFID, IDCANCEL, 0);
        SetFocus(keep);
#ifdef PASTE_TESTS
        if (pictureQuestion) SetTimer(hwnd, 1, 400, nullptr);
#endif
        return FALSE;
    }
#ifdef PASTE_TESTS
    case WM_TIMER:
        KillTimer(hwnd, w);
        Picture(hwnd, L"close-question");
        pictureQuestion = false;
        EndDialog(hwnd, 0);
        return TRUE;
#endif
    case WM_ERASEBKGND: {
        if (!background) return FALSE;
        RECT all{};
        GetClientRect(hwnd, &all);
        Ground(reinterpret_cast<HDC>(w), all, 0, all.bottom - Scale(bandHeight));
        SetWindowLongPtrW(hwnd, DWLP_MSGRESULT, TRUE);
        return TRUE;
    }
    case WM_CTLCOLORDLG:
    case WM_CTLCOLORBTN:
        return background ? reinterpret_cast<INT_PTR>(background) : FALSE;
    case WM_CTLCOLORSTATIC: {
        if (!background) return FALSE;
        HDC dc = reinterpret_cast<HDC>(w);
        SetBkColor(dc, surface);
        SetTextColor(dc, GetDlgCtrlID(reinterpret_cast<HWND>(l)) == 101 ? ink : softInk);
        return reinterpret_cast<INT_PTR>(background);
    }
    case WM_DRAWITEM:
        if (background && l) return DrawAction(*reinterpret_cast<DRAWITEMSTRUCT*>(l));
        return FALSE;
    case WM_COMMAND:
        if (LOWORD(w) == IDCANCEL || LOWORD(w) == stopAllButton) EndDialog(hwnd, LOWORD(w) == stopAllButton ? 1 : 0);
        return TRUE;
    }
    return FALSE;
}

static bool AskClose(HWND owner, bool many)
{
    // Its words from the program, one a tab: the heading for many and for one, the sentence, Stop all, Stop, Keep going.
    const wchar_t* part[6] = { L"Stop all transfers?", L"Stop the transfer?",
        L"Files already copied or moved stay in the destination. The rest stay in their original folders.", L"Stop all", L"Stop", L"Keep going" };
    wchar_t told[1024]{};
    if (waiting[Closing]) {
        wcsncpy_s(told, waiting[Closing].get(), _TRUNCATE);
        wchar_t* next = nullptr;
        wchar_t* word = wcstok_s(told, L"\t", &next);
        for (int i = 0; i < 6 && word; i++, word = wcstok_s(nullptr, L"\t", &next)) part[i] = word;
    }
    const wchar_t* words[] = { part[many ? 0 : 1], part[2], part[many ? 3 : 4], part[5] };
    struct alignas(4) Template { DLGTEMPLATE dialog; WORD menu, type, title; };
    Template layout{};
    layout.dialog.style = WS_POPUP | WS_CAPTION | WS_SYSMENU | WS_CLIPCHILDREN | DS_MODALFRAME;
    layout.dialog.dwExtendedStyle = fromRight ? WS_EX_LAYOUTRTL : 0;
    return DialogBoxIndirectParamW(GetModuleHandleW(nullptr), &layout.dialog, owner, CloseQuestion,
        reinterpret_cast<LPARAM>(words)) == 1;
}

// This transfer stops as its own Stop stops it - a move leaves what it has not moved where it was, one that waits for its
// turn leaves the queue - and its window goes, with no report: it leaves the list at once, and nothing takes its place.
static void Close(HWND hwnd)
{
    if (closingAll) return;
    closingAll = true;
    ShowWindow(hwnd, SW_HIDE);
    TransferList::Detach();
    if (dispatch(Stop, 1, nullptr)) Leave(hwnd);
}

// To the other windows of the list of transfers.
static void TellOthers(UINT message, WPARAM w)
{
    static TransferList::Group group;
    group = {};
    if (!TransferList::joined || !EnumWindows(TransferList::Collect, reinterpret_cast<LPARAM>(&group)) || group.overflow) return;
    for (int i = 0; i < group.count; i++)
        if (group.items[i].panel != window) PostMessageW(group.items[i].panel, message, w, 0);
}

// Auto verify was turned on or off, here or in another window of the list: this copy follows while it still can, unless
// its own box was clicked. Turned on here (`now`), it also checks a copy that is done and was not checked, as Verify does.
static void FollowAuto(bool on, bool now)
{
    autoVerify = on;
    if (controls[Auto]) SendMessageW(controls[Auto], BM_SETCHECK, on ? BST_CHECKED : BST_UNCHECKED, 0);
    if (moving) return;
    if (Running() && !rechecking && controls[After] && IsWindowEnabled(controls[After]) && Checked(After) != on && (on || autoChose) &&
        dispatch(VerifyAfter, on ? 1 : 0, nullptr)) {
        SendMessageW(controls[After], BM_SETCHECK, on ? BST_CHECKED : BST_UNCHECKED, 0);
        autoChose = on;
    }
    if (on && now && phase == 4 && progressed && Recheckable() && controls[Hold])
        SendMessageW(window, WM_COMMAND, MAKEWPARAM(Hold, BN_CLICKED), reinterpret_cast<LPARAM>(controls[Hold]));
}

// The window's X, Alt+F4 and Close on its taskbar button: the whole list of transfers goes, as a window goes with all it
// holds. With nothing under way at once; with a transfer that copies, is paused or waits, after one question for all.
static void CloseAll(HWND hwnd)
{
    static TransferList::Group group;
    group = {};
    if (!TransferList::joined || !EnumWindows(TransferList::Collect, reinterpret_cast<LPARAM>(&group)) || group.overflow ||
        group.count == 0)
        group = {}, group.items[0].panel = hwnd, group.count = 1;
    int busy = 0;
    for (int i = 0; i < group.count; i++) {
        auto at = reinterpret_cast<UINT_PTR>(GetPropW(group.items[i].panel, TransferList::stage));
        if (at == 2 || at == 3 || at == 4 || at == 6) busy++;
    }
    if (busy && !AskClose(hwnd, group.count > 1)) return;
    // (the list as it is now: a transfer may have ended, or another come, while the question was open)
    TellOthers(closeAll, 0);
    Close(hwnd);
}

static INT_PTR CALLBACK Dialog(HWND hwnd, UINT message, WPARAM w, LPARAM l)
{
    switch (message) {
    case WM_WINDOWPOSCHANGING:
        if (TransferList::hidden) reinterpret_cast<WINDOWPOS*>(l)->flags &= ~SWP_SHOWWINDOW;
        return FALSE;
    case WM_WINDOWPOSCHANGED:
        // (shown, put away, minimized or back: the bar moves only while it can be seen)
        Animate();
        return FALSE;
    case TransferList::refresh:
        TransferList::Update();
        return TRUE;
    case TransferList::selectJob:
        TransferList::Update(reinterpret_cast<HWND>(w));
        if (l) TransferList::Front();
        return TRUE;
    case WM_CTLCOLORLISTBOX:
        return reinterpret_cast<INT_PTR>(background);
    case WM_ERASEBKGND: {
        if (!background) return FALSE;
        HDC dc = reinterpret_cast<HDC>(w);
        RECT all{};
        GetClientRect(hwnd, &all);
        Ground(dc, all, footTop, bandTop);
        TransferList::Erase(dc, all);
        // The box to type the folder in: a frame around the text, in the accent while the keyboard is in it.
        if (controls[Target] && (GetWindowLongPtrW(controls[Target], GWL_STYLE) & WS_VISIBLE)) {
            RECT box{};
            GetWindowRect(controls[Target], &box);
            MapWindowPoints(nullptr, hwnd, reinterpret_cast<POINT*>(&box), 2);
            InflateRect(&box, Scale(9), Scale(6));
            Rounded(dc, box, Scale(8), surface, field, GetFocus() == controls[Target] ? accent : field);
        }
        SetWindowLongPtrW(hwnd, DWLP_MSGRESULT, TRUE);
        return TRUE;
    }
    case WM_CTLCOLORDLG:
        return reinterpret_cast<INT_PTR>(background);
    case WM_CTLCOLOREDIT:
    case WM_CTLCOLORSTATIC:
    case WM_CTLCOLORBTN: {
        if (!background) return FALSE;
        int id = GetDlgCtrlID(reinterpret_cast<HWND>(l));
        HDC dc = reinterpret_cast<HDC>(w);
        SetBkColor(dc, id == Target ? field : surface);
        // Words are the text's color, and what only accompanies is quieter; amber is the bar's, never that of words.
        SetTextColor(dc, id == Source ? (phase == 4 && !progressed ? ink : softInk) :
            id == Skip || id == Destination || id == Count ? softInk : ink);
        return reinterpret_cast<INT_PTR>(id == Target ? input : background);
    }
    case WM_MEASUREITEM:
        if (w != FileRows || !l) return FALSE;
        reinterpret_cast<MEASUREITEMSTRUCT*>(l)->itemHeight = FileList::RowHeight();
        return TRUE;
    case WM_NOTIFY:
        if (w == FileRows && l) return FileList::Notify(reinterpret_cast<NMHDR*>(l));
        return FALSE;
    case WM_DRAWITEM:
        if (w == FileRows && l) return FileList::Draw(*reinterpret_cast<DRAWITEMSTRUCT*>(l));
        if (w == Clock && l) {
            const auto& item = *reinterpret_cast<DRAWITEMSTRUCT*>(l);
            AtOnce(item.hDC, item.rcItem, [&](HDC dc, const RECT& r) { PaintClock(item.hwndItem, dc, r); });
            return TRUE;
        }
        if (w == Graph && l) return FileList::DrawGraph(*reinterpret_cast<DRAWITEMSTRUCT*>(l));
        if (w == TransferList::listId && l) return TransferList::Draw(*reinterpret_cast<DRAWITEMSTRUCT*>(l));
        if (background && w && l) return DrawAction(*reinterpret_cast<DRAWITEMSTRUCT*>(l));
        return FALSE;
    case askMessage: {
        // Accept only the current in-process question, once, even in a nested message loop.
        const auto* asked = pendingQuestion.load();
        if (!asked || reinterpret_cast<LPARAM>(asked) != l ||
            !pendingQuestion.compare_exchange_strong(asked, nullptr)) return FALSE;
        if (!TransferList::hidden && !IsWindowVisible(hwnd)) ShowPainted(hwnd, SW_SHOWNOACTIVATE);
        // Keep the job list usable during a review, even if this job is in the background.
        HWND owner = TransferList::joined ? nullptr : hwnd;
        const int result = asked->review ? asked->review(owner, asked->state) :
            MessageBoxW(owner, asked->text, asked->title, MB_YESNOCANCEL | MB_ICONQUESTION);
        SetWindowLongPtrW(hwnd, DWLP_MSGRESULT, result);
        return TRUE;
    }
    case WM_INITDIALOG:
        window = controls[Title] = hwnd;
        windowGone = closingAll = false;
        initializing = true;
        Palette(hwnd);
        PasteMark(5);
        if (!Layout()) { EndDialog(hwnd, -1); return TRUE; }
        PasteMark(6);
        dispatch(Init, started ? 1 : 0, nullptr);
        PasteMark(7);
        if (!started) PastePhase(0, -1, L"");
        if (incomplete) { EndDialog(hwnd, -1); return TRUE; }
        PasteMark(8);
        initializing = false;
        // The copy ended while its window was built, with nothing to tell (see PasteQuiet): the program is
        // ending, and the window never shows.
        if (int building = 1; started && !opened.compare_exchange_strong(building, 3) && building == 2) {
            EndDialog(hwnd, 0);
            return TRUE;
        }
        if (HICON icon = static_cast<HICON>(LoadImageW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(1), IMAGE_ICON,
                GetSystemMetrics(SM_CXICON), GetSystemMetrics(SM_CYICON), LR_SHARED)))
            SendMessageW(hwnd, WM_SETICON, ICON_BIG, reinterpret_cast<LPARAM>(icon));
        if (HICON icon = static_cast<HICON>(LoadImageW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(1), IMAGE_ICON,
                GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_SHARED)))
            SendMessageW(hwnd, WM_SETICON, ICON_SMALL, reinterpret_cast<LPARAM>(icon));
        if (started) {
            // Only the initial reveal of a paste from the active Explorer window
            // can take focus. Reports for invalid selections stay in the background.
            bool front = !testing && phase != 4 && dispatch(PasteInFront, 0, nullptr);
            if (phase != 0) TransferList::Join(front);
            if (!TransferList::hidden) {
                SetWindowPos(hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW |
                    (front ? 0 : SWP_NOZORDER | SWP_NOACTIVATE));
                if (front) SetForegroundWindow(hwnd);
            }
        }
        listening.store(hwnd);
        if (listens) SetEvent(listens);
        if (testing) PostMessageW(hwnd, readyMessage, 0, 0);
        if (completed.load()) PostMessageW(hwnd, doneMessage, 0, 0);
        return FALSE;
    case WM_ACTIVATE:
        // Coming to the front, the window would start the keyboard on its first control, a file name, and
        // mark that name as selected. It starts where Focus says, once the window is in front.
        if (LOWORD(w) != WA_INACTIVE && !initializing && phase != 0 && phase != 3) PostMessageW(hwnd, focusMessage, 0, 0);
        return FALSE;
    case focusMessage:
        if (GetActiveWindow() == hwnd && phase != 0 && phase != 3) Focus();
        return TRUE;
    case WM_SYSCOMMAND:
        if ((w & 0xFFF0) != SC_CLOSE || initializing || phase == 0) return FALSE;
        CloseAll(hwnd);
        return TRUE;
    case closeAll:
        Close(hwnd);
        return TRUE;
    case autoMessage:
        FollowAuto(w != 0, false);
        return TRUE;
    case WM_CLOSE:
        if (dispatch(Stop, 0, nullptr)) Leave(hwnd);
        return TRUE;
    case WM_QUERYENDSESSION:
        // An installer asks programs to close before it replaces their files. A transfer that runs or waits
        // says no, and the installer says so. (Signing out or shutting down is not asked this way.)
        if ((l & ENDSESSION_CLOSEAPP) && ((phase >= 1 && phase <= 3) || phase == 5)) {
            SetWindowLongPtrW(hwnd, DWLP_MSGRESULT, FALSE);
            return TRUE;
        }
        return FALSE;
    case WM_TIMER:
#ifdef PASTE_TESTS
        if (w == 9) {
            KillTimer(hwnd, 9);
            PastePicture(L"report");
            PasteMark(17);
            Leave(hwnd);
            return TRUE;
        }
        if (w == 10) {
            KillTimer(hwnd, 10);
            wchar_t pictures[8];
            if (GetEnvironmentVariableW(L"ST_PICTURES", pictures, 8)) PastePicture(L"unchecked");
            if (controls[Hold]) PostMessageW(controls[Hold], BM_CLICK, 0, 0);
            return TRUE;
        }
#endif
        if (w == 3) { TransferList::Update(); return TRUE; }
        if (w == 4) { KillTimer(hwnd, 4); TransferList::Update(); return TRUE; }
        if (w == TransferList::sayTimer) { TransferList::SayAgain(); return TRUE; }
        if (w == 2) {
            if (controls[Bar]) InvalidateRect(controls[Bar], nullptr, FALSE);
            return TRUE;
        }
        if ((phase == 1 || phase == 2 || phase == 5) && dispatch(Tick, 0, nullptr) && controls[After])
            EnableWindow(controls[After], FALSE);
        return TRUE;
#ifdef PASTE_TESTS
    case reportPicture:
        // (a moment later, once Windows has composed the report)
        SetTimer(hwnd, 9, 300, nullptr);
        return TRUE;
    case listPicture: {
        // The tip of the row w, and with ST_PICTURES the window with its list of transfers and that tip ("list", "tip").
        bool shown = TransferList::list && SendMessageW(TransferList::list, TransferList::tipNow, w, 0);
        if (shown) {
            Picture(hwnd, L"list");
            Picture(TransferList::tip, L"tip");
        }
        TransferList::HideTip();
        SetWindowLongPtrW(hwnd, DWLP_MSGRESULT, shown);
        return TRUE;
    }
#endif
    case doneMessage:
        // A test of a started paste ends with its report. Paint the window once before that.
        if (testing && started) FirstPaint(hwnd);
        // 1: the copy did all it was asked and the window is not kept open, so it goes without a report.
        // (and one whose window goes with the others, stopped by its X, goes without it)
        if (dispatch(Completed, 0, nullptr) == 1 || closingAll) Leave(hwnd);
        return TRUE;
    case readyMessage:
        if (testing && (phase == 0 || started)) {
            FirstPaint(hwnd);
#ifdef PASTE_TESTS
            if (phase == 0) PastePicture(L"question");
#endif
            if (phase == 0) Input(Start);
        }
        return TRUE;
    case WM_COMMAND:
        if (initializing) return FALSE;
        if (LOWORD(w) == TransferList::listId && HIWORD(w) == LBN_SELCHANGE && TransferList::list)
            TransferList::Choose();
        else if (LOWORD(w) == Hold && phase == 5 && HIWORD(w) == BN_CLICKED)
            dispatch(StartNow, 0, nullptr);
        else if (LOWORD(w) == Hold && phase == 4 && Recheckable() && HIWORD(w) == BN_CLICKED) {
            // (set first: the engine moves the window back to its progress at once)
            rechecking = true;
            if (!dispatch(CheckNow, 0, nullptr)) rechecking = false;
        }
        else if (LOWORD(w) == Cancel && HIWORD(w) == BN_CLICKED) {
            // 1: stopped from its row in the list of transfers, its own or another window's.
            bool row = l && GetDlgCtrlID(reinterpret_cast<HWND>(l)) == TransferList::listId;
            if (dispatch(Stop, row ? 1 : 0, nullptr)) Leave(hwnd);
        }
        else if (LOWORD(w) == Hold && phase == 2 && HIWORD(w) == BN_CLICKED) {
            barPaused = dispatch(Pause, 0, nullptr) != 0;
            if (barPaused) TransferList::Say(TransferList::paused, 1);
            else TransferList::Unsay(TransferList::paused);
            for (int id : { Heading, Percent }) if (controls[id]) InvalidateRect(controls[id], nullptr, TRUE);
            if (background && customBar && controls[Bar]) {
                InvalidateRect(controls[Bar], nullptr, FALSE);
                Animate();
            }
            else if (controls[Bar]) SendMessageW(controls[Bar], PBM_SETSTATE, barPaused ? PBST_PAUSED : PBST_NORMAL, 0);
        }
        else if (LOWORD(w) == Details && phase == 4 && controls[Details] && HIWORD(w) == BN_CLICKED) {
            expanded = !expanded;
            dispatch(DetailsChanged, expanded ? 1 : 0, nullptr);
            Arrange();
        }
        else if (LOWORD(w) == Files && Copying() && HIWORD(w) == BN_CLICKED) {
            filesShown = !filesShown;
            // (the engine renames the button and says where the copy is: then the list is placed and shown)
            dispatch(FilesShown, filesShown ? 1 : 0, nullptr);
            Arrange();
        }
        else if ((LOWORD(w) == AllHold || LOWORD(w) == AllClear) && HIWORD(w) == BN_CLICKED) TransferList::Every(LOWORD(w));
        else if (LOWORD(w) == SkipFile && phase == 2 && HIWORD(w) == BN_CLICKED) FileList::Skip();
        else if (LOWORD(w) == After && HIWORD(w) == BN_CLICKED) {
            bool check = Checked(After);
            autoChose = false;
            if (!dispatch(VerifyAfter, check ? 1 : 0, nullptr)) {
                SendMessageW(controls[After], BM_SETCHECK, check ? BST_UNCHECKED : BST_CHECKED, 0);
                EnableWindow(controls[After], FALSE);
            }
        }
        else if (LOWORD(w) == Auto && HIWORD(w) == BN_CLICKED) {
            const bool on = Checked(Auto);
            dispatch(AutoVerify, on ? 1 : 0, nullptr);
            TellOthers(autoMessage, on);
            FollowAuto(on, true);
        }
        else if (LOWORD(w) == Keep && HIWORD(w) == BN_CLICKED) {
            keepOpen = Checked(Keep);
            dispatch(KeepOpen, keepOpen ? 1 : 0, nullptr);
        }
        else if (phase == 0) {
            // (the frame around the box to type in follows the keyboard)
            if (LOWORD(w) == Target && (HIWORD(w) == EN_SETFOCUS || HIWORD(w) == EN_KILLFOCUS) && background)
                Repaint();
            if (LOWORD(w) == Go && HIWORD(w) == BN_CLICKED && IsWindowEnabled(controls[Go]) &&
                (GetFocus() == controls[Target] || GetFocus() == controls[Go] || testing)) Input(Start);
            else if (LOWORD(w) == Browse && HIWORD(w) == BN_CLICKED) ChooseFolder();
            else if (LOWORD(w) == Fast && HIWORD(w) == BN_CLICKED) {
                if (Checked(Fast) && (!waiting[FastQuestion] || MessageBoxW(hwnd, waiting[FastQuestion].get(),
                    L"SpaceTide", MB_YESNO | MB_ICONWARNING | MB_DEFBUTTON2 | BoxDirection()) != IDYES))
                    SendMessageW(controls[Fast], BM_SETCHECK, BST_UNCHECKED, 0);
                Input(Changed);
            }
            else if ((LOWORD(w) == Target && HIWORD(w) == EN_CHANGE) ||
                (LOWORD(w) == Verify && HIWORD(w) == BN_CLICKED)) Input(Changed);
        }
        return TRUE;
    }
    return FALSE;
}

#ifdef PASTE_TESTS
// A hidden host receives the same list notifications as the dialog. The list of files shows six rows of a long
// transfer, follows the file being copied until a row is picked, and skips the picked file, or else the one being
// copied. The engine's rows here are numbered: row n is in state n % 5.
static int skippedForCheck = -2;
extern "C" int PasteFilesCheck(int total, FileList::Read reader, const wchar_t* states)
{
    if (window || total < 20) return 0;
    window = CreateWindowW(L"STATIC", L"", WS_POPUP, 0, 0, panelWidth, 560, nullptr, nullptr, nullptr, nullptr);
    if (!window) return 0;
    SetWindowSubclass(window, [](HWND hwnd, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR) -> LRESULT {
        if ((msg == WM_MEASUREITEM || msg == WM_DRAWITEM || msg == WM_NOTIFY) && Dialog(hwnd, msg, w, l)) return TRUE;
        return DefSubclassProc(hwnd, msg, w, l);
    }, 1, 0);
    windowDpi = static_cast<int>(GetDpiForWindow(window));
    normal = CreatePasteFont(windowDpi, 14, FW_NORMAL);
    background = input = GetSysColorBrush(COLOR_WINDOW);
    dispatch = [](int action, int flags, const wchar_t*) { if (action == SkipRow) skippedForCheck = flags; return action == SkipRow ? 1 : 0; };
    phase = 2;
    FileList::Words(states);
    FileList::PasteFiles(total, reader);
    // (a failure says which step: the check returns minus its number)
    int failed = 0, step = 0;
    auto need = [&](bool ok) { ++step; if (!ok && !failed) failed = step; };
    need(FileList::Make() && !incomplete);
    HWND list = controls[FileRows];
    if (!failed) {
        FileList::Place(0);
        need(ListView_GetItemCount(list) == total);
        need(ListView_GetCountPerPage(list) == FileList::rows);
        need(!(GetWindowLongPtrW(list, GWL_STYLE) & WS_HSCROLL));
        need(!std::wcscmp(FileList::said[4], L"Skipped"));
        // It keeps the file being copied in view, two rows from the top.
        FileList::current = total / 2;
        FileList::Follow();
        need(ListView_GetTopIndex(list) == total / 2 - 2);
        // The last file on that page needs no scrolling, even after the interval between automatic moves.
        FileList::followed = 0;
        FileList::current = total / 2 + 3;
        FileList::Follow();
        need(ListView_GetTopIndex(list) == total / 2 - 2);
        need(FileList::Changed(list) && !FileList::Changed(list));
        // A file outside the page cannot move it under the mouse, even without a selection.
        FileList::tracking = true;
        FileList::current = total - 1;
        FileList::Follow();
        need(ListView_GetTopIndex(list) == total / 2 - 2);
        SendMessageW(list, WM_MOUSELEAVE, 0, 0);
        // Until a row is picked: then it stays where it is.
        ListView_SetItemState(list, total / 2 + 3, LVIS_SELECTED, LVIS_SELECTED);
        FileList::current = total - 1;
        FileList::Follow();
        need(ListView_GetTopIndex(list) == total / 2 - 2);
        // A file that waits or is being copied can be skipped, one that is done, failed or skipped cannot.
        need(FileList::Skippable(0) && FileList::Skippable(1) && !FileList::Skippable(2) && !FileList::Skippable(3) &&
            !FileList::Skippable(4) && !FileList::Skippable(total));
        // The picked row is skipped, and then the list follows again; with no row picked, the file being copied is.
        int chosen = (total / 2 + 3) / 5 * 5;
        ListView_SetItemState(list, -1, 0, LVIS_SELECTED);
        ListView_SetItemState(list, chosen, LVIS_SELECTED, LVIS_SELECTED);
        FileList::current = 1;
        FileList::Enable();
        need(IsWindowEnabled(controls[SkipFile]) != FALSE);
        FileList::Skip();
        need(skippedForCheck == chosen && FileList::Picked() < 0);
        FileList::Skip();
        need(skippedForCheck == -1);
        ListView_SetItemState(list, 2, LVIS_SELECTED, LVIS_SELECTED);
        need(!IsWindowEnabled(controls[SkipFile]));
        // (Del is Skip this file)
        ListView_SetItemState(list, -1, 0, LVIS_SELECTED);
        ListView_SetItemState(list, 5, LVIS_SELECTED, LVIS_SELECTED);
        SendMessageW(list, WM_KEYDOWN, VK_DELETE, 0);
        need(skippedForCheck == 5);
        // The same point after scrolling down one line belongs to file 1, not file 0.
        ListView_EnsureVisible(list, 0, FALSE);
        HDC dc = GetDC(list);
        if (dc) {
            auto font = SelectObject(dc, normal);
            RECT box{};
            ListView_GetItemRect(list, 0, &box, LVIR_BOUNDS);
            RECT skip = FileList::SkipArea(dc, box);
            SelectObject(dc, font);
            ReleaseDC(list, dc);
            LPARAM point = MAKELPARAM((skip.left + skip.right) / 2, (box.top + box.bottom) / 2);
            SendMessageW(list, WM_MOUSEMOVE, 0, point);
            need(FileList::hotRow == 0 && FileList::hotSkip);
            SendMessageW(list, WM_VSCROLL, SB_LINEDOWN, 0);
            need(ListView_GetTopIndex(list) == 1);
            need(FileList::hotRow == 1 && FileList::hotSkip);
            SendMessageW(list, WM_LBUTTONDOWN, MK_LBUTTON, point);
            need(skippedForCheck == 1);
            SendMessageW(list, WM_VSCROLL, SB_LINEDOWN, 0);
            need(FileList::hotRow == 2 && !FileList::hotSkip);
        } else need(false);
        // The words of the list of transfers, sent again when a paste starts anew: never those of the text before.
        TransferList::Group none{};
        PasteText(Queue, L"{0} running\t{0} paused\t{0} queued\t{0} done\tPause all\tResume all\tClear finished");
        TransferList::Tally(none);
        need(!std::wcscmp(TransferList::said[0], L"{0} running") && !std::wcscmp(TransferList::said[6], L"Clear finished"));
        PasteText(Queue, L"{0} laufen\t{0} pausiert\t{0} warten\t{0} fertig\tAlle pausieren\tAlle fortsetzen\tFertige entfernen");
        need(!std::wcscmp(TransferList::said[0], L"{0} running"));
        TransferList::Tally(none);
        need(!std::wcscmp(TransferList::said[0], L"{0} laufen") && !std::wcscmp(TransferList::said[6], L"Fertige entfernen"));
    }
    DestroyWindow(window);
    window = controls[FileRows] = controls[Graph] = controls[SkipFile] = nullptr;
    DeleteObject(normal);
    normal = nullptr;
    FileList::line.reset();
    FileList::words.reset();
    FileList::read = nullptr;
    FileList::count = 0;
    FileList::current = -1;
    background = input = nullptr;
    dispatch = nullptr;
    phase = 0;
    FileList::handled = 0;
    return failed ? -failed : 1;
}
#endif

// test: 1 confirms at the first paint and ends with the copy, 2 ticks Verify, 4 the copy is already
// running, 8 keeps the window open, 16 preselects verification without enabling test automation.
// Developer tests use 128 to click the progress checkbox once the dialog can handle commands.
// 256 opens it with its activity shown, as Show activity or Hide activity left the last transfer.
// 512 to 2048 (test >> 9): the bar, a BarStyle (0 Windows' own). 8192 makes every corner square. 16384: Auto verify is on.
extern "C" int PasteDialog(Dispatch callback, int cut, int test)
{
    dispatch = callback;
    moving = cut != 0;
    testing = test & (3 | 32 | 128);
    started = (test & 4) != 0;
    keepOpen = (test & 8) != 0;
    verifyDefault = (test & 16) != 0;
    autoVerify = (test & 16384) != 0;
    barStyle = (test >> 9) & 7;
    if (barStyle > ChomperBar) barStyle = WindowsBar;
    customBar = barStyle != WindowsBar;
    filesShown = (test & 256) != 0;
    offerFast = (test & 4096) != 0;
    squareCorners = (test & 8192) != 0;
    INITCOMMONCONTROLSEX common = {sizeof(common), ICC_PROGRESS_CLASS};
    PasteMark(4);
    if (!InitCommonControlsEx(&common)) return -1;
    // An empty template gives us the system dialog manager without a separate resource file.
    struct alignas(4) Template { DLGTEMPLATE dialog; WORD menu, type, title; };
    Template layout{};
    // (WS_CLIPCHILDREN: the window paints around its controls, never over them, so nothing flashes
    // while the layout changes)
    layout.dialog.style = WS_POPUP | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_CLIPCHILDREN | DS_CENTER | DS_MODALFRAME;
    PTP_WORK text = CreateThreadpoolWork(PrepareText, nullptr, nullptr);
    if (text) SubmitThreadpoolWork(text);
    // In a language read from right to left Windows mirrors the window: every place in it counts from its right edge then.
    fromRight = dispatch(FromRight, 0, nullptr) != 0;
    layout.dialog.dwExtendedStyle = fromRight ? WS_EX_LAYOUTRTL : 0;
    INT_PTR result = DialogBoxIndirectParamW(GetModuleHandleW(nullptr), &layout.dialog, nullptr, Dialog, 0);
    if (text) {
        WaitForThreadpoolWorkCallbacks(text, TRUE);
        CloseThreadpoolWork(text);
    }
    DeleteObject(normal);
    DeleteObject(bold);
    if (largeFont) DeleteObject(largeFont);
    if (mediumFont) DeleteObject(mediumFont);
    if (smallFont) DeleteObject(smallFont);
    if (input) DeleteObject(input);
    if (background) DeleteObject(background);
    return static_cast<int>(result);
}

// The window on a thread of its own, so that building it never holds back the engine: the question
// while the engine reads what was picked, the progress of a paste that began at once beside its copy.
// The caller works meanwhile, then waits for PasteJoin.
static DWORD WINAPI OpenDialog(void*)
{
    // The copy goes first. Loading the controls and building the window waits until the copy
    // has finished or has run for `wait` milliseconds and so has progress worth watching.
    if (openNow && opening.wait > 0 && WaitForSingleObject(openNow, opening.wait) == WAIT_TIMEOUT && !(opening.test & 8)) {
        // A copy that is about to end has no progress worth a window that would only flash before it closes
        // itself: while the engine says it ends within a moment, the window waits a little more, at most 0.6 s.
        for (int more = 0; more < 600 && opening.callback(Soon, 0, nullptr) == 1; more += 50)
            if (WaitForSingleObject(openNow, 50) != WAIT_TIMEOUT) break;
    }
    int idle = 0;
    if (!opened.compare_exchange_strong(idle, 1)) return 0;
    dialogResult = PasteDialog(opening.callback, opening.cut, opening.test);
    return 0;
}

// The copy ended before its window was on screen, with nothing to tell: it gets none, as a paste in
// File Explorer gets none, and the caller ends the program without waiting for a window nobody would see.
// 0 when the window is on screen and shows the report instead. (A test that asks for its window gets it.)
extern "C" int PasteQuiet()
{
    int idle = 0, building = 1;
    if (!opened.compare_exchange_strong(idle, 2) &&
        (opening.wait <= 0 || (opening.test & (3 | 128)) || !opened.compare_exchange_strong(building, 2))) return 0;
    if (openNow) SetEvent(openNow);
    return 1;
}

// Review takes place on the window thread while unrelated files can keep copying.
// If there is no window the question stands alone.
extern "C" int PasteQuestion(const wchar_t* text, const wchar_t* title, Review review, void* state)
{
    if (openNow) SetEvent(openNow);
    if (dialogThread && listens) {
        HANDLE either[] = { listens, dialogThread };
        WaitForMultipleObjects(2, either, FALSE, INFINITE);
    }
    if (HWND owner = listening.load()) {
        Asked asked = { text, title, review, state };
        const Asked* empty = nullptr;
        if (!pendingQuestion.compare_exchange_strong(empty, &asked)) return review ? 0 : IDCANCEL;
        int answer = static_cast<int>(SendMessageW(owner, askMessage, 0, reinterpret_cast<LPARAM>(&asked)));
        const Asked* sent = &asked;
        if (pendingQuestion.compare_exchange_strong(sent, nullptr)) return review ? 0 : IDCANCEL;
        if (review || answer == IDYES || answer == IDNO || answer == IDCANCEL) return answer;
    }
    if (review) return review(nullptr, state);
    return MessageBoxW(nullptr, text, title, MB_YESNOCANCEL | MB_ICONQUESTION);
}

extern "C" int PasteOpen(Dispatch callback, int cut, int test, int wait)
{
    opening = { callback, cut, test, wait };
    openNow = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    listens = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    dialogThread = CreateThread(nullptr, 0, OpenDialog, nullptr, 0, nullptr);
    return dialogThread ? 1 : 0;
}

extern "C" int PasteJoin()
{
    WaitForSingleObject(dialogThread, INFINITE);
    CloseHandle(dialogThread);
    dialogThread = nullptr;
    return dialogResult;
}
