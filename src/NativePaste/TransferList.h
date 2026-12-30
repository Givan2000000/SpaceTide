// Each paste retains its own worker, dialog and controls. Present one at a time on
// the same desktop. Selecting a row reveals that job's own panel. A row's Pause and Stop
// pass on the click, as that transfer's own button gets it, and nothing else: no paths,
// copy instructions or conflict answers travel between processes this way. (A paste reads what
// the transfers under way take where, only to leave out what is already on its way: OnTheirWay.)
namespace TransferList
{
constexpr wchar_t member[] = L"SpaceTide.Transfer.1";
constexpr wchar_t selected[] = L"SpaceTide.Selected.1";
constexpr wchar_t paused[] = L"SpaceTide.Paused.1";
constexpr wchar_t troubled[] = L"SpaceTide.Troubled.1";
// The window's phase + 1: what the transfer does now, and so what its row says and offers.
constexpr wchar_t stage[] = L"SpaceTide.Stage.1";
// How tall the window of a transfer needs to be for what it shows now (at 96 dpi): in a list of transfers every window
// is as tall as the tallest of them needs, so that a click on another's row shows it in the same place and size.
constexpr wchar_t tall[] = L"SpaceTide.Height.1";
// It plainly copies, so that its row needs no word for that: how far it got says it.
constexpr wchar_t plainly[] = L"SpaceTide.Plainly.1";
constexpr UINT refresh = WM_APP + 4, selectJob = WM_APP + 5;
// Rows are low, so that many transfers fit: of twenty the window shows six or more, the others a turn of
// the wheel away. Above them a line says how many run, wait and are done.
constexpr int listId = After + 1, rowHeight = 52, listWidth = 260, headHeight = 42;
static HWND list;
static wchar_t head[160];
// The words of that line and of what can be done with all of them: {0} running, {0} paused, {0} waiting, {0} done, Pause
// all, Resume all, Clear finished. (They come as waiting[Queue], one a tab, and again when a paste starts anew.)
static Text wordsOfAll;
static const wchar_t* said[7];
static bool allHeld;
// The row under the mouse and its action there (0 or 1, or -1), and the action that is pressed.
static int hotRow = -1, hotAction = -1, armedRow = -1, armedAction = -1;
// The list's own scroll mark: whether the mouse is over it, and where on it the mouse holds it (or -1).
static bool hotMark;
static int dragged = -1;
// How wide a row is drawn: Windows' own scroll bar lies beyond that, outside the window.
static int inner;
static bool tracking;
static HANDLE presence;
static bool joined, hidden;
// Another transfer was seen beside this one: the others are told when this one leaves.
static bool company;
static RECT lastPosition;
static bool minimized;
// What this window says of itself, for the others to read. Windows may refuse a mark whose name no window uses at that
// moment, for up to a second and on some PCs most of the time (error 8). A refused one is said again until Windows takes
// it (SayAgain): said only once, a transfer that is quickly done was often missing from the list.
struct Saying { const wchar_t* mark; UINT_PTR value; bool refused; };
static Saying sayings[] = { { member }, { selected }, { paused }, { troubled }, { stage }, { tall }, { plainly } };
constexpr UINT_PTR sayTimer = 5;

static bool Say(const wchar_t* mark, UINT_PTR value)
{
    for (auto& saying : sayings) {
        if (saying.mark != mark) continue;
        bool taken = SetPropW(window, mark, reinterpret_cast<HANDLE>(value)) != FALSE;
#ifdef PASTE_TESTS
        // (ST_REFUSE: every mark of the first so many milliseconds is refused, as Windows does)
        static const ULONGLONG first = GetTickCount64();
        wchar_t refuse[8];
        if (GetEnvironmentVariableW(L"ST_REFUSE", refuse, 8) && GetTickCount64() - first < static_cast<ULONGLONG>(_wtoi(refuse))) {
            RemovePropW(window, mark);
            taken = false;
        }
#endif
        saying.value = value;
        saying.refused = !taken;
        if (!taken) SetTimer(window, sayTimer, 15, nullptr);
        return taken;
    }
    return false;
}

static void Unsay(const wchar_t* mark)
{
    for (auto& saying : sayings) if (saying.mark == mark) saying.refused = false;
    RemovePropW(window, mark);
}
// What this transfer's window needs (its client height at 96 dpi; 0 before it is known), and the most any in the list needs.
static int need, most;
// How many transfers the list has.
static int members;

struct Job {
    HWND panel;
    UINT_PTR created, chosen, height;
};
struct Group {
    Job items[256];
    int count;
    bool overflow;
};

// Windows lets no messages through to a window with administrator rights from one without, so the two keep lists of their own.
static bool Raised(HANDLE process)
{
    using Open = LONG(WINAPI*)(HANDLE, ACCESS_MASK, HANDLE*);
    using Ask = LONG(WINAPI*)(HANDLE, int, void*, ULONG, ULONG*);
    // (asked of ntdll, which every program has: no other library is loaded for it)
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    auto open = reinterpret_cast<Open>(GetProcAddress(ntdll, "NtOpenProcessToken"));
    auto ask = reinterpret_cast<Ask>(GetProcAddress(ntdll, "NtQueryInformationToken"));
    HANDLE token;
    if (!open || !ask || open(process, TOKEN_QUERY, &token) < 0) return true;   // (refused to one without the rights)
    TOKEN_ELEVATION raised{};
    ULONG length;
    bool known = ask(token, TokenElevation, &raised, sizeof(raised), &length) >= 0;
    CloseHandle(token);
    return !known || raised.TokenIsElevated;
}

static bool Raised()
{
    static const bool raised = Raised(GetCurrentProcess());
    return raised;
}

static bool SameProgram(HWND panel)
{
    DWORD pid = 0;
    GetWindowThreadProcessId(panel, &pid);
    if (pid == GetCurrentProcessId()) return panel == window;
    HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!process) return false;
    wchar_t path[1024], own[1024];
    DWORD length = ARRAYSIZE(path);
    DWORD ours = GetModuleFileNameW(nullptr, own, ARRAYSIZE(own));
    bool ok = ours && ours < ARRAYSIZE(own) && QueryFullProcessImageNameW(process, 0, path, &length) &&
        length == ours && CompareStringOrdinal(own, ours, path, length, TRUE) == CSTR_EQUAL && Raised(process) == Raised();
    CloseHandle(process);
    return ok;
}

