// Only handles opened by CopyRun are allowed here. No path lookup, replacement, deletion or policy.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <winioctl.h>
#include <algorithm>
#include <new>
#ifdef PASTE_TESTS
#include <tuple>
#include <vector>
extern "C" void PasteMark(int id) noexcept;
#else
#define PasteMark(id)
#endif

static DWORD Read(HANDLE source, void* buffer, DWORD capacity, DWORD expected)
{
    DWORD n = 0;
    if (!ReadFile(source, buffer, capacity, &n, nullptr)) return GetLastError();
    return n == expected ? ERROR_SUCCESS : ERROR_FILE_INVALID;
}

static DWORD Write(HANDLE target, BYTE* buffer, DWORD length, DWORD aligned)
{
    if (aligned > length) ZeroMemory(buffer + length, aligned - length);
    DWORD n = 0;
    if (!WriteFile(target, buffer, aligned, &n, nullptr)) return GetLastError();
    return n == aligned ? ERROR_SUCCESS : ERROR_WRITE_FAULT;
}

// Set two seconds after a stop (StuckCalls.cs): what still waits for the drive then is cancelled, and that is noted.
static volatile LONG overdue, cancelled;
extern "C" int PasteOverdue(int on)
{
    overdue = on;
    return InterlockedExchange(&cancelled, 0);
}

static constexpr DWORD look = 200;      // how often a wait asks for it
static void Join(HANDLE thread)
{
    while (WaitForSingleObject(thread, look) == WAIT_TIMEOUT)
        if (overdue && CancelSynchronousIo(thread)) cancelled = 1;
    CloseHandle(thread);
}

// Use the performance counter for elapsed time even when the system clock changes.
static LONGLONG Tick() noexcept
{
    LARGE_INTEGER tick;
    QueryPerformanceCounter(&tick);
    return tick.QuadPart;
}

static LONGLONG MicrosecondsSince(LONGLONG start) noexcept
{
    LARGE_INTEGER second;
    QueryPerformanceFrequency(&second);
    return (Tick() - start) * 1'000'000 / second.QuadPart;
}

extern "C" {
__declspec(dllimport) LONG NTAPI NtSetInformationThread(HANDLE thread, int kind, const void* value, ULONG length);
__declspec(dllimport) LONG NTAPI NtReadFile(HANDLE file, HANDLE event, void* apc, void* context, void* result, void* data, ULONG length, const LONGLONG* at, void* key);
__declspec(dllimport) LONG NTAPI NtWriteFile(HANDLE file, HANDLE event, void* apc, void* context, void* result, const void* data, ULONG length, const LONGLONG* at, void* key);
}

// Windows notes what a program reads and writes through Windows' memory in its first ten seconds, and reads all of it
// again before the program's next start. Here that is the files of the last copy, and the next one would wait for them,
// up to a second from a hard drive. What a thread does at a low I/O priority is not noted. A drive serves such a request
// after everybody else's, so this is only for a read of what is in memory already, or a write that goes no further.
// missing: Ahead's, for a read that took so long that a drive must have been asked after all. Null: the usual priority stays.
struct Quietly {
    Quietly(volatile LONG* missing, DWORD bytes) noexcept : missing(missing), limit(2000 + bytes / 1024), start(missing ? Tick() : 0) { if (missing) Priority(1); }
    ~Quietly()
    {
        if (!missing) return;
        Priority(2);
        if (MicrosecondsSince(start) > limit) *missing = 2;
    }
    Quietly(const Quietly&) = delete;
    Quietly& operator=(const Quietly&) = delete;

private:
    volatile LONG* const missing;
    const DWORD limit;
    const LONGLONG start;

    // ThreadIoPriority: 1 is low, 2 the usual.
    static void Priority(ULONG level) noexcept
    {
        NtSetInformationThread(GetCurrentThread(), 22, &level, sizeof(level));
#ifdef PASTE_TESTS
        if (level == 1) InterlockedIncrement(&used);
#endif
    }
#ifdef PASTE_TESTS
public:
    static inline volatile LONG used = 0;
#endif
};
#ifdef PASTE_TESTS
extern "C" LONG QuietCount() { return InterlockedExchange(&Quietly::used, 0); }
#endif

