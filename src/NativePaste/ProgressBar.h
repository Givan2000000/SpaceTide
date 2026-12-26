// The bar of a transfer as SpaceTide's own Progress bars draw theirs (Theme.xaml: the ProgressBar style, StillProgress and
// MovingProgress, with TaskIndicators.xaml's TaskChomper), at their sizes and their pace: Static, Sweep, Blocks and the
// moving chomper. (Windows' own bar is the standard control as Windows draws it.) Each picture of the bar is worked out
// here point by point, with smooth edges, and put on the screen at once, so that a bar that moves never flickers. A column
// that only runs through the middle of the bar is one colour from top to bottom and is worked out once; only the round
// ends are worked out point by point. The chomper's pictures are made once and kept.
namespace ProgressBar
{
// The picture of the bar, the size it is made for, and what it is put on the screen from.
static HDC paper;
static HBITMAP sheet;
static DWORD* dots;
static int sheetWidth, sheetHeight;
// The chomper's pictures: 36 for each of its 0.6 seconds, facing right and facing left, and which of them are made.
constexpr int bites = 36;
static std::unique_ptr<DWORD[]> chomper;
static int chomperSize;
static bool made[2][bites];

struct Shade { float r, g, b; };
static Shade Of(COLORREF c) { return { float(GetRValue(c)), float(GetGValue(c)), float(GetBValue(c)) }; }
static Shade Over(Shade under, Shade over, float share)
{
    return { under.r + (over.r - under.r) * share, under.g + (over.g - under.g) * share, under.b + (over.b - under.b) * share };
}
// (a picture's points keep blue first)
static DWORD Dot(Shade s) { return (DWORD(s.r + 0.5f) << 16) | (DWORD(s.g + 0.5f) << 8) | DWORD(s.b + 0.5f); }

// A box with round ends: its left and right, its top and bottom, how round, and what it is filled with (at its left
// and its right, which may differ), seen through as much as shown says.
struct Box { float left, right, top, bottom, round; Shade from, to; float shown; };

// How much of the point whose middle is (x, y) the box covers, from 0 to 1.
static float Cover(const Box& box, float x, float y)
{
    float halfWidth = (box.right - box.left) / 2, halfHeight = (box.bottom - box.top) / 2;
    if (halfWidth <= 0 || halfHeight <= 0) return 0;
    float bend = std::min(box.round, std::min(halfWidth, halfHeight));
    float across = std::fabs(x - (box.left + box.right) / 2) - (halfWidth - bend);
    float down = std::fabs(y - (box.top + box.bottom) / 2) - (halfHeight - bend);
    float out = across > 0 && down > 0 ? std::sqrt(across * across + down * down) - bend : std::max(across, down) - bend;
    return std::clamp(0.5f - out, 0.f, 1.f);
}

static Shade Paint(Shade under, const Box& box, float x, float y)
{
    float covered = Cover(box, x, y) * box.shown;
    if (covered <= 0) return under;
    float along = box.right > box.left ? std::clamp((x - box.left) / (box.right - box.left), 0.f, 1.f) : 0;
    return Over(under, Over(box.from, box.to, along), covered);
}

// The point at (x, y): the window, the track over it, what is done over that.
static Shade At(Shade ground, const Box* boxes, int count, float x, float y)
{
    Shade shade = ground;
    for (int i = 0; i < count; i++) shade = Paint(shade, boxes[i], x, y);
    return shade;
}

// ---- The chomper (TaskChomper): a gold disc of two jaws that open and close around one middle, with a face that stays
// still and a crumb in front, drawn in its 24 units. The upper jaw turns from -32 to -1 degrees and back in 0.6 seconds
// (eased as a sine), the lower one as far the other way; the crumb comes towards the mouth, fades and comes back.

static bool InEllipse(double u, double v, double x, double y, double across, double down)
{
    double a = (u - x) / across, b = (v - y) / down;
    return a * a + b * b <= 1;
}

// The shine on the upper jaw: a curve (M3.4 8.6 Q5.2 4.9 9 4.5) drawn 1.25 wide with round ends.
static bool OnShine(double u, double v)
{
    if (u < 2.7 || u > 9.7 || v < 3.8 || v > 9.3) return false;
    double best = 1e9, x0 = 3.4, y0 = 8.6;
    for (int i = 1; i <= 12; i++) {
        double t = i / 12.0, s = 1 - t;
        double x1 = s * s * 3.4 + 2 * s * t * 5.2 + t * t * 9, y1 = s * s * 8.6 + 2 * s * t * 4.9 + t * t * 4.5;
        double dx = x1 - x0, dy = y1 - y0;
        double along = std::clamp(((u - x0) * dx + (v - y0) * dy) / (dx * dx + dy * dy), 0.0, 1.0);
        double ax = x0 + dx * along - u, ay = y0 + dy * along - v;
        best = std::min(best, ax * ax + ay * ay);
        x0 = x1;
        y0 = y1;
    }
    return best <= 0.625 * 0.625;
}

// The gold of the disc, by the distance from its middle (ChomperGold: #FFDB53, #FFCA32 at 0.78, #E78912 at the edge).
static void Gold(double share, double& r, double& g, double& b)
{
    if (share <= 0.78) {
        double t = share / 0.78;
        r = 255; g = 219 + (202 - 219) * t; b = 83 + (50 - 83) * t;
    }
    else {
        double t = std::min(1.0, (share - 0.78) / 0.22);
        r = 255 + (231 - 255) * t; g = 202 + (137 - 202) * t; b = 50 + (18 - 50) * t;
    }
}

// One sample: its colour and how much of it shows (0: none).
static double Sample(double u, double v, double turnCos, double turnSin, double crumbAt, double crumbShown,
                     double& r, double& g, double& b)
{
    if (InEllipse(u, v, 7.5, 11.45, 1.9, 1.05)) { r = 242; g = 138; b = 59; return 1; }   // the cheek
    if (InEllipse(u, v, 12.75, 6.65, 0.75, 0.75)) { r = g = b = 255; return 1; }         // the light in the eye
    if (InEllipse(u, v, 12.3, 7.6, 1.9, 2.3)) { r = 40; g = 33; b = 52; return 1; }       // the eye
    if (OnShine(u, v)) { r = 255; g = 245; b = 180; return 1; }
    double dx = u - 10.25, dy = v - 12, away = dx * dx + dy * dy;
    if (away <= 9.75 * 9.75) {
        // (the upper half turned by the jaw's angle, the lower half as far the other way, and the back between them)
        bool upper = -dx * turnSin + dy * turnCos <= 0, lower = -dx * turnSin - dy * turnCos <= 0;
        bool back = away <= 8.64 * 8.64 && dx < 0 && std::fabs(dy) <= -dx * 5 / 7.05;
        if (upper || lower || back) {
            Gold(std::sqrt(away) / 9.75, r, g, b);
            return 1;
        }
    }
    if (crumbShown > 0 && InEllipse(u, v, 22.1 + crumbAt, 12, 1.6, 1.6)) {
        r = GetRValue(crumbFill); g = GetGValue(crumbFill); b = GetBValue(crumbFill);
        return crumbShown;
    }
    return 0;
}

// Picture k of the 36, facing left when back: its points seen through as much as their alpha says (premultiplied),
// each from 16 samples.
static void Make(DWORD* to, int size, int k, bool back)
{
    constexpr double pi = 3.14159265358979323846;
    double t = k / 60.0;
    double swing = t < 0.3 ? t / 0.3 : (0.6 - t) / 0.3;
    double turn = (-32 + 31 * (1 - std::cos(pi * swing)) / 2) * pi / 180;
    double crumbAt = t < 0.28 ? -9 * t / 0.28 : t < 0.42 ? -9 : 0;
    double crumbShown = t < 0.2 ? 1 : t < 0.28 ? (0.28 - t) / 0.08 : t < 0.44 ? 0 : t < 0.58 ? (t - 0.44) / 0.14 : 1;
    double turnCos = std::cos(turn), turnSin = std::sin(turn);
    for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++) {
            double r = 0, g = 0, b = 0, a = 0;
            for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++) {
                    double u = (x + (sx + 0.5) / 4) * 24 / size, v = (y + (sy + 0.5) / 4) * 24 / size;
                    if (back) u = 24 - u;
                    double sr = 0, sg = 0, sb = 0;
                    double seen = Sample(u, v, turnCos, turnSin, crumbAt, crumbShown, sr, sg, sb);
                    r += sr * seen; g += sg * seen; b += sb * seen; a += seen;
                }
            to[y * size + x] = (DWORD(a * 255 / 16 + 0.5) << 24) | (DWORD(r / 16 + 0.5) << 16) | (DWORD(g / 16 + 0.5) << 8) |
                DWORD(b / 16 + 0.5);
        }
}

