using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Recover;

namespace Spacetide.UI.Views
{
    // Record numbers, cluster numbers and restore points belong to one volume.
    internal sealed class RecoverySource
    {
        internal readonly VolumeInfo Volume;
        internal readonly string[] Paths;
        internal readonly bool WholeDrive;
        internal readonly bool? ErasesDeleted;
        internal DeletedSearch Search;
        internal FreeSpace Free;
        internal List<int> Candidates = new List<int>(), Gone = new List<int>();
        internal int CouldBeWhole, LostPart, CheckPosition;
        internal readonly Queue<int> PriorityChecks = new Queue<int>();
        internal readonly HashSet<int> Checking = new HashSet<int>();
        internal Task CheckTask = Task.CompletedTask;
        internal int CheckedCount;
        // Keep only the key. The progress row resolves one name per refresh, even when thousands finish together.
        internal int LastChecked = -1;
        // Common verdicts need only a flag per record for browsing. A restore checks the
        // written copy again when there is no detailed outcome to reuse.
        enum Brief : byte { Unchecked, Empty, Resident, Erased, NameOnly }
        Brief[] _simple;
        BitArray _namesOnly;
        readonly Recovery.Outcome[] _examples = new Recovery.Outcome[(int)Brief.NameOnly + 1];
        internal RecycleBinList.Result Bin = new RecycleBinList.Result();
        internal Dictionary<int, Recovery.Outcome> Outcomes = new Dictionary<int, Recovery.Outcome>();
        internal HashSet<int> Restored = new HashSet<int>();

        // ---- what the list says of each record and whether it is marked, one byte each: a list of millions is filtered,
        // sorted and counted without looking at an outcome, also from another thread

        const byte MarkBit = 0x80;
        byte[] _files, _gone, _found;
        object _counted;                        // what the counts below were made of
        int _countedFiles, _countedGone;
        readonly int[] _count = new int[RecoverStates.Count];
        readonly long[] _bytes = new long[RecoverStates.Count];
        FreeSpace _countedFree;
        internal int Marked { get; private set; }
        internal int MarkedPartial { get; private set; }
        internal int MarkedComplete { get; private set; }
        internal long MarkedBytes { get; private set; }

        static byte At(byte[] states, int i) => states != null && i < states.Length ? states[i] : (byte)0;

        byte Kept(int key) => key >= 0 ? At(_files, key) : key < int.MinValue / 2 ? At(_found, key - int.MinValue) : At(_gone, -2 - key);

        internal RecoverState StateOf(int key)
        {
            int kept = Kept(key) & ~MarkBit;
            return kept > 0 ? (RecoverState)(kept - 1) : key >= int.MinValue / 2 ? RecoverState.NotChecked
                : Free.Proof[key - int.MinValue] == Proof.EveryByte ? RecoverState.Whole : RecoverState.WholeByStructure;
        }

        internal bool IsMarked(int key) => (Kept(key) & MarkBit) != 0;

        // (of a file whose record is gone, the size is known only once a restore point has it)
        internal long BytesOf(int key) => key >= 0 ? Search.Files.Size[key] : key < int.MinValue / 2 ? Free.Bytes[key - int.MinValue]
            : !RecoverStates.Open(StateOf(key)) && Outcomes.TryGetValue(key, out var o) && o.Proof == Proof.RestorePoint ? o.Bytes : 0;

        void Keep(int key, byte value)
        {
            if (key >= 0) (_files ??= new byte[Search.Files.Count])[key] = value;
            else if (key < int.MinValue / 2) (_found ??= new byte[Free.Count])[key - int.MinValue] = value;
            else (_gone ??= new byte[Search.Files.Journal.Count])[-2 - key] = value;
        }

        /// <summary>What the list says of a record from now on.  One that has nothing left to give back loses its mark.</summary>
        internal void SetState(int key, RecoverState state)
        {
            Count();
            int before = (int)StateOf(key);
            bool marked = IsMarked(key);
            SetMark(key, false);
            _count[before]--;
            _bytes[before] -= BytesOf(key);
            Keep(key, (byte)((int)state + 1));
            _count[(int)state]++;
            _bytes[(int)state] += BytesOf(key);
            if (marked && RecoverStates.CanMark(state)) SetMark(key, true);
        }

