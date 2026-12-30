using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // Each submitted list owns its confirmation, progress, result and undo. Keep
        // the list intact when its dialog goes to Tasks and a fresh editor takes over.
        readonly List<DeleteFilesView> _deletions = new List<DeleteFilesView>();
        int _deletionNumber;
        readonly List<CopyView> _transfers = new List<CopyView>();
        int _transferNumber;

        // Editors can be reused. Keep the result rows themselves, never the editor or its
        // actions, so that opening a past result cannot retry or change a new list.
        sealed class JobReport
        {
            internal int Number, Rows;
            internal string Name, Target;
            internal DateTime Finished;
            internal Controls.Outcome Result;
        }

        readonly List<JobReport> _copyReports = new List<JobReport>(), _deleteReports = new List<JobReport>();

        internal void RememberResult(FrameworkElement page, Controls.Outcome result, string target = null)
        {
            if (IsClosed) return;
            int number = page is CopyView copy ? copy.JobNumber : ((DeleteFilesView)page).JobNumber;
            if (number == 0) return;
            var reports = page is CopyView ? _copyReports : _deleteReports;
            // Finishing a protected part or emptying the bin updates the same job.
            reports.RemoveAll(item => item.Number == number);
            reports.Insert(0, new JobReport
            {
                Number = number, Name = JobName(page), Target = target, Finished = DateTime.Now,
                Result = result, Rows = result.Groups.Sum(group => group.Items.Count)
            });
            // Bound older detail by the same row budget as a result. The Action log keeps its own history.
            int rows = reports[0].Rows;
            for (int i = 1; i < reports.Count; i++)
                if (i >= 50 || (rows += reports[i].Rows) > Controls.Outcome.Most)
                {
                    reports.RemoveRange(i, reports.Count - i);
                    break;
                }
        }

        void PreviousResults(PageMenu entries, bool copy)
        {
            var reports = copy ? _copyReports : _deleteReports;
            if (reports.Count == 0) return;
            var open = new HashSet<Controls.Outcome>(copy ? _transfers.Select(p => p.Picked.Outcome) : _deletions.Select(p => p.Picked.Outcome));
            bool first = true;
            foreach (var report in reports)
            {
                if (open.Contains(report.Result)) continue;
                if (first) entries.Line();
                first = false;
                string when = Core.Format.Moment(report.Finished, true);
                entries.Add(report.Name + "    " + report.Result.Title, () => ShowResult(report, copy), "IcHistory",
                    keys: when, tip: string.IsNullOrEmpty(report.Target) ? report.Result.Problem : report.Target);
            }
        }

        void ShowResult(JobReport report, bool copy)
        {
            var window = Dialogs.NewWindow(this, report.Name + ", " + Core.Format.Moment(report.Finished, true));
            var room = Dialogs.Room(this);
            var list = new Controls.QueueList { Height = Math.Min(520, Math.Max(120, room.Height - 152)) };
            list.ShowHistory(copy ? "copy" : "delete", report.Result);
            var buttons = new List<Button>();
            if (!string.IsNullOrEmpty(report.Target))
                buttons.Add(V.Button(Words.Get("Open in File Explorer"), (s, e) => Actions.OpenFolder(report.Target)));
            buttons.Add(new Button { Content = Words.Get("Close"), IsCancel = true });
            Dialogs.Fill(window, Math.Min(920, room.Width), new UIElement[] { list }, buttons.ToArray());
            Dialogs.ShowModal(window);
        }

        internal bool BeginTransfer(CopyView page)
        {
            // Never replay a move automatically against a file another job might replace.
            // Check waiting jobs too, even if the user changes work mode during a copy.
            foreach (var other in _transfers)
                if (page != other && page.DirectTransfer && other.DirectTransfer && !page.CanShareWith(other))
                {
                    Toast(Words.Get("Another transfer is using these files. Check the list and try again when it finishes."));
                    return false;
                }
            RegisterTransfer(page);
            if (_copyReports.Any(item => item.Number == page.JobNumber)) page.JobNumber = ++_transferNumber;
            return true;
        }

        void RegisterTransfer(CopyView page)
        {
            if (_transfers.Contains(page)) return;
            page.JobNumber = ++_transferNumber;
            _transfers.Add(page);
        }

        internal void TransferEnded(CopyView page)
        {
            if (IsClosed || !_transfers.Contains(page)) return;
            if (_transfers.Count > 1 && page != _views["copy"] && page.EmptyList && page.Picked.Outcome == null)   // (what came of it is still to be seen there)
                ForgetTransfer(page);
            UpdateTransferBar();
        }

        internal void UpdateTransferBar()
        {
            var current = ViewHost.Content as CopyView;
            bool several = _transfers.Count > 1;
            JobHistory.Visibility = ViewHost.Content is DeleteFilesView || current != null && !several ? Visibility.Visible : Visibility.Collapsed;
            NewTransfer.Visibility = current?.Transferring == true && !several ? Visibility.Visible : Visibility.Collapsed;
            PickTransfer.Visibility = current != null && several ? Visibility.Visible : Visibility.Collapsed;
            if (current != null && several) PickTransfer.Content = !current.Transferring && current.Picked.Outcome == null
                ? Words.Get("History") : Words.Get("History") + ", " + current.JobName + (current.JobWhat.Length > 0 ? ", " + current.JobWhat : "");
        }

        static string JobName(FrameworkElement page) => page switch
        {
            CopyView copy => copy.JobName,
            DeleteFilesView delete when delete.JobNumber > 0 => Words.Get("Delete") + " #" + delete.JobNumber,
            _ => null
        };

        internal void RegisterDeletion(DeleteFilesView page, bool starting = false)
        {
            if (!_deletions.Contains(page))
            {
                page.JobNumber = ++_deletionNumber;
                _deletions.Add(page);
            }
            else if (starting && _deleteReports.Any(item => item.Number == page.JobNumber)) page.JobNumber = ++_deletionNumber;
        }

        internal void SelectTransfer(FrameworkElement page)
        {
            if (IsClosed) return;
            string key = page is CopyView ? "copy" : "delete";
            if (!_views.TryGetValue(key, out var current)) return;
            if (page != current)
            {
                if (page is CopyView copy && !_transfers.Contains(copy)) return;
                if (page is DeleteFilesView delete && !_deletions.Contains(delete)) return;
                _views[key] = page;
            }
            ShowView(key);
        }

        void MinimizeJob(Controls.BusyCard card, bool submitted)
        {
            card.Minimized = true;
            ShowCurrentCard();
            if (!submitted || card.Transfer != ViewHost.Content || IsClosed) return;
            if (card.Transfer is CopyView copy && copy.Transferring && _transfers.Contains(copy)) AnotherTransfer();
            else if (card.Transfer is DeleteFilesView delete && delete.ListBusy && _deletions.Contains(delete))
                SelectTransfer(DeletionDraft());
        }

        DeleteFilesView DeletionDraft()
        {
            var current = GetView<DeleteFilesView>("delete");
            if (current.ListBusy || current.HoldsWork) RegisterDeletion(current);
            var draft = _deletions.FirstOrDefault(d => !d.ListBusy && !d.HoldsWork);
            if (draft != null) return draft;
            draft = new DeleteFilesView(this);
            Loading.Observe(draft, (load, started) => PageLoadChanged("delete", load, started));
            RegisterDeletion(draft);
            return draft;
        }

        internal DeleteFilesView DeletionForSelection()
        {
            var current = GetView<DeleteFilesView>("delete");
            if (current.ListBusy || current.Picked.Outcome != null) current = DeletionDraft();
            _views["delete"] = current;
            return current;
        }

        void JobLog(PageMenu entries, bool copy)
        {
            entries.Add(Words.Get("Action log"), () =>
            {
                ShowView("log");
                GetView<LogView>("log").ShowJobs(copy);
            }, "IcHistory");
        }

        void JobHistory_Click(object sender, RoutedEventArgs e)
        {
            ButtonMenu.Toggle(JobHistory, () =>
            {
                var menu = new ContextMenu { Placement = PlacementMode.Bottom, MaxHeight = 500 };
                var entries = new PageMenu(menu.Items);
                bool copy = ViewHost.Content is CopyView;
                if (ViewHost.Content is DeleteFilesView delete && (delete.ListBusy || delete.Picked.Outcome != null))
                    entries.Add(Words.Get("New"), () => SelectTransfer(DeletionDraft()), "IcPlus");
                if (ViewHost.Content is CopyView transfer && transfer.Picked.Outcome != null)
                    entries.Add(Words.Get("New transfer"), AnotherTransfer, "IcPlus");
                JobLog(entries, copy);
                if (copy)
                {
                    foreach (var page in _transfers) AddTransfer(entries, page);
                    PreviousResults(entries, true);
                    return menu;
                }
                if (ViewHost.Content is DeleteFilesView current && _deletions.Count > 1)
                    entries.Add(Words.Get("Close list"), () => CloseDeletion(current), "IcClose", enabled: !current.ListBusy);
                bool first = true;
                foreach (var page in _deletions.AsEnumerable().Reverse())
                {
                    if (!page.ListBusy && !page.HoldsWork) continue;
                    if (first) entries.Line();
                    first = false;
                    var slot = _slots.FirstOrDefault(s => s.Transfer == page);
                    var card = _cards.LastOrDefault(c => c.Transfer == page);
                    string state = slot?.Waiting == true ? Words.Get("Queued") : card?.Pause?.Paused == true ? Words.Get("Paused")
                        : page.ListBusy ? Words.Get("Running") : page.Picked.Outcome != null ? Words.Get("Done") : null;
                    string label = page.Picked.Outcome?.Title ?? (page.ListBusy ? page.JobSummary : page.Picked.BatchLabel);
                    bool draft = !page.ListBusy && page.Picked.Outcome == null;
                    entries.Add((draft ? Words.Get("List") : JobName(page)) + "    " + label, () => SelectTransfer(page), on: page == ViewHost.Content, keys: state, tip: draft ? null : page.JobSummary);
                }
                PreviousResults(entries, false);
                return menu;
            });
        }

        void CloseDeletion(DeleteFilesView page)
        {
            if (page.ListBusy || _deletions.Count < 2) return;
            if (page.Picked.Total > 0 && !Dialogs.Confirm(this, Words.Get("Close this list?"),
                Words.Get("Remove the items from this list. Files on disk are not changed."), Words.Get("Close list"))) return;
            if (page.ListBusy || _deletions.Count < 2) return;
            ForgetDeletion(page);
            SelectTransfer(_deletions.Last());
        }

        void ForgetDeletion(DeleteFilesView page)
        {
            _deletions.Remove(page);
            Loading.Observe(page, null);
            page.Detach();
        }

        CopyView TransferForSelection()
        {
            var current = GetView<CopyView>("copy");
            if (!current.ListBusy && current.Picked.Outcome == null) return current;
            RegisterTransfer(current);
            var draft = _transfers.FirstOrDefault(p => !p.HoldsWork) ?? CreateTransfer();
            _views["copy"] = draft;
            return draft;
        }

        /// <summary>Opens Copy / Move for these files and the folder they go to, in a list of its own when the one there has items.</summary>
        internal async void CopyTo(string[] paths, string folder, bool move = false)
        {
            var list = TransferForSelection();
            if (!list.EmptyList)
            {
                RegisterTransfer(list);
                list = CreateTransfer();
            }
            ShowView("copy");
            list.To.Text = folder;
            // An empty editor can still be in Move mode from its previous job.
            list.Move(move);
            await list.AddPaths(paths);
        }

        CopyView CreateTransfer()
        {
            var page = new CopyView(this);
            Loading.Observe(page, (load, started) => PageLoadChanged("copy", load, started));
            RegisterTransfer(page);
            _views["copy"] = page;
            return page;
        }

        void NewTransfer_Click(object sender, RoutedEventArgs e) => AnotherTransfer();

        void AnotherTransfer() => SelectTransfer(_transfers.FirstOrDefault(p => p.EmptyList && p.Picked.Outcome == null) ?? CreateTransfer());

        void PickTransfer_Click(object sender, RoutedEventArgs e)
        {
            ButtonMenu.Toggle(PickTransfer, () =>
            {
                var menu = new ContextMenu { Placement = PlacementMode.Bottom, MaxHeight = 500 };
                var entries = new PageMenu(menu.Items);
                entries.Add(Words.Get("New transfer"), AnotherTransfer, "IcPlus");
                JobLog(entries, true);
                bool running = (ViewHost.Content as CopyView)?.ListBusy == true;
                entries.Add(Words.Get("Close list"), CloseTransfer, "IcClose", enabled: !running, tip: running ? Words.Get("Stop it first.") : null);
                // Those at work first, then those in the queue. An empty editor is reached through New transfer.
                foreach (var group in _transfers.Where(p => p.HoldsWork).GroupBy(page => page.Queued ? 1 : page.Transferring ? 0 : 2).OrderBy(group => group.Key))
                {
                    entries.Line();
                    if (group.Key < 2) entries.Heading(Words.Get(group.Key == 0 ? "Running" : "Queued") + " (" + group.Count().ToString("N0") + ")");
                    foreach (var page in group) AddTransfer(entries, page);
                }
                PreviousResults(entries, true);
                return menu;
            });
        }

        void AddTransfer(PageMenu entries, CopyView page)
        {
            if (!page.HoldsWork) return;
            bool draft = !page.Transferring && page.Picked.Outcome == null;
            var card = _cards.LastOrDefault(c => c.Transfer == page);
            string state = page.Queued || draft ? null : page.Picked.Outcome != null ? Words.Get("Done") :
                card?.Pause?.Paused == true ? Words.Get("Paused") : card?.BusyPercent.Text;
            var name = V.Text(draft ? Words.Get("List") : page.JobName, weight: FontWeights.SemiBold);
            name.MinWidth = 72;
            var what = new Controls.NameText { NameOfItem = page.Picked.Outcome?.Title ?? page.JobWhat, MaxWidth = 380 };
            TextBlock.SetForeground(what, V.Res("Text2"));
            entries.Add(null, () => SelectTransfer(page), on: page == ViewHost.Content, keys: state, tip: page.To.Text)
                .Header = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, what } };
        }

        void CloseTransfer()
        {
            if (!(ViewHost.Content is CopyView page) || page.ListBusy || _transfers.Count < 2) return;
            if (!page.EmptyList && !Dialogs.Confirm(this, Words.Get("Close this list?"),
                Words.Get("Remove the items from this list. Files on disk are not changed."), Words.Get("Close list"))) return;
            if (page.ListBusy || _transfers.Count < 2) return;
            ForgetTransfer(page);
            SelectTransfer(_transfers.Last());
        }

        void ForgetTransfer(CopyView page)
        {
            _transfers.Remove(page);
            Loading.Observe(page, null);
            page.Detach();
        }

#if TESTS
        /// <summary>For a picture: 50 transfers, two of them at work, with their menu open.  Says what they take in memory.</summary>
        internal async void ManyTransfers(CopyView first)
        {
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            RegisterTransfer(first);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            long before = System.GC.GetTotalMemory(true);
            for (int i = 2; i <= 50; i++)
            {
                var page = new CopyView(this);
                RegisterTransfer(page);
                page.Pretend(i % 7 == 3 ? @"E:\Backup\A very long name of a folder that somebody made for everything from the old computer\Pictures and videos" : @"E:\Backup\Part " + i, i > 3);
            }
            long took = watch.ElapsedMilliseconds;
            System.IO.File.WriteAllText(System.IO.Path.Combine(App.DataDir, "transfers.txt"), $"49 more transfers: {took} ms, {(System.GC.GetTotalMemory(true) - before) / 1024:N0} KB");
            UpdateTransferBar();
            PickTransfer_Click(null, null);
        }
#endif

        void ClearTransfers()
        {
            _copyReports.Clear();
            _deleteReports.Clear();
            foreach (var page in _transfers.ToArray()) ForgetTransfer(page);
            foreach (var page in _deletions.ToArray()) ForgetDeletion(page);
        }
    }
}