static BOOL CALLBACK Collect(HWND panel, LPARAM data)
{
    auto born = reinterpret_cast<UINT_PTR>(GetPropW(panel, member));
    if (!born || !SameProgram(panel)) return TRUE;
    auto& group = *reinterpret_cast<Group*>(data);
    if (group.count == ARRAYSIZE(group.items)) { group.overflow = true; return FALSE; }
    group.items[group.count++] = { panel, born, reinterpret_cast<UINT_PTR>(GetPropW(panel, selected)),
        reinterpret_cast<UINT_PTR>(GetPropW(panel, tall)) };
    return TRUE;
}

// GetWindowText reads another process's static captions without blocking on its UI thread.
static void Caption(HWND panel, int id, wchar_t* text, int length)
{
    text[0] = 0;
    if (HWND label = GetDlgItem(panel, id)) GetWindowTextW(label, text, length);
}

// What a row offers: bit 0 its Pause, Resume or Start now, bit 1 its Stop or Close.
static int Offers(HWND panel)
{
    auto at = reinterpret_cast<UINT_PTR>(GetPropW(panel, stage));
    return at == 3 || at == 6 ? 3 : at == 2 || at == 5 ? 2 : 0;
}

// A row's whole name and where it goes, in a tip under it once the mouse rests there: the row has room for only so
// much of them. It looks as the desktop program's tips do (its Elevated fill, Border line and Text), and the mouse
// passes through it.
static HWND tip;
static int tipRow = -1;
constexpr UINT_PTR tipTimer = 7;
#ifdef PASTE_TESTS
// (the tests show a row's tip at once: the mouse is not on their desktop)
constexpr UINT tipNow = WM_APP + 9;
#endif

// The tip's name and folder. In a mirrored window each is drawn by itself: a path that needs a second line would lose its
// order there, since Windows orders every line for itself and knows nothing of a mark on the line before (TextRuns.Embedded).
static void TipLines(HDC dc, const wchar_t* text, RECT& at, UINT how)
{
    if (!fromRight) {
        DrawTextW(dc, text, -1, &at, how);
        return;
    }
    RECT line = at;
    int right = at.left;
    for (const wchar_t* next = text; next; ) {
        const wchar_t* end = std::wcsstr(next, L"\r\n");
        int length = static_cast<int>(end ? end - next : std::wcslen(next));
        bool leftToRight = length > 4 && next[0] == 0x202A && next[length - 1] == 0x202C;
        line.right = at.right;
        // (in a mirrored window this flag means from left to right)
        line.top += DrawTextW(dc, leftToRight ? next + 2 : next, leftToRight ? length - 4 : length, &line, how | (leftToRight ? DT_RTLREADING : 0));
        right = std::max<int>(right, line.right);
        next = end ? end + 2 : nullptr;
    }
    at.right = right;
    at.bottom = line.top;
}

static LRESULT CALLBACK TipProc(HWND hwnd, UINT message, WPARAM w, LPARAM l)
{
    switch (message) {
    case WM_NCHITTEST:
        return HTTRANSPARENT;
    case WM_MOUSEACTIVATE:
        return MA_NOACTIVATE;
    case WM_ERASEBKGND:
        return 1;
    case WM_PAINT: {
        PAINTSTRUCT paint;
        HDC dc = BeginPaint(hwnd, &paint);
        RECT r{};
        GetClientRect(hwnd, &r);
        auto fill = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
        SetDCBrushColor(dc, edge);
        FillRect(dc, &r, fill);
        RECT inside{ r.left + 1, r.top + 1, r.right - 1, r.bottom - 1 };
        SetDCBrushColor(dc, raisedFill);
        FillRect(dc, &inside, fill);
        wchar_t text[900];
        GetWindowTextW(hwnd, text, ARRAYSIZE(text));
        auto font = SelectObject(dc, normal);
        SetBkMode(dc, TRANSPARENT);
        SetTextColor(dc, ink);
        RECT words{ inside.left + Scale(10), inside.top + Scale(6), inside.right - Scale(10), inside.bottom - Scale(6) };
        TipLines(dc, text, words, DT_WORDBREAK | DT_EDITCONTROL | DT_NOPREFIX);
        SelectObject(dc, font);
        EndPaint(hwnd, &paint);
        return 0;
    }
    }
    return DefWindowProcW(hwnd, message, w, l);
}

static void HideTip()
{
    if (tip) ShowWindow(tip, SW_HIDE);
    tipRow = -1;
}

static RECT Box(const RECT& row);