// Brings a part of a file into Windows' memory with many requests at once, and waits for it. False: it may not be there.
// To ask for what is there already takes longer than to read it, so one page is asked for first: from memory that takes a
// microsecond or two, from any drive more than five. (A thread's first request is slower: a second page settles it.)
// missing: 1 if the part before came from a drive, and the whole is asked for at once. If that is faster than 4 GB a
// second, it was there, or the drive is a very fast one, and the next part is tried with a page again. 2 if a page was
// missing beside one that was there: the whole every time.
static bool Ahead(HANDLE section, LONGLONG at, DWORD n, volatile LONG& missing, bool* brought = nullptr)
{
    void* view = MapViewOfFile(section, FILE_MAP_READ, static_cast<DWORD>(at >> 32), static_cast<DWORD>(at), n);
    if (!view) return false;
    static constexpr LONGLONG never = MAXLONGLONG;
    const auto ask = [view](DWORD from, DWORD bytes) {
        WIN32_MEMORY_RANGE_ENTRY range{ static_cast<BYTE*>(view) + from, bytes };
        const LONGLONG start = Tick();
        return PrefetchVirtualMemory(GetCurrentProcess(), 1, &range, 0) ? MicrosecondsSince(start) : never;
    };
    LONGLONG took = missing ? never : ask(n / 2, 1);
    if (took > 5 && took <= 25) took = ask(n / 4, 1);
    const bool all = took > 5;
    if (all) {
        took = ask(0, n);
        const bool slow = took > 5 + n / 4200;
        InterlockedCompareExchange(&missing, slow, !slow);
        // As in SpreadCopy.Ahead, a fast SSD can beat the threshold for trying a page again.
        // Only a block returned at memory speed is free of the job's share.
        if (brought) *brought = took > 5 + n / 16384;
    }
    UnmapViewOfFile(view);
    return !all || took != never;
}

// The same for a file that has no section yet.
static bool AheadOf(HANDLE file, LONGLONG at, DWORD n, volatile LONG& missing)
{
    HANDLE section = CreateFileMappingW(file, nullptr, PAGE_READONLY, 0, 0, nullptr);
    if (!section) return false;
    const bool there = Ahead(section, at, n, missing);
    CloseHandle(section);
    return there;
}

// A part of a source of this size that is read through Windows' memory.
extern "C" LONG QuietRead(HANDLE source, void* data, DWORD capacity, LONGLONG at, LONGLONG size, void* result, volatile LONG* missing)
{
    const DWORD n = static_cast<DWORD>(std::min<LONGLONG>(capacity, size - at));
    Quietly quietly(at < size && AheadOf(source, at, n, *missing) ? missing : nullptr, n);
    return NtReadFile(source, nullptr, nullptr, nullptr, result, data, capacity, &at, nullptr);
}

// A part of a target that is left in Windows' memory.
extern "C" LONG QuietWrite(HANDLE target, const void* data, DWORD length, LONGLONG at, void* result)
{
    LONG none = 0;
    Quietly quietly(&none, length);
    return NtWriteFile(target, nullptr, nullptr, nullptr, result, data, length, &at, nullptr);
}

// buffered: the target is left in Windows' memory.
extern "C" DWORD PasteBlock(HANDLE source, HANDLE target, BYTE* buffer, DWORD capacity, DWORD size, DWORD aligned, int buffered, volatile LONG* missing)
{
    if (!size || size >= capacity || size > aligned || aligned > capacity) return ERROR_INVALID_PARAMETER;
    DWORD error;
    {
        Quietly quietly(AheadOf(source, 0, size, *missing) ? missing : nullptr, size);
        error = Read(source, buffer, capacity, size);
    }
    if (error) return error;
    LONG none = 0;
    Quietly quietly(buffered ? &none : nullptr, size);
    return Write(target, buffer, size, aligned);
}