        internal void SetMark(int key, bool on)
        {
            byte kept = Kept(key);
            if ((kept & MarkBit) != 0 == on) return;
            var state = StateOf(key);
            Keep(key, on ? (byte)(kept | MarkBit) : (byte)(kept & ~MarkBit));
            int step = on ? 1 : -1;
            Marked += step;
            MarkedBytes += step * BytesOf(key);
            if (state == RecoverState.Partly) MarkedPartial += step;
            else if (RecoverStates.Complete(state)) MarkedComplete += step;
        }

        internal void ClearMarks()
        {
            foreach (var states in new[] { _files, _gone, _found })
                for (int i = 0; states != null && i < states.Length; i++) states[i] &= unchecked((byte)~MarkBit);
            Marked = MarkedPartial = MarkedComplete = 0;
            MarkedBytes = 0;
        }

        /// <summary>The keys that are marked: the drive's files, the deletions its record of changes tells of, the files found in free space.</summary>
        internal IEnumerable<int> MarkedKeys()
        {
            if (Marked == 0) yield break;
            foreach (int i in Candidates) if ((At(_files, i) & MarkBit) != 0) yield return i;
            foreach (int k in Gone) if ((At(_gone, k) & MarkBit) != 0) yield return -2 - k;
            for (int k = 0; Free != null && k < Free.Count; k++) if ((At(_found, k) & MarkBit) != 0) yield return int.MinValue + k;
        }

        void Count()
        {
            if (_counted == (object)Candidates && _countedFiles == Candidates.Count && _countedGone == Gone.Count && _countedFree == Free) return;
            (_counted, _countedFiles, _countedGone, _countedFree) = (Candidates, Candidates.Count, Gone.Count, Free);
            Array.Clear(_count, 0, _count.Length);
            Array.Clear(_bytes, 0, _bytes.Length);
            if (Search == null) return;
            void Add(int key)
            {
                int state = (int)StateOf(key);
                _count[state]++;
                _bytes[state] += BytesOf(key);
            }
            foreach (int i in Candidates) Add(i);
            foreach (int k in Gone) Add(-2 - k);
            for (int k = 0; Free != null && k < Free.Count; k++) Add(int.MinValue + k);
        }

        /// <summary>Adds how many of its files are in each state, and their bytes.</summary>
        internal void AddCounts(int[] files, long[] bytes)
        {
            Count();
            for (int s = 0; s < files.Length; s++)
            {
                files[s] += _count[s];
                bytes[s] += _bytes[s];
            }
        }

        /// <summary>What another search of the free space found takes the place of what the last one did.</summary>
        internal void Found(FreeSpace free)
        {
            for (int k = 0; Free != null && k < Free.Count; k++)
            {
                SetMark(int.MinValue + k, false);
                Restored.Remove(int.MinValue + k);
                Outcomes.Remove(int.MinValue + k);
            }
            _found = null;
            Free = free;
        }

        internal Recovery.Outcome ListedOutcome(int key)
        {
            if (Outcomes.TryGetValue(key, out var detailed)) return detailed;
            if (key >= 0) return _simple == null ? null : _examples[(int)_simple[key]];
            return _namesOnly != null && _namesOnly[-2 - key] ? _examples[(int)Brief.NameOnly] : null;
        }

        internal bool HasOutcome(int key) => ListedOutcome(key) != null;

        internal void RememberCheck(int key, Recovery.Outcome result)
        {
            LastChecked = key;
            CheckedCount++;
            Remember(key, result);
            SetState(key, RecoverStates.Of(result, key < 0));
        }

        void Remember(int key, Recovery.Outcome result)
        {
            var kind = Brief.Unchecked;
            if (key >= 0 && result.Proof == Proof.InRecord)
                kind = result.Bytes == 0 ? Brief.Empty : Brief.Resident;
            else if (key >= 0 && result.Proof == Proof.Erased && result.Taken == 0 && result.Copy == null &&
                     !Search.Files.Has(key, DeletedFiles.InPieces))
                kind = Brief.Erased;
            else if (key < 0 && result.What.StartsWith("only its name", StringComparison.Ordinal))
                kind = Brief.NameOnly;
            if (kind == Brief.Unchecked) { Outcomes[key] = result; return; }
            // Only proof and explanation are shared. File sizes, hashes and damage maps
            // from one file must never be offered as evidence when restoring another.
            _examples[(int)kind] ??= new Recovery.Outcome { Proof = result.Proof, What = result.What };
            if (key >= 0) (_simple ??= new Brief[Search.Files.Count])[key] = kind;
            else (_namesOnly ??= new BitArray(Search.Files.Journal.Count))[-2 - key] = true;
        }