static void ShowTip(int row)
{
    HideTip();
    if (!list || row < 0 || !IsWindowVisible(list)) return;
    auto panel = reinterpret_cast<HWND>(SendMessageW(list, LB_GETITEMDATA, row, 0));
    if (!panel || panel == reinterpret_cast<HWND>(LB_ERR) || !GetPropW(panel, member)) return;
    wchar_t name[320], folder[540], text[900];
    Caption(panel, JobName, name, ARRAYSIZE(name));
    if (wchar_t* gap = std::wcsstr(name, L"   ")) std::wmemmove(gap + 1, gap + 3, std::wcslen(gap + 3) + 1);
    Caption(panel, JobTarget, folder, ARRAYSIZE(folder));
    _snwprintf_s(text, _TRUNCATE, folder[0] ? L"%s\r\n%s" : L"%s", name, folder);
    if (!text[0]) return;
    if (!tip) {
        WNDCLASSEXW kind{ sizeof(kind) };
        kind.lpfnWndProc = TipProc;
        kind.hInstance = GetModuleHandleW(nullptr);
        kind.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        kind.lpszClassName = L"SpaceTide.Tip";
        if (!RegisterClassExW(&kind) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return;
        tip = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | (fromRight ? WS_EX_LAYOUTRTL : 0), kind.lpszClassName, nullptr, WS_POPUP,
            0, 0, 1, 1, window, nullptr, kind.hInstance, nullptr);
        if (!tip) return;
        // (on Windows 11 its corners are round, as the program's own tips are)
        Compose(tip, 33, 3);
        Compose(tip, 34, edge);
    }
    SetWindowTextW(tip, text);
    RECT words{ 0, 0, Scale(440), 0 };
    if (HDC dc = GetDC(tip)) {
        auto font = SelectObject(dc, normal);
        TipLines(dc, text, words, DT_CALCRECT | DT_WORDBREAK | DT_EDITCONTROL | DT_NOPREFIX);
        SelectObject(dc, font);
        ReleaseDC(tip, dc);
    }
    int width = words.right + Scale(20) + 2, height = words.bottom + Scale(12) + 2;
    RECT item{};
    if (SendMessageW(list, LB_GETITEMRECT, row, reinterpret_cast<LPARAM>(&item)) == LB_ERR) return;
    RECT box = Box(item);
    POINT below{ box.left, box.bottom + Scale(4) }, above{ box.left, box.top - Scale(4) };
    ClientToScreen(list, &below);
    ClientToScreen(list, &above);
    // Under the row, or over it where the screen ends first; never past the screen's edge. (On the screen itself nothing is
    // mirrored: from the right the tip begins at the row's right end, and lies to the left of it.)
    if (fromRight) below.x -= width;
    MONITORINFO monitor{};
    monitor.cbSize = sizeof(monitor);
    if (GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), &monitor)) {
        if (below.y + height > monitor.rcWork.bottom) below.y = std::max<int>(monitor.rcWork.top, above.y - height);
        below.x = std::max<int>(monitor.rcWork.left, std::min<int>(below.x, monitor.rcWork.right - width));
    }
    SetWindowPos(tip, HWND_TOP, below.x, below.y, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    tipRow = row;
}

// A row between its edges; the list's scroll mark has the room at the right to itself.
static RECT Box(const RECT& row) { return { row.left, row.top, row.left + inner, row.bottom }; }

// The two actions, at the right of a row's first line: 0 pauses, resumes or starts, 1 stops or closes.
static RECT Action(const RECT& row, int which)
{
    int right = row.left + inner - Scale(12) - (1 - which) * Scale(26);
    return { right - Scale(24), row.top + Scale(4), right, row.top + Scale(28) };
}

// Where the list's scroll mark is, in the list: false when every row fits.
static bool Scrolls(RECT& mark)
{
    RECT client{};
    if (!background || !list || !GetClientRect(list, &client)) return false;
    int count = static_cast<int>(SendMessageW(list, LB_GETCOUNT, 0, 0)), page = client.bottom / Scale(rowHeight);
    if (page < 1 || count <= page) return false;
    int top = static_cast<int>(SendMessageW(list, LB_GETTOPINDEX, 0, 0)), range = count - page;
    int height = std::max(Scale(24), MulDiv(client.bottom, page, count));
    int y = MulDiv(client.bottom - height, std::clamp(top, 0, range), range);
    mark = { inner - Scale(8), y, inner - Scale(4), y + height };
    return true;
}

// The mark is slim and in the window's colors, as the desktop program's are. Every row draws the part of
// it that lies on the row, so it is whole whichever row Windows asks for.
static void Mark(HDC dc, int above)
{
    RECT mark{};
    if (!Scrolls(mark)) return;
    OffsetRect(&mark, 0, -above);
    COLORREF color = dragged >= 0 ? accent : hotMark ? Mix(fieldLine, ink, 70) : Mix(surface, fieldLine, 170);
    Rounded(dc, mark, Scale(2), surface, color, color);
}

// One transfer, as a row of the desktop program's own lists is one: what it is, what it does now and how
// far it got, where it goes to, and its Pause and Stop. The transfer on screen is the chosen row. Drawn aside and
// shown in one go, so that a row never flickers while its numbers change.
static void Paint(HDC dc, const RECT& r, HWND panel, int index, bool keys)
{
    bool current = panel == window, over = index == hotRow;
    auto fill = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
    COLORREF under = background ? current ? pickFill : over ? Mix(surface, veil, 26) : surface :
        GetSysColor(current ? COLOR_HIGHLIGHT : COLOR_WINDOW);
    SetDCBrushColor(dc, under);
    FillRect(dc, &r, fill);
    RECT box = Box(r);
    if (background && keys) {
        RECT mark = box;
        InflateRect(&mark, -Scale(2), -Scale(2));
        Rounded(dc, mark, Scale(4), under, under, current ? onPick : accent);
    }
    auto color = [&](COLORREF theme, COLORREF picked) {
        return background ? current ? picked : theme : GetSysColor(current ? COLOR_HIGHLIGHTTEXT : COLOR_WINDOWTEXT);
    };
    int offers = Offers(panel);
    int left = box.left + Scale(14), right = box.right - Scale(14);
    SetBkMode(dc, TRANSPARENT);
    const UINT one = DT_SINGLELINE | DT_NOPREFIX | DT_VCENTER;
    wchar_t text[540], state[200], percent[20], where[540];
    // "Copy   3 items": what is done and to what, as one name.
    Caption(panel, JobName, text, ARRAYSIZE(text));
    if (wchar_t* gap = std::wcsstr(text, L"   ")) std::wmemmove(gap + 1, gap + 3, std::wcslen(gap + 3) + 1);
    RECT first = Action(r, offers & 1 ? 0 : 1);
    RECT line{ left, r.top + Scale(5), offers ? first.left - Scale(6) : right, r.top + Scale(27) };
    auto font = SelectObject(dc, mediumFont ? mediumFont : normal);
    SetTextColor(dc, color(ink, onPick));
    DrawTextW(dc, text, -1, &line, one | DT_END_ELLIPSIS);
    SelectObject(dc, normal);
    // What it does now and how far it got, then where it goes to. A transfer that is paused, or whose report
    // has something to review, says so in amber; one that waits or stops, quietly.
    auto at = reinterpret_cast<UINT_PTR>(GetPropW(panel, stage));
    bool held = GetPropW(panel, paused) != nullptr, waits = at == 6, ends = at == 4;
    bool failed = GetPropW(panel, troubled) != nullptr;
    Caption(panel, Percent, percent, ARRAYSIZE(percent));
    state[0] = 0;
    if (!percent[0] || !GetPropW(panel, plainly)) Caption(panel, Heading, state, ARRAYSIZE(state));
    if (percent[0] && !ends && at != 5) {
        if (state[0]) wcscat_s(state, L"  ");
        wcscat_s(state, percent);
    }
    line = { left, r.top + Scale(26), right, r.top + Scale(45) };
    SIZE size{};
    GetTextExtentPoint32W(dc, state, lstrlenW(state), &size);
    SetTextColor(dc, color(held || failed ? warning : waits || ends || at == 5 ? softInk : ink, onPick));
    DrawTextW(dc, state, -1, &line, one | DT_END_ELLIPSIS);
    line.left += size.cx;
    Caption(panel, JobTarget, text, ARRAYSIZE(text));
    if (text[0] && line.left + Scale(40) < line.right) {
        _snwprintf_s(where, _TRUNCATE, fromRight ? L"  \u2190  %s" : L"  \u2192  %s", text);
        SetTextColor(dc, color(softInk, onPickSoft));
        DrawTextW(dc, where, -1, &line, one | DT_PATH_ELLIPSIS | DT_END_ELLIPSIS);
    }
    SelectObject(dc, font);
    for (int which = 0; which < 2; which++) {
        if (!(offers & (1 << which))) continue;
        RECT area = Action(r, which);
        bool hot = over && which == hotAction, pressed = hot && index == armedRow && which == armedAction;
        COLORREF behind = under;
        if (background && hot) {
            behind = Mix(under, current ? onPick : veil, pressed ? 56 : 34);
            Rounded(dc, area, Scale(7), under, behind, behind);
        }
        InflateRect(&area, -Scale(6), -Scale(6));
        Sign(dc, area, which ? at == 5 ? 2 : 8 : held || waits ? 1 : 0, color(hot ? ink : softInk, onPick), behind);
    }
    // How far it got, along the foot of its row: amber while paused, as its own bar is.  (High contrast
    // keeps the plain list, as it keeps the standard progress control.)
    if (background && percent[0] && at != 5) {
        RECT done{ r.left, r.bottom - Scale(3), 0, r.bottom };
        done.right = done.left + MulDiv(r.right - r.left, std::clamp(_wtoi(percent + std::wcscspn(percent, L"0123456789")), 0, 100), 100);
        SetDCBrushColor(dc, held && (darkLook || !current) ? warning : current ? onPick : accent);
        FillRect(dc, &done, fill);
    }
}

