using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Spacetide.Core.Copy;
using static Spacetide.UI.Words;

namespace Spacetide.UI
{
    // Shared by the desktop and native helper. Created only for an actual collision.
    // No COM apartment, clipboard or shell extensions are needed to display the two files.
    internal sealed class PasteConflict
    {
        const int Replace = 6, Skip = 7, Cancel = 2, Both = 8, All = 101;
        const uint Command = 0x111, Init = 0x110, Close = 0x10, Timer = 0x113;
        const uint SetFont = 0x30, Check = 0xf1, Checked = 0xf0;
        const uint Child = 0x50000000, Tab = 0x10000, Literal = 0x80;
        readonly CopyConflict _item;
        readonly bool _all;
        readonly CancellationToken _token;
        readonly List<IntPtr> _fonts = new List<IntPtr>();
        ConflictChoice _answer;
        IntPtr _check;
        bool _background;

        PasteConflict(CopyConflict item, bool all, CancellationToken token)
        {
            _item = item;
            _all = all;
            _token = token;
        }

#if TESTS
        /// <summary>A test's look at the window once it is on screen (its first tick): true closes it, as Cancel does.</summary>
        internal static Func<IntPtr, bool> ShownForTests;
#endif

        internal static unsafe ConflictChoice Show(IntPtr owner, CopyConflict item, bool all, CancellationToken token)
        {
            if (token.IsCancellationRequested) return ConflictChoice.Cancel;
            var dialog = new PasteConflict(item, all, token);
            dialog._background = owner == IntPtr.Zero || GetForegroundWindow() != owner;
            // Empty DLGTEMPLATE with caption, system menu and modal frame.
            var layout = new int[6];
            layout[0] = unchecked((int)0x80C80080);
            // In a language read from right to left Windows mirrors the window (WS_EX_LAYOUTRTL): every place below counts from
            // its right edge then.
            layout[1] = Core.Region.TextsFromRight ? 0x400000 : 0;
#if NATIVE_PASTE
            var before = _shown;
            _shown = dialog;
#else
            DialogProc callback = dialog.Handle;
#endif
            try
            {
#if NATIVE_PASTE
                var ended = DialogBoxIndirectParamW(IntPtr.Zero, layout, owner, &Handled, IntPtr.Zero);
#else
                var ended = DialogBoxIndirectParamW(IntPtr.Zero, layout, owner, callback, IntPtr.Zero);
#endif
                return ended == (IntPtr)1 ? dialog._answer : ConflictChoice.Cancel;
            }
            finally
            {
#if NATIVE_PASTE
                _shown = before;
#else
                GC.KeepAlive(callback);
#endif
                foreach (var font in dialog._fonts) DeleteObject(font);
                if (dialog._surface != IntPtr.Zero) DeleteObject(dialog._surface);
                if (dialog._bandBrush != IntPtr.Zero) DeleteObject(dialog._bandBrush);
            }
        }

        IntPtr Handle(IntPtr hwnd, uint message, IntPtr w, IntPtr l)
        {
            try
            {
                if (message == Init)
                {
                    Layout(hwnd);
                    return IntPtr.Zero;
                }
#if TESTS
                if (message == Timer && ShownForTests is Func<IntPtr, bool> shown && shown(hwnd))
                {
                    ShownForTests = null;
                    return Finish(hwnd, ConflictChoice.Cancel);
                }
#endif
                // The answer under the mouse, told by the pointer Windows is asked for; the timer sees it leave the window.
                if (message == 0x20) Point(w); // WM_SETCURSOR
                else if (message == Timer && _hot != IntPtr.Zero && GetCursorPos(out var at) && WindowFromPoint(at) != _hot) Point(IntPtr.Zero);
                if (message == Close || message == Timer && _token.IsCancellationRequested)
                    return Finish(hwnd, ConflictChoice.Cancel);
                if (message == Command && (w.ToInt64() >> 16) == 0)
                {
                    int id = (int)w;
                    if (id == Cancel) return Finish(hwnd, ConflictChoice.Cancel);
                    if (id == Replace || id == Skip || id == Both)
                    {
                        bool all = _check != IntPtr.Zero && SendMessageW(_check, Checked, IntPtr.Zero, IntPtr.Zero) == (IntPtr)1;
                        if (id == Both) return Finish(hwnd, all ? ConflictChoice.KeepBothAll : ConflictChoice.KeepBoth);
                        return Finish(hwnd, id == Replace ? (all ? ConflictChoice.ReplaceAll : ConflictChoice.Replace)
                            : (all ? ConflictChoice.SkipAll : ConflictChoice.Skip));
                    }
                }
                if (_surface != IntPtr.Zero) return Paint(hwnd, message, w, l);
            }
            catch { return Finish(hwnd, ConflictChoice.Cancel); }
            return IntPtr.Zero;
        }

