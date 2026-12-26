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
        // Keep each running page and its selection intact. Only the selected page is in
        // the visual tree. A second editor is created only on an explicit request.
        readonly List<CopyView> _transfers = new List<CopyView>();
        int _transferNumber;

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
            NewTransfer.Visibility = current?.Transferring == true && !several ? Visibility.Visible : Visibility.Collapsed;
            PickTransfer.Visibility = current != null && several ? Visibility.Visible : Visibility.Collapsed;
            if (current != null && several) PickTransfer.Content = current.JobName + (current.JobWhat.Length > 0 ? ", " + current.JobWhat : "");
        }

        internal void SelectTransfer(CopyView page)
        {
            if (!_transfers.Contains(page) || IsClosed) return;
            _views["copy"] = page;
            ShowView("copy");
        }

        CopyView TransferForSelection()
        {
            var current = GetView<CopyView>("copy");
            return current.Transferring ? CreateTransfer() : current;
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
                bool running = (ViewHost.Content as CopyView)?.ListBusy == true;
                entries.Add(Words.Get("Close list"), CloseTransfer, "IcClose", enabled: !running, tip: running ? Words.Get("Stop it first.") : null);
                // those at work first, then those in the queue; a list that was not started or is done has no heading
                foreach (var group in _transfers.GroupBy(page => page.Queued ? 1 : page.Transferring ? 0 : 2).OrderBy(group => group.Key))
                {
                    entries.Line();
                    if (group.Key < 2) entries.Heading(Words.Get(group.Key == 0 ? "Running" : "Queued") + " (" + group.Count().ToString("N0") + ")");
                    foreach (var page in group) AddTransfer(entries, page);
                }
                return menu;
            });
        }

        void AddTransfer(PageMenu entries, CopyView page)
        {
            var card = _cards.LastOrDefault(c => c.Transfer == page);
            string state = page.Queued ? null : page.Picked.Outcome != null ? Words.Get("Done") : !page.Transferring ? Words.Get("Not started") :
                card?.Pause?.Paused == true ? Words.Get("Paused") : card?.BusyPercent.Text;
            var name = V.Text(page.JobName, weight: FontWeights.SemiBold);
            name.MinWidth = 72;
            var what = new Controls.NameText { NameOfItem = page.JobWhat, MaxWidth = 380 };
            TextBlock.SetForeground(what, V.Res("Text2"));
            entries.Add(null, () => SelectTransfer(page), on: page == ViewHost.Content, keys: state, tip: page.To.Text)
                .Header = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, what } };
        }

        void CloseTransfer()
        {
            if (!(ViewHost.Content is CopyView page) || page.ListBusy || _transfers.Count < 2) return;
            if (!page.EmptyList && !Dialogs.Confirm(this, Words.Get("Close this list?"),
                Words.Get("Remove the items from this list. Files on disk stay as they are."), Words.Get("Close list"))) return;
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
            foreach (var page in _transfers.ToArray()) ForgetTransfer(page);
        }
    }
}