        internal void RememberRestore(RecoverRow row, Recovery.Outcome outcome)
        {
            if (row.Found < 0 && !HasOutcome(row.Key)) CheckedCount++;
            Outcomes[row.Key] = outcome;
            if (outcome.Path != null) Restored.Add(row.Key);
            SetState(row.Key, outcome.Path == null ? RecoverStates.Of(outcome, row.Key < 0) : outcome.Proof == Proof.Partly ? RecoverState.SavedInPart : RecoverState.Restored);
        }

        internal void ClearChecks()
        {
            CheckPosition = CheckedCount = 0;
            LastChecked = -1;
            PriorityChecks.Clear();
            Checking.Clear();
            // The source stays selected after clearing. Release the backing arrays as well as the entries.
            if (Outcomes.Count != 0) Outcomes = new Dictionary<int, Recovery.Outcome>();
            Array.Clear(_examples, 0, _examples.Length);
            _countedFree = null;
            _simple = null;
            _namesOnly = null;
            _files = _gone = _found = null;
            _counted = null;
            Marked = MarkedPartial = MarkedComplete = 0;
            MarkedBytes = 0;
        }

        internal RecoverySource(VolumeInfo volume, string[] paths)
        {
            Volume = volume;
            ErasesDeleted = volume.Trim.HasValue ? TrimStatus.ErasesDeleted(volume,
                TrimStatus.WindowsSendsTrim(string.Equals(volume.FileSystem, "ReFS", StringComparison.OrdinalIgnoreCase))) : null;
            Paths = paths;
            WholeDrive = paths.Any(p => string.Equals(p.TrimEnd('\\'), volume.Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        }

        internal bool Includes(string path)
        {
            if (WholeDrive) return true;
            foreach (string folder in Paths)
                if (ScanSet.Contains(folder, path)) return true;
            return false;
        }

        internal delegate DeletedSearch OpenDrive(VolumeInfo volume, CancellationToken token, out string why, DeletedSearchProgress progress);

        internal string Look(CancellationToken token, DeletedSearchProgress progress, OpenDrive open)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                Search = open(Volume, token, out string why, progress);
                token.ThrowIfCancellationRequested();
                if (Search == null) return why ?? Words.Get("The drive could not be searched.");
                progress.PhasePercent = -1;
                progress.Read.Phase = Words.Get("Preparing results");
                Collect(token);
                token.ThrowIfCancellationRequested();
                return null;
            }
            catch (OperationCanceledException) { ClearSearch(); return null; }
            catch (Exception ex) { ClearSearch(); return ex.Message; }
        }

        internal void Collect(CancellationToken token)
        {
            var files = Search.Files;
            Candidates = Search.Candidates(inPart: true, all: Search.Points.Points.Count > 0);
            Gone = Search.Gone();
            if (!WholeDrive)
            {
                Candidates.RemoveAll(i =>
                {
                    token.ThrowIfCancellationRequested();
                    string path = files.PathOf(i, out int kind);
                    return kind == DeletedFiles.PathLost || !Includes(path);
                });
                Gone.RemoveAll(i =>
                {
                    token.ThrowIfCancellationRequested();
                    string path = Recovery.PathOfGone(files, i, out int kind);
                    return kind == DeletedFiles.PathLost || !Includes(path);
                });
            }
            CouldBeWhole = LostPart = 0;
            foreach (int i in Candidates)
            {
                token.ThrowIfCancellationRequested();
                if (Recovery.WhyNot(files, i) == null) CouldBeWhole++;
                else if (Recovery.WhyNot(files, i, true) == null) LostPart++;
            }
        }

        internal void ClearSearch()
        {
            Search?.Dispose();
            Search = null;
            // (new ones: a list that is still being put together may read the old)
            Candidates = new List<int>();
            Gone = new List<int>();
            Free = null;
            CouldBeWhole = LostPart = 0;
            ClearChecks();
            if (Restored.Count != 0) Restored = new HashSet<int>();
        }
    }

    public partial class RecoverView
    {
        bool _switching;
        bool _choosing;
        internal string InitialLocations { get; set; }
        internal string SelectedLocations => _target;