        IntPtr Finish(IntPtr hwnd, ConflictChoice answer)
        {
            _answer = _token.IsCancellationRequested ? ConflictChoice.Cancel : answer;
            EndDialog(hwnd, (IntPtr)1);
            return (IntPtr)1;
        }

        void Layout(IntPtr hwnd)
        {
            var work = new Monitor { Size = Marshal.SizeOf<Monitor>() };
            if (!GetMonitorInfoW(MonitorFromWindow(hwnd, 2), ref work)) throw new IOException();
            int width = work.Area.Right - work.Area.Left, height = work.Area.Bottom - work.Area.Top;
            int dpi;
            try { dpi = (int)GetDpiForWindow(hwnd); }
            catch (EntryPointNotFoundException) { dpi = 96; }
#if TESTS
            // (the developer build's pictures at twice the size, as the paste window's: ST_DPI=192)
            if (int.TryParse(Environment.GetEnvironmentVariable("ST_DPI"), out int forced)) dpi = Math.Min(Math.Max(forced, 96), 384);
#endif
            _scale = Math.Min(Math.Max(1, dpi / 96.0), Math.Min(width / 800.0, height / 560.0));
            IntPtr Font(int size, int weight)
            {
                var font = CreateFontW(-Px(size), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
                if (font == IntPtr.Zero) throw new IOException();
                _fonts.Add(font);
                return font;
            }
            var normal = Font(14, 400);
            var strong = Font(14, 600);
            var title = Font(19, 600);
            _buttonFont = normal;
            Palette(hwnd);
            IntPtr Add(string kind, string label, uint style, IntPtr font, int x, int y, int cx, int cy,
                int id = 0, uint ink = DefaultInk)
            {
                // (the paths stay as they are, to be copied, and run from left to right: in a mirrored window the style that
                // makes a text box read the other way, WS_EX_RTLREADING, says that)
                bool path = kind == "EDIT";
                var h = CreateWindowExW(path && Core.Region.TextsFromRight ? 0x2000u : 0, kind, path ? label : Core.TextRuns.Embedded(label),
                    Child | style, Px(x), Px(y), Px(cx), Px(cy), hwnd, (IntPtr)id, IntPtr.Zero, IntPtr.Zero);
                if (h == IntPtr.Zero) throw new IOException();
                _colors[h] = ink == DefaultInk ? Ink : ink;
                SendMessageW(h, SetFont, font, IntPtr.Zero);
                return h;
            }
            SetWindowTextW(hwnd, Get("Replace the existing file?"));
            Add("STATIC", Path.GetFileName(_item.Destination), Literal | 0x4000, title, Margin, 15, Content, 28);

            // The two files beside each other, line by line: where each is, how large and how old.
            string Size(long bytes)
            {
                string exact = bytes.ToString("N0") + " B";
                return bytes < 1024 ? exact : Core.Format.Bytes(bytes) + " (" + exact + ")";
            }
            string Modified(long time)
            {
                var date = Core.Format.FromFileTime(time);   // (a file can carry a date no calendar has: the question is asked all the same)
                if (date == DateTime.MinValue) return "";
                // (parts of a second are said where they tell the two apart)
                bool close = Math.Abs(_item.SourceModified - _item.DestinationModified) < TimeSpan.TicksPerSecond;
                return Core.Format.Exact(close ? date : date.AddTicks(-(date.Ticks % TimeSpan.TicksPerSecond)));
            }
            string[] names = { Get("Folder"), Get("Size"), Get("Last change") };
            string[] incoming = { Path.GetDirectoryName(_item.Source), Size(_item.SourceSize), Modified(_item.SourceModified) };
            string[] existing = { Path.GetDirectoryName(_item.Destination), Size(_item.DestinationSize), Modified(_item.DestinationModified) };
            string newer = Get("Newer");
            int Width(string text, IntPtr font) => Units(Measure(hwnd, text, font).Right) + 2;
            int named = 0, widest = 0, mark = Width(newer, normal) + 8;
            for (int i = 0; i < 3; i++)
            {
                named = Math.Max(named, Width(names[i], normal));
                if (i > 0) widest = Math.Max(widest, Math.Max(Width(incoming[i], normal), Width(existing[i], normal)) + (i == 2 ? mark : 0));
            }
            // (each name over its value where words are too long to stand beside each other)
            bool stacked = named + 16 + widest > Inner;
            int line = Measure(hwnd, "Ag", normal).Bottom, high = Units(line);
            int from = stacked ? 0 : named + 16, room = Inner - from;
            Add("STATIC", Get("Incoming file"), Literal, strong, Left, BoxTop + 14, Inner, high);
            Add("STATIC", Get("Existing file"), Literal, strong, Right, BoxTop + 14, Inner, high);
            int y = BoxTop + 14 + high + 10;

            // Windows wraps a folder with the edit's own font and margins. Both have the longer one's height, and one of
            // more than four lines scrolls.
            const int maxLines = 4;
            int lines = 1;
            IntPtr Location(int x, string path)
            {
                Add("STATIC", names[0], Literal, normal, x, y, stacked ? Inner : named, high, ink: Subtle);
                var edit = Add("EDIT", path, Tab | 0x844, normal, x + from, y, room, high * maxLines);
                SendMessageW(edit, 0xd3, (IntPtr)(Core.Region.TextsFromRight ? 2 : 1), IntPtr.Zero); // EM_SETMARGINS, the side its lines begin at
                // An edit lays its text out anew when it is sized: once with its font and margins, before it is counted.
                // (As made, it still wraps for the font it was made with, and can count a line more than it shows.)
                MoveWindow(edit, Px(x + from), Px(y), Px(room), line, false);
                int count = (int)SendMessageW(edit, 0xba, IntPtr.Zero, IntPtr.Zero); // EM_GETLINECOUNT
                lines = Math.Max(lines, Math.Min(count, maxLines));
                if (count > maxLines && !StyleControl(edit, maxLines))
                {
                    if (_surface != IntPtr.Zero && Settings.Current.DarkTransfer)
                        SetWindowTheme(edit, "DarkMode_Explorer", null);
                    ShowScrollBar(edit, 1, true);
                }
                return edit;
            }
            var source = Location(Left, incoming[0]);
            var destination = Location(Right, existing[0]);
            if (stacked) y += high;
            void Fit(IntPtr edit, int x, int length)
            {
                MoveWindow(edit, Px(x + from), Px(y), Px(room), line * lines, false);
                SendMessageW(edit, 0xb1, (IntPtr)length, (IntPtr)length); // EM_SETSEL
                // Another control has the first focus, so the edit may have no caret to scroll.
                SendMessageW(edit, 0x115, (IntPtr)7, IntPtr.Zero); // WM_VSCROLL, SB_BOTTOM
            }
            Fit(source, Left, incoming[0].Length);
            Fit(destination, Right, existing[0].Length);
            y += Units(line * lines) + 8;
            for (int i = 1; i < 3; i++)
            {
                foreach (int x in new[] { Left, Right })
                {
                    string value = x == Left ? incoming[i] : existing[i];
                    int down = stacked ? high : 0, wide = Math.Min(room, Width(value, normal));
                    Add("STATIC", names[i], Literal, normal, x, y, stacked ? Inner : named, high, ink: Subtle);
                    Add("STATIC", value, Literal, normal, x + from, y + down, wide, high);
                    bool late = i == 2 && (x == Left ? _item.SourceModified > _item.DestinationModified : _item.DestinationModified > _item.SourceModified);
                    if (late) Add("STATIC", newer, Literal, normal, x + from + wide + 8, y + down, mark, high, ink: Good);
                }
                y += (stacked ? 2 * high : high) + 8;
            }
            _boxBottom = y + 6;
            y = _boxBottom + Rule + 12;
            // What each answer does.
            string name = Path.GetFileNameWithoutExtension(_item.Destination) + " (2)" + Path.GetExtension(_item.Destination);
            foreach (string told in new[] { string.Format(Get("Keep both gives the incoming file a number, such as {0}."), name),
                Get("Replace deletes the existing file permanently. Stop keeps what is done so far.") })
            {
                int tall = Units(Measure(hwnd, told, normal, Content).Bottom);
                Add("STATIC", told, Literal, normal, Margin, y, Content, tall, ink: Subtle);
                y += tall + 4;
            }
            y += 12;
            // The answers, at the right of the band, the last at its edge; and at its left, where there is room for it, whether
            // the answer is for all of them. (Remaining includes this file: a final decision has no later files to apply to.)
            (int Id, string Text)[] answers = { (Cancel, Get("Stop")), (Skip, Get("Skip file")), (Both, Get("Keep both")), (Replace, Get("Replace")) };
            int place = Content + 2 * Margin - 12;
            var places = new int[4];
            for (int i = 3; i >= 0; i--)
            {
                places[i] = Math.Max(82, Width(answers[i].Text, normal) + 30);
                place -= places[i] + (i < 3 ? 8 : 0);
            }
            if (_item.Remaining > 1)
            {
                string scope = Get("Apply to all remaining conflicts") + " (" + _item.Remaining.ToString("N0") + ")";
                int wide = Width(scope, normal) + 30;
                bool beside = Margin + wide + 16 <= place;
                _check = Add("BUTTON", scope, Tab | 3, normal, Margin, beside ? y + Rule + 14 : y, beside ? wide : Content, 24, All);
                _checkInBand = beside;
                if (!StyleControl(_check, beside ? -1 : 0) && _surface != IntPtr.Zero && Settings.Current.DarkTransfer &&
                    SetWindowTheme(_check, "DarkMode_Explorer", null) != 0) SetWindowTheme(_check, "", "");
                if (_all) SendMessageW(_check, Check, (IntPtr)1, IntPtr.Zero);
                if (!beside) y += 24 + 14;
            }
            _band = y;
            var skip = IntPtr.Zero;
            for (int i = 0; i < 4; i++)
            {
                var (id, text) = answers[i];
                _buttons[id] = text;
                uint style = _surface != IntPtr.Zero ? 11u : id == Skip ? 1u : 0u;
                var button = Add("BUTTON", text, Tab | style, normal, place, _band + Rule + 10, places[i], 32, id);
                if (id == Skip) skip = button;
                place += places[i] + 8;
            }
            var rect = new Rect { Right = Px(Content + 2 * Margin), Bottom = Px(_band + Band) };
            if (!AdjustWindowRectEx(ref rect, 0x80C80080, false, 0)) throw new IOException();
            int cx = rect.Right - rect.Left, cy = rect.Bottom - rect.Top;
            MoveWindow(hwnd, work.Area.Left + (width - cx) / 2, work.Area.Top + (height - cy) / 2, cx, cy, false);
            if (SetTimer(hwnd, (UIntPtr)1, 120, IntPtr.Zero) == UIntPtr.Zero) throw new IOException();
            // Skip file is the answer Enter gives: it loses nothing, and the rest goes on.
            if (!_background) SetFocus(skip);
            else
            {
                // Leave typing in the foreground app. Skip file remains the default button.
                SendMessageW(hwnd, 0x401, (IntPtr)Skip, IntPtr.Zero);  // DM_SETDEFID
                const uint showInactive = 0x0040 | 0x0010 | 0x0004 | 0x0002 | 0x0001;
                if (!SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, showInactive)) throw new IOException();
            }
        }