// The chomper laid on the bar's picture, its left at x.
static void Lay(int x, int size, int k, bool back)
{
    if (size <= 0 || size > sheetHeight) return;
    if (size != chomperSize) {
        chomper.reset(new (std::nothrow) DWORD[static_cast<size_t>(size) * size * bites * 2]);
        chomperSize = chomper ? size : 0;
        std::memset(made, 0, sizeof(made));
        if (!chomper) return;
    }
    DWORD* picture = chomper.get() + (static_cast<size_t>(back) * bites + k) * size * size;
    if (!made[back][k]) {
        Make(picture, size, k, back);
        made[back][k] = true;
    }
    int top = (sheetHeight - size) / 2;
    for (int y = 0; y < size; y++)
        for (int i = 0; i < size; i++) {
            if (x + i < 0 || x + i >= sheetWidth) continue;
            DWORD source = picture[y * size + i];
            DWORD alpha = source >> 24;
            if (!alpha) continue;
            DWORD& dot = dots[(top + y) * sheetWidth + x + i];
            if (alpha == 255) { dot = source & 0xFFFFFF; continue; }
            auto part = [&](int shift) {
                return (((source >> shift) & 255) + ((dot >> shift) & 255) * (255 - alpha) / 255) << shift;
            };
            dot = part(0) | part(8) | part(16);
        }
}