        async void LoadInitialLocations()
        {
            var target = InitialLocations;
            InitialLocations = null;
            using var loading = Loading.Begin(this, Words.Get("Reading available drives"));
            var drives = await Task.Run(ScanSet.LocalDrives);
            if (_madeUp || _detached || _target != null) return;
            await SelectLocations(target, drives);
            if (_sources.Length > 0) ShowDeleted.IsChecked = true;
        }

        void Locations_Click(object sender, RoutedEventArgs e) => ChooseLocations();

        internal async void ChooseLocations(params string[] include)
        {
            if (!TakesLocations) return;
            _choosing = true;
            try
            {
                string initial = include.Length == 0 ? _target : ScanSet.Canonical(ScanSet.Parts(_target).Concat(include));
                var (target, drives) = await ScanSetDialog.AskRecoveryAsync(Window.GetWindow(this), initial);
                if (target == null || !IsVisible || _detached || _switching || !_work.IsCompleted || !_checkTask.IsCompleted) return;
                await SelectLocations(target, drives);
            }
            finally { _choosing = false; }
        }

        /// <summary>Nothing runs that needs the locations as they are.</summary>
        internal bool TakesLocations => !_choosing && !_switching && _work.IsCompleted && _checkTask.IsCompleted;

        /// <summary>Dropped on the page or pasted there: these locations, without asking for them.</summary>
        /// <param name="name">Of what is gone and was asked for: the list shows only what has it in its name.</param>
        internal async void LookIn(string target, string name)
        {
            if (!TakesLocations) return;
            _choosing = true;
            try
            {
                using var loading = Loading.Begin(this, Words.Get("Reading available drives"));
                var drives = await Task.Run(ScanSet.LocalDrives);
                if (_detached) return;
                await SelectLocations(target, drives);
                if (name != null && string.Equals(target, _target, StringComparison.OrdinalIgnoreCase)) Search.Text = "\"" + name + "\"";
            }
            finally { _choosing = false; }
        }

        static (RecoverySource[] Sources, string Missing) ResolveLocations(string target, List<VolumeInfo> drives)
        {
            var paths = new Dictionary<VolumeInfo, List<string>>();
            foreach (string path in ScanSet.Parts(target))
            {
                string real = Safety.RealPath(path) ?? path;
                string root = VolumeInfo.GetVolumeRoot(real);
                var volume = drives.FirstOrDefault(d => string.Equals(d.Root, root, StringComparison.OrdinalIgnoreCase));
                if (volume == null && (volume = WaitFor(root)) != null) drives.Add(volume);
                if (volume == null) return (null, path);
                if (!paths.TryGetValue(volume, out var selected)) paths[volume] = selected = new List<string>();
                selected.Add(real);
            }
            return (paths.Select(group => new RecoverySource(group.Key, ScanSet.Parts(ScanSet.Canonical(group.Value)))).ToArray(), null);
        }