        // The window is made of sections from edge to edge, as the one it stands over (PasteWindow.cpp): the file's name, the two
        // files in a half each, what the answers do, and the band with the answers. Hard lines (Rule) part them.
        const int Margin = 20, Content = 740, BoxTop = 52, Rule = 2, Band = 54;
        const int Half = (Content + 2 * Margin - Rule) / 2, Inner = Half - 2 * Margin;
        const int Left = Margin, Right = Half + Rule + Margin;
        int _boxBottom, _band;
        bool _checkInBand;
        int Units(int pixels) => (int)Math.Ceiling(pixels / _scale);

        Rect Measure(IntPtr hwnd, string text, IntPtr font, int width = 0)
        {
            var dc = GetDC(hwnd);
            if (dc == IntPtr.Zero) throw new IOException();
            var prior = SelectObject(dc, font);
            try
            {
                var bounds = new Rect { Right = Px(width) };
                // DT_CALCRECT | DT_NOPREFIX, single line or wrapped to the given width.
                DrawTextW(dc, text, -1, ref bounds, width == 0 ? 0xc20u : 0xc10u);
                return bounds;
            }
            finally
            {
                SelectObject(dc, prior);
                ReleaseDC(hwnd, dc);
            }
        }

        bool StyleControl(IntPtr control, int lines)
        {
#if NATIVE_PASTE
            if (_surface != IntPtr.Zero && PasteReviewControl(control, lines) != 0) return true;
#endif
            return false;
        }

