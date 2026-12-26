// The first page of a search by name: the names that come first, chosen from millions. No allocations or CRT calls here.
#include <algorithm>
#include <cstdint>
#include <intrin.h>

namespace {
// Same layout as NameSearch.NameOrder. Names and lengths are immutable in a scan.
struct Order
{
    const int* starts;
    const uint8_t* lengths;
    const uint8_t* names;
    const uint16_t* wide;
    const uint16_t* fold;
    int descending;
};

inline bool Digit(unsigned c) { return c - '0' < 10; }

// Match CompareNames, including leading zeroes and invariant casing from .NET.
template<class A, class B>
int Natural(const A* a, int na, const B* b, int nb, const uint16_t* fold)
{
    int i = 0, j = 0;
    while (i < na && j < nb) {
        unsigned x = a[i], y = b[j];
        if (Digit(x) && Digit(y)) {
            const int i0 = i, j0 = j;
            while (i < na && a[i] == '0') ++i;
            while (j < nb && b[j] == '0') ++j;
            const int di = i, dj = j;
            while (i < na && Digit(a[i])) ++i;
            while (j < nb && Digit(b[j])) ++j;
            if (i - di != j - dj) return (i - di) - (j - dj);
            for (int k = 0; k < i - di; ++k)
                if (a[di + k] != b[dj + k]) return a[di + k] - b[dj + k];
            if (di - i0 != dj - j0) return (dj - j0) - (di - i0);
        } else {
            if (x != y && fold[x] != fold[y]) return fold[x] - fold[y];
            ++i;
            ++j;
        }
    }
    return (na - i) - (nb - j);
}

int Names(const Order& o, int a, int b)
{
    const int x = o.starts[a], y = o.starts[b], na = o.lengths[a], nb = o.lengths[b];
    if (!na || !nb) return na - nb;
    if ((x | y) >= 0) return Natural(o.names + x, na, o.names + y, nb, o.fold);
    if (x >= 0) return Natural(o.names + x, na, o.wide + ~y, nb, o.fold);
    if (y >= 0) return Natural(o.wide + ~x, na, o.names + y, nb, o.fold);
    return Natural(o.wide + ~x, na, o.wide + ~y, nb, o.fold);
}

// Place the last visible name at its final position. Only the retained
// IDs are partitioned. Bound the work for unfavourable pivots with a heap.
template<class By>
void Select(int* best, int n, int limit, By before)
{
    int lo = 0, hi = n - 1;
    int64_t budget = 4LL * n;
    while (lo < hi) {
        budget -= hi - lo + 1;
        if (budget < 0) {
            std::partial_sort(best + lo, best + limit, best + hi + 1, before);
            return;
        }
        const int pivot = best[lo + (hi - lo) / 2];
        int left = lo, right = hi;
        while (left <= right) {
            while (left <= right && before(best[left], pivot)) ++left;
            while (left <= right && before(pivot, best[right])) --right;
            if (left <= right) {
                const int temp = best[left];
                best[left++] = best[right];
                best[right--] = temp;
            }
        }
        if (limit - 1 <= right) hi = right;
        else if (limit - 1 >= left) lo = left;
        else break;
    }
}
}

extern "C" int SelectNames(const Order* order, const int* ids, int n, int* best, int used, int limit)
{
    const auto& o = *order;
    auto before = [&](int a, int b) {
        return o.descending ? Names(o, b, a) < 0 : Names(o, a, b) < 0;
    };
    int worst = used == limit ? best[limit - 1] : -1;
    for (int i = 0; i < n; ++i) {
        if (worst >= 0 && !before(ids[i], worst)) continue;
        best[used++] = ids[i];
        if (used == 4 * limit) {
            Select(best, used, limit, before);
            used = limit;
            worst = best[limit - 1];
        }
    }
    if (used < limit) return used;
    if (used == limit && worst >= 0) return limit;
    Select(best, used, limit, before);
    return limit;
}
