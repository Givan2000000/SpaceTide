using System;
using System.Collections.Generic;
using System.Threading;

namespace Spacetide.Core.Copy
{
    /// <summary>What a run did with a picked item: all of it; not all of it; nothing, as it was taken off; or nothing, as the
    /// files already there are kept.</summary>
    enum Went : byte { All, InPart, TakenOut, Left }

    /// <summary>
    /// The picked items of one run, any of which can be held back or taken off while the others go on.  The run passes
    /// by the files of a held item and comes back to them when it goes on; a large file already being copied waits
    /// between its pieces.  The files of an item taken off stay where they are, and a large one being copied ends,
    /// its unfinished copy removed; what the item had copied by then stays copied.  The run is done when every item is
    /// done or taken off.  Until an item is held or taken off, a file costs the run one read of <see cref="Any"/>.
    /// A single file can be skipped as well (<see cref="Skip"/>, the Skip of a transfer's list of files): it is then off
    /// as the files of an item taken off are, and so is a run made for that alone (<see cref="CopyItems(CopyPlan)"/>).
    /// </summary>
    internal sealed class CopyItems
    {
        internal const byte Going = 0, Held = 1, Off = 2;

        readonly CopyPlan _plan;
        readonly byte[] _state;
        // The item of each folder of the plan, or -1 for the folder of files picked one by one: those are looked up
        // by their place in the plan.
        readonly int[] _ofFolder;
        readonly Dictionary<long, int> _ofFile;
        // The files skipped one by one, by CopyPlan.Key.  Never changed once seen: a skip puts a new set in its place, so
        // the workers read it without a lock.
        HashSet<long> _skipped;
        // what each item has to copy: its folders, the files picked one by one, and their counts
        readonly List<int>[] _folders;
        readonly List<long>[] _files;
        readonly long[] _fileCount, _bytes, _size;
        int _touched;

        internal int Count => _state.Length;

        /// <summary>No picked items, only files skipped one by one: what an Explorer paste's list of files needs.  Costs
        /// nothing per file.</summary>
        internal CopyItems(CopyPlan plan)
        {
            _plan = plan;
            _state = Array.Empty<byte>();
            _folders = Array.Empty<List<int>>();
            _files = Array.Empty<List<long>>();
            _fileCount = _bytes = _size = Array.Empty<long>();
        }
        /// <summary>Whether any item is held or taken off.  Until one is, the workers read no more than this.</summary>
        internal bool Any => Volatile.Read(ref _touched) != 0;
        /// <summary>After an item is held, goes on or is taken off: on the thread that changed it.</summary>
        internal event Action Changed;

        /// <summary>The items, in the order of <paramref name="picked"/>, the paths the plan was made from.</summary>
        internal CopyItems(CopyPlan plan, IReadOnlyList<string> picked)
        {
            _plan = plan;
            int n = picked.Count;
            _state = new byte[n];
            _folders = new List<int>[n];
            _files = new List<long>[n];
            _fileCount = new long[n];
            _bytes = new long[n];
            _size = new long[n];
            var index = new Dictionary<string, int>(n, StringComparer.OrdinalIgnoreCase);
            for (int k = n - 1; k >= 0; k--) index[Trim(picked[k])] = k;
            _ofFolder = new int[plan.Folders];
            for (int d = 0; d < plan.Folders; d++)
            {
                int root = plan.Root[d];
                if ((plan.FolderFlags[root] & CopyPlan.FolderLoose) != 0)
                {
                    _ofFolder[d] = -1;
                    if (plan.Count[d] == 0) continue;
                    int p = plan.PartOf[d];
                    var part = plan.Parts[p];
                    for (int i = plan.First[d], end = i + plan.Count[d]; i < end; i++)
                    {
                        if (!index.TryGetValue(plan.PathOf(d, part, i), out int k)) continue;
                        long key = CopyPlan.Key(p, i);
                        (_ofFile ??= new Dictionary<long, int>())[key] = k;
                        (_files[k] ??= new List<long>()).Add(key);
                        Tally(k, part, i);
                    }
                    continue;
                }
                int item = index.TryGetValue(Trim(plan.From[root]), out int found) ? found : -1;
                _ofFolder[d] = item;
                if (item < 0) continue;
                (_folders[item] ??= new List<int>()).Add(d);
                if (plan.Count[d] == 0) continue;
                var files = plan.Parts[plan.PartOf[d]];
                for (int i = plan.First[d], end = i + plan.Count[d]; i < end; i++) Tally(item, files, i);
            }
        }