        // Only a name conflict creates these GDI objects. Standard controls keep their
        // accessibility names, tab order and keyboard behavior. Respect High Contrast.
        const uint DefaultInk = 0xffffffff;
        uint Surface, Bar, Line, Ink, Subtle, Good, Accent, Main, MainInk, Button, ButtonLine, RedButton, RedInk;
        readonly Dictionary<IntPtr, uint> _colors = new Dictionary<IntPtr, uint>();
        readonly Dictionary<int, string> _buttons = new Dictionary<int, string>();
        IntPtr _surface, _bandBrush, _buttonFont, _hot;
        int _corner;
        double _scale;
        int Px(int value) => (int)Math.Round(value * _scale);

        void Palette(IntPtr hwnd)
        {
            var contrast = new Contrast { Size = Marshal.SizeOf<Contrast>() };
            if (!SystemParametersInfoW(0x42, contrast.Size, ref contrast, 0) || (contrast.Flags & 1) != 0) return;
            // The very look of the window it stands over: the paste window's own (of the helper), or that of the app's window
            // (Settings > Copy / Move: Same as SpaceTide, or a dark or light one of its own).
            bool dark = Settings.Current.DarkTransfer;
            var look = new uint[Settings.LookParts];
#if NATIVE_PASTE
            unsafe
            {
                fixed (uint* into = look)
                    if (PasteReviewLook(into, look.Length) == 0) return;
            }
#else
            look = Array.ConvertAll(Settings.Current.TransferLook(dark) ?? new Settings().AppLook(dark), Settings.GdiColor);
#endif
            Surface = look[2]; Ink = look[7]; Subtle = look[8]; Accent = look[10]; Main = look[15]; MainInk = look[16]; Button = look[17];
            ButtonLine = look[18]; RedInk = look[23]; Good = look[24]; Bar = look[28]; Line = look[31];
            RedButton = Mix(Bar, look[22], 18);
            _corner = Settings.Current.TransferSquare ? 0 : (int)(Settings.GdiColor(look[30]) & 0xFF);
            _surface = CreateSolidBrush(Surface);
            _bandBrush = CreateSolidBrush(Bar);
            if (_surface == IntPtr.Zero || _bandBrush == IntPtr.Zero) throw new IOException();
            try
            {
                int value = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref value, 4);
                value = (int)look[0];
                DwmSetWindowAttribute(hwnd, 35, ref value, 4);
                value = (int)Ink;
                DwmSetWindowAttribute(hwnd, 36, ref value, 4);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        // a, by so many hundredths toward b
        static uint Mix(uint a, uint b, int hundredths)
        {
            uint Part(int shift) => (uint)(((a >> shift & 255) * (100 - hundredths) + (b >> shift & 255) * hundredths) / 100) << shift;
            return Part(0) | Part(8) | Part(16);
        }

        static void Fill(IntPtr dc, int left, int top, int right, int bottom, uint color)
        {
            var area = new Rect { Left = left, Top = top, Right = right, Bottom = bottom };
            SetDCBrushColor(dc, color);
            FillRect(dc, ref area, GetStockObject(18)); // DC_BRUSH
        }

        // A plate with smooth corners, as the window's own (PasteWindow.cpp: Rounded).
        void Box(IntPtr dc, Rect r, int corner, uint outside, uint fill, uint line)
        {
            Fill(dc, r.Left, r.Top, r.Right, r.Bottom, line);
            Fill(dc, r.Left + 1, r.Top + 1, r.Right - 1, r.Bottom - 1, fill);
            int n = Math.Min(Px(Math.Min(corner, _corner)), (r.Bottom - r.Top) / 2);
            if (n < 2) return;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double away = Math.Sqrt((n - x - 0.5) * (n - x - 0.5) + (n - y - 0.5) * (n - y - 0.5));
                    int plate = (int)(100 * Math.Min(Math.Max(n - away + 0.5, 0), 1)), body = (int)(100 * Math.Min(Math.Max(n - 1 - away + 0.5, 0), 1));
                    if (body == 100) continue;
                    uint color = Mix(outside, body > 0 ? Mix(line, fill, body) : line, plate);
                    foreach (int left in new[] { r.Left + x, r.Right - 1 - x })
                        foreach (int top in new[] { r.Top + y, r.Bottom - 1 - y }) SetPixelV(dc, left, top, color);
                }
        }