static INT_PTR Draw(const DRAWITEMSTRUCT& item)
{
    if (item.itemID == UINT(-1) || !item.itemData) return TRUE;
    auto panel = reinterpret_cast<HWND>(item.itemData);
    if (!GetPropW(panel, member)) return TRUE;
    bool keys = (item.itemState & (ODS_FOCUS | ODS_NOFOCUSRECT)) == ODS_FOCUS;
    AtOnce(item.hDC, item.rcItem, [&](HDC dc, const RECT& r) {
        Paint(dc, r, panel, static_cast<int>(item.itemID), keys);
        Mark(dc, item.rcItem.top - r.top);
    });
    if (keys && !background) DrawFocusRect(item.hDC, &item.rcItem);
    return TRUE;
}

// The list's side: the line between it and the transfer, and how many run, wait and are done over it.
static void Erase(HDC dc, const RECT& all)
{
    if (!list || !(GetWindowLongPtrW(list, GWL_STYLE) & WS_VISIBLE)) return;
    // (a section of its own beside the transfer's: its head, its rows, and the band under them)
    const int side = Scale(panelWidth), foot = all.bottom - Scale(bandHeight);
    auto brush = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
    RECT part{ side, 0, all.right, foot };
    FillRect(dc, &part, background);
    part = { side, foot, all.right, all.bottom };
    SetDCBrushColor(dc, bandFill);
    FillRect(dc, &part, brush);
    for (int top : { 0, Scale(headHeight - ruleHeight), foot }) Rule(dc, side, all.right, top);
    RECT edgeLine{ side, 0, side + Scale(ruleHeight), all.bottom };
    FillRect(dc, &edgeLine, brush);
    RECT line{ edgeLine.right + Scale(14), Scale(ruleHeight), all.right - Scale(12), Scale(headHeight - ruleHeight) };
    auto font = SelectObject(dc, normal);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, softInk);
    DrawTextW(dc, head, -1, &line, DT_SINGLELINE | DT_NOPREFIX | DT_VCENTER | DT_END_ELLIPSIS);
    SelectObject(dc, font);
}

// What a word of the list says for a number.
static void Say(wchar_t (&line)[160], int word, int number)
{
    if (!number || !said[word]) return;
    const wchar_t* at = std::wcsstr(said[word], L"{0}");
    wchar_t text[80];
    if (at) _snwprintf_s(text, _TRUNCATE, L"%.*s%d%s", static_cast<int>(at - said[word]), said[word], number, at + 3);
    else _snwprintf_s(text, _TRUNCATE, L"%s", said[word]);
    if (line[0]) wcscat_s(line, L", ");
    wcscat_s(line, text);
}

// How many transfers run, wait and are done, and what can be done with all of them: Pause all once two run (Resume all
// once they are paused), and Clear finished once one is done.
static void Tally(const Group& group)
{
    if (waiting[Queue]) {
        wordsOfAll = std::move(waiting[Queue]);
        wchar_t* next = nullptr;
        wchar_t* word = wcstok_s(wordsOfAll.get(), L"\t", &next);
        for (auto& one : said) { one = word ? word : L""; word = wcstok_s(nullptr, L"\t", &next); }
    }
    int run = 0, wait = 0, done = 0, held = 0, pausable = 0;
    for (int i = 0; i < group.count; i++) {
        auto at = reinterpret_cast<UINT_PTR>(GetPropW(group.items[i].panel, stage));
        if (at == 6) wait++;
        else if (at == 5) done++;
        else run++;
        if (at == 3) { pausable++; if (GetPropW(group.items[i].panel, paused)) held++; }
    }
    wchar_t line[160]{};
    Say(line, 0, run - held);
    Say(line, 1, held);
    Say(line, 2, wait);
    Say(line, 3, done);
    if (std::wcscmp(line, head)) {
        wcscpy_s(head, line);
        RECT part{ Scale(panelWidth), 0, Scale(panelWidth + listWidth), Scale(headHeight) };
        InvalidateRect(window, &part, TRUE);
    }
    allHeld = pausable > 0 && held == pausable;
    const bool hold = pausable > 1, clear = done > 0;
    if (hold) {
        PasteText(AllHold, said[allHeld ? 5 : 4]);
        Show(AllHold, true);
    } else Show(AllHold, false);
    if (clear && !controls[AllClear]) PasteText(AllClear, said[6]);
    Show(AllClear, clear);
    Band();
}