#ifdef PASTE_TESTS
// One writer per counter. The caller reads these only after PasteEnd joins the reader.
struct Sample {
    LONGLONG calls, total, peak, offset;

    void Add(LONGLONG start, LONGLONG at) noexcept
    {
        const LONGLONG elapsed = Tick() - start;
        ++calls;
        total += elapsed;
        if (elapsed > peak) { peak = elapsed; offset = at; }
    }
};

struct PipeTimes { Sample read, full, write, empty; };
static_assert(sizeof(PipeTimes) == 16 * sizeof(LONGLONG));
#endif

// The writer owns the oldest slot until its synchronous write finishes. The reader owns
// the newest slot until the full read succeeds. No locks are held across disk operations.
struct Pipe {
    HANDLE source;
    BYTE** buffers;
    DWORD count, capacity;
    LONGLONG remaining;
    const LONGLONG size = remaining;
    HANDLE thread = nullptr, hint = nullptr;
    SRWLOCK lock = SRWLOCK_INIT;
    CONDITION_VARIABLE changed = CONDITION_VARIABLE_INIT;
    CONDITION_VARIABLE advance = CONDITION_VARIABLE_INIT;
    DWORD head = 0, queued = 0, error = 0;
    bool closed = false;
#ifdef PASTE_TESTS
    // Vary only the first read. The consumer checks the same byte boundary
    // independently before letting any data from this buffer reach the drive.
    DWORD first = 0;
    LONGLONG consumed = 0;
    PipeTimes* times = nullptr;
#endif

    // A hint never supplies copy data. Only the regular reader advances the window
    // and validates bytes. Stop at memory pressure or any failed hint.
    static DWORD WINAPI Hint(void* context)
    {
        auto& p = *static_cast<Pipe*>(context);
        HANDLE map = CreateFileMappingW(p.source, nullptr, PAGE_READONLY, 0, 0, nullptr);
        if (!map) return 0;
        auto* base = static_cast<BYTE*>(MapViewOfFile(map, FILE_MAP_READ, 0, 0, static_cast<SIZE_T>(p.size)));
        CloseHandle(map);
        if (!base) return 0;

        constexpr LONGLONG slice = 8LL << 20, lead = 16LL << 20;
        MEMORYSTATUSEX memory{};
        memory.dwLength = sizeof(memory);
        LONGLONG at = 0;
        AcquireSRWLockExclusive(&p.lock);
        while (!p.closed && !p.error && p.remaining && at < p.size) {
            const LONGLONG done = p.size - p.remaining;
            if (at + slice > done + lead) {
                SleepConditionVariableSRW(&p.advance, &p.lock, INFINITE, 0);
                continue;
            }
            // Don't chase the reader over ranges it has already consumed.
            at = std::max(at, done);
            const LONGLONG length = std::min(slice, p.size - at);
            ReleaseSRWLockExclusive(&p.lock);
            WIN32_MEMORY_RANGE_ENTRY range{ base + at, static_cast<SIZE_T>(length) };
            bool ok = GlobalMemoryStatusEx(&memory) && memory.dwMemoryLoad < 80 &&
                memory.ullAvailPhys >= (2ULL << 30) && PrefetchVirtualMemory(GetCurrentProcess(), 1, &range, 0);
            at += length;
            AcquireSRWLockExclusive(&p.lock);
            if (!ok) break;
        }
        ReleaseSRWLockExclusive(&p.lock);
        UnmapViewOfFile(base);
        return 0;
    }