        void Point(IntPtr at)
        {
            if (at == _hot) return;
            foreach (var one in new[] { _hot, _hot = at })
                if (one != IntPtr.Zero && _buttons.ContainsKey(GetDlgCtrlID(one))) InvalidateRect(one, IntPtr.Zero, false);
        }

        IntPtr Paint(IntPtr hwnd, uint message, IntPtr w, IntPtr l)
        {
            if (message == 0x14) // WM_ERASEBKGND
            {
                GetClientRect(hwnd, out var bounds);
                FillRect(w, ref bounds, _surface);
                bounds.Top = Px(_band);
                FillRect(w, ref bounds, _bandBrush);
                foreach (int top in new[] { 0, BoxTop, _boxBottom, _band }) Fill(w, 0, Px(top), bounds.Right, Px(top) + Px(Rule), Line);
                Fill(w, Px(Half), Px(BoxTop), Px(Half) + Px(Rule), Px(_boxBottom), Line);
                return (IntPtr)1;
            }
            if (message == 0x138 || message == 0x135 || message == 0x133) // STATIC, BUTTON, EDIT
            {
                if (!_colors.TryGetValue(l, out uint ink)) return IntPtr.Zero;
                SetTextColor(w, ink);
                bool low = l == _check && _checkInBand;
                SetBkColor(w, low ? Bar : Surface);
                return low ? _bandBrush : _surface;
            }
            if (message == 0x2b) // WM_DRAWITEM
            {
                var item = DrawItem.At(l);
                if (!_buttons.TryGetValue(item.Id, out string caption)) return IntPtr.Zero;
                // (Skip file, which loses nothing, is the filled one, and Replace the red one. A veil lies on the one under the
                // mouse; the line inside is the keyboard's mark, once the keyboard is in use.)
                bool red = item.Id == Replace, main = item.Id == Skip, pressed = (item.State & 1) != 0;
                uint plate = main ? Main : red ? RedButton : Button, words = main ? MainInk : red ? RedInk : Ink;
                uint fill = pressed ? Mix(plate, Ink, 19) : item.Window == _hot ? Mix(plate, Ink, 10) : plate;
                Box(item.Dc, item.Area, 7, Bar, fill, main || red || ButtonLine == Button ? fill : ButtonLine);
                if ((item.State & 0x210) == 0x10) // ODS_FOCUS without ODS_NOFOCUSRECT
                {
                    int inside = Px(3);
                    var mark = new Rect { Left = item.Area.Left + inside, Top = item.Area.Top + inside, Right = item.Area.Right - inside, Bottom = item.Area.Bottom - inside };
                    Box(item.Dc, mark, 5, fill, fill, main ? MainInk : Accent);
                }
                SetBkColor(item.Dc, fill);
                SetTextColor(item.Dc, words);
                var prior = SelectObject(item.Dc, _buttonFont);
                DrawTextW(item.Dc, caption, -1, ref item.Area, 0x825); // centered, single line, literal
                SelectObject(item.Dc, prior);
                return (IntPtr)1;
            }
            return IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Contrast { internal int Size, Flags; internal IntPtr Scheme; }
        [StructLayout(LayoutKind.Sequential)]
        struct DrawItem
        {
            internal int Type, Id, Index, Action, State;
            internal IntPtr Window, Dc;
            internal Rect Area;
            internal UIntPtr Data;

            // (Marshal.PtrToStructure would bring reflection into the paste helper, a tenth of its size)
            internal static unsafe DrawItem At(IntPtr place) => *(DrawItem*)place;
        }
#if NATIVE_PASTE
        [DllImport("PasteWindow", ExactSpelling = true)] static extern int PasteReviewControl(IntPtr control, int lines);
        [DllImport("PasteWindow", ExactSpelling = true)] static extern unsafe int PasteReviewLook(uint* into, int count);
#endif
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("user32.dll")] static extern bool SystemParametersInfoW(int action, int size, ref Contrast data, int flags);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string list);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int key, ref int value, int bytes);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect bounds);
        [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref Rect bounds, IntPtr brush);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int DrawTextW(IntPtr dc, string text, int length, ref Rect bounds, uint format);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int kind);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] static extern uint SetBkColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] static extern uint SetDCBrushColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll")] static extern bool SetPixelV(IntPtr dc, int x, int y, uint color);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot at);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Spot at);
        [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr window);
        [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr window, IntPtr area, bool erase);

        [StructLayout(LayoutKind.Sequential)]
        struct Spot { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct Rect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct Monitor { internal int Size; internal Rect Screen, Area; internal int Flags; }
#if NATIVE_PASTE
        // (a function's address, not a delegate: what makes code for one at run time would be 27 KB more in the paste helper)
        [ThreadStatic] static PasteConflict _shown;
        [UnmanagedCallersOnly] static IntPtr Handled(IntPtr h, uint message, IntPtr w, IntPtr l) => _shown.Handle(h, message, w, l);
        [DllImport("user32.dll", ExactSpelling = true)] static extern unsafe IntPtr DialogBoxIndirectParamW(IntPtr module, int[] layout, IntPtr owner,
            delegate* unmanaged<IntPtr, uint, IntPtr, IntPtr, IntPtr> callback, IntPtr data);
#else
        delegate IntPtr DialogProc(IntPtr h, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll", ExactSpelling = true)] static extern IntPtr DialogBoxIndirectParamW(IntPtr module, int[] layout, IntPtr owner, DialogProc callback, IntPtr data);
#endif
        [DllImport("user32.dll")] static extern bool EndDialog(IntPtr h, IntPtr result);
        [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr h, int bar, bool show);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr callback);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr monitor, ref Monitor info);
        [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int cx, int cy, bool repaint);
        [DllImport("user32.dll")] static extern bool AdjustWindowRectEx(ref Rect rect, uint style, bool menu, uint extended);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool SetWindowTextW(IntPtr h, string text);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr CreateWindowExW(uint extended, string kind, string text, uint style, int x, int y, int cx, int cy,
            IntPtr parent, IntPtr id, IntPtr instance, IntPtr data);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr CreateFontW(int h, int w, int escape, int orientation, int weight, uint italic, uint underline,
            uint strike, uint charset, uint output, uint clip, uint quality, uint pitch, string name);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr font);
    }
}