// Pause all, Resume all and Clear finished: each transfer they are for gets the click its own button would get.
static void Every(int id)
{
    static Group group;
    group = {};
    if (!EnumWindows(Collect, reinterpret_cast<LPARAM>(&group)) || group.overflow) return;
    for (int i = 0; i < group.count; i++) {
        HWND panel = group.items[i].panel;
        auto at = reinterpret_cast<UINT_PTR>(GetPropW(panel, stage));
        const bool meant = id == AllClear ? at == 5 : at == 3 && (GetPropW(panel, paused) != nullptr) == allHeld;
        if (meant) PostMessageW(panel, WM_COMMAND, MAKEWPARAM(id == AllClear ? Cancel : Hold, BN_CLICKED), reinterpret_cast<LPARAM>(list));
    }
    SetTimer(window, 4, 60, nullptr);
}

// The row at a point of the list, and its action there (0 or 1): false when the point is on no action.
static bool Hit(HWND box, POINT at, int& row, int& action)
{
    row = action = -1;
    LRESULT found = SendMessageW(box, LB_ITEMFROMPOINT, 0, MAKELPARAM(at.x, at.y));
    RECT r{};
    if (HIWORD(found) || SendMessageW(box, LB_GETITEMRECT, LOWORD(found), reinterpret_cast<LPARAM>(&r)) == LB_ERR ||
        !PtInRect(&r, at)) return false;
    row = LOWORD(found);
    auto panel = reinterpret_cast<HWND>(SendMessageW(box, LB_GETITEMDATA, row, 0));
    if (reinterpret_cast<LRESULT>(panel) == LB_ERR || !panel) return false;
    int offers = Offers(panel);
    for (int which = 0; which < 2; which++) {
        RECT area = Action(r, which);
        if ((offers & (1 << which)) && PtInRect(&area, at)) { action = which; return true; }
    }
    return false;
}

// A press on a row's Pause or Stop is no choice of row: the transfer on screen stays, and the row's own
// window gets the click its button would get. The list scrolls by its own mark and by the wheel, a row at a
// step: Windows' steps would pass a whole page of rows this tall.
static LRESULT CALLBACK Mouse(HWND box, UINT message, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR)
{
    switch (message) {
    case WM_NCDESTROY:
        RemoveWindowSubclass(box, Mouse, 1);
        break;
    case WM_TIMER:
        if (w != tipTimer) break;
        KillTimer(box, tipTimer);
        if (hotRow >= 0 && hotAction < 0 && dragged < 0) ShowTip(hotRow);
        return 0;
#ifdef PASTE_TESTS
    case tipNow:
        ShowTip(static_cast<int>(w));
        return tip && IsWindowVisible(tip) && tipRow == static_cast<int>(w);
#endif
    case WM_PAINT: {
        // (the mark once more over all of it, also where no row is)
        LRESULT result = DefSubclassProc(box, message, w, l);
        if (HDC dc = GetDC(box)) {
            Mark(dc, 0);
            ReleaseDC(box, dc);
        }
        return result;
    }
    case WM_MOUSEWHEEL: {
        HideTip();
        static int turned;
        turned += GET_WHEEL_DELTA_WPARAM(w);
        int rows = turned / WHEEL_DELTA;
        turned -= rows * WHEEL_DELTA;
        if (rows) {
            LRESULT top = SendMessageW(box, LB_GETTOPINDEX, 0, 0);
            SendMessageW(box, LB_SETTOPINDEX, std::max<LRESULT>(0, top - rows), 0);
        }
        return 0;
    }
    case WM_VSCROLL:
    case WM_KEYDOWN:
    case LB_SETCURSEL:
    case LB_SETTOPINDEX: {
        // The rows Windows moves keep the picture of the mark on them: all of the list is drawn anew.
        LRESULT before = SendMessageW(box, LB_GETTOPINDEX, 0, 0);
        LRESULT result = DefSubclassProc(box, message, w, l);
        if (SendMessageW(box, LB_GETTOPINDEX, 0, 0) != before) InvalidateRect(box, nullptr, FALSE);
        return result;
    }
    case WM_CAPTURECHANGED:
        if (dragged >= 0) {
            dragged = -1;
            InvalidateRect(box, nullptr, FALSE);
        }
        break;
    case WM_MOUSELEAVE:
        KillTimer(box, tipTimer);
        HideTip();
        tracking = hotMark = false;
        hotRow = hotAction = armedRow = armedAction = -1;
        InvalidateRect(box, nullptr, FALSE);
        break;
    case WM_MOUSEMOVE:
    case WM_LBUTTONDOWN:
    case WM_LBUTTONDBLCLK:
    case WM_LBUTTONUP: {
        POINT at{ static_cast<short>(LOWORD(l)), static_cast<short>(HIWORD(l)) };
        RECT mark{};
        bool scrolls = Scrolls(mark);
        // (a press puts the tip away, as Windows' own tips go)
        if (message != WM_MOUSEMOVE) {
            KillTimer(box, tipTimer);
            HideTip();
        }
        if (dragged >= 0) {
            RECT client{};
            if (message == WM_LBUTTONUP) ReleaseCapture();
            else if (message == WM_MOUSEMOVE && scrolls && GetClientRect(box, &client)) {
                int travel = client.bottom - (mark.bottom - mark.top);
                int range = static_cast<int>(SendMessageW(box, LB_GETCOUNT, 0, 0)) - client.bottom / Scale(rowHeight);
                if (travel > 0 && range > 0)
                    SendMessageW(box, LB_SETTOPINDEX, MulDiv(std::clamp<int>(at.y - dragged, 0, travel), range, travel), 0);
            }
            return 0;
        }
        bool onMark = scrolls && at.x >= mark.left - Scale(4);
        if (onMark != hotMark) {
            hotMark = onMark;
            InvalidateRect(box, nullptr, FALSE);
        }
        if (message == WM_MOUSEMOVE) {
            TRACKMOUSEEVENT leave{ sizeof(leave), TME_LEAVE, box, 0 };
            if (!tracking) tracking = TrackMouseEvent(&leave) != FALSE;
        }
        else if (onMark) {
            // Beside the mark a press turns a page, on it the mouse takes hold of it.
            if (message != WM_LBUTTONUP) {
                if (at.y < mark.top || at.y >= mark.bottom) SendMessageW(box, WM_VSCROLL, at.y < mark.top ? SB_PAGEUP : SB_PAGEDOWN, 0);
                else {
                    dragged = at.y - mark.top;
                    SetCapture(box);
                    InvalidateRect(box, nullptr, FALSE);
                }
            }
            return 0;
        }
        int row = -1, action = -1;
        bool on = !onMark && Hit(box, at, row, action);
        if (onMark) row = -1;
        if (row != hotRow || action != hotAction) {
            // (the tip waits for the mouse to rest on a row, and leaves its Pause and Stop alone)
            if (row != tipRow || action >= 0) HideTip();
            KillTimer(box, tipTimer);
            if (message == WM_MOUSEMOVE && row >= 0 && action < 0 && row != tipRow) SetTimer(box, tipTimer, GetDoubleClickTime(), nullptr);
            hotRow = row;
            hotAction = action;
            InvalidateRect(box, nullptr, FALSE);
        }
        if (message == WM_LBUTTONUP) {
            bool fire = on && row == armedRow && action == armedAction;
            bool armed = armedRow >= 0;
            armedRow = armedAction = -1;
            if (fire) {
                auto panel = reinterpret_cast<HWND>(SendMessageW(box, LB_GETITEMDATA, row, 0));
                if (GetPropW(panel, member) && SameProgram(panel))
                    PostMessageW(panel, WM_COMMAND, MAKEWPARAM(action ? Cancel : Hold, BN_CLICKED), reinterpret_cast<LPARAM>(box));
                // Its row says what came of it as soon as that window has acted: the dialog looks again then.
                SetTimer(window, 4, 60, nullptr);
            }
            if (armed) { InvalidateRect(box, nullptr, FALSE); return 0; }
        }
        else if (message != WM_MOUSEMOVE && on) {
            armedRow = row;
            armedAction = action;
            InvalidateRect(box, nullptr, FALSE);
            return 0;
        }
        break;
    }
    }
    return DefSubclassProc(box, message, w, l);
}