static void Free()
{
    if (paper) DeleteDC(paper);
    if (sheet) DeleteObject(sheet);
    paper = nullptr;
    sheet = nullptr;
    dots = nullptr;
    sheetWidth = sheetHeight = 0;
    chomper.reset();
    chomperSize = 0;
}

// Draws the bar of size width x height on dc. style: BarStyle. value: the percent done, or -1 while it is not known.
// held: paused (the bar of a paused transfer is still, in the colour of care). moves: it is to move now, at this time
// (milliseconds); a bar that is still shows its first picture. ground, track, care: the window, the bar's track, a pause.
static void Draw(HDC dc, int width, int height, int style, int value, bool held, bool moves, ULONGLONG now, int dpi,
                 COLORREF ground, COLORREF track, COLORREF care)
{
    if (width <= 0 || height <= 0) return;
    if (width != sheetWidth || height != sheetHeight || !paper) {
        Free();
        BITMAPINFO info{};
        info.bmiHeader.biSize = sizeof(info.bmiHeader);
        info.bmiHeader.biWidth = width;
        info.bmiHeader.biHeight = -height;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        void* bits = nullptr;
        paper = CreateCompatibleDC(dc);
        sheet = paper ? CreateDIBSection(dc, &info, DIB_RGB_COLORS, &bits, nullptr, 0) : nullptr;
        if (!sheet) { Free(); return; }
        // (in a mirrored window the bar fills from the right: its picture is not mirrored itself, so Windows turns it around)
        SetLayout(paper, 0);
        SelectObject(paper, sheet);
        dots = static_cast<DWORD*>(bits);
        sheetWidth = width;
        sheetHeight = height;
    }
    GdiFlush();
    auto scaled = [dpi](double units) { return static_cast<float>(units * dpi / 96); };
    // The track: the bar's whole height, but for the chomper's, which is 6 high in the middle of its 16.
    float top = 0, bottom = static_cast<float>(height);
    if (style == ChomperBar) {
        top = std::floor((height - scaled(6)) / 2);
        bottom = top + std::round(scaled(6));
    }
    float bend = squareCorners ? 0 : style == BlocksBar ? std::min(scaled(3), (bottom - top) / 2) : (bottom - top) / 2;
    const Shade behind = Of(ground);
    Box boxes[2] = { { 0, float(width), top, bottom, bend, Of(track), Of(track), 1 }, {} };
    int count = 1;
    Shade from = Of(held ? care : barFrom), to = Of(held ? care : barTo);
    double seconds = moves ? static_cast<double>(now % 3600000) / 1000 : 0;
    // The pulse of a bar that fills (Sweep and Blocks): what is done fades to 72% and back in 0.9 seconds each way.
    float pulse = 1;
    if (moves && style != ChomperBar) {
        double swing = std::fmod(seconds, 1.8);
        pulse = static_cast<float>(1 - 0.28 * (swing < 0.9 ? swing / 0.9 : (1.8 - swing) / 0.9));
    }
    int front = 0;
    if (value >= 0) {
        // (a first bit of progress shows as a dot, not as a sliver)
        front = MulDiv(width, std::min(value, 100), 100);
        if (front > 0) front = std::max(front, std::min(width, static_cast<int>(bottom - top)));
        if (front > 0) boxes[count++] = { 0, float(front), top, bottom, bend, from, to, pulse };
    }
    else if (style == StaticBar) boxes[count++] = { 0, float(width), top, bottom, bend, from, to, 1 };
    else if (style != ChomperBar) {
        // Sweep: a part 30% as long goes from the left to 70% of the way and back, in 0.9 seconds each way.
        double swing = std::fmod(seconds, 1.8);
        float at = static_cast<float>(0.7 * width * (swing < 0.9 ? swing / 0.9 : (1.8 - swing) / 0.9));
        boxes[count++] = { std::round(at), std::round(at + 0.3f * width), top, bottom, bend, from, to, 1 };
    }
    // Blocks: 8 of every 10 units, from the left, of all of it (and of Static's bar while the total is not known).
    bool blocks = style == BlocksBar || (style == StaticBar && value < 0);
    int block = 0, gapFrom = MulDiv(8, dpi, 96), gapTo = MulDiv(10, dpi, 96);
    const int rowsFrom = static_cast<int>(top), rowsTo = static_cast<int>(bottom);
    const DWORD empty = Dot(behind);
    for (int x = 0; x < width; x++) {
        DWORD* column = dots + x;
        if (blocks) {
            while (x >= gapTo) {
                block++;
                gapFrom = MulDiv(10 * block + 8, dpi, 96);
                gapTo = MulDiv(10 * block + 10, dpi, 96);
            }
            if (x >= gapFrom) {
                for (int y = 0; y < height; y++) column[y * width] = empty;
                continue;
            }
        }
        float middle = x + 0.5f;
        bool rounding = false;
        for (int i = 0; i < count; i++) {
            float reach = std::min(boxes[i].round, (boxes[i].right - boxes[i].left) / 2) + 1;
            if (middle > boxes[i].left - 1 && middle < boxes[i].right + 1 &&
                (middle < boxes[i].left + reach || middle > boxes[i].right - reach)) rounding = true;
        }
        if (rounding) {
            for (int y = 0; y < height; y++) column[y * width] = Dot(At(behind, boxes, count, middle, y + 0.5f));
            continue;
        }
        DWORD inside = Dot(At(behind, boxes, count, middle, (top + bottom) / 2));
        for (int y = 0; y < height; y++) column[y * width] = y >= rowsFrom && y < rowsTo ? inside : empty;
    }
    if (style == ChomperBar) {
        // The chomper's middle at the front of what is done; while the total is not known it goes along the bar and
        // back, facing the way it goes, in a second for each 180 units of the way (one at least, four at most).
        int size = height, span = std::max(0, width - size), x;
        bool back = false;
        if (value >= 0) x = std::clamp(front - size / 2, 0, span);
        else {
            double lap = std::clamp(span * 96.0 / dpi / 180, 1.0, 4.0), at = std::fmod(seconds, 2 * lap);
            back = at >= lap;
            x = static_cast<int>(span * (back ? 2 * lap - at : at) / lap + 0.5);
        }
        int k = moves ? static_cast<int>(now % 600) * bites / 600 : 0;
        Lay(x, size, k, back);
    }
    BitBlt(dc, 0, 0, width, height, paper, 0, 0, SRCCOPY);
}
}