        // (it was chosen while it was still to answer: a drive in a USB case can take a while to wake)
        static VolumeInfo WaitFor(string root)
        {
            if (!VolumeInfo.LocalLetters().Exists(letter => string.Equals(letter + @":\", root, StringComparison.OrdinalIgnoreCase))) return null;
            var answer = VolumeInfo.Ask(root.ToUpperInvariant(), journal: false);
            return Task.WaitAny(new Task[] { answer }, 30_000) == 0 && answer.Status == TaskStatus.RanToCompletion && answer.Result.IsReady ? answer.Result : null;
        }

        async Task SelectLocations(string target, List<VolumeInfo> drives)
        {
            if (_switching || !_work.IsCompleted || !_checkTask.IsCompleted || string.Equals(target, _target, StringComparison.OrdinalIgnoreCase)) return;
            _switching = true;
            UpdateFreeSpaceButton();
            try
            {
                // Resolving a junction opens its target volume, which can be busy serving another scan.
                (RecoverySource[] Sources, string Missing) resolved;
                using (Loading.Begin(this, Words.Get("Reading the drive…"), delayBar: true)) resolved = await Task.Run(() => ResolveLocations(target, drives));
                if (_detached || _madeUp) return;
                if (resolved.Missing != null)
                {
                    Dialogs.Info(Window.GetWindow(this), Words.Get("Choose a ready local drive or folder"), resolved.Missing);
                    return;
                }
                if (resolved.Sources.Length == 0) return;
                bool first = _sources.Length == 0;
                if (!await ResetForLocations()) return;
                SetSearchLocations(target, resolved.Sources);
                await LoadBins(_locations);
                if (_detached) return;
                if (first && Elevation.IsAdministrator && !_locations.Any(s => s.Bin.Items.Any(i => i.Present && s.Includes(i.Original))))
                    ShowDeleted.IsChecked = true;
                Rebuild();
            }
            finally { _switching = false; Locations.IsEnabled = true; UpdateFreeSpaceButton(); }
        }

        async Task<bool> ResetForLocations()
        {
            bool results = _binMarks.Count > 0 || _shown.Count > 0 ||
                _sources.Any(s => s.Marked > 0 || s.Candidates.Count > 0 || s.Gone.Count > 0 || s.Free?.Count > 0) ||
                BinSources.Any(s => s.Bin.Items.Any(i => i.Present && s.Includes(i.Original)));
            if (results && !ToolList.ConfirmLocationChange(this)) return false;
            if (!HasSearch && _runs == null) return true;
            await ClearResults();
            return !_detached;
        }

        void SetSearchLocations(string target, RecoverySource[] locations)
        {
            _locations = _sources = locations;
            _target = target;
            _resultDrive = null;
            _driveChoices = null;
            _help = null;
            _binMarks.Clear();
            ShowSearchTarget();
            ShowDriveRows();
            ClearFilters();
        }

        void ShowSearchTarget() => Locations.SetTarget(_target);

        async Task DropSearch(CancellationToken stop = default)
        {
            var sources = _sources;
            _automaticChecks = false;
            _checking?.Cancel();
            _checkPause?.Set(false);
            _looking?.Cancel();
            LostBtn.IsEnabled = false;
            try { await _checkTask; }
            catch (OperationCanceledException) { }
            catch (Exception ex) { App.WriteCrash("file checks", ex); }   // the checks are over either way: a new search must still start
            // A filter or sort may still be reading the old results on a worker thread.
            while (!_listReaders.IsCompleted && !stop.IsCancellationRequested)
            {
                _listVersion++;
                await _listReaders;
            }
            // A preview can still be reading the drive after the user clears the list.
            while (!stop.IsCancellationRequested)
            {
                CloseDetails();
                if (_previewRead.IsCompleted) break;
                await _previewRead;
            }
            if (!stop.IsCancellationRequested)
            {
                ForgetCopies();
                foreach (var source in sources) source.ClearSearch();
            }
            UpdateFreeSpaceButton();
        }

        async Task LoadBins(RecoverySource[] sources)
        {
            using var loading = Loading.Begin(this, Words.Get("Reading Recycle Bin items"));
            int version = ++_binVersion;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var results = await Task.WhenAll(sources.Select(source => Task.Run(() =>
            {
                try { return (Bin: RecycleBinList.ForDrive(source.Volume.Root), Error: (string)null); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { return (Bin: new RecycleBinList.Result(), Error: ex.Message + " (" + source.Volume.Root + ")"); }
            })));
            if (_detached || sources != BinSources || version != _binVersion) return;
            for (int i = 0; i < sources.Length; i++) sources[i].Bin = results[i].Bin;
            _binTook = clock.Elapsed;
            // (an item that is gone takes its mark along)
            _binMarks.IntersectWith(sources.SelectMany(source => source.Bin.Items).Where(item => item.Present).Select(item => item.Note ?? item.Original).ToList());
            if (ShowBin.IsChecked == true) Rebuild(live: true);
            else UpdateBar();
            var errors = results.Where(result => result.Error != null).Select(result => result.Error).ToArray();
            if (errors.Length > 0) _main.Toast(string.Join("\n", errors), kind: NoteKind.Failure);
        }

        bool IsSourceDrive(string folder)
        {
            string real = Safety.RealPath(folder);
            string root = VolumeInfo.GetVolumeRoot(real ?? folder);
            // by name, or the same drive through a network path back to this PC (\\localhost\c$)
            bool Same(RecoverySource s) => string.Equals(s.Volume.Root, root, StringComparison.OrdinalIgnoreCase) || VolumeInfo.IsShareOf(real ?? folder, s.Volume.Root);
            return _sources.Any(Same) || (_locations != null && _locations.Any(Same));
        }
    }
}