    static DWORD WINAPI ReadAhead(void* context)
    {
        auto& p = *static_cast<Pipe*>(context);
        AcquireSRWLockExclusive(&p.lock);
        while (!p.closed && !p.error && p.remaining > 0) {
            if (p.queued == p.count) {
#ifdef PASTE_TESTS
                const auto start = p.times ? Tick() : 0;
#endif
                SleepConditionVariableSRW(&p.changed, &p.lock, INFINITE, 0);
#ifdef PASTE_TESTS
                if (p.times) p.times->full.Add(start, p.size - p.remaining);
#endif
                continue;
            }
            auto* next = p.buffers[(p.head + p.queued) % p.count];
            DWORD request = p.capacity;
#ifdef PASTE_TESTS
            if (p.remaining == p.size) request = p.first;
#endif
            DWORD n = static_cast<DWORD>(std::min<LONGLONG>(request, p.remaining));
            ReleaseSRWLockExclusive(&p.lock);
#ifdef PASTE_TESTS
            const auto start = p.times ? Tick() : 0;
#endif
            DWORD status = Read(p.source, next, request, n);
#ifdef PASTE_TESTS
            if (p.times) p.times->read.Add(start, p.size - p.remaining);
#endif
            // Check through EOF, including an original that exactly fills the last block.
            if (!status && p.remaining == request) {
                LARGE_INTEGER actual{}, pos{};
                if (!GetFileSizeEx(p.source, &actual) || !SetFilePointerEx(p.source, {}, &pos, FILE_CURRENT) ||
                    actual.QuadPart != pos.QuadPart) status = ERROR_FILE_INVALID;
            }
            AcquireSRWLockExclusive(&p.lock);
            p.error = status;
            if (!status) { ++p.queued; p.remaining -= n; }
            WakeConditionVariable(&p.changed);
            WakeConditionVariable(&p.advance);
        }
        ReleaseSRWLockExclusive(&p.lock);
        return 0;
    }
};

#ifdef PASTE_TESTS
extern "C" Pipe* PasteBegin(HANDLE source, BYTE** buffers, DWORD count, DWORD capacity, LONGLONG size, int prefetch, DWORD first, PipeTimes* times)
#else
extern "C" Pipe* PasteBegin(HANDLE source, BYTE** buffers, DWORD count, DWORD capacity, LONGLONG size, int prefetch)
#endif
{
    if (count < 2 || !capacity || size <= 0) return nullptr;
    // A cache probe can leave a synchronous source at a nonzero offset. The fallback reads by offset.
    if (!SetFilePointerEx(source, {}, nullptr, FILE_BEGIN)) return nullptr;
    auto* pipe = new (std::nothrow) Pipe{ source, buffers, count, capacity, size };
    if (!pipe) return nullptr;
#ifdef PASTE_TESTS
    if (!first || first > capacity || first % 4096) { delete pipe; return nullptr; }
    pipe->first = first;
    pipe->times = times;
#endif
    pipe->thread = CreateThread(nullptr, 0, Pipe::ReadAhead, pipe, 0, nullptr);
    if (pipe->thread) {
        if (prefetch) pipe->hint = CreateThread(nullptr, 0, Pipe::Hint, pipe, 0, nullptr);
        return pipe;
    }
    delete pipe;
    return nullptr;
}

extern "C" DWORD PasteNext(Pipe* p, HANDLE target, DWORD size, DWORD aligned)
{
    if (!size || size > aligned || aligned > p->capacity) return ERROR_INVALID_PARAMETER;
#ifdef PASTE_TESTS
    const DWORD request = p->consumed == 0 ? p->first : p->capacity;
    if (size != std::min<LONGLONG>(request, p->size - p->consumed)) return ERROR_INVALID_DATA;
#endif
    AcquireSRWLockExclusive(&p->lock);
    while (!p->error && !p->queued && p->remaining) {
#ifdef PASTE_TESTS
        const auto start = p->times ? Tick() : 0;
#endif
        if (!SleepConditionVariableSRW(&p->changed, &p->lock, look, 0) && overdue && CancelSynchronousIo(p->thread)) cancelled = 1;
#ifdef PASTE_TESTS
        if (p->times) p->times->empty.Add(start, p->consumed);
#endif
    }
    DWORD error = p->error;
    if (!error && !p->queued) error = ERROR_HANDLE_EOF;
    BYTE* data = p->buffers[p->head];
    ReleaseSRWLockExclusive(&p->lock);
    if (error) return error;
#ifdef PASTE_TESTS
    const auto start = p->times ? Tick() : 0;
#endif
    error = Write(target, data, size, aligned);
#ifdef PASTE_TESTS
    if (p->times) p->times->write.Add(start, p->consumed);
    if (!error) p->consumed += size;
#endif
    AcquireSRWLockExclusive(&p->lock);
    p->head = (p->head + 1) % p->count;
    --p->queued;
    WakeConditionVariable(&p->changed);
    ReleaseSRWLockExclusive(&p->lock);
    return error;
}