// The window's size: alone as tall as its transfer needs, in a list of transfers as tall as the tallest of them needs
// (and three rows of the list, four once there are more). Its top left corner stays where it is, unless the screen ends
// first: the upper right one from right to left, where the list is at the left of the transfer.
static void Resize(bool many)
{
    RECT box{}, client{};
    GetWindowRect(window, &box);
    GetClientRect(window, &client);
    int width = Scale(many ? panelWidth + listWidth : panelWidth);
    int own = need ? Scale(need) : client.bottom;
    int height = many ? std::max({ own, Scale(most), Scale(headHeight + (members > 3 ? 4 : 3) * rowHeight + bandHeight) }) : own;
    const bool sized = width != client.right || height != client.bottom;
    if (sized) {
        int left = box.left, top = box.top;
        MONITORINFO monitor{};
        monitor.cbSize = sizeof(monitor);
        int full = width + box.right - box.left - client.right, tallness = box.bottom - box.top + height - client.bottom;
        if (fromRight) left = box.right - full;
        if (GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), &monitor)) {
            left = std::max<int>(monitor.rcWork.left, std::min<int>(left, monitor.rcWork.right - full));
            if (top + tallness > monitor.rcWork.bottom) top = std::max<int>(monitor.rcWork.top, monitor.rcWork.bottom - tallness);
        }
        SetWindowPos(window, nullptr, left, top, full, tallness, SWP_NOACTIVATE | SWP_NOZORDER);
    }
    if (list && many) {
        // Between the line over it and the band; where the window has its own colors, Windows' scroll bar lies beyond the
        // window's edge: the list has a mark of its own.
        int line = background ? Scale(ruleHeight) : 0, top = background ? Scale(headHeight) : 0;
        int beyond = background ? GetSystemMetricsForDpi(SM_CXVSCROLL, windowDpi) : 0;
        inner = width - Scale(panelWidth) - line;
        RECT current{};
        GetWindowRect(list, &current);
        const int rowsHeight = height - top - Scale(bandHeight);
        if (current.bottom - current.top != rowsHeight || current.right - current.left != inner + beyond)
            MoveWindow(list, Scale(panelWidth) + line, top, inner + beyond, rowsHeight, TRUE);
    }
    Band();
    // (drawn at once: what the window grew by is never seen empty)
    if (sized && IsWindowVisible(window)) RedrawWindow(window, nullptr, nullptr, RDW_UPDATENOW | RDW_ALLCHILDREN);
}

// This window stands where another one of the list is. Their sizes can differ: the corner that stays in place meets the
// other's, as in Resize.
static void StandAt(const RECT& other)
{
    RECT own{};
    int left = fromRight && GetWindowRect(window, &own) ? other.right - (own.right - own.left) : other.left;
    SetWindowPos(window, nullptr, left, other.top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER);
}

static void ShowParts(bool on)
{
    if (!on) HideTip();
    if (list) ShowWindow(list, on ? SW_SHOWNA : SW_HIDE);
    if (!on) for (int id : { AllHold, AllClear }) Show(id, false);
}

