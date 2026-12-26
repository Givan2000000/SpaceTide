// The files of the running transfer, shown when asked for (Show activity, under the full paths): those done, the ones
// being copied and the next ones, failed and skipped ones as well, then those being checked and checked, under a graph of
// its speed so far. Both go from one edge of the window's part to the other. A transfer that is done keeps them, and its
// graph shows all of it. The list is virtual: Windows asks the engine for a row only when it draws it, so a million files
// cost it nothing more than ten do. Skip this file skips the row picked in it, or else the file being copied; the row
// under the mouse has a Skip of its own.
namespace FileList
{
// state, text: name \t folder under the destination \t size. Null buffer: just the state. -1: no such row.
using Read = int (*)(int, wchar_t*, int);
static Read read;
static int count, current = -1;
constexpr int capacity = 2048, rows = 6;
static Text line;
// What each state is called (Waiting, Copying, Done, Failed, Skipped, Verifying, Verified), then the heads of the columns
// (Name, Size, Status) and the Skip of a row, from one text of the engine's.
constexpr int states = 7, texts = states + 4;
static Text words;
static const wchar_t* said[texts];
static int stateWidth, stateDpi;
static RECT skipWord;
// The graph: the speed over the last minute of copying, or all of it once it is done (see TransferSpeed). Each point
// two numbers: where it starts, a share of the width, and its speed, a share of the top. Its scale: the speeds of the
// lines across it from the base up, and the marks along its bottom, round times of copying, each where it is in
// thousandths of the width.
constexpr int most = 160, mostLines = 8, mostMarks = 8;
static float points[2 * most];
static int shown, lines, marks;
static wchar_t speeds[mostLines + 1][24], times[mostMarks][16];
static int markAt[mostMarks];
// Whether the list keeps the file being copied in view: until the user picks a row or scrolls, and again a while after.
static ULONGLONG handled, followed;
static int lastTop = -1, lastStates[rows];

static int RowHeight() { return Scale(28); }
// (as many rows as there are files, at most six)
static int Height() { return std::clamp(count, 1, rows) * RowHeight(); }
// (each with the hard line it begins with, the heads of the columns also with the one under them)
constexpr int graphHeight = 114, headHeight = 32;
// The columns, from the window's left edge: the files' names (and folders), their sizes and what became of them. The
// scroll mark has the room at the right to itself.
constexpr int nameLeft = margin + 22, stateLeft = 424, stateRight = panelWidth - margin, columnGap = 16, lane = panelWidth - 14;
// The row under the mouse, and whether the mouse is on its Skip.
static POINT pointer;
static int hotRow = -1;
static bool hotSkip, tracking;

static void Words(const wchar_t* text)
{
    size_t length = std::wcslen(text) + 1;
    stateWidth = 0;
    words.reset(new (std::nothrow) wchar_t[length]);
    if (!words) return;
    std::wmemcpy(words.get(), text, length);
    wchar_t* at = words.get();
    for (int n = 0; n < texts; n++) {
        said[n] = at;
        wchar_t* tab = std::wcschr(at, L'\t');
        if (!tab) { for (int k = n + 1; k < texts; k++) said[k] = L""; break; }
        *tab = 0;
        at = tab + 1;
    }
}

static const wchar_t* Word(int n)
{
    if (!words && waiting[States]) Words(waiting[States].get());
    return said[n] ? said[n] : L"";
}

// Where the column of the states begins: it is as wide as its longest word, which some languages need, and leaves most of
// the row to the names.
static int StateLeft(HDC dc)
{
    if (!stateWidth || stateDpi != windowDpi) {
        stateDpi = windowDpi;
        stateWidth = Scale(stateRight - stateLeft);
        auto old = SelectObject(dc, normal);
        for (int n = 0; n < states; n++) {
            SIZE size{};
            if (GetTextExtentPoint32W(dc, Word(n), static_cast<int>(std::wcslen(Word(n))), &size))
                stateWidth = std::clamp<int>(size.cx + 1, stateWidth, Scale(150));
        }
        SIZE size{};
        GetTextExtentPoint32W(dc, Word(states + 3), static_cast<int>(std::wcslen(Word(states + 3))), &size);
        int left = Scale(stateRight) - stateWidth;
        skipWord = { left, 0, std::min(left + static_cast<int>(size.cx), Scale(stateRight)), size.cy };
        SelectObject(dc, old);
    }
    return Scale(stateRight) - stateWidth;
}

// state: -1 when there is no such row. The text is split in place at its tabs.
static int Row(int index, const wchar_t*& name, const wchar_t*& where, const wchar_t*& size)
{
    name = where = size = L"";
    if (!read || !line || index < 0 || index >= count) return -1;
    int state = read(index, line.get(), capacity);
    if (state < 0 || state >= states) return -1;
    wchar_t* text = line.get();
    name = text;
    if (wchar_t* tab = std::wcschr(text, L'\t')) {
        *tab = 0;
        where = tab + 1;
        if (wchar_t* second = std::wcschr(tab + 1, L'\t')) { *second = 0; size = second + 1; }
    }
    return state;
}

// Check the visible rows without formatting their names, paths and sizes again on every tick.
static int State(int index) { return read && index >= 0 && index < count ? read(index, nullptr, 0) : -1; }

static bool Changed(HWND list)
{
    int first = ListView_GetTopIndex(list);
    bool changed = first != lastTop;
    lastTop = first;
    for (int k = 0; k < rows && k < count - first; k++) {
        int state = State(first + k);
        if (state != lastStates[k]) changed = true;
        lastStates[k] = state;
    }
    return changed;
}

// A file that waits or is being copied can be skipped.
static bool Skippable(int index)
{
    int state = State(index);
    return state == 0 || state == 1;
}

static int Picked()
{
    HWND list = controls[FileRows];
    return list ? ListView_GetNextItem(list, -1, LVNI_SELECTED) : -1;
}

// The button skips the row picked in the list, or else the file being copied: it can be used when one of them can be.
static void Enable()
{
    if (!controls[SkipFile]) return;
    int row = Picked();
    EnableWindow(controls[SkipFile], phase == 2 && (row >= 0 ? Skippable(row) : current >= 0 && Skippable(current)));
}

// The screen reader's text of a row: its name, where it goes and what became of it.
static INT_PTR Notify(NMHDR* notice)
{
    if (notice->hwndFrom != controls[FileRows]) return FALSE;
    if (notice->code == LVN_GETDISPINFOW) {
        auto& item = reinterpret_cast<NMLVDISPINFOW*>(notice)->item;
        if ((item.mask & LVIF_TEXT) && item.pszText && item.cchTextMax > 0) {
            const wchar_t *name, *where, *size;
            int state = Row(item.iItem, name, where, size);
            if (state < 0) item.pszText[0] = 0;
            else _snwprintf_s(item.pszText, item.cchTextMax, _TRUNCATE, L"%s%s%s, %s, %s", name, *where ? L", " : L"", where, size,
                Word(state));
        }
        return TRUE;
    }
    if (notice->code == LVN_ITEMCHANGED) {
        Enable();
        return TRUE;
    }
    return FALSE;
}

// A file name cut in its middle, its ending kept (as in the list of what was picked before).
static int Filename(HDC dc, wchar_t* name, int length, int width)
{
    const wchar_t* dot = std::wcsrchr(name, L'.');
    if (!dot || dot == name || length - (dot - name) > 12) return length;
    SIZE size{}, ending{}, mark{};
    if (GetTextExtentPoint32W(dc, name, length, &size) && size.cx <= width) return length;
    int stem = static_cast<int>(dot - name);
    int fit = 0, suffix = length - stem;
    if (!GetTextExtentPoint32W(dc, dot, suffix, &ending) || !GetTextExtentPoint32W(dc, L"\u2026", 1, &mark) ||
        ending.cx + mark.cx >= width || !GetTextExtentExPointW(dc, name, stem, width - ending.cx - mark.cx, &fit, nullptr, &size) ||
        fit >= stem) return length;
    if (fit && IS_HIGH_SURROGATE(name[fit - 1])) --fit;
    name[fit] = L'\u2026';
    std::wmemmove(name + fit + 1, dot, suffix);
    return fit + 1 + suffix;
}

static bool Scrolls() { return count > rows; }

// The Skip of a row, in place of its state while the mouse is on the row: from the list's left edge.
static RECT SkipArea(HDC dc, const RECT& row)
{
    StateLeft(dc);
    RECT box = skipWord;
    OffsetRect(&box, 0, (row.top + row.bottom - box.bottom) / 2);
    return box;
}

// A name or a size runs from left to right, but for a name with letters that are written from right to left. (In a
// mirrored window DT_RTLREADING says "the other reading", which there is from left to right.)
static UINT Reading(const wchar_t* text)
{
    if (!fromRight) return 0;
    for (; *text; ++text)
        if ((*text >= 0x590 && *text <= 0x8FF) || (*text >= 0xFB1D && *text <= 0xFDFF) || (*text >= 0xFE70 && *text <= 0xFEFC)) return 0;
    return DT_RTLREADING;
}

// One row: a sign of what became of the file, its name, the folder it goes to, its size and the word for its state. The
// file being copied or checked stands out in the text's own color, one that is done says so in green, one that failed in
// the color of care, and what waits stays quiet. The picked row is the deep blue of every chosen row of the program.
static INT_PTR Draw(const DRAWITEMSTRUCT& row)
{
    const wchar_t *name, *where, *size;
    const int index = static_cast<int>(row.itemID);
    int state = Row(index, name, where, size);
    HDC dc = row.hDC;
    int saved = SaveDC(dc);
    RECT box = row.rcItem;
    const bool selected = (row.itemState & ODS_SELECTED) != 0, over = index == hotRow, busy = state == 1 || state == 5;
    COLORREF under = background ? (selected ? pickFill : over ? Mix(surface, veil, 26) : surface) :
        GetSysColor(selected ? COLOR_HIGHLIGHT : COLOR_WINDOW);
    SetDCBrushColor(dc, under);
    FillRect(dc, &box, static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
    if (state >= 0) {
        auto color = [&](COLORREF theme, COLORREF chosen) {
            return background ? selected ? chosen : theme : GetSysColor(selected ? COLOR_HIGHLIGHTTEXT : COLOR_WINDOWTEXT);
        };
        const COLORREF tone = color(busy ? accent : state == 3 ? warning : state == 2 || state == 6 ? success : muted, onPick);
        SetBkMode(dc, TRANSPARENT);
        const UINT one = DT_SINGLELINE | DT_NOPREFIX | DT_VCENTER;
        const int middle = (box.top + box.bottom) / 2;
        // (waiting files have no sign: the list stays quiet below the file being copied)
        if (state != 0) {
            RECT sign{ Scale(margin), middle - Scale(7), Scale(margin + 14), middle + Scale(7) };
            static constexpr int kinds[states] = { 0, 1, 3, 2, 4, 1, 7 };
            Sign(dc, sign, kinds[state], tone, under);
        }
        SelectObject(dc, normal);
        RECT text = box;
        text.left = StateLeft(dc);
        text.right = Scale(stateRight);
        const int sizes = text.left - Scale(columnGap);
        if (over && phase == 2 && (state == 0 || state == 1) && background) {
            // (a word that can be clicked: a plate under it once the mouse is on it, as under the app's)
            RECT skip = SkipArea(dc, box);
            if (hotSkip) {
                RECT around{ skip.left - Scale(8), box.top + Scale(2), skip.right + Scale(8), box.bottom - Scale(2) };
                const COLORREF fill = Mix(under, color(ink, onPick), 48);
                Rounded(dc, around, Scale(7), under, fill, fill);
            }
            SetTextColor(dc, color(ink, onPick));
            DrawTextW(dc, Word(states + 3), -1, &skip, one | DT_END_ELLIPSIS);
        } else {
            SetTextColor(dc, busy ? color(ink, onPick) : tone);
            DrawTextW(dc, Word(state), -1, &text, one | DT_END_ELLIPSIS);
        }
        text.right = sizes;
        text.left = text.right - Scale(76);
        SetTextColor(dc, color(busy ? ink : softInk, onPick));
        DrawTextW(dc, size, -1, &text, one | DT_RIGHT | Reading(size));
        int left = Scale(nameLeft), end = text.left - Scale(12);
        bool folder = *where != 0;
        int split = folder ? left + MulDiv(end - left, 62, 100) : end;
        if (folder) {
            text.left = split + Scale(12);
            text.right = end;
            SetTextColor(dc, color(muted, onPickSoft));
            DrawTextW(dc, where, -1, &text, one | DT_PATH_ELLIPSIS | DT_END_ELLIPSIS | (fromRight ? DT_RTLREADING : 0));
        }
        text.left = left;
        text.right = split;
        SetTextColor(dc, color(state == 0 ? softInk : state == 3 ? warning : ink, onPick));
        SelectObject(dc, busy && mediumFont ? mediumFont : normal);
        auto* leaf = const_cast<wchar_t*>(name);
        DrawTextW(dc, leaf, Filename(dc, leaf, static_cast<int>(std::wcslen(leaf)), text.right - text.left), &text, one | DT_END_ELLIPSIS | Reading(leaf));
    }
    // (the dotted mark shows once the keyboard is in use, as everywhere in Windows)
    if ((row.itemState & ODS_FOCUS) && !(SendMessageW(row.hwndItem, WM_QUERYUISTATE, 0, 0) & UISF_HIDEFOCUS))
        DrawFocusRect(dc, &row.rcItem);
    RestoreDC(dc, saved);
    return TRUE;
}

// row: the one to skip; -1 the file being copied.
static void Skip(int row)
{
    if (dispatch(SkipRow, row, nullptr) && row >= 0) {
        // (the list follows the file being copied again)
        ListView_SetItemState(controls[FileRows], -1, 0, LVIS_SELECTED);
        handled = 0;
    }
    if (controls[FileRows]) InvalidateRect(controls[FileRows], nullptr, FALSE);
    Enable();
}

static void Skip() { Skip(Picked()); }

// Moves the list without painting on the way: Windows would move what is on screen first, the scroll mark with the rows,
// and paint the rest after. The whole list is painted once, in its new place (see Events).
template <typename Move> static auto Still(HWND list, Move move)
{
    SendMessageW(list, WM_SETREDRAW, FALSE, 0);
    auto result = move();
    SendMessageW(list, WM_SETREDRAW, TRUE, 0);
    InvalidateRect(list, nullptr, FALSE);
    return result;
}

// The scroll mark, over the rows Windows drew.
static void Over(HDC dc, int top, int height, bool dragging)
{
    if (!Scrolls()) return;
    int saved = SaveDC(dc);
    RECT side{ Scale(lane), 0, Scale(panelWidth), Height() };
    FillRect(dc, &side, background);
    RECT mark{ Scale(lane + 5), top + Scale(2), Scale(lane + 9), top + height - Scale(2) };
    COLORREF shade = dragging ? accent : Mix(surface, fieldLine, 170);
    Rounded(dc, mark, Scale(2), surface, shade, shade);
    RestoreDC(dc, saved);
}

// Which row the mouse is on, and whether on its Skip. false: nothing changed.
static bool Point(HWND list, int x, int y)
{
    LVHITTESTINFO hit{};
    hit.pt = pointer = { x, y };
    int row = x >= 0 && x < Scale(Scrolls() ? lane : panelWidth) ? ListView_HitTest(list, &hit) : -1;
    bool skip = false;
    if (row >= 0 && phase == 2) {
        // The same horizontal range in every row, measured with the state column once per DPI and language.
        if (!stateWidth || stateDpi != windowDpi)
            if (HDC dc = GetDC(list)) {
                StateLeft(dc);
                ReleaseDC(list, dc);
            }
        skip = stateWidth && stateDpi == windowDpi && x >= skipWord.left - Scale(8) &&
            x < skipWord.right + Scale(8) && Skippable(row);
    }
    if (row == hotRow && skip == hotSkip) return false;
    hotRow = row;
    hotSkip = skip;
    return true;
}

static LRESULT CALLBACK Events(HWND list, UINT msg, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    if (msg == WM_NCDESTROY) RemoveWindowSubclass(list, Events, 1);
    if (msg == WM_MOUSELEAVE || msg == WM_NCDESTROY || (msg == WM_SHOWWINDOW && !w)) {
        tracking = false;
        if (hotRow >= 0 && msg == WM_MOUSELEAVE) InvalidateRect(list, nullptr, FALSE);
        hotRow = -1;
        hotSkip = false;
    }
    if (msg == WM_MOUSEMOVE && !tracking) {
        TRACKMOUSEEVENT leave{ sizeof(leave), TME_LEAVE, list, 0 };
        tracking = TrackMouseEvent(&leave) != FALSE;
    }
    if (msg == WM_MOUSEWHEEL || msg == WM_VSCROLL || msg == WM_LBUTTONDOWN || msg == WM_KEYDOWN) handled = GetTickCount64();
    if (msg == WM_KEYDOWN && w == VK_DELETE) { Skip(); return 0; }
    // (one row at a time: a skip is for one file)
    if (msg == WM_KEYDOWN && w == 'A' && GetKeyState(VK_CONTROL) < 0) return 0;
    if (msg == WM_CHAR && w == 1) return 0;
    if (background) {
        // Windows owns the rows, scrolling, key selection and the wheel. Over what it draws goes, for a long list, a slim
        // scroll mark in the window's colors: all of it drawn out of sight first and put on screen at once, so that
        // nothing flickers as the rows change or move.
        static int drag = -1;
        if (msg == WM_CAPTURECHANGED) drag = -1;
        if (msg == WM_ERASEBKGND) return TRUE;
        // A wheel or key can move another file under a stationary mouse. Hit-test again before skipping it.
        if ((msg == WM_LBUTTONDOWN || (msg == WM_MOUSEMOVE && drag < 0)) &&
            Point(list, static_cast<short>(LOWORD(l)), static_cast<short>(HIWORD(l))))
            InvalidateRect(list, nullptr, FALSE);
        if (msg == WM_SETCURSOR && hotSkip) {
            SetCursor(LoadCursorW(nullptr, IDC_HAND));
            return TRUE;
        }
        if (msg == WM_LBUTTONDOWN && hotSkip && hotRow >= 0) {
            Skip(hotRow);
            return 0;
        }
        if (msg == WM_MOUSEWHEEL || msg == WM_VSCROLL || msg == WM_KEYDOWN) {
            auto result = Still(list, [&] { return DefSubclassProc(list, msg, w, l); });
            if (hotRow >= 0) Point(list, pointer.x, pointer.y);
            return result;
        }
        bool paint = msg == WM_PAINT || msg == WM_PRINTCLIENT, many = Scrolls();
        if (paint || (many && (((msg == WM_LBUTTONDOWN || msg == WM_LBUTTONDBLCLK) && static_cast<short>(LOWORD(l)) >= Scale(lane)) ||
            (drag >= 0 && (msg == WM_LBUTTONUP || msg == WM_MOUSEMOVE))))) {
            int first = ListView_GetTopIndex(list), range = std::max(1, count - rows);
            int height = std::max(Scale(22), static_cast<int>(static_cast<long long>(Height()) * rows / std::max(rows, count)));
            int travel = Height() - height;
            int top = static_cast<int>(static_cast<long long>(travel) * first / range);
            if (msg == WM_PRINTCLIENT) {
                auto result = DefSubclassProc(list, msg, w, l);
                Over(reinterpret_cast<HDC>(w), top, height, drag >= 0);
                return result;
            }
            if (paint) {
                PAINTSTRUCT sheet{};
                HDC dc = BeginPaint(list, &sheet);
                RECT all{};
                GetClientRect(list, &all);
                HDC hidden = dc ? CreateCompatibleDC(dc) : nullptr;
                HBITMAP picture = hidden ? CreateCompatibleBitmap(dc, all.right, all.bottom) : nullptr;
                if (picture) {
                    auto old = SelectObject(hidden, picture);
                    DefSubclassProc(list, WM_PRINTCLIENT, reinterpret_cast<WPARAM>(hidden), PRF_CLIENT | PRF_ERASEBKGND);
                    Over(hidden, top, height, drag >= 0);
                    BitBlt(dc, 0, 0, all.right, all.bottom, hidden, 0, 0, SRCCOPY);
                    SelectObject(hidden, old);
                    DeleteObject(picture);
                }
                if (hidden) DeleteDC(hidden);
                EndPaint(list, &sheet);
                // (without a picture to draw into: Windows' own painting, the marks over it)
                if (!picture) {
                    InvalidateRect(list, nullptr, FALSE);
                    auto result = DefSubclassProc(list, WM_PAINT, 0, 0);
                    if (HDC direct = GetDC(list)) {
                        Over(direct, top, height, drag >= 0);
                        ReleaseDC(list, direct);
                    }
                    return result;
                }
                return 0;
            }
            int y = static_cast<short>(HIWORD(l));
            if (msg == WM_LBUTTONUP) ReleaseCapture();
            else if (msg == WM_MOUSEMOVE) {
                int target = static_cast<int>(static_cast<long long>(std::clamp(y - drag, 0, travel)) * range / std::max(1, travel));
                if (target != first) Still(list, [&] { return ListView_EnsureVisible(list, target > first ? target + rows - 1 : target, FALSE); });
            } else if (y < top || y >= top + height) {
                Still(list, [&] { return SendMessageW(list, WM_VSCROLL, y < top ? SB_PAGEUP : SB_PAGEDOWN, 0); });
            } else {
                drag = y - top;
                SetCapture(list);
            }
            InvalidateRect(list, nullptr, FALSE);
            return 0;
        }
    }
    return DefSubclassProc(list, msg, w, l);
}

// The graph of the speed, as a chart on the darker ground, and under it the heads of the files' columns: while it copies
// the last minute, now at the right edge, and once it is done all of it. Lines across it at round speeds, said at the left, the base at 0; round times of copying marked
// along the bottom, with quiet lines up from them. Drawn out of sight and put on screen at once.
static void PaintGraph(HDC dc, const RECT& r)
{
    COLORREF under = background ? groundFill : GetSysColor(COLOR_WINDOW), stroke = background ? accent : GetSysColor(COLOR_HIGHLIGHT);
    auto brush = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
    int saved = SaveDC(dc);
    SetBkMode(dc, TRANSPARENT);
    const int foot = r.bottom - Scale(headHeight);
    RECT sky{ r.left, r.top, r.right, foot }, head{ r.left, foot, r.right, r.bottom };
    SetDCBrushColor(dc, under);
    FillRect(dc, &sky, brush);
    FillRect(dc, &head, background ? background : GetSysColorBrush(COLOR_WINDOW));
    const int thick = background ? Scale(ruleHeight) : 1;
    SetDCBrushColor(dc, background ? sectionLine : GetSysColor(COLOR_WINDOWTEXT));
    for (int y : { static_cast<int>(r.top), foot, static_cast<int>(r.bottom) - thick }) {
        RECT edgeLine{ r.left, y, r.right, y + thick };
        FillRect(dc, &edgeLine, brush);
    }
    SelectObject(dc, normal);
    SetTextColor(dc, background ? softInk : GetSysColor(COLOR_WINDOWTEXT));
    const int state = StateLeft(dc), sizes = state - Scale(columnGap);
    const int heads[][2] = { { Scale(nameLeft), sizes - Scale(80) }, { sizes - Scale(76), sizes }, { state, Scale(stateRight) } };
    for (int i = 0; i < 3; i++) {
        // (this picture runs from left to right, the rows under it as the window does)
        RECT place{ fromRight ? r.right - heads[i][1] : r.left + heads[i][0], foot + thick, fromRight ? r.right - heads[i][0] : r.left + heads[i][1], r.bottom - thick };
        DrawTextW(dc, Word(states + i), -1, &place,
            DT_SINGLELINE | DT_NOPREFIX | DT_VCENTER | DT_END_ELLIPSIS | ((i == 1) != fromRight ? DT_RIGHT : 0) | (fromRight ? DT_RTLREADING : 0));
    }
    SelectObject(dc, smallFont ? smallFont : normal);
    // (the speeds as wide as the widest of them, at the left; the times under the plot; the plot has the rest, with
    // room above it for half the top speed's height)
    TEXTMETRICW metrics{};
    GetTextMetricsW(dc, &metrics);
    int textHeight = metrics.tmHeight, labels = 0;
    for (int i = 0; i <= lines; i++) {
        SIZE size{};
        GetTextExtentPoint32W(dc, speeds[i], static_cast<int>(std::wcslen(speeds[i])), &size);
        labels = std::max(labels, static_cast<int>(size.cx));
    }
    RECT plot{ r.left + Scale(margin) + (labels ? labels + Scale(8) : 0), r.top + Scale(10) + textHeight / 2, r.right - Scale(margin),
        foot - Scale(8) - textHeight - Scale(4) };
    int width = plot.right - plot.left, height = plot.bottom - plot.top;
    COLORREF base = background ? Mix(groundFill, partLine, 230) : GetSysColor(COLOR_GRAYTEXT);
    COLORREF grid = background ? Mix(groundFill, partLine, 150) : GetSysColor(COLOR_GRAYTEXT);
    COLORREF fill = background ? Mix(groundFill, accent, 70) : GetSysColor(COLOR_HIGHLIGHT);
    if (width > 0 && height > 0) {
        // Drawn twice as large and brought down to size, so that its edges are smooth (as Sign is).
        constexpr int twice = 2;
        HDC large = CreateCompatibleDC(dc);
        HBITMAP picture = large ? CreateCompatibleBitmap(dc, width * twice, height * twice) : nullptr;
        if (picture) {
            auto old = SelectObject(large, picture);
            int wide = width * twice, high = height * twice, thin = twice;
            RECT all{ 0, 0, wide, high };
            SetDCBrushColor(large, under);
            FillRect(large, &all, brush);
            SelectObject(large, brush);
            // (the lines across at each speed and up from each time; the base stronger)
            auto across = [&](int i) { return lines ? (high - thin) - static_cast<int>(std::lround((high - thin) * static_cast<double>(i) / lines)) : high - thin; };
            auto up = [&](int k) { return std::clamp(static_cast<int>(std::lround(wide * markAt[k] / 1000.0)), 0, wide - thin); };
            auto drawGrid = [&](HDC on, COLORREF color) {
                SetDCBrushColor(on, color);
                for (int i = 1; i <= lines; i++) {
                    RECT band{ 0, across(i), wide, across(i) + thin };
                    FillRect(on, &band, brush);
                }
                for (int k = 0; k < marks; k++) {
                    RECT band{ up(k), 0, up(k) + thin, high };
                    FillRect(on, &band, brush);
                }
            };
            drawGrid(large, grid);
            POINT shape[most * 2 + 2];
            int n = 0;
            if (shown > 0 && lines > 0) {
                auto x = [&](int i) { return i >= shown ? wide : static_cast<int>(std::lround(wide * std::clamp(points[2 * i], 0.0f, 1.0f))); };
                auto y = [&](float v) { return static_cast<int>((high - thin) * (1 - std::clamp(v, 0.0f, 1.0f))) + thin / 2; };
                shape[n++] = { 0, high };
                for (int i = 0; i < shown; i++) {
                    shape[n++] = { x(i), y(points[2 * i + 1]) };
                    shape[n++] = { x(i + 1), y(points[2 * i + 1]) };
                }
                shape[n++] = { wide, high };
                SelectObject(large, GetStockObject(NULL_PEN));
                SetDCBrushColor(large, fill);
                Polygon(large, shape, n);
                // (the lines go on through the speed, a little brighter than it)
                if (background) {
                    if (HRGN area = CreatePolygonRgn(shape, n, WINDING)) {
                        SelectClipRgn(large, area);
                        drawGrid(large, Mix(groundFill, accent, 110));
                        SelectClipRgn(large, nullptr);
                        DeleteObject(area);
                    }
                }
            }
            SetDCBrushColor(large, base);
            RECT bottom{ 0, high - thin, wide, high };
            FillRect(large, &bottom, brush);
            if (n > 0) {
                HPEN pen = CreatePen(PS_SOLID, twice * Scale(2) / 2 + 1, stroke);
                if (pen) {
                    auto oldPen = SelectObject(large, pen);
                    Polyline(large, shape + 1, n - 2);
                    SelectObject(large, oldPen);
                    DeleteObject(pen);
                }
            }
            int mode = SetStretchBltMode(dc, HALFTONE);
            POINT origin{};
            SetBrushOrgEx(dc, 0, 0, &origin);
            StretchBlt(dc, plot.left, plot.top, width, height, large, 0, 0, wide, high, SRCCOPY);
            SetBrushOrgEx(dc, origin.x, origin.y, nullptr);
            SetStretchBltMode(dc, mode);
            SelectObject(large, old);
            DeleteObject(picture);
        }
        if (large) DeleteDC(large);
        if (!picture) {
            SetDCBrushColor(dc, base);
            RECT rule{ plot.left, plot.bottom - 1, plot.right, plot.bottom };
            FillRect(dc, &rule, brush);
        }
    }
    // (each speed at the left of its line, in the middle of its height; each time under its mark, kept inside the plot)
    SetTextColor(dc, background ? muted : GetSysColor(COLOR_WINDOWTEXT));
    for (int i = 0; i <= lines && height > 0; i++) {
        int middle = plot.bottom - 1 - static_cast<int>(std::lround((height - 1) * static_cast<double>(i) / std::max(lines, 1)));
        RECT label{ r.left + Scale(8), middle - textHeight, plot.left - Scale(8), middle + textHeight };
        DrawTextW(dc, speeds[i], -1, &label, DT_SINGLELINE | DT_NOPREFIX | DT_RIGHT | DT_VCENTER);
    }
    for (int k = 0; k < marks && width > 0; k++) {
        SIZE size{};
        GetTextExtentPoint32W(dc, times[k], static_cast<int>(std::wcslen(times[k])), &size);
        int at = plot.left + static_cast<int>(std::lround(width * markAt[k] / 1000.0));
        int left = std::clamp(at - static_cast<int>(size.cx) / 2, static_cast<int>(plot.left), std::max(static_cast<int>(plot.left), static_cast<int>(plot.right - size.cx)));
        RECT label{ left, plot.bottom + Scale(4), left + size.cx, plot.bottom + Scale(4) + textHeight };
        DrawTextW(dc, times[k], -1, &label, DT_SINGLELINE | DT_NOPREFIX | DT_NOCLIP);
    }
    RestoreDC(dc, saved);
}

static INT_PTR DrawGraph(const DRAWITEMSTRUCT& item)
{
    const RECT& r = item.rcItem;
    int width = r.right - r.left, height = r.bottom - r.top;
    HDC hidden = width > 0 && height > 0 ? CreateCompatibleDC(item.hDC) : nullptr;
    HBITMAP picture = hidden ? CreateCompatibleBitmap(item.hDC, width, height) : nullptr;
    if (!picture) {
        if (hidden) DeleteDC(hidden);
        PaintGraph(item.hDC, r);
        return TRUE;
    }
    auto old = SelectObject(hidden, picture);
    RECT all{ 0, 0, width, height };
    // (time runs from left to right in it in every language, as in the desktop program's)
    if (fromRight) Upright(hidden, item.hDC, true);
    PaintGraph(hidden, all);
    if (fromRight) Upright(hidden, item.hDC, false);
    BitBlt(item.hDC, r.left, r.top, width, height, hidden, 0, 0, SRCCOPY);
    SelectObject(hidden, old);
    DeleteObject(picture);
    DeleteDC(hidden);
    return TRUE;
}

// The graph and the list from top (a point of the screen) on; returns where they end.
static int Place(int top)
{
    HWND list = controls[FileRows];
    if (!list) return top;
    const int graph = Scale(graphHeight + headHeight), width = Scale(panelWidth);
    Put(Graph, 0, top, width, graph);
    // Keep the system scrollbar for High Contrast. Otherwise clip it outside our own mark.
    int bar = Scrolls() ? GetSystemMetricsForDpi(SM_CXVSCROLL, windowDpi) : 0;
    Put(FileRows, 0, top + graph, width + (background ? bar : 0), Height());
    if (background) {
        HRGN clip = CreateRectRgn(0, 0, width, Height());
        if (clip && !SetWindowRgn(list, clip, FALSE)) DeleteObject(clip);
    }
    ListView_SetColumnWidth(list, 0, width - (background ? 0 : bar) - 1);
    return top + graph + Height();
}

static bool Make()
{
    if (controls[FileRows]) return true;
    INITCOMMONCONTROLSEX common{sizeof(common), ICC_LISTVIEW_CLASSES};
    line.reset(new (std::nothrow) wchar_t[capacity]);
    if (!line || !InitCommonControlsEx(&common)) return false;
    HWND list = ::Make(FileRows);
    if (!list || !::Make(Graph) || !::Make(SkipFile)) return false;
    if (background) {
        ListView_SetBkColor(list, surface);
        ListView_SetTextBkColor(list, surface);
    }
    LVCOLUMNW column{};
    column.mask = LVCF_WIDTH;
    column.cx = Scale(480);
    ListView_SetExtendedListViewStyle(list, LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER);
    ListView_SetUnicodeFormat(list, TRUE);
    if (!SetWindowSubclass(list, Events, 1, 0) || ListView_InsertColumn(list, 0, &column) != 0) return false;
    ListView_SetItemCountEx(list, count, LVSICF_NOINVALIDATEALL);
    return true;
}

// Leave the page still while it is being read. Only move once the active file has left it, and at most
// once per 600 ms even if a different worker leads on every tick (as in TransferFiles).
static void Follow()
{
    HWND list = controls[FileRows];
    if (!list || current < 0 || current >= count || tracking || GetCapture() == list || Picked() >= 0) return;
    int first = ListView_GetTopIndex(list);
    if (current >= first && current - first < rows) return;
    ULONGLONG now = GetTickCount64();
    if ((handled && now - handled < 4000) || (followed && now - followed < 600)) return;
    followed = now;
    int want = std::clamp(current - 2, 0, std::max(0, count - rows));
    // (a row made visible from above comes in at the top, from below at the bottom: exact, where a scroll by
    // pixels over a long list is not)
    if (want != first) Still(list, [&] { return ListView_EnsureVisible(list, want > first ? want + rows - 1 : want, FALSE); });
}

// The engine's word: what the window shows of a row. Before the files are shown, nothing is asked.
extern "C" void PasteFiles(int total, Read reader)
{
    read = reader;
    handled = followed = 0;
    lastTop = -1;
    count = std::max(0, total);
    if (controls[FileRows]) ListView_SetItemCountEx(controls[FileRows], count, LVSICF_NOINVALIDATEALL | LVSICF_NOSCROLL);
}

// Each moment while the files are shown: the row being copied (or -1), the graph so far (n points, two numbers each) and
// its scale: the speeds of its lines from the base up, a tab between them, then a line break and its marks, each where it
// is in thousandths of the width, a space and its time (see TransferSpeed.Axes).
static void GraphNow(const float* values, int n, const wchar_t* scale)
{
    shown = std::clamp(n, 0, most);
    if (values && shown) std::memcpy(points, values, 2 * shown * sizeof(float));
    lines = marks = 0;
    for (auto& speed : speeds) speed[0] = 0;
    if (const wchar_t* from = scale) {
        // (the speeds, up to the line break; any beyond room are left out, as is the end of a word too long)
        int speedCount = 0;
        while (*from && *from != L'\n') {
            size_t length = std::wcscspn(from, L"\t\n");
            if (speedCount <= mostLines) wcsncpy_s(speeds[speedCount++], from, std::min(length, _countof(speeds[0]) - 1));
            from += length;
            if (*from == L'\t') from++;
        }
        lines = std::max(0, speedCount - 1);
        if (*from == L'\n') from++;
        // (then the marks)
        while (*from && marks < mostMarks) {
            size_t length = std::wcscspn(from, L"\t");
            wchar_t mark[40]{};
            wcsncpy_s(mark, from, std::min(length, _countof(mark) - 1));
            from += length;
            if (*from == L'\t') from++;
            wchar_t* space = std::wcschr(mark, L' ');
            if (!space) continue;
            *space = 0;
            markAt[marks] = std::clamp(static_cast<int>(std::wcstol(mark, nullptr, 10)), 0, 1000);
            wcsncpy_s(times[marks], space + 1, _TRUNCATE);
            marks++;
        }
    }
}

// n < 0 keeps the graph as it is, for instance while checking the copies.
extern "C" void PasteFilesNow(int at, const float* values, int n, const wchar_t* scale)
{
    current = at;
    if (n >= 0) GraphNow(values, n, scale);
    HWND list = controls[FileRows];
    if (!list || !IsWindowVisible(list)) return;
    Follow();
    if (Changed(list)) {
        if (tracking && hotRow >= 0) Point(list, pointer.x, pointer.y);
        InvalidateRect(list, nullptr, FALSE);
    }
    if (n >= 0) InvalidateRect(controls[Graph], nullptr, FALSE);
    Enable();
}
}