extern "C" void PasteEnd(Pipe* p)
{
    AcquireSRWLockExclusive(&p->lock);
    p->closed = true;
    WakeConditionVariable(&p->advance);
    WakeConditionVariable(&p->changed);
    ReleaseSRWLockExclusive(&p->lock);
    Join(p->thread);
    if (p->hint) Join(p->hint);
    delete p;
}

// One new file, written by several threads at once. NTFS takes the blocks of a new file one after the
// other: each write moves the end of the data that is there, and a write past that end first fills the
// gap with zeros. In a sparse file the gap costs nothing, so its end is moved once, before the data, and
// every block then goes straight to its own place. The caller takes the sparse mark off again once the
// whole file is written, and gives the file its own name only after that.
// The source is read past Windows' memory, or through it (section). Once any program has read a file
// through that memory, Windows lets reads past it start only one after the other, for a second or more.
// Reads through it have no such limit, use what is there already, and are as fast from the drive if all
// of a block is asked for at once first (Ahead).
struct Spread {
    static constexpr DWORD most = 16, sector = 4096;
    HANDLE source;
    DWORD count, first, block;          // the first block of every thread is a short one: writing starts as soon as one is read
    LONGLONG size;
    HANDLE section = nullptr;
    HANDLE target = nullptr;            // set by SpreadReady; the first blocks are read before it exists
    volatile LONG64 next = 0, done = 0, fetched = 0;
    volatile LONG missing = 0;          // (Ahead's)
    SRWLOCK lock = SRWLOCK_INIT;
    CONDITION_VARIABLE changed = CONDITION_VARIABLE_INIT;
    DWORD error = 0;
    volatile bool closed = false;
    bool held = false;
    HANDLE event = nullptr;             // the caller's own; every other thread has one too
    HANDLE threads[most]{};
    BYTE* buffers[most]{};
    struct Helper { Spread* spread; DWORD slot; } helpers[most]{};
#ifdef PASTE_TESTS
    std::vector<std::pair<LONGLONG, DWORD>> written;    // for the hook that sees every block (SpreadWritten)
    size_t shown = 0;
#endif

    // Both handles are asynchronous, so the threads can share them: every request has its own place and event.
    static DWORD Result(HANDLE file, BOOL started, OVERLAPPED& io, DWORD expected, DWORD mismatch)
    {
        DWORD n = 0;
        if (!started && GetLastError() != ERROR_IO_PENDING) return GetLastError();
        while (!HasOverlappedIoCompleted(&io) && WaitForSingleObject(io.hEvent, look) == WAIT_TIMEOUT)
            if (overdue && CancelIoEx(file, &io)) cancelled = 1;
        if (!GetOverlappedResult(file, &io, &n, TRUE)) return GetLastError();
        return n == expected ? ERROR_SUCCESS : mismatch;
    }

    static OVERLAPPED Place(LONGLONG at, HANDLE event)
    {
        OVERLAPPED io{};
        io.Offset = static_cast<DWORD>(at);
        io.OffsetHigh = static_cast<DWORD>(at >> 32);
        io.hEvent = event;
        return io;
    }

    // Waits until the target can be written to, and while the copy is held.
    bool Go()
    {
        AcquireSRWLockExclusive(&lock);
        while (!closed && !error && (held || !target)) SleepConditionVariableSRW(&changed, &lock, INFINITE, 0);
        const bool go = !closed && !error;
        ReleaseSRWLockExclusive(&lock);
        return go;
    }

    void Fail(DWORD why)
    {
        AcquireSRWLockExclusive(&lock);
        if (!error) error = why;
        ReleaseSRWLockExclusive(&lock);
        WakeAllConditionVariable(&changed);
    }