static bool ShowList(const Group& group)
{
    if (!list) {
        list = CreateWindowExW(0, L"LISTBOX", nullptr, WS_CHILD | WS_TABSTOP | WS_VSCROLL |
            LBS_OWNERDRAWFIXED | LBS_HASSTRINGS | LBS_NOTIFY | LBS_NOINTEGRALHEIGHT,
            0, 0, 1, 1, window, reinterpret_cast<HMENU>(static_cast<INT_PTR>(listId)), GetModuleHandleW(nullptr), nullptr);
        if (!list) return false;
        SendMessageW(list, WM_SETFONT, reinterpret_cast<WPARAM>(normal), FALSE);
        SendMessageW(list, LB_SETITEMHEIGHT, 0, Scale(rowHeight));
        if (background) SetWindowSubclass(list, Whole, 5, 0);
        SetWindowSubclass(list, Mouse, 1, 0);
    }
    bool changed = SendMessageW(list, LB_GETCOUNT, 0, 0) != group.count;
    for (int i = 0; !changed && i < group.count; ++i)
        changed = reinterpret_cast<HWND>(SendMessageW(list, LB_GETITEMDATA, i, 0)) != group.items[i].panel;
    if (changed) {
        // (the rows change under the eye: it keeps looking at the same ones)
        LRESULT top = SendMessageW(list, LB_GETTOPINDEX, 0, 0);
        SendMessageW(list, WM_SETREDRAW, FALSE, 0);
        SendMessageW(list, LB_RESETCONTENT, 0, 0);
        bool added = true;
        for (int i = 0; added && i < group.count; ++i) {
            HWND panel = group.items[i].panel;
            wchar_t name[320], folder[512], text[850];
            Caption(panel, JobName, name, ARRAYSIZE(name));
            Caption(panel, JobTarget, folder, ARRAYSIZE(folder));
            _snwprintf_s(text, _TRUNCATE, L"%s → %s", name, folder);
            added = SendMessageW(list, LB_ADDSTRING, 0, reinterpret_cast<LPARAM>(text)) == i;
            if (!added) break;
            SendMessageW(list, LB_SETITEMDATA, i, reinterpret_cast<LPARAM>(panel));
            if (panel == window) SendMessageW(list, LB_SETCURSEL, i, 0);
        }
        if (added && top > 0) SendMessageW(list, LB_SETTOPINDEX, top, 0);
        SendMessageW(list, WM_SETREDRAW, TRUE, 0);
        if (!added) return false;
    }
    Resize(true);
    ShowParts(true);
    Tally(group);
    InvalidateRect(list, nullptr, FALSE);
    return true;
}

// The transfer shown after this one, as Update picks it: the one chosen last, else the oldest.
static HWND Next(const Group& group)
{
    Job next{};
    for (int i = 0; i < group.count; i++)
        if (group.items[i].panel != window && (!next.panel || group.items[i].chosen > next.chosen)) next = group.items[i];
    return next.panel;
}

