using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using Spacetide.Core.Rename;

namespace Spacetide.Core.Organize
{
    /// <summary>
    /// Lists folders ahead of a walk that goes through them one after another, the one the walk comes to next first,
    /// while the drive is what the walk waits for: it takes several folders at once in less time.  (Folders Windows
    /// still has in memory are listed quicker by the walk alone.)  The walk takes the entries of each folder in its own
    /// turn either way, so it finds the same files in the same order.
    /// </summary>
    sealed class ListAhead : IDisposable
    {
        internal sealed class Folder
        {
            internal string Path;
            internal List<FolderEntry> Entries;
            internal Exception Failed;
            internal bool? KeepsIds; // see FolderListing.List; null: not asked yet
            internal int State;      // 0 waiting, 1 being listed, 2 listed
        }

        /// <summary>Folders listed and not gone through yet: the most that a walk which stops early has read in vain.</summary>
        internal const int Ahead = 64;
        /// <summary>After so many folders that Windows had in memory a lister leaves the rest to the walk again.</summary>
        const int InMemory = 32;
#if TESTS
        internal static int StartedForTests;
#endif

        readonly Stack<Folder> _waiting = new Stack<Folder>();   // also what everything below is locked with
        readonly CancellationToken _stop;
        readonly StuckCalls _calls;
        readonly StuckCalls.Entry _walk;
        int _listers, _listed;
        bool _ended;
        IntPtr _buffer;   // of the walk itself

        internal ListAhead(CancellationToken stop)
        {
            _stop = stop;
            _calls = new StuckCalls(stop);
            _walk = _calls.Enter();
        }

        /// <summary>A folder the walk comes to later, before all that were added earlier.  It is in the folder
        /// <paramref name="up"/>, which the walk is at, and no link; null for one the walk begins with.</summary>
        internal Folder Add(string path, Folder up = null)
        {
            var folder = new Folder { Path = path, KeepsIds = up?.KeepsIds };
            lock (_waiting)
            {
                _waiting.Push(folder);
                if (_listers > 0) Monitor.Pulse(_waiting);
            }
            return folder;
        }

        /// <summary>The entries of the folder the walk has come to; null when it is not there or may not be read.</summary>
        internal List<FolderEntry> Take(Folder folder)
        {
            lock (_waiting)
            {
                if (folder.State == 0) folder.State = 1;   // nobody has come to it yet: the walk lists it itself
                else
                {
                    while (folder.State != 2)
                        if (!Monitor.Wait(_waiting, 100)) _stop.ThrowIfCancellationRequested();
                    _listed--;
                    Monitor.Pulse(_waiting);
                    if (folder.Failed != null) ExceptionDispatchInfo.Capture(folder.Failed).Throw();
                    return folder.Entries;
                }
            }
            if (_buffer == IntPtr.Zero) _buffer = FolderListing.AllocateBuffer();
            var entries = Entries(folder, _buffer, out bool waited);
            if (waited)
                lock (_waiting)
                    if (_waiting.Count > 0 && _listers < Math.Min(8, Environment.ProcessorCount))
                    {
                        _listers++;
#if TESTS
                        StartedForTests++;
#endif
                        new Thread(List) { IsBackground = true, Name = "list-ahead" }.Start();
                    }
            return entries;
        }

        List<FolderEntry> Entries(Folder folder, IntPtr buffer, out bool waited)
        {
            string path = folder.Path;
            long since = Stopwatch.GetTimestamp();
            var entries = FolderListing.List(path.Length == 2 && path[1] == ':' ? path + "\\" : path, buffer, _stop, ref folder.KeepsIds);
            // from memory: some hundredths of a millisecond, and far less than two thousandths for each entry
            waited = (Stopwatch.GetTimestamp() - since) * 1e6 / Stopwatch.Frequency > 200 + 2.0 * (entries?.Count ?? 0);
            return entries;
        }

        void List()
        {
            using var working = _calls.Enter();
            IntPtr buffer = IntPtr.Zero;
            int inMemory = 0;
            try
            {
                while (true)
                {
                    Folder folder = null;
                    lock (_waiting)
                    {
                        while (!_ended)
                        {
                            while (folder == null && _listed < Ahead && _waiting.Count > 0)
                                if ((folder = _waiting.Pop()).State != 0) folder = null;   // the walk was here already
                            if (folder != null) break;
                            Monitor.Wait(_waiting);
                        }
                        if (_ended) return;
                        if (inMemory == InMemory)
                        {
                            _waiting.Push(folder);
                            _listers--;
                            return;
                        }
                        folder.State = 1;
                        _listed++;
                    }
                    try
                    {
                        if (buffer == IntPtr.Zero) buffer = FolderListing.AllocateBuffer();
                        folder.Entries = Entries(folder, buffer, out bool waited);
                        inMemory = waited ? 0 : inMemory + 1;
                    }
                    catch (Exception ex) { folder.Failed = ex; }
                    lock (_waiting)
                    {
                        folder.State = 2;
                        Monitor.PulseAll(_waiting);
                    }
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        /// <summary>The walk is over: what is still waiting is not listed any more.</summary>
        public void Dispose()
        {
            lock (_waiting)
            {
                _ended = true;
                Monitor.PulseAll(_waiting);
            }
            Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
            _walk?.Dispose();
            _calls.Dispose();
        }
    }
}