    // Takes the next block, reads it and writes it to the same place. False once there is nothing left to do.
    bool Step(DWORD slot, HANDLE mine)
    {
        if (closed) return false;
        const LONGLONG i = InterlockedIncrement64(&next) - 1;
        const LONGLONG at = i < count ? i * first : count * static_cast<LONGLONG>(first) + (i - count) * block;
        if (at >= size) return false;
        const DWORD n = static_cast<DWORD>(std::min<LONGLONG>(i < count ? first : block, size - at)), aligned = (n + sector - 1) & ~(sector - 1);
        BYTE* data = buffers[slot];
        bool brought = false;
        const bool there = section && Ahead(section, at, n, missing, &brought);
        if (brought) InterlockedExchangeAdd64(&fetched, n);
        OVERLAPPED io = Place(at, mine);
        DWORD status;
        {
            Quietly quietly(there ? &missing : nullptr, n);
            status = Result(source, ReadFile(source, data, i < count ? first : block, nullptr, &io), io, n, ERROR_FILE_INVALID);
        }
        if (status == ERROR_HANDLE_EOF) status = ERROR_FILE_INVALID;
        if (!status) {
            PasteMark(23);      // First block read, and the last
            PasteMark(44);
            if (!Go()) return false;
            if (aligned > n) ZeroMemory(data + n, aligned - n);
            io = Place(at, mine);
            status = Result(target, WriteFile(target, data, aligned, nullptr, &io), io, aligned, ERROR_WRITE_FAULT);
        }
        if (status) { Fail(status); return false; }
        PasteMark(20);
        PasteMark(32);
#ifdef PASTE_TESTS
        AcquireSRWLockExclusive(&lock);
        written.emplace_back(at, aligned);
        ReleaseSRWLockExclusive(&lock);
#endif
        InterlockedExchangeAdd64(&done, n);
        return true;
    }

    // Each helper starts two more, so the caller only waits for the start of the first.
    void Start(DWORD slot)
    {
        if (slot >= count) return;
        helpers[slot] = { this, slot };
        threads[slot] = CreateThread(nullptr, 64 << 10, Help, &helpers[slot], STACK_SIZE_PARAM_IS_A_RESERVATION, nullptr);
    }

    static DWORD WINAPI Help(void* context)
    {
        auto& me = *static_cast<Helper*>(context);
        Spread& s = *me.spread;
        s.Start(me.slot * 2);
        s.Start(me.slot * 2 + 1);
        if (HANDLE mine = CreateEventW(nullptr, TRUE, FALSE, nullptr)) {
            while (s.Step(me.slot, mine) && s.Go()) {}
            CloseHandle(mine);
        }
        return 0;
    }
};

// through: read through Windows' memory. missing: the file before this one was not there (Ahead's).
extern "C" Spread* SpreadBegin(HANDLE source, BYTE** buffers, DWORD count, DWORD first, DWORD block, LONGLONG size, int through, LONG missing)
{
    if (!count || count > Spread::most || !first || first > block || first % Spread::sector || block % Spread::sector || size <= 0) return nullptr;
    auto* s = new (std::nothrow) Spread{ source, count, first, block, size };
    if (!s) return nullptr;
    s->event = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!s->event) { delete s; return nullptr; }
    std::copy(buffers, buffers + count, s->buffers);
    if (through) s->section = CreateFileMappingW(source, nullptr, PAGE_READONLY, 0, 0, nullptr);
    s->missing = missing;
    s->Start(1);
    return s;
}