static void Update(HWND requested = nullptr, bool arriving = false)
{
    if (!joined) return;
    Group group{};
    if (!EnumWindows(Collect, reinterpret_cast<LPARAM>(&group)) || group.overflow) group.count = 0;
    std::sort(group.items, group.items + group.count, [](const Job& a, const Job& b) {
        return a.created != b.created ? a.created < b.created :
            reinterpret_cast<UINT_PTR>(a.panel) < reinterpret_cast<UINT_PTR>(b.panel);
    });
    Job active{};
    most = 0;
    for (int i = 0; i < group.count; i++) {
        if (!active.panel || group.items[i].chosen > active.chosen) active = group.items[i];
        most = std::max(most, static_cast<int>(group.items[i].height));
    }
    members = group.count;
    if (group.count > 1) company = true;

    // No polling for a single transfer. A new member wakes existing panels.
    if (arriving)
        for (int i = 0; i < group.count; ++i) {
            HWND other = group.items[i].panel;
            if (other == window) continue;
            PostMessageW(other, refresh, 0, 0);
            // A paste that takes the view opens where the transfer on screen is, not back at the middle.
            RECT at{};
            if (active.panel == window && !IsWindowVisible(window) && IsWindowVisible(other) && !IsIconic(other) &&
                GetWindowRect(other, &at)) StandAt(at);
        }
    if (group.count == 1) KillTimer(window, 3);
    else if (!hidden && !SetTimer(window, 3, 300, nullptr)) {
        // Never hide a panel that cannot monitor the selected worker's lifetime.
        group.count = 0;
    }

    // A click on this transfer's row in the one on screen: this one takes the view. A click changes only the selected
    // view: never relay input to a worker. This one comes on screen in that one's place, and takes the keyboard from
    // it, before that one is told to go (at the end): were that one gone first, Windows would hand the keyboard to
    // whatever lies behind, and the place would show empty for a moment.
    UINT_PTR taking = 0;
    if (requested && requested == active.panel && requested != window) {
        taking = std::max<UINT_PTR>(GetTickCount64(), active.chosen + 1);
        active.panel = window;
    }
    if (group.count > 1 && active.panel != window && IsWindow(active.panel) && !IsHungAppWindow(active.panel)) {
        if (IsWindowVisible(active.panel)) {
            minimized = IsIconic(active.panel) != FALSE;
            if (!minimized) GetWindowRect(active.panel, &lastPosition);
        }
        hidden = true;
        HideTip();
        if (IsWindowVisible(window)) {
            // Still in front, as when the other could not take the keyboard: it is handed on before this one goes,
            // or Windows gives it to whatever lies behind.
            if (GetForegroundWindow() == window && IsWindowVisible(active.panel) && !IsIconic(active.panel))
                SetForegroundWindow(active.panel);
            ShowWindow(window, SW_HIDE);
        }
        return;
    }
    bool show = hidden;
    hidden = false;
    // The transfer this one takes over from is still on screen: this one opens exactly there.
    if (show && requested && requested != window && IsWindowVisible(requested)) {
        minimized = IsIconic(requested) != FALSE;
        if (!minimized) GetWindowRect(requested, &lastPosition);
    }
    if (!IsIconic(window)) {
        if (group.count > 1 && !ShowList(group)) {
            // If the selector cannot be created, release every other window.
            Unsay(member);
            if (presence) { CloseHandle(presence); presence = nullptr; }
            KillTimer(window, 3);
            joined = false;
        }
        if (group.count <= 1 || !joined) {
            if (list) { ShowParts(false); Resize(false); }
        }
        if (show && lastPosition.right > lastPosition.left) StandAt(lastPosition);
    }
    if (show) {
        // Its own row is the chosen one again, for the arrow keys too.
        if (list)
            for (int i = 0; i < group.count; i++)
                if (group.items[i].panel == window && SendMessageW(list, LB_GETCURSEL, 0, 0) != i) SendMessageW(list, LB_SETCURSEL, i, 0);
        // (painted, in what it shows now, before Windows puts it on screen)
        if (minimized) ShowWindow(window, SW_SHOWMINNOACTIVE);
        else ShowPainted(window, SW_SHOWNOACTIVATE);
        if (requested && requested != window && !minimized) {
            // Only a transfer that was in front hands on the keyboard: a row chosen in it, or its end.
            // Any other is followed in its place among the windows, behind what the user works in.
            if (GetForegroundWindow() == requested) {
                SetForegroundWindow(window);
                if (list && IsWindowVisible(list) && GetActiveWindow() == window) SetFocus(list);
            }
            else if (IsWindowVisible(requested))
                SetWindowPos(window, requested, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }
    if (taking) {
        // On screen now: the one chosen before goes (its Update hides it)
        Say(selected, taking);
        PostMessageW(requested, refresh, 0, 0);
    }
}

static void Join(bool front = false)
{
    if (joined || testing || !controls[JobName] || !controls[JobTarget]) return;
    // (said again, it keeps its place in the list: that of the moment it came)
    if (!Say(member, sayings[0].refused ? sayings[0].value : GetTickCount64() + 1)) return;
    joined = true;
    if (need) Say(tall, need);
    // Publish the panel before opening the session marker. Even simultaneous arrivals
    // have a discoverable first member. A lone job needs no desktop scan or list timer.
    presence = CreateEventW(nullptr, TRUE, FALSE, Raised() ? L"Local\\SpaceTide.TransferList.1.Administrator" : L"Local\\SpaceTide.TransferList.1");
    if (presence && GetLastError() != ERROR_ALREADY_EXISTS) return;
    // The foreground paste should display its progress, even if an older job
    // is minimized. A background arrival still leaves the selected job alone.
    if (front) Say(selected, GetTickCount64() + 1);
    Update(nullptr, true);
}

// What Windows refused, once more. (Say starts the timer again for what it still refuses.)
static void SayAgain()
{
    KillTimer(window, sayTimer);
    bool taken = false;
    for (auto& saying : sayings)
        if (saying.refused && saying.mark != member) taken |= Say(saying.mark, saying.value);
    if (sayings[0].refused) Join(GetForegroundWindow() == window);
    else if (taken && joined) Update(nullptr, true);
}

// The other program may come to the front, when this one is there and may say so.
static void Allow(HWND other)
{
    DWORD pid = 0;
    if (GetForegroundWindow() == window && GetWindowThreadProcessId(other, &pid)) AllowSetForegroundWindow(pid);
}

// leaving: this transfer's window closes for good. The next one takes its place at once, in front if this
// one was, and every other one draws its list anew: nobody waits for a timer to notice.
static void Detach(bool leaving = false)
{
    if (!joined) {
        sayings[0].refused = false;
        return;
    }
    Group group{};
    bool shown = !hidden;
    if (company && (!EnumWindows(Collect, reinterpret_cast<LPARAM>(&group)) || group.overflow)) group.count = 0;
    joined = hidden = minimized = false;
    Unsay(member);
    if (presence) { CloseHandle(presence); presence = nullptr; }
    for (const wchar_t* mark : { selected, paused, troubled, stage, tall, plainly }) Unsay(mark);
    KillTimer(window, 4);
    KillTimer(window, 3);
    if (list) { ShowParts(false); Resize(false); }
    HWND next = leaving && shown ? Next(group) : nullptr;
    if (next) {
        Allow(next);
        DWORD_PTR answer = 0;
        // (waits for it, so that it is on screen before this window goes: at most a moment if it is busy)
        SendMessageTimeoutW(next, selectJob, reinterpret_cast<WPARAM>(window), 0, SMTO_ABORTIFHUNG, 200, &answer);
    }
    for (int i = 0; i < group.count; i++)
        if (group.items[i].panel != window && group.items[i].panel != next) PostMessageW(group.items[i].panel, refresh, 0, 0);
}

// This transfer's window needs another height (at 96 dpi): for its progress, its list of files or its report. Alone it
// takes it at once; in a list of transfers every one of them is told, so that all stay one size.
static void Need(int height)
{
    need = height;
    if (!joined) {
        Resize(false);
        return;
    }
    Say(tall, height);
    Group group{};
    if (!EnumWindows(Collect, reinterpret_cast<LPARAM>(&group)) || group.overflow) group.count = 0;
    if (group.count <= 1) {
        most = height;
        if (!hidden) Resize(false);
        return;
    }
    most = 0;
    for (int i = 0; i < group.count; i++) most = std::max(most, static_cast<int>(group.items[i].height));
    if (!hidden && list && IsWindowVisible(list)) Resize(true);
    for (int i = 0; i < group.count; i++)
        if (group.items[i].panel != window) PostMessageW(group.items[i].panel, refresh, 0, 0);
}

// Called forward by a paste of items this transfer already takes where they go (PasteTakeOver): after Update has put it
// on screen, it comes to the front, out of the taskbar if it was there, as a click on its row in front leaves it.
static void Front()
{
    if (!joined || hidden) return;
    if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
    SetForegroundWindow(window);
}

static void Choose()
{
    int index = static_cast<int>(SendMessageW(list, LB_GETCURSEL, 0, 0));
    if (index < 0) return;
    auto other = reinterpret_cast<HWND>(SendMessageW(list, LB_GETITEMDATA, index, 0));
    if (other != window && GetPropW(other, member) && SameProgram(other)) {
        Allow(other);
        PostMessageW(other, selectJob, reinterpret_cast<WPARAM>(window), 0);
    }
}
}