        // Files left by the choice for taken names are not the item's to copy.
        void Tally(int item, CopyPlan.Part part, int i)
        {
            _size[item] += part.Size[i];
            if ((part.Flags[i] & CopyPlan.Leave) != 0) return;
            _fileCount[item]++;
            _bytes[item] += part.Size[i];
        }

        static string Trim(string path) => path.Length > 3 ? path.TrimEnd('\\') : path;

        internal byte State(int item) => Volatile.Read(ref _state[item]);

        /// <summary>Holds an item back, lets it go on, or takes it off - for good: an item taken off stays off.</summary>
        internal void Set(int item, byte state)
        {
            lock (_state)
            {
                byte was = _state[item];
                if (was == state || was == Off) return;
                Volatile.Write(ref _state[item], state);
                Touched();
            }
            Changed?.Invoke();
        }

        // Under _state.
        void Touched()
        {
            int touched = _skipped == null ? 0 : 1;
            foreach (byte s in _state) if (s != Going) touched++;
            Volatile.Write(ref _touched, touched);
        }

        /// <summary>Skips one file of the plan, by its part and place there, for good: it is left where it is, or the copy of it
        /// being made ends and is removed.  A file done by then stays done.</summary>
        internal void Skip(int part, int index)
        {
            lock (_state)
            {
                long key = CopyPlan.Key(part, index);
                if (_skipped != null && _skipped.Contains(key)) return;
                var next = _skipped == null ? new HashSet<long>() : new HashSet<long>(_skipped);
                next.Add(key);
                Volatile.Write(ref _skipped, next);
                Touched();
            }
            Changed?.Invoke();
        }

        /// <summary>Whether a file was skipped by itself (<see cref="Skip"/>).</summary>
        internal bool Skipped(int part, int index)
        {
            var skipped = Volatile.Read(ref _skipped);
            return skipped != null && skipped.Contains(CopyPlan.Key(part, index));
        }

        /// <summary>The item a file belongs to, or -1 when none does.</summary>
        internal int Of(int folder, int part, int index)
        {
            if (_ofFolder == null) return -1;
            int item = _ofFolder[folder];
            if (item >= 0 || _ofFile == null) return item;
            return _ofFile.TryGetValue(CopyPlan.Key(part, index), out int k) ? k : -1;
        }

        internal byte StateOf(int folder, int part, int index)
        {
            if (Skipped(part, index)) return Off;
            int item = Of(folder, part, index);
            return item < 0 ? Going : State(item);
        }

        /// <summary>A folder of one item, rather than of files picked one by one from it.</summary>
        internal bool Whole(int folder) => _ofFolder != null && _ofFolder[folder] >= 0;

        /// <summary>The state of the item a whole folder belongs to (<see cref="Going"/> for a folder of picked files).</summary>
        internal byte FolderState(int folder)
        {
            if (_ofFolder == null) return Going;
            int item = _ofFolder[folder];
            return item < 0 ? Going : State(item);
        }

        /// <summary>Waits while an item is held, as a large file being copied does between its pieces.</summary>
        internal void WaitWhileHeld(int item, CancellationToken ct)
        {
            while (State(item) == Held && !ct.IsCancellationRequested) ct.WaitHandle.WaitOne(50);
        }