// The new, empty target: its full length first, then its last sector, which moves the end of its data there.
extern "C" DWORD SpreadReady(Spread* s, HANDLE target)
{
    OVERLAPPED io = Spread::Place(0, s->event);
    DWORD error = Spread::Result(target, DeviceIoControl(target, FSCTL_SET_SPARSE, nullptr, 0, nullptr, 0, nullptr, &io), io, 0, 0);
    if (error) return error;
    FILE_END_OF_FILE_INFO end{};
    end.EndOfFile.QuadPart = (s->size + Spread::sector - 1) & ~static_cast<LONGLONG>(Spread::sector - 1);
    if (!SetFileInformationByHandle(target, FileEndOfFileInfo, &end, sizeof(end))) return GetLastError();
    alignas(Spread::sector) static BYTE zeros[Spread::sector];
    io = Spread::Place(end.EndOfFile.QuadPart - Spread::sector, s->event);
    error = Spread::Result(target, WriteFile(target, zeros, Spread::sector, nullptr, &io), io, Spread::sector, ERROR_WRITE_FAULT);
    if (error) return error;
    PasteMark(24);   // The target can be written to
    AcquireSRWLockExclusive(&s->lock);
    s->target = target;
    ReleaseSRWLockExclusive(&s->lock);
    WakeAllConditionVariable(&s->changed);
    return ERROR_SUCCESS;
}

// One block on the caller's thread. ERROR_HANDLE_EOF: every block has been taken.
extern "C" DWORD SpreadNext(Spread* s, LONGLONG* done)
{
    const bool more = s->Step(0, s->event);
    *done = s->done;
    AcquireSRWLockExclusive(&s->lock);
    const DWORD error = s->error;
    ReleaseSRWLockExclusive(&s->lock);
    return error ? error : more ? ERROR_SUCCESS : ERROR_HANDLE_EOF;
}

#ifdef PASTE_TESTS
// The next block that is written and was not told yet, in the order they were.
extern "C" int SpreadWritten(Spread* s, LONGLONG* at, DWORD* length)
{
    AcquireSRWLockExclusive(&s->lock);
    const bool more = s->shown < s->written.size();
    if (more) std::tie(*at, *length) = s->written[s->shown++];
    ReleaseSRWLockExclusive(&s->lock);
    return more;
}
#endif

extern "C" void SpreadHold(Spread* s, int hold)
{
    AcquireSRWLockExclusive(&s->lock);
    s->held = hold != 0;
    ReleaseSRWLockExclusive(&s->lock);
    WakeAllConditionVariable(&s->changed);
}

// Waits for every thread. Success only if all of the file was read, at its length, and written.
// fetched: how much of it was not in Windows' memory before.
extern "C" DWORD SpreadEnd(Spread* s, int stop, LONGLONG* fetched)
{
    if (stop) {
        AcquireSRWLockExclusive(&s->lock);
        s->closed = true;
        ReleaseSRWLockExclusive(&s->lock);
        WakeAllConditionVariable(&s->changed);
    }
    // (a helper has started its own two before it ends, so in this order every thread is seen)
    for (DWORD i = 1; i < s->count; ++i)
        if (s->threads[i]) Join(s->threads[i]);
    DWORD error = s->error;
    LARGE_INTEGER now{};
    if (!error && (s->done != s->size || !GetFileSizeEx(s->source, &now) || now.QuadPart != s->size)) error = ERROR_FILE_INVALID;
    *fetched = s->fetched;
    if (s->section) CloseHandle(s->section);
    CloseHandle(s->event);
    delete s;
    return error;
}

// The whole file is written: no longer sparse. Refused while any of it is still missing.
extern "C" DWORD SpreadWhole(HANDLE target, LONGLONG size)
{
    FILE_STANDARD_INFO info{};
    if (!GetFileInformationByHandleEx(target, FileStandardInfo, &info, sizeof(info))) return GetLastError();
    if (info.EndOfFile.QuadPart != size || info.AllocationSize.QuadPart < size) return ERROR_WRITE_FAULT;
    HANDLE event = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!event) return GetLastError();
    FILE_SET_SPARSE_BUFFER no{ FALSE };
    OVERLAPPED io = Spread::Place(0, event);
    const DWORD error = Spread::Result(target, DeviceIoControl(target, FSCTL_SET_SPARSE, &no, sizeof(no), nullptr, 0, nullptr, &io), io, 0, 0);
    CloseHandle(event);
    return error;
}
