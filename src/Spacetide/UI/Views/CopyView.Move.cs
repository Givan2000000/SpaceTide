using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    internal partial class CopyView
    {
        // A move chosen in the results, or a move with a folder rule, keeps the organizer's
        // protected-file checks, exact destinations, no-overwrite policy and undo journal.
        async Task<Outcome> MoveWithPreview(string target, WorkPause pause, CancellationTokenSource stop, RunningButton running)
        {
            var rule = new MoveRule
            {
                Destination = target, KeepStructure = !Here && KeepFolders.IsChecked == true,
                Subfolders = MoveRule.Pattern(SortBy, Pattern.Text)
            };
            var clash = MoveClash.Choices[0].IsChecked == true ? ClashMode.Skip : ClashMode.AddNumber;
            var apps = AppState.I.Apps.All.Where(a => !string.IsNullOrEmpty(a.DiskFolder)).Select(a => (a.DiskFolder, a.Name)).ToList();
            string Protected(string path) => Safety.CannotOrganize(path, apps);
            var scan = Picked.Scanned as ScanFiles;
            // WPF owns SelectedItems. Snapshot just the numbers of the selection.
            var numbers = Picked.BatchNumbers;
            var items = Picked.Items;
            Item[] files = null;   // in place of the numbers, once the folders among them were replaced by what is in them
            bool folders = Picked.BatchFolders != 0;
            var token = stop.Token;
            const int group = 65536;
            int listed = numbers.Length, count = listed, at = 0;
            string common = null;
            List<Source> contents = null;
            string[] roots = null;
            int Node(int index) => files != null ? files[index].Node : scan?.Node(numbers[index]) ?? -1;
            string PathAt(int index) => files != null ? files[index].Path : items[numbers[index]].Path;

            IEnumerable<string> Parents()
            {
                for (int i = 0; i < listed; i++)
                {
                    token.ThrowIfCancellationRequested();
                    int n = Node(i);
                    yield return n >= 0 ? FileTree.FolderOf(scan.Tree.GetPath(n)) : Path.GetDirectoryName(PathAt(i));
                }
                if (contents != null)
                    foreach (var file in contents) yield return file.Dir;
            }

            Plan Next()
            {
                token.ThrowIfCancellationRequested();
                scan?.Check();
                int start = at, end = at + Math.Min(group, count - at);
                var sources = new List<Source>(end - start);
                for (; at < Math.Min(end, listed); at++)
                {
                    if ((at & 255) == 0) token.ThrowIfCancellationRequested();
                    int n = Node(at);
                    sources.Add(n >= 0 ? Source.FromNode(scan.Tree, n) : ReadFile(PathAt(at)));
                }
                if (scan != null) Organizer.Refresh(sources);
                for (; at < end; at++) sources.Add(contents[at - listed]);
                token.ThrowIfCancellationRequested();
                scan?.Check();
                var plan = Organizer.Move(sources, rule, clash, Organizer.World.Real(Protected), start, count, common, Words.Get);
                if (plan.Problem != null) throw new IOException(plan.Problem);
                return plan;
            }

            Plan first;
            var checking = Stopwatch.StartNew();
            using (_main.ShowBusy("copy", Words.Get("Checking where files will go"), stop.Cancel, Words.Get("Stop"), holdsResults: false, transfer: this))
                first = await Task.Run(() =>
                {
                    scan?.Check();
                    if (folders)
                    {
                        var batch = ToolList.WithoutCovered(numbers.Select(i => (Item)items[i]).ToArray(), StringComparer.OrdinalIgnoreCase);
                        roots = batch.Where(item => item.IsFolder).Select(item => item.Path).ToArray();
                        foreach (string folder in roots)
                        {
                            var attributes = File.GetAttributes(Organizer.Long(folder));
                            if ((attributes & FileAttributes.ReparsePoint) != 0)
                                throw new IOException(Words.Get("Choose the original folder instead of a link.") + "\n" + folder);
                        }
                        contents = Organizer.FilesIn(roots, true, "", int.MaxValue, out _, token);
                        files = batch.Where(item => !item.IsFolder).ToArray();
                        listed = files.Length;
                        count = checked(listed + contents.Count);
                    }
                    if (rule.KeepStructure)
                    {
                        common = Organizer.CommonFolder(Parents());
                        if (common == null && count > 0)
                            throw new IOException(Words.Get("These files are on different drives. Choose files on one drive or turn off Keep folder structure."));
                    }
                    var plan = Next();
                    Naturally(plan.Steps, step => step.From.Path);
                    return plan;
                }, token);
            token.ThrowIfCancellationRequested();
            scan?.Check();
            if (!first.CanApply && at == count)
            {
                string reason = first.Steps.FirstOrDefault(s => s.Note.Length > 0)?.Note;
                Dialogs.Info(_main, Words.Get("No files to move"), reason != null ? CopyStatus.Sentence(reason) : Words.Get("No files would change folders."));
                return null;
            }

            if (!await _main.AnswerOn("copy", this, token) || !running.Asked(() => Asked(first, at, count, rule, clash, checking.Elapsed))) return null;
            token.ThrowIfCancellationRequested();
            scan?.Check();

            var progress = new OrganizeRun.Progress();
            var removed = scan == null ? null : new BitArray(scan.Tree.Count);
            var completed = new List<string>();
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // both ends of each move
            var went = new MoveLog();
            int checkedFiles = 0;
            IEnumerable<Step> Moves()
            {
                var plan = first;
                while (true)
                {
                    if (token.IsCancellationRequested) yield break;
                    if (target.Length > 0 && AppData.IsHeld(target))
                        throw new IOException(Words.Get("Recover is searching that drive. Finish recovery before moving files there."));
                    foreach (var step in plan.Steps)
                        if (step.Status != StepStatus.Ready && went.Stayed(step, clash)) Dealt(step);
                    foreach (var step in plan.Order)
                    {
                        if (token.IsCancellationRequested) yield break;
                        yield return step;
                        if (step.Status == StepStatus.Done)
                        {
                            changed.Add(step.From.Dir);
                            changed.Add(FileTree.FolderOf(step.To));
                        }
                        if (step.Status == StepStatus.Done && step.Note.Length == 0) Dealt(step);
                        went.Tried(step);
                    }
                    Interlocked.Exchange(ref checkedFiles, at);
                    if (at == count || token.IsCancellationRequested) yield break;
                    plan = Next();
                }
            }

            // moved, or left where it is as chosen: it leaves the list
            void Dealt(Step step)
            {
                if (step.From.Node >= 0) removed[step.From.Node] = true;
                else if (contents == null || _queue.ContainsKey(step.From.Path)) completed.Add(step.From.Path);
            }

            string error = null, what = ToolList.Count(count, "file", "files");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Flow.Visibility = System.Windows.Visibility.Visible;
                using var busy = _main.ShowBusy("copy", string.Format(Words.Get("Moving {0}"), what), stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: pause, transfer: this);
                using var tick = Every(150, () =>
                {
                    int done = Math.Max(Volatile.Read(ref checkedFiles), progress.Done + progress.Failed);
                    busy.Update(null, done / (double)count, string.Format(Words.Get("{0} moved of {1}"), progress.Done.ToString("N0"), count.ToString("N0")) + "\n" + progress.Current);
                });
                _undo = await Task.Run(() => WorkPause.Run(pause, () =>
                    OrganizeRun.ApplySteps(Moves(), string.Format(Words.Get("Moved {0}"), what), progress, token)));
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex) { error = CopyStatus.Sentence(ex.Message); }
            // of rows chosen in the list, those that did not go are what Retry takes; without a choice, all that is left
            if (Picked.Chosen)
                _left = new HashSet<string>(numbers.Where(i => !(scan?.Node(i) is int node && node >= 0 && removed[node])).Select(i => items[i].Path), StringComparer.OrdinalIgnoreCase);
            if (progress.Done > 0)
            {
                _undo ??= progress.Journal;
                if (folders && progress.Done + went.Skipped == count && went.Troubles == 0) completed.AddRange(roots);
                _taken = ToolList.TakeOff(_queue, completed.Where(_queue.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).Select(path => _queue[path]));
                if (scan != null)
                {
                    // (an undo lists them again by their paths: the scan has changed by then)
                    if (progress.Done <= QueueList.Many)
                        _taken = _taken.Concat(numbers.Where(i => scan.Node(i) is int node && node >= 0 && removed[node]).Select(i => new Item(items.Path(i), false, items.Bytes(i), modified: items.Modified(i)))).ToArray();
                    scan.Remove(removed);
                    if (scan.Empty) Picked.Scanned = null;
                }
                if (!_main.IsClosed && changed.Count != 0) _main.RefreshAfterFileChanges(changed);
            }
            var took = watch.Elapsed - pause.Held;
            // What only an administrator may move: each file with the place it was to get.
            var refused = error == null && !stop.IsCancellationRequested ? await Task.Run(went.Refused) : null;
            if (refused != null)
            {
                string into = target.Length > 0 ? IgnoredPaths.Normalize(target) : FileTree.FolderOf(refused[0].From.Path);
                var paths = refused.ConvertAll(step => step.From.Path);
                if (into != null && PasteHere.CanAsk(paths.Concat(refused.Select(step => step.To)).ToArray(), into))
                {
                    var still = new List<Step>(refused);
                    int more = 0;
                    var copied = new HashSet<string>(refused.Where(step => step.Status == StepStatus.Done).Select(step => step.From.Path), StringComparer.OrdinalIgnoreCase);
                    _refused = new Refused
                    {
                        Paths = paths.ToArray(), Target = into, Move = true, Verify = Settings.Current.VerifyMoves, Locked = went.Locked,
                        Rest = CopyPlan.Earlier.Sorted(refused.Select(step => (step.From.Path, step.To)), copied.Contains),
                        With = report =>
                        {
                            var now = went.Finished(still, report, ref more);
                            still.RemoveAll(now.Contains);
                            report.Left.Files = still.Count;
                            var gone = now.Select(step => new Item(step.From.Path, false, step.From.Size, modified: step.From.Modified) { Node = step.From.Node }).ToList();
                            if (folders && progress.Done + more + went.Skipped == count && went.Troubles == 0) gone.AddRange(roots.Select(path => new Item(path, true, -1)));
                            var left = _left == null ? null : new HashSet<string>(_left, StringComparer.OrdinalIgnoreCase);
                            left?.ExceptWith(gone.Select(item => item.Path));
                            return (went.Result(progress.Done + more, count, report.Did.Stopped, null, took), gone, left, still.ConvertAll(step => step.From.Path).ToArray());
                        }
                    };
                }
            }
            return await Task.Run(() => went.Result(progress.Done, count, stop.IsCancellationRequested, error, took));
        }

        /// <summary>Asks before files are sorted into folders, with where each of them goes.</summary>
        /// <param name="at">How many of the <paramref name="count"/> files are worked out: a very long list is checked in groups as it goes.</param>
        bool Asked(Plan first, int at, int count, MoveRule rule, ClashMode clash, TimeSpan took)
        {
            string target = rule.Destination, files = ToolList.Count(first.Ready, "file", "files");
            bool all = at == count, here = target.Length == 0;
            string details = all && first.Ready < count ? string.Format(Words.Get("{0} will stay in place."), (count - first.Ready).ToString("N0")) + " " : "";
            if (rule.Subfolders.Length > 0 && first.Order.Count > 0)
            {
                // (the folders of the first of them, in place of a pattern in code words)
                var parts = FileTree.FolderOf(first.Order[0].To).Split('\\');
                string such = string.Join("\\", parts.Skip(parts.Length - rule.Subfolders.Trim('\\').Split('\\').Length));
                details += string.Format(Words.Get("{0}, such as {1}."), SortInto.Chosen, such) + " ";
            }
            details += Words.Get(clash == ClashMode.Skip ? "If a name is already taken, the file is not moved." : "If a name is already taken, the file gets a number.");
            var items = Reviewed(first.Steps, target, took);
            items.Summary = all
                ? string.Format(Words.Get(here ? "{0} ({1}) will move in their current folders." : "{0} ({1}) will move to {2}."), files, Format.Bytes(first.Order.Sum(s => s.From.Size)), target)
                : string.Format(Words.Get(here ? "This shows the first {0} of {1} files. All of them are checked, then sorted inside their current folders."
                    : "This shows the first {0} of {1} files. All of them are checked, then moved to {2}."), at.ToString("N0"), count.ToString("N0"), target);
            long arrives = first.CrossDriveBytes;
            if (all && arrives > 0 && _drives.Of(target) is VolumeInfo drive)
                items.Aside = string.Format(Words.Get("{0} {1} free now, {2} after"), DriveRoom.Short(drive), Format.Bytes(drive.FreeBytes), Format.Bytes(drive.FreeBytes - arrives));
            return Dialogs.Confirm(_main, Words.Get("Review move"), details, string.Format(Words.Get("Move {0}"), all ? files : ToolList.Count(count, "file", "files")), review: true, items: items);
        }

        /// <summary>In the order File Explorer has: file 2 before file 10.</summary>
        static void Naturally<T>(List<T> items, Func<T, string> path)
        {
            var paths = new string[items.Count];
            for (int i = 0; i < paths.Length; i++) paths[i] = path(items[i]);
            var order = ParallelSort.ByKey(paths, Organizer.LogicalComparer.Instance);
            if (order == null) return;
            var before = items.ToArray();
            for (int i = 0; i < order.Length; i++) items[i] = before[order[i]];
        }

        /// <summary>The files of a review: those that get another name first, then those that stay, then the rest.</summary>
        /// <param name="target">Where they go; empty for subfolders of the folders they are in.</param>
        static ReviewTable.Items Reviewed(List<Step> steps, string target, TimeSpan took)
        {
            int Rank(Step step) => step.Status != StepStatus.Ready ? 1 : step.Numbered ? 0 : 2;
            var starts = new int[4];
            long largest = 0;
            foreach (var step in steps)
            {
                starts[Rank(step) + 1]++;
                largest = Math.Max(largest, step.From.Size);
            }
            for (int i = 1; i < starts.Length; i++) starts[i] += starts[i - 1];
            int taken = starts[1], stay = starts[2] - starts[1];
            var order = new int[steps.Count];
            for (int i = 0; i < order.Length; i++) order[starts[Rank(steps[i])]++] = i;

            var review = new ReviewTable.Items(steps.Count, i =>
            {
                var step = steps[order[i]];
                bool moves = step.Status == StepStatus.Ready;
                string folder = FileTree.FolderOf(step.To);
                // (only what is new: the heading says what all go into, and without that the row its own folder)
                string to = step.Numbered ? step.To : folder, known = target.Length == 0 ? step.From.Dir : target;
                if (to.Length > known.Length && PathScope.IsUnder(to, known)) to = to.Substring(known.Length).TrimStart('\\');
                return new ReviewTable.Row(step.From.Path, false, moves ? to : Words.Get("Stays here"), stays: !moves, bytes: step.From.Size, modified: step.From.Modified,
                    why: moves ? step.Numbered ? string.Format(Words.Get("{0} already has a file with this name, so this one gets a number."), folder) : null
                        : step.Note.Length == 0 ? Words.Get("This file is already in the right folder.") : CopyStatus.Sentence(step.Note));
            }, (Words.Get("Moves to") + " " + (target.Length < 32 ? target : FileTree.NameIn(target.TrimEnd('\\')))).TrimEnd(), detailIsSize: false) { Largest = largest, Took = took };
            if (taken + stay > 0) review.Parts.Add((Words.Get("All"), 0, steps.Count));
            if (taken > 0) review.Parts.Add((Words.Get("Name taken"), 0, taken));
            if (stay > 0) review.Parts.Add((Words.Get("Stays"), taken, stay));
            return review;
        }

        /// <summary>What a move with a review did with each file, gathered as it goes: of a long one the first of each kind.</summary>
        sealed class MoveLog
        {
            const int Most = 65536;
            sealed class Moved : IPickedItem
            {
                readonly Step _step;
                internal Step Step => _step;
                internal readonly string Why;
                internal Moved(Step step)
                {
                    _step = step;
                    Why = step.Note.Length == 0 ? step.Status == StepStatus.Unchanged ? Words.Get("This file is already in the right folder.") : null : CopyStatus.Sentence(step.Note);
                }
                public string Path => _step.From.Path;
                public string Name => _step.From.Name;
                public bool IsFolder => false;
                public long Bytes => _step.From.Size;
                public long FileCount => 1;
                public long Modified => _step.From.Modified;
                public string Contents => "";
                internal string Now => FileTree.FolderOf(_step.Status == StepStatus.Done ? _step.To : _step.From.Path);
            }

            // What failed for lack of administrator rights. Null once there are too many to hand to another program.
            List<Step> _refused = new List<Step>();
            /// <summary>The first thing only an administrator may change.</summary>
            internal string Locked { get; private set; }

            readonly List<Moved> _done = new List<Moved>(), _failed = new List<Moved>(), _stayed = new List<Moved>(), _skipped = new List<Moved>();
            int _failures, _stays, _skips, _taken;
            long _bytes;
            internal int Skipped => _skips;
            internal int Troubles => _failures + _stays;

            static void Add(List<Moved> to, Step step) { if (to.Count < Most) to.Add(new Moved(step)); }

            /// <summary>Whether a file that stays does so as chosen, or because it is where it should be: no trouble.</summary>
            internal static bool AsChosen(Step step, ClashMode clash) => step.Status == StepStatus.Unchanged || step.Status == StepStatus.Clash && clash == ClashMode.Skip;

            /// <summary>A file that stays; false when it does for a reason of its own.</summary>
            internal bool Stayed(Step step, ClashMode clash)
            {
                bool chosen = AsChosen(step, clash);
                if (chosen) _skips++; else _stays++;
                if (chosen && step.Status == StepStatus.Clash) _taken++;
                Add(chosen ? _skipped : _stayed, step);
                return chosen;
            }

            internal void Tried(Step step)
            {
                if (step.Status == StepStatus.Done) { _bytes += step.From.Size; Add(_done, step); }
                if (step.Status == StepStatus.Done && step.Note.Length == 0) return;
                _failures++;
                Add(_failed, step);
                if (step.Locked && _refused != null)
                {
                    _refused.Add(step);
                    if (_refused.Count > Most) _refused = null;
                }
            }

            /// <summary>The files that did not go for lack of administrator rights, or null.</summary>
            internal List<Step> Refused()
            {
                if (Elevation.IsAdministrator || !(_refused?.Count > 0)) return null;
                Locked = new ExplorerFolder(FileTree.FolderOf(_refused[0].To)).NeedsAdministrator(() => new[] { _refused[0].From.Path }, move: true);
                return Locked == null ? null : _refused;
            }

            /// <summary>... once a run with the rights took them on.</summary>
            /// <param name="more">Counts those moved now that were not, not even as a copy.</param>
            /// <returns>Those moved now, or left where they are because the user said so.</returns>
            internal HashSet<Step> Finished(List<Step> steps, CopyPlan.Report report, ref int more)
            {
                var why = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string error in report.Did.Errors)
                    if (error.IndexOf('\n') is > 0 and var line) why[error.Substring(0, line)] = error.Substring(line + 1);
                var done = new HashSet<Step>();
                var stayed = new HashSet<Step>();
                foreach (var step in steps)
                {
                    if (!report.Ways.TryGetValue(step.From.Path, out var went)) continue;
                    if (went.Way == Went.All) done.Add(step);
                    else if (went.Way == Went.Left && step.Status != StepStatus.Done) stayed.Add(step);
                    else if (why.TryGetValue(step.From.Path, out string now)) step.Note = now;
                }
                _failed.RemoveAll(item => done.Contains(item.Step) || stayed.Contains(item.Step));
                for (int i = 0; i < _failed.Count; i++)
                    if (why.ContainsKey(_failed[i].Path)) _failed[i] = new Moved(_failed[i].Step);
                _done.RemoveAll(item => done.Contains(item.Step));   // (copied, with the original kept)
                _failures -= done.Count + stayed.Count;
                _skips += stayed.Count;
                _taken += stayed.Count;
                foreach (var step in stayed)
                {
                    step.Note = "";
                    Add(_skipped, step);
                }
                foreach (var step in done)
                {
                    if (step.Status != StepStatus.Done)
                    {
                        more++;
                        _bytes += step.From.Size;
                    }
                    (step.Status, step.Note, step.Locked) = (StepStatus.Done, "", false);
                    Add(_done, step);
                }
                done.UnionWith(stayed);
                return done;
            }

            internal Outcome Result(int done, int count, bool stopped, string error, TimeSpan took)
            {
                var outcome = new Outcome { Took = took, Bytes = _bytes, Places = Words.Get("Current location"),
                    Note = error ?? (_taken == 0 ? null : string.Format(Words.Get("Skipped {0} to keep the existing files."), ToolList.Count(_taken, "file", "files"))) };
                outcome.Title = (stopped ? Words.Get("Stopped.") + " " : "") + string.Format(Words.Get("Moved {0}, {1}"), ToolList.Count(done, "file", "files"), Format.Bytes(_bytes));
                outcome.Did = done > 0;
                outcome.Amount = ToolList.Count(done, "file", "files");
                int not = count - done - _skips;
                if (not > 0) outcome.Problem = string.Format(Words.Get("{0} not moved"), not.ToString("N0"));
                foreach (var list in new[] { _failed, _stayed, _done, _skipped }) Naturally(list, item => item.Path);
                Group("Not moved", "Not moved", "IcAlert", "DangerText", _failed, _failures);
                Group("Left where they were", "Skipped", "IcAlert", "Warning", _stayed, _stays);
                Group("Moved", "Moved", "IcCheck", "Success", _done, done);
                Group("Skipped", "Skipped", "IcInfo", "Text2", _skipped, _skips);
                return outcome;

                void Group(string title, string word, string icon, string ink, List<Moved> items, int all)
                {
                    if (all > 0)
                        outcome.Groups.Add(new Outcome.Group(Words.Get(title), ToolList.Count(all, "file", "files"), Words.Get(word), icon, ink, ink != "Success" && ink != "Text2", items,
                            item => ((Moved)item).Why, item => ((Moved)item).Now, all, items == _done ? _bytes : 0) { Open = ink != "Text2" });
                }
            }
        }

        static Source ReadFile(string path)
        {
            var file = new FileInfo(Organizer.Long(path));
            if (!file.Exists) throw new IOException(Words.Get("The file is no longer available.") + "\n" + path);
            const FileAttributes hidden = FileAttributes.Hidden | FileAttributes.System;
            return new Source
            {
                Path = path, Kind = FileTypes.OfName(file.Name), Size = file.Length,
                Created = file.CreationTimeUtc.ToFileTimeUtc(), Modified = file.LastWriteTimeUtc.ToFileTimeUtc(),
                HiddenSystem = (file.Attributes & hidden) == hidden,
                Reparse = (file.Attributes & FileAttributes.ReparsePoint) != 0,
                CloudOnly = (file.Attributes & (FileAttributes.Offline | (FileAttributes)Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS |
                    (FileAttributes)Native.FILE_ATTRIBUTE_RECALL_ON_OPEN)) != 0
            };
        }
    }
}