        /// <summary>What an item has to copy, and how much of it is done: copied, moved, left or not copied.  Reads
        /// the results the workers write, without waiting for them (for a progress line, a few times a second).</summary>
        internal (long Files, long Bytes, long DoneFiles, long DoneBytes, long Failed) Progress(int item)
        {
            long doneFiles = 0, doneBytes = 0, failed = 0;
            void Look(CopyPlan.Part part, int i)
            {
                if ((part.Flags[i] & CopyPlan.Leave) != 0) return;
                byte result = Volatile.Read(ref part.Result[i]);
                if (result == CopyPlan.Pending) return;
                doneFiles++;
                doneBytes += part.Size[i];
                if (result == CopyPlan.Failed) failed++;
            }
            var folders = _folders[item];
            if (folders != null)
                foreach (int d in folders)
                {
                    if (_plan.Count[d] == 0) continue;
                    var part = _plan.Parts[_plan.PartOf[d]];
                    for (int i = _plan.First[d], end = i + _plan.Count[d]; i < end; i++) Look(part, i);
                }
            var files = _files[item];
            if (files != null)
                foreach (long key in files) Look(_plan.Parts[(int)(key >> 32)], (int)key);
            return (_fileCount[item], _bytes[item], doneFiles, doneBytes, failed);
        }

        /// <summary>A folder of the item could not be read, made or moved: that is not among the files of <see cref="Progress"/>.</summary>
        internal bool FolderFailed(int item) => _folders[item]?.Exists(_plan.FolderFailed) == true;

        /// <summary>What the run that is over did with an item.</summary>
        /// <param name="skips">The files skipped one by one, where they are not skipped here.</param>
        internal Went How(int item, CopyResult r, CopyItems skips = null)
        {
            if (State(item) == Off) return Went.TakenOut;
            if (!Planned(item)) return Went.InPart;   // (it could not be read)
            var (done, stayed, off, undone) = Sum(item, r, skips ?? this);
            bool folder = _folders[item] != null;
            if (undone || folder && (off > 0 || r.Stopped && (done == 0 || CutShort(item, r)) || FolderFailed(item))) return Went.InPart;
            return off > 0 ? Went.TakenOut : done == 0 && stayed > 0 ? Went.Left : Went.All;
        }

        // The files go first: a stop can leave folders with none in them unmade, and those a move emptied where they are.
        bool CutShort(int item, CopyResult r) => _plan.Move
            ? r.GoneFolders?[_folders[item][0]] != true
            : _folders[item].Exists(d => _plan.Count[d] == 0 && r.Made?[d] != 2);

        /// <summary>Whether that run did anything of the item.</summary>
        internal bool Did(int item, CopyResult r) => Planned(item) && Sum(item, r, this).Done > 0;

        (long Done, long Stayed, long Off, bool Undone) Sum(int item, CopyResult r, CopyItems skips)
        {
            long done = 0, stayed = 0, off = 0;
            bool undone = false;
            void Look(int p, int i)
            {
                var part = _plan.Parts[p];
                bool leave = (part.Flags[i] & CopyPlan.Leave) != 0;
                switch (part.Result[i])
                {
                    case CopyPlan.Moved: done++; break;
                    case CopyPlan.Copied when !_plan.Move && !_plan.Damaged(p, i): done++; break;
                    case CopyPlan.Skipped when !leave && skips.Skipped(p, i): off++; break;
                    case CopyPlan.Skipped: stayed++; break;
                    default: if (leave) stayed++; else undone = true; break;
                }
            }
            if (_folders[item] is { } folders)
                foreach (int d in folders)
                {
                    if ((_plan.FolderFlags[d] & CopyPlan.FolderWhole) != 0)
                        if (r.GoneFolders?[d] == false) undone = true; else done++;
                    for (int i = _plan.First[d], end = i + _plan.Count[d]; i < end; i++) Look(_plan.PartOf[d], i);
                }
            if (_files[item] is { } files)
                foreach (long key in files) Look((int)(key >> 32), (int)key);
            return (done, stayed, off, undone);
        }

        /// <summary>The size of an item's files, those left where they are among them.</summary>
        internal long Size(int item) => _size[item];

        /// <summary>Whether the plan holds anything of an item: a picked path that could not be read holds nothing.</summary>
        internal bool Planned(int item) => _folders[item] != null || _files[item] != null;
    }
}
