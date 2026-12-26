// Leave selection, wrapping and keyboard scrolling to the native read-only edit.
// Only overflowing text needs a thumb. High Contrast keeps the system scrollbar.
namespace TextScroll
{
// The thumb stands at the end of the lines, and takes its room from the text there. (Windows does not mirror a text box in
// a mirrored window: with lines from right to left that end is at the left.)
static void Room(HWND edit, int width)
{
    SendMessageW(edit, EM_SETMARGINS, fromRight ? EC_LEFTMARGIN : EC_RIGHTMARGIN, fromRight ? MAKELPARAM(width, 0) : MAKELPARAM(0, width));
}
static int drag = -1;
static HWND wheelTarget;
static int delta;

static LRESULT CALLBACK Edit(HWND edit, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR page)
{
    if (message == WM_NCDESTROY) {
        if (wheelTarget == edit) wheelTarget = nullptr;
        RemoveWindowSubclass(edit, Edit, 1);
    }
    if (message == WM_CAPTURECHANGED && drag >= 0) {
        drag = -1;
        InvalidateRect(edit, nullptr, FALSE);
    }
    const bool held = drag >= 0 && GetCapture() == edit;
    const bool paint = message == WM_PAINT || message == WM_PRINTCLIENT;
    const bool mouse = message == WM_LBUTTONDOWN || message == WM_LBUTTONDBLCLK ||
        message == WM_MOUSEMOVE || message == WM_LBUTTONUP;
    if (!paint && !mouse && message != WM_MOUSEWHEEL) return DefSubclassProc(edit, message, w, l);

    RECT r{};
    GetClientRect(edit, &r);
    if (fromRight) r.right = r.left + Scale(14);
    else r.left = r.right - Scale(14);
    const int across = static_cast<short>(LOWORD(l));
    if (mouse && !held && (across < r.left || across >= r.right || GetCapture() == edit))
        return DefSubclassProc(edit, message, w, l);
    int lines = static_cast<int>(SendMessageW(edit, EM_GETLINECOUNT, 0, 0));
    int range = lines - static_cast<int>(page);
    if (range <= 0) return DefSubclassProc(edit, message, w, l);
    int first = static_cast<int>(SendMessageW(edit, EM_GETFIRSTVISIBLELINE, 0, 0));
    if (message == WM_MOUSEWHEEL) {
        // The edit leaves wheel input to its parent when WS_VSCROLL is off.
        // Keep fractional detents from a touchpad and respect Windows' page setting.
        UINT step = 3;
        SystemParametersInfoW(SPI_GETWHEELSCROLLLINES, 0, &step, 0);
        // The two review paths have no control IDs. Don't carry a partial
        // wheel step from one path into the other.
        if (wheelTarget != edit) { wheelTarget = edit; delta = 0; }
        delta += GET_WHEEL_DELTA_WPARAM(w) * static_cast<int>(std::min<UINT>(step, static_cast<UINT>(page) - 1));
        int line = std::clamp(first - delta / WHEEL_DELTA, 0, range);
        delta %= WHEEL_DELTA;
        if (line != first) {
            SendMessageW(edit, EM_LINESCROLL, 0, line - first);
            InvalidateRect(edit, &r, FALSE);
        }
        return 0;
    }
    int height = std::max(Scale(22), MulDiv(r.bottom, static_cast<int>(page), lines));
    int travel = std::max<int>(1, r.bottom - height);
    int top = MulDiv(travel, std::min(first, range), range);
    if (paint) {
        LRESULT result = DefSubclassProc(edit, message, w, l);
        HDC dc = message == WM_PAINT ? GetDC(edit) : reinterpret_cast<HDC>(w);
        if (dc) {
            FillRect(dc, &r, background);
            int gap = Scale(held ? 3 : 4);
            auto pen = SelectObject(dc, GetStockObject(NULL_PEN));
            auto brush = SelectObject(dc, GetStockObject(DC_BRUSH));
            COLORREF old = SetDCBrushColor(dc, held ? accent : fieldLine);
            RoundRect(dc, r.left + gap, top, r.right - gap, top + height, Scale(6), Scale(6));
            SetDCBrushColor(dc, old);
            SelectObject(dc, brush);
            SelectObject(dc, pen);
            if (message == WM_PAINT) ReleaseDC(edit, dc);
        }
        return result;
    }
    SetCursor(LoadCursorW(nullptr, IDC_ARROW));
    int y = static_cast<short>(HIWORD(l));
    if (message == WM_LBUTTONDOWN || message == WM_LBUTTONDBLCLK) {
        if (y < top || y >= top + height)
            SendMessageW(edit, WM_VSCROLL, y < top ? SB_PAGEUP : SB_PAGEDOWN, 0);
        else {
            SetCapture(edit);
            drag = y - top;
        }
    } else if (held && message == WM_MOUSEMOVE) {
        int line = MulDiv(std::clamp(y - drag, 0, travel), range, travel);
        if (line == first) return 0;
        SendMessageW(edit, EM_LINESCROLL, 0, line - first);
    } else if (held && message == WM_LBUTTONUP) ReleaseCapture();
    else return 0;
    InvalidateRect(edit, &r, FALSE);
    return 0;
}

static bool Attach(HWND edit, int limit)
{
    if (!background || !SetWindowSubclass(edit, Edit, 1, limit)) return false;
    Room(edit, Scale(14));
    return true;
}

static void Reset(HWND edit)
{
    if (RemoveWindowSubclass(edit, Edit, 1)) {
        if (wheelTarget == edit) wheelTarget = nullptr;
        Room(edit, EC_USEFONTINFO);
    }
    if (GetWindowLongPtrW(edit, GWL_STYLE) & WS_VSCROLL) ShowScrollBar(edit, SB_VERT, FALSE);
}

// Windows puts each line of a text box in order by itself: a path among lines from right to left loses its own order where it
// goes on in the next one, which the marks around it (TextRuns.Embedded) do not reach. There the line is ended (turn), and the
// next has marks of its own; measured anew or copied (CopiedText), the text is whole again.
static void Turns(HWND edit, bool on)
{
    int length = GetWindowTextLengthW(edit), lines = on ? static_cast<int>(SendMessageW(edit, EM_GETLINECOUNT, 0, 0)) : 1;
    Text text(new (std::nothrow) wchar_t[static_cast<size_t>(length) + 1]);
    Text turned(new (std::nothrow) wchar_t[static_cast<size_t>(length) + static_cast<size_t>(lines) * (turnLength + 1) + 1]);
    if (!text || !turned) return;
    length = GetWindowTextW(edit, text.get(), length + 1);
    wchar_t* to = turned.get();
    bool inside = false, changed = false;
    int next = lines > 1 ? static_cast<int>(SendMessageW(edit, EM_LINEINDEX, 1, 0)) : -1;
    for (int i = 0, line = 1; i < length; i++) {
        if (i == next) {
            if (inside) {
                // (the marks end before the space that the line broke at, which then lies past the line's end)
                wchar_t* end = to;
                while (end[-1] == L' ') end--;
                std::copy_backward(end, to, to + 1);
                *end = pop;
                to = std::copy_n(turn, turnLength, to + 1);
                changed = true;
            }
            next = ++line < lines ? static_cast<int>(SendMessageW(edit, EM_LINEINDEX, line, 0)) : -1;
        }
        int spaces = 0;
        if (int skip = on ? 0 : TurnAt(&text[i], spaces)) {
            to = std::fill_n(to, spaces, L' ');
            i += skip - 1;
            changed = true;
            continue;
        }
        if (text[i] == push) inside = true;
        else if (text[i] == pop) inside = false;
        *to++ = text[i];
    }
    *to = 0;
    if (changed) SetWindowTextW(edit, turned.get());
}

// Measure at full width first. Reserving space for an unused thumb can itself wrap a path.
static int Fit(HWND edit, int top, int limit, int line)
{
    Reset(edit);
    if (fromRight) Turns(edit, false);
    int lines = static_cast<int>(SendMessageW(edit, EM_GETLINECOUNT, 0, 0));
    int height = std::min(lines, limit) * line;
    SetWindowPos(edit, nullptr, Scale(margin), top, Scale(textWidth), height, SWP_NOACTIVATE | SWP_NOZORDER);
    if (lines > limit && !Attach(edit, limit)) ShowScrollBar(edit, SB_VERT, TRUE);
    if (fromRight) Turns(edit, true);
    return height;
}

#ifdef PASTE_TESTS
// Use a hidden native edit so Windows performs the wrapping and scrolling.
extern "C" int PasteScrollCheck()
{
    HWND host = CreateWindowW(L"STATIC", L"", WS_POPUP, 0, 0, panelWidth, 240, nullptr, nullptr, nullptr, nullptr);
    if (!host) return 0;
    HWND edit = CreateWindowW(L"EDIT", L"one", WS_CHILD | readOnly, 0, 0, textWidth, 72, host,
        reinterpret_cast<HMENU>(Source), nullptr, nullptr);
    if (!edit) { DestroyWindow(host); return 0; }
    auto saved = background;
    int dpi = windowDpi;
    windowDpi = 96;
    background = GetSysColorBrush(COLOR_WINDOW);
    HDC dc = GetDC(edit);
    TEXTMETRICW metrics{};
    GetTextMetricsW(dc, &metrics);
    ReleaseDC(edit, dc);
    int line = metrics.tmHeight;
    auto thumb = [&] { DWORD_PTR page; return GetWindowSubclass(edit, Edit, 1, &page) != FALSE; };
    auto systemBar = [&] { return (GetWindowLongPtrW(edit, GWL_STYLE) & WS_VSCROLL) != 0; };
    bool ok = line > 0 && Fit(edit, 0, 3, line) == line && !thumb() && !systemBar();
    SetWindowTextW(edit, L"one\r\ntwo\r\nthree\r\nfour\r\nfive");
    ok = ok && Fit(edit, 0, 3, line) == 3 * line && thumb() && !systemBar();
    SendMessageW(edit, WM_VSCROLL, SB_BOTTOM, 0);
    ok = ok && SendMessageW(edit, EM_GETFIRSTVISIBLELINE, 0, 0) > 0;
    // A conflict uses a second independently scrollable edit, without a control ID.
    HWND path = CreateWindowW(L"EDIT", L"a\r\nb\r\nc\r\nd\r\ne\r\nf", WS_CHILD | readOnly,
        0, 0, 294, 4 * line, host, nullptr, nullptr, nullptr);
    ok = ok && path && Attach(path, 4);
    SendMessageW(path, WM_VSCROLL, SB_BOTTOM, 0);
    SendMessageW(edit, WM_VSCROLL, SB_TOP, 0);
    ok = ok && SendMessageW(path, EM_GETFIRSTVISIBLELINE, 0, 0) == 2 &&
        SendMessageW(edit, EM_GETFIRSTVISIBLELINE, 0, 0) == 0;
    background = nullptr;
    Fit(edit, 0, 3, line);
    ok = ok && !thumb() && systemBar();
    background = saved;
    SetWindowTextW(edit, L"short\r\npath");
    ok = ok && Fit(edit, 0, 3, line) == 2 * line && !thumb() && !systemBar();
    // In a mirrored window lines end at the left: the thumb stands there, and a press under it turns a page.
    bool before = fromRight;
    fromRight = true;
    background = GetSysColorBrush(COLOR_WINDOW);
    HWND mirrored = CreateWindowExW(WS_EX_LAYOUTRTL, L"STATIC", L"", WS_POPUP, 0, 0, 550, 240, nullptr, nullptr, nullptr, nullptr);
    HWND other = mirrored ? CreateWindowW(L"EDIT", L"a\r\nb\r\nc\r\nd\r\ne\r\nf", WS_CHILD | readOnly, 0, 0, 294, 4 * line, mirrored,
        nullptr, nullptr, nullptr) : nullptr;
    ok = ok && other && Attach(other, 4) && LOWORD(SendMessageW(other, EM_GETMARGINS, 0, 0)) == Scale(14);
    SendMessageW(other, WM_LBUTTONDOWN, MK_LBUTTON, MAKELPARAM(Scale(5), 4 * line - 2));
    ok = ok && SendMessageW(other, EM_GETFIRSTVISIBLELINE, 0, 0) == 2;
    // A path that needs several lines has its marks in each of them, and is whole again when it is measured anew.
    const wchar_t* path1 = L"\u202A\u200EC:\\Folder with a name\\Another folder with a longer name\\A third one\\And a last folder\\file (1).txt\u200E\u202C";
    wchar_t shown[512]{};
    SetWindowTextW(other, path1);
    ok = ok && Fit(other, 0, 9, line) > line;
    int broken = static_cast<int>(SendMessageW(other, EM_GETLINECOUNT, 0, 0));
    GetWindowTextW(other, shown, ARRAYSIZE(shown));
    for (int i = 0; i < broken; i++) ok = ok && shown[SendMessageW(other, EM_LINEINDEX, i, 0) + (i ? 1 : 0)] == push;
    ok = ok && broken > 1 && Fit(other, 0, 9, line) == broken * line && SendMessageW(other, EM_GETLINECOUNT, 0, 0) == broken;
    Turns(other, false);
    GetWindowTextW(other, shown, ARRAYSIZE(shown));
    ok = ok && !std::wcscmp(shown, path1);
    if (mirrored) DestroyWindow(mirrored);
    fromRight = before;
    background = saved;
    windowDpi = dpi;
    DestroyWindow(host);
    return ok;
}
#endif
}
