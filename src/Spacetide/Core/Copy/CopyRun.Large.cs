using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Spacetide.Core.Duplicates;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    internal sealed unsafe partial class CopyRun
    {
        /// <summary>Default large-file piece size; sustained local NVMe transfers may scale up to 32 MiB.</summary>
        internal const int LargeChunk = 4 << 20;
        int _largeChunk = LargeChunk;
        int _largeBuffers, _largeChecks;
        bool _canWiden;
#if !NATIVE_PASTE
        static volatile bool _sampledSource;
#endif

        // A cache hint only. Every byte still comes from the source held against writers.
        static bool IsResidentInCache(IntPtr cachedHandle, long size, bool disk)
        {
            byte* scratch = stackalloc byte[Sector];
            long q = size >> 2;
            long pos = 0;
            // A slow first sector on a hard drive is enough to avoid two more seeks.
            // On an SSD keep the first call outside the timings to warm the P/Invoke stub.
#if !NATIVE_PASTE
            // On the desktop the first sample includes the cost of setting up NtReadFile.
            // Let the remaining samples decide for that file.
            if (!_sampledSource) { _sampledSource = true; disk = false; }
#endif
            long start = disk ? Stopwatch.GetTimestamp() : 0;
            if (NtReadFile(cachedHandle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, scratch, Sector, &pos, IntPtr.Zero) != 0)
                return false;
            if (disk && Stopwatch.GetTimestamp() - start > Stopwatch.Frequency / 10000) return false;
            // Cold reads on a fast NVMe can take under 35 microseconds. Prefer a direct read
            // when unsure. One preempted sample should not disqualify a warm file.
            long limitTicks = Math.Max(1, Stopwatch.Frequency * 14 / 1_000_000);
            int hits = 0;
            for (int k = 1; k <= 3; k++)
            {
                pos = (q * k) & ~4095L;
                long t0 = Stopwatch.GetTimestamp();
                if (NtReadFile(cachedHandle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, scratch, Sector, &pos, IntPtr.Zero) != 0)
                    return false;
                if (Stopwatch.GetTimestamp() - t0 < limitTicks) hits++;
                // Two that agree settle it: a third read, from the drive when the file is cold, could not change it.
                if (k == 2 && hits != 1) break;
            }
            return hits >= 2;
        }

        /// <summary>Take one file directly from the plan, or from the folder workers on mixed selections.</summary>
        void LargeLoop(Worker w)
        {
            void Process(int folder, CopyPlan.Part part, int index)
            {
                w.Folder = folder;
                Volatile.Write(ref w.Active, CopyPlan.Key(_plan.PartOf[folder], index) + 1);
                CopyLarge(w, folder, part, index);
                Volatile.Write(ref w.Active, 0);
            }

            if (_large == null)
            {
                // Claim just one index under the cursor lock. The rest of the plan stays in place.
                while (!_ct.IsCancellationRequested && Next(1, out int d, out int i, out _))
                {
                    if ((_plan.FolderFlags[d] & CopyPlan.FolderSame) != 0) continue;
                    var part = _plan.Parts[_plan.PartOf[d]];
                    if ((part.Flags[i] & CopyPlan.Leave) == 0 && (_o.Items == null || !_o.Items.Any || Pass(w, d, part, i, i + 1) == 0))
                        Process(d, part, i);
                }
            }
            else if (_o.Items != null) LargeJobs(w, Process);
            else
            {
                while (_large.TryTake(out var job, Timeout.Infinite))
                    if (!_ct.IsCancellationRequested) Process(job.Folder, job.Part, job.Index);
            }
            w.Folder = -1;
            // Given back here, by each thread as it ends, the buffers of one are freed while another still waits
            // for its last file to reach the drive. (Freed once: the run's own clean-up finds nothing left.)
            Free(w);
        }

        /// <summary>
        /// A large file: one thread reads it sequentially, this one writes the pieces as they come,
        /// and others read each written piece back from the drive and compare it (<see cref="Pipe"/>) - all at once,
        /// so the copy is checked by the time it is written.  It is written
        /// under a name that says it is not finished and gets its own name once it is whole and checked: a copy cut
        /// short, by a crash or a pulled cable, is never taken for the file.
        /// </summary>
        void CopyLarge(Worker w, int d, CopyPlan.Part part, int i)
        {
            string name = part.Name(i);
            long before = w.Before = w.Bytes, planned = part.Size[i];
            IntPtr source = IntPtr.Zero, folder = IntPtr.Zero, target = IntPtr.Zero, reread = IntPtr.Zero;
            string why = null;
            bool done = false;
            try
            {
                if (!EnsureFolder(d)) { why = "The destination folder could not be created: " + _plan.Problem[d]; return; }
                // A folder that compresses or encrypts gets Windows' own copy for a large file too,
                // also when only large files were picked and none came by way of CopyOne.
                if (_ownWay[d])
                {
                    CopySpecial(w, d, part, i);
                    planned = w.Bytes - before;
                    done = true;
                    return;
                }
                int status = OpenCheckedFolder(_plan.From[d], _plan.SourceFolderIds?[d], out IntPtr from);
                if (status != 0) { why = "Its folder could not be opened: " + Message(status); return; }
                bool sourceCached = _cachedSource;
#if TESTS
                if (_o.ForceColdSource) sourceCached = false;
#endif
                // On local NVMe unverified copies without read-ahead, open cached first (still denying concurrent writers)
                // to sample residency. Reopen a cold source by handle before releasing the first handle.
                // A hard drive feeding another drive can use the same cached pages as a copy within the drive.
                bool probeCache = !sourceCached && !_o.Cached &&
                    (_fromDisk && !_diskCold || _localNvme && !_writeBehind && !_o.Move);
                bool retain, directRead;
                fixed (char* p = name) status = OpenSource(from, p, name.Length, !(sourceCached || probeCache), planned, out source, out retain, out directRead, probeCache);
                Native.NtClose(from);
                if (status != 0) { why = "This file could not be opened: " + Message(status); return; }
                if (!Query(source, out OpenInfo info)) { why = "This file could not be read."; return; }
                if (NeedsApproval(part, i) && !SourceMatches(d, i, source, info)) { why = SourceChanged; return; }
                if ((info.Attributes & OwnWay) != 0)
                {
                    Close(ref source);
                    CopySpecial(w, d, part, i);
                    planned = w.Bytes - before; // CopySpecial accounted for a possible removal.
                    done = true;
                    return;
                }
                long size = info.Size;
                if (_fat32 && size >= 4L << 30) { why = "This file is too large. FAT32 drives only support files of up to 4 GB."; return; }
                if ((status = OpenCheckedFolder(_plan.To[d], _targetFolderIds[d], out folder)) != 0) { why = "Its folder could not be opened: " + Message(status); return; }
                if (_volume != IntPtr.Zero) CheckFlushVolume(folder);

                // Never reuse a previous run's partial file or a user's file with the same suffix.
                // Choose the final name atomically once all the data has been checked.
                string final = NameThere(part, i) ?? name;
                // Windows can satisfy sequential source reads from resident pages on the same
                // SSD. The target and its verification handle still do independent direct I/O.
                var clash = ClashFor(part, i);
                bool buffered = _writeBehind && (clash == CopyClash.Skip || clash == CopyClash.KeepBoth) &&
                    (info.Attributes & Native.FILE_ATTRIBUTE_READONLY) == 0;
                bool direct = _direct && !buffered;
                string unfinished = TempName();
                const uint options = FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_SEQUENTIAL_ONLY;
                uint attributes = info.Attributes & Unfinished;
                bool spread = false;
                if (_spread && direct && size >= SpreadFrom)
                {
                    why = Spread(w, source, ReadThrough(size, info.Modified), folder, unfinished, attributes, size, out target);
                    if (why == Stopped) return;
                    spread = why == null;
                    if (!spread)
                    {
                        // Made again from its start by one thread. It may be only that this drive does not let several
                        // write a file; if there is more to it, the usual way says what.
                        _spread = false;
                        why = null;
#if TESTS
                        Interlocked.Increment(ref SpreadUndone);
#endif
                        w.Bytes = before;
                        if (target != IntPtr.Zero) Unlink(target, 0);
                        Close(ref target);
                        unfinished = TempName();
                    }
                }
                if (!spread && probeCache && size >= LargeFrom)
                {
                    bool resident = IsResidentInCache(source, size, _fromDisk);
#if TESTS
                    if (_o.ForceColdSource) resident = false;
#endif
                    if (resident)
                        sourceCached = true;
                    else
                    {
                        // ReadQueued already opens a direct reader on this file. Keep the source
                        // handle protecting it, including the delete access held for a move.
                        if (_fromDisk) _diskCold = true;
                        else if (Create(source, "", FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_READ, FILE_OPEN,
                            FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_SEQUENTIAL_ONLY | FILE_NO_INTERMEDIATE_BUFFERING,
                            0, 0, out IntPtr directSource) == 0)
                        {
                            Native.NtClose(source);
                            source = directSource;
                            directRead = true;
                        }
                    }
                }
                if (!spread) status = Create(folder, unfinished, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE,
                    options | (direct ? FILE_NO_INTERMEDIATE_BUFFERING : 0), attributes, size, out target);
                if (direct && CannotWriteDirect(status))
                {
                    direct = false;
                    status = Create(folder, unfinished, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, size, out target);
                }
                if (status != 0) { why = "The copy could not be created: " + Message(status); return; }
                if (_canWiden && directRead && direct && size >= (1L << 30))
                {
                    _largeChunk = 32 << 20;
                    _largeBuffers = 2;
                }
                int block = _largeChunk;
                bool parallelReads = !spread && direct && _localNvme && !_verify && !_writeBehind && _o.ReadDepth == 0 && _plan.LargeFiles > 1;
                // A two-slot cached reader issues at most 1 MiB per request.
                // Wait for the cache probe before committing its buffers.
                if (parallelReads && sourceCached && _largeBuffers == 2) block = Math.Min(1 << 20, block);
                int slots = _largeBuffers;
                // A cached hard-drive source can feed a direct copy in larger pieces.
                // The deep queue is only needed when the disk has to supply them.
                if (_fromDisk && sourceCached && direct && !_verify && !_o.Move)
                {
                    block = LargeChunk;
                    slots = 3;
                }
#if NATIVE_PASTE
                // Two active workers can use the same short direct pipeline even when
                // more files are waiting. Keep a larger pool once a long transfer needs it.
                if (parallelReads && directRead && !_o.Move && _plan.LargeFiles > 2 &&
                    block == LargeChunk && slots == 3 && size >= LargeFrom && size < (128L << 20) &&
                    (w.Pool == null || w.Pool.Length == 2))
                {
                    block = 2 << 20;
                    slots = 2;
                }
                if (_trimDirectPair && parallelReads && directRead) slots = 2;
                // The two short direct streams grow the file on every write. Set the
                // end once while the destination still has its private name. Keep
                // the normal byte counts, source check, flush and publication order.
                // A move leaves the last sector to the last write, so the length checks
                // before its original is removed still show that the last block arrived.
                if (parallelReads && directRead && _plan.LargeFiles == 2 &&
                    slots == 2 && block == (2 << 20) && size >= LargeFrom && size < (128L << 20) &&
                    (size & (Sector - 1)) == 0)
                {
                    status = SetLength(target, _o.Move ? size - Sector : size);
                    if (status != 0) { why = "Space for the copy could not be allocated: " + Message(status); return; }
                }
#endif
                if (!spread) block = AllocateLarge(w, block, slots);
                if (_verify && Reopen(target, out reread) != 0 &&
                    (status = Create(target, "", FILE_READ_DATA | SYNCHRONIZE, Native.FILE_SHARE_ALL, FILE_OPEN, options, 0, 0, out reread)) != 0)
                { why = "The copy could not be opened to check it: " + Message(status); return; }

                if (spread) { }     // (its data is there already)
                else
#if NATIVE_PASTE
                if (parallelReads)
                {
#if TESTS
                    if (PipeLog != null)
                        w.ReadMode = directRead ? "direct" : !sourceCached ? "buffered fallback" :
                            probeCache ? "cache probe hit" : "read-ahead";
#endif
                    why = NativePipe(w, source, target, size, sourceCached, block);
                }
                else
#endif
                if (!_queueReads || !directRead || !direct || size < LargeFrom || size >= (256L << 20) ||
                    !TryQueueReads(w, source, target, size, out why))
                    why = Pipe(w, source, target, reread, size, direct, sourceCached, _queueDepth > 0 && !sourceCached, retain);
                Stage(39);   // Last large data pipeline returned
                if (why == null && _o.Move && !_verify && !HasLength(target, size)) why = NotTheSame;
                if (why == null && CheckStreams(d))
                {
                    // (what is stored beside a file is small: two of this thread's buffers carry it)
                    w.Data = (byte*)w.Pool[0];
                    w.Check = (byte*)w.Pool[1];
                    try { why = CopyStreams(w, source, target, w.Capacity, retain); }
                    finally { w.Data = w.Check = null; }
                }
                if (why != null) return;
                Close(ref reread);
                Stage(40);   // Named streams handled
                // Set timestamps before flushing so they are persisted with the file flush.
                bool dateLeft = SetBasic(target, info.Created, info.Modified, 0) != 0;
                // Move and copy opt-ins are independent. Never publish a replacement early.
                // (the check that follows an early finish opens the copy for writing, which Windows refuses for a read-only one)
                bool atOnce = (_finishEarly && (info.Attributes & Native.FILE_ATTRIBUTE_READONLY) == 0 || _skipMoveFlush) && (clash == CopyClash.Skip || clash == CopyClash.KeepBoth);
                // A verified NVMe move of large files alone has no pending small
                // files, but the same full drive barrier still precedes removal.
                bool shareFlush = _pendingMoves != null ||
                    _localNvme && _verify && _plan.Replaced == 0 && _plan.Files == _plan.LargeFiles;
                bool noSync = !atOnce && direct && _o.Move && shareFlush &&
                    (clash == CopyClash.Skip || clash == CopyClash.KeepBoth) &&
                    _folderOnVolume != null && OnFlushVolume(folder, _flushVolume);
                why = !direct ? FinishWrite(target) : atOnce ? null : Flush(target, dataOnly: false, noSync: noSync);
                if (why != null) return;
                if (dateLeft) w.DatesLeft++;
                Stage(41);   // Required flushes done
                status = Publish(d, target, folder, final, info.Modified, clash, out bool skip, i);
                if (skip) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; return; }
                if (status != 0) { why = "The finished copy could not be renamed to its final name: " + Message(status); return; }
                if ((info.Attributes & Native.FILE_ATTRIBUTE_READONLY) != 0) SetBasic(target, 0, 0, info.Attributes & Settable);
                part.Size[i] = size;
                part.Modified[i] = info.Modified;
                if (_o.Move) RememberMove(d, i, ref source, ref target, retain);
                if (_o.Move && direct && atOnce) w.EarlyMoves++;
                part.Result[i] = CopyPlan.Copied;
                w.Files++;
                w.Written += size;
                w.Buffered |= buffered;
                // (a copy named without its flush, through Windows' memory or past it, is sent to the drive after)
                // (one that was flushed under its unfinished name still needs its final one stored)
                if (_waits || buffered || atOnce && direct && !_o.Move && size >= LargeFrom)
                    Unconfirmed(target, _writeOrder.Reserve());
                done = true;
                Stage(42);   // Dates set and final name published
            }
            finally
            {
                Close(ref reread);
                if (!done && CutShort) why = Stopped;
                // ended because its item was taken off: left where it is, as the item's other files are
                bool off = w.Off && !done;
                w.Off = false;
                if (!done)
                {
                    if (target != IntPtr.Zero) Unlink(target, 0);
                    if (off) Drop(w, part, i);
                    else if (why != Stopped && part.Result[i] != CopyPlan.Skipped) Fail(w, d, part, i, why ?? "This item was not copied.");
                }
                // (a file the stop ended counts what it had reached, so the window says how far the copy got; one that
                // failed counts whole, and the bar goes on past it)
                w.Bytes = off ? before : why == Stopped && !done ? Math.Min(w.Bytes, before + planned) : before + planned;
                w.Before = -1;
                Close(ref target);
                Close(ref folder);
                Close(ref source);
                Stage(43);   // Large file handles released
            }
        }

        // File jobs have several producers. Pieces of a file have one producer
        // and up to two consumers. In both cases the last producer signals the
        // end, and consumers finish the queue before they return.
        sealed class CopyQueue<T>
        {
            readonly Queue<T> _items;
            int _waiting;
            bool _finished;

            // Only a hint for short handoffs. Always check the queue under the lock.
            volatile bool _needsItem = true;

            internal CopyQueue(int capacity = 0) { _items = new Queue<T>(capacity); }
            internal bool IsAddingCompleted { get { lock (_items) return _finished; } }
            internal bool IsCompleted { get { lock (_items) return _finished && _items.Count == 0; } }

            internal void Add(T item)
            {
                lock (_items)
                {
                    if (_finished) throw new InvalidOperationException();
                    _items.Enqueue(item);
                    _needsItem = false;
                    if (_waiting != 0) Monitor.Pulse(_items);
                }
            }

            internal void CompleteAdding()
            {
                lock (_items)
                {
                    _finished = true;
                    _needsItem = false;
                    Monitor.PulseAll(_items);
                }
            }

            internal bool TryTake(out T item, int wait = 0)
            {
                if (wait != 0 && _needsItem)
                {
                    var spin = new SpinWait();
                    while (_needsItem && !spin.NextSpinWillYield) spin.SpinOnce();
                }
                lock (_items)
                {
                    while (_items.Count == 0)
                    {
                        if (_finished || wait == 0) { item = default; return false; }
                        _waiting++;
                        try { Monitor.Wait(_items, wait); }
                        finally { _waiting--; }
                        // A timed wait lets LargeJobs revisit paused files. If a
                        // different worker took the job, do not wait a second time.
                        if (wait > 0) wait = 0;
                    }
                    item = _items.Dequeue();
                    _needsItem = !_finished && _items.Count == 0;
                    return true;
                }
            }

            internal T Take() => TryTake(out var item, Timeout.Infinite) ? item : throw new InvalidOperationException();
        }

        struct Piece
        {
            internal IntPtr Buffer;
            internal int Bytes, Index;
        }

        /// <summary>
        /// One reader and one writer feed up to two independent checkers. Each reads a written piece
        /// back from the drive and compares it directly with the original, without a checksum.
        /// The reader gets a buffer back only when its piece has been compared: it cannot
        /// run far ahead of the check.  On a spinning disk, and through the cache, the pieces are read back once all
        /// are written and held against checksums taken as they were read: a head cannot be in two places, and what
        /// the cache still holds is not on the drive yet.  Returns null, or why the copy does not count.
        /// </summary>
        string Pipe(Worker w, IntPtr source, IntPtr target, IntPtr reread, long size, bool direct, bool sourceCached,
            bool queued = false, bool retained = false)
        {
            int chunk = w.Capacity;
            // On native reader startup failure, use this file's actual allocation.
            int slots = w.Pool.Length - _largeChecks;
            int pieces = (int)((size + chunk - 1) / chunk);
            bool behind = _verify && direct && !_spinning;
            var sums = _verify && !behind ? new ulong[pieces] : null;
            // A piece always owns one of these buffers until its last consumer
            // returns it. The same slots bound all three queues together.
            var free = new CopyQueue<IntPtr>(slots);
            var filled = new CopyQueue<Piece>(slots);
            var written = behind ? new CopyQueue<Piece>(slots) : null;
            for (int k = 0; k < slots; k++) free.Add(w.Pool[k]);
            string readError = null, checkError = null, writeError = null;
            int stop = 0;
            long compared = 0, writeTicks = 0;
            int writtenPieces = 0;
            // Multiple file pipelines already issue concurrent reads. Splitting their requests
            // further lost throughput. Only tune sustained transfers with a single source stream.
            bool tune = _localNvme && !_writeBehind && direct && OsVersion.Build >= 22000 &&
                (_o.ReadDepth < 0 || _o.ReadDepth == 0 && _plan.LargeFiles == 1 && size >= 256L << 20);
            CopyReadRing ring = null;

            var reader = new Thread(() =>
            {
                using var working = _calls.Enter();
                try
                {
                    if (queued && ReadQueued(source, retained, size, chunk, pieces, sums, free, filled, ref stop, ref readError)) return;
                    bool adaptive = tune;
                    if (_o.ReadDepth > 1 && direct && _localNvme)
                        ring = CopyReadRing.Open(source, w.Pool, slots, sourceCached, chunk);
                    int depth = ring == null ? 1 : _o.ReadDepth;
                    long at = 0, reads = 0, writes = 0, baseline = 0;
                    int measured = 0, slowWindows = 0;
                    for (int k = 0; Volatile.Read(ref stop) == 0; k++)
                    {
                        IntPtr buffer = free.Take();
                        long start = adaptive ? Stopwatch.GetTimestamp() : 0;
                        int n;
                        if (depth > 1 && size - at >= chunk && ring.Read(buffer, at, depth))
                        {
                            n = chunk;
#if TESTS
                            w.RingBytes += n;
#endif
                        }
                        else
                        {
                            // Unsupported operation, partial last piece or EOF. Repeat a failed
                            // batch in full on the original handle before trusting any bytes.
                            if (depth > 1 && size - at >= chunk) { depth = 1; adaptive = false; }
                            int status = ReadPart(source, sourceCached, (byte*)buffer, chunk, at, size, out var io);
                            n = status == 0 ? (int)(long)io.Information : 0;
                            if (status != 0 && status != STATUS_END_OF_FILE) readError = "This file could not be read: " + Message(status);
                        }
                        if (adaptive && n == chunk)
                        {
                            reads += Stopwatch.GetTimestamp() - start;
                            if ((k & 15) == 15 && k + 16 < pieces)
                            {
                                // Only try a second outstanding request if reads starve the writer.
                                // Retire it for this file if it loses to the original 16-piece window.
                                int count = Volatile.Read(ref writtenPieces);
                                long elapsed = Interlocked.Read(ref writeTicks);
                                long perWrite = (elapsed - writes) / Math.Max(1, count - measured);
                                int previous = depth;
                                slowWindows = perWrite > 0 && reads > 20 * perWrite ? slowWindows + 1 : 0;
                                if (depth == 1 && slowWindows >= 2)
                                {
                                    baseline = reads;
                                    ring = CopyReadRing.Open(source, w.Pool, slots, sourceCached, chunk);
                                    if (ring == null) adaptive = false;
                                    else depth = 2;
                                }
                                else if (depth == 2 && (reads >= baseline || reads < 12 * perWrite))
                                {
                                    depth = 1;
                                    adaptive = false;
                                }
#if TESTS
                                if (previous != depth) w.DepthChanges++;
#endif
                                writes = elapsed;
                                measured = count;
                                reads = 0;
                            }
                        }
                        if (n > 0 && (k >= pieces || at + n > size)) { n = 0; readError = "This file changed while it was being copied."; }
                        if (n == 0) { free.Add(buffer); break; }
                        if (sums != null) sums[k] = ContentHash.Hash((byte*)buffer, n, _hashChoice);
                        filled.Add(new Piece { Buffer = buffer, Bytes = n, Index = k });
                        at += n;
                        if (n < chunk) break;
                    }
                }
                catch (Exception ex) { readError = ex.Message; }
                finally { ring?.Dispose(); filled.CompleteAdding(); }
            }) { IsBackground = true, Name = "Copy (reading)" };

            // Each checker owns a read handle and a buffer. Adjacent pieces may finish in either
            // order. The original buffer stays reserved until every byte of that piece matches.
            Thread Checker(IntPtr file, IntPtr check) => new Thread(() =>
            {
                using var working = _calls.Enter();
                while (written.TryTake(out var piece, Timeout.Infinite))
                {
                    try
                    {
                        if (Volatile.Read(ref stop) != 0) continue;
                        long pos = (long)piece.Index * chunk;
                        int status = NtReadFile(file, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, (byte*)check, (uint)chunk, &pos, IntPtr.Zero);
                        if (status != 0 || (long)io.Information < piece.Bytes || !Same((byte*)piece.Buffer, (byte*)check, piece.Bytes))
                        {
                            checkError = NotTheSame;
                            Volatile.Write(ref stop, 1);
                            continue;
                        }
                        Interlocked.Add(ref compared, piece.Bytes);
                        Interlocked.Add(ref w.Checked, piece.Bytes);
                    }
                    catch (Exception ex) { checkError = ex.Message; Volatile.Write(ref stop, 1); }
                    finally { free.Add(piece.Buffer); }
                }
            }) { IsBackground = true, Name = "Copy (checking)" };

            IntPtr second = IntPtr.Zero;
            Thread firstCheck = null, secondCheck = null;
            long offset = 0;
            bool reading = false, clean = false;
            try
            {
                // Read the first piece while the checker threads start. No writes are
                // submitted until a checker has its own handle and buffer.
                reader.Start();
                reading = true;
                if (behind)
                {
#if TESTS
                    _o.BeforeLargeCheck?.Invoke();
#endif
                    firstCheck = Checker(reread, w.Pool[slots]);
                    firstCheck.Start();
                    if (_largeChecks > 1 && Reopen(target, out second) == 0)
                    {
                        secondCheck = Checker(second, w.Pool[slots + 1]);
                        secondCheck.Start();
                    }
                }
                while (filled.TryTake(out var piece, Timeout.Infinite))
                {
                    if (Volatile.Read(ref stop) == 0)
                    {
                        byte* data = (byte*)piece.Buffer;
                        int length = piece.Bytes;
                        if (direct && (length & (Sector - 1)) != 0)
                        {
                            length = (length + Sector - 1) & ~(Sector - 1);
                            for (byte* p = data + piece.Bytes, end = data + length; p < end; p++) *p = 0;
                        }
                        long start = tune ? Stopwatch.GetTimestamp() : 0;
                        int status = WritePart(target, !direct, data, length, offset, out var io);
                        if (tune)
                        {
                            Interlocked.Add(ref writeTicks, Stopwatch.GetTimestamp() - start);
                            Volatile.Write(ref writtenPieces, writtenPieces + 1);
                        }
                        if (status != 0) { writeError = "The copy could not be written: " + Message(status); Volatile.Write(ref stop, 1); }
                        else if ((long)io.Information != length) { writeError = "The copy could not be written in full."; Volatile.Write(ref stop, 1); }
                        else
                        {
#if TESTS
                            AfterWriteForTests?.Invoke(target, offset, length);
#endif
                            offset += piece.Bytes;
                            w.Bytes += piece.Bytes;
                        }
                    }
                    if (behind) written.Add(piece);
                    else free.Add(piece.Buffer);
                    if (Volatile.Read(ref stop) == 0)
                    {
                        try { _o.Pause?.Wait(_ct); }
                        catch (OperationCanceledException) { }
                        if (_ct.IsCancellationRequested || TakenOff(w)) Volatile.Write(ref stop, 1);
                    }
                }
                clean = true;
            }
            finally
            {
                if (reading && !clean)
                {
                    // whatever went wrong here, the reader gets its buffers back and ends
                    Volatile.Write(ref stop, 1);
                    // Nothing in this queue has been written. Return its buffers
                    // directly, even if a checker could not start.
                    while (filled.TryTake(out var piece, Timeout.Infinite)) free.Add(piece.Buffer);
                }
                written?.CompleteAdding();
                if (reading) reader.Join();
                if (firstCheck?.IsAlive == true) firstCheck.Join();
                if (secondCheck?.IsAlive == true) secondCheck.Join();
                Close(ref second);
            }
            if (_ct.IsCancellationRequested) return Stopped;
            string why = readError ?? writeError ?? checkError;
            if (why != null) return why;
            if (offset != size) return "This file changed while it was being copied.";
            if (behind && Interlocked.Read(ref compared) != size) return NotTheSame;
            if (sums != null)
            {
                if (!direct && (why = Flush(target, dataOnly: true)) != null) return why;
                for (long k = 0; k < pieces; k++)
                {
                    why = Reread(w, reread, (byte*)w.Pool[slots], k, size, sums);
                    if (why != null) return why;
                    if (_ct.IsCancellationRequested) return Stopped;
                }
            }
            int cut;
            if (direct && (size & (Sector - 1)) != 0 && (cut = SetLength(target, size)) != 0)
                return "Space for the copy could not be allocated: " + Message(cut);
            return _verify && !HasLength(target, size) ? NotTheSame : null;
        }

        /// <summary>Reads one written piece back from the drive and holds it against the checksum of what was read.</summary>
        string Reread(Worker w, IntPtr reread, byte* buffer, long k, long size, ulong[] sums)
        {
            long pos = k * w.Capacity;
            int status = NtReadFile(reread, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, buffer, (uint)w.Capacity, &pos, IntPtr.Zero);
            int n = (int)Math.Min(w.Capacity, size - k * w.Capacity);
            if (status != 0 || (long)io.Information < n || ContentHash.Hash(buffer, n, _hashChoice) != sums[k]) return NotTheSame;
            Interlocked.Add(ref w.Checked, n);
            return null;
        }
    }
}
