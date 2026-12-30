using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Views
{
    public partial class RenameView
    {
        internal Action BeforeFolderForTest;
        internal bool PreviewIdle => _changing == 0 && !_planning && !_filtering;
        internal int PreviewCount => _list.Count;
        internal BusyCard BuildCard => BuildPlace.Content as BusyCard;
        internal int BuildParts => _build?.Parts.Count ?? 0;
        internal string StripText => Detail.ToolTip as string ?? "";
        internal bool Invites => EmptyPreview.IsVisible;
        /// <summary>What must wait for the list is greyed and says why; what may go on is not.</summary>
        internal bool SaysItWaits => new FrameworkElement[] { ClearBtn, RenameBtn, FiltersBtn, NameFilter, ClashPicker, FoldersBtn }.Any(x => Equals(x.ToolTip, Words.Get("Wait until the items are added, or stop.")));
        internal bool WaitsForList => new FrameworkElement[] { ClearBtn, RenameBtn, FiltersBtn, NameFilter }.All(x => !x.IsEnabled && x.ToolTip is string && ToolTipService.GetShowOnDisabled(x)) &&
            AddBtn.IsEnabled && AddStep.IsEnabled && !CanRefresh;
    }
}

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --sample-data --view search --action rename-import-check. Hold the workers at known points, then let the
        // real pause and stop checks end or free them. Never apply a rename.
        async Task CheckRenameImport(string image)
        {
            string report = image + ".import.txt";
            void Check(bool ok, string message)
            {
                File.AppendAllText(report, (ok ? "PASS " : "FAIL ") + message + Environment.NewLine);
                if (!ok) throw new InvalidOperationException(message);
            }
            const int folders = 1024, each = 32;
            string path = Path.Combine(Path.GetTempPath(), "rename-import-" + Guid.NewGuid().ToString("N"));
            var b = new TreeBuilder(folders * (each + 1) + 1, 1024 * 1024, false);
            int root = b.AddNode(-1, path, NodeFlags.Directory);
            for (int f = 0; f < folders; f++)
            {
                int folder = b.AddNode(root, "Folder " + f, NodeFlags.Directory);
                for (int i = 0; i < each; i++)
                    b.Size[b.AddNode(folder, "File " + i + ".txt", NodeFlags.None)] = 128;
            }
            var tree = FileTree.Build(b, root, path);
            AppState.I.SetTree(tree);
            var files = Enumerable.Range(1, tree.Count - 1).Where(i => !tree.IsDir(i)).Take(2).ToArray();   // (a folder alone opens the window for adding)
            var rename = GetView<RenameView>("rename");
            using var gate = new ManualResetEventSlim();
            int calls = 0;
            void Gather()
            {
                SearchFor("size:<1mb");
                var all = GetView<ExploreView>("explore").AllMatches;
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var menu = all.ContextMenu;
                menu.IsOpen = false;
                menu.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            void Hold(int after)
            {
                calls = 0;
                gate.Reset();
                rename.BeforeFolderForTest = () =>
                {
                    if (Interlocked.Increment(ref calls) > after) gate.Wait(TimeSpan.FromSeconds(10));
                };
            }
            try
            {
                Hold(folders / 4);
                Gather();
                Check(await WaitForPage(() => rename.BuildCard is BusyCard c && c.Page == "rename" &&
                    c.BusyProgress.Value == 0.25 && c.BusyValues.Text.Contains($"{folders * each:N0}")),
                    "All matches reaches Rename with measured progress and the full selection count, in the place of the list.");
                Check(!rename.Invites && rename.WaitsForList && BusyOverlay.Visibility != Visibility.Visible && ViewHost.IsEnabled,
                    "While names are added the page does not invite to add names; what needs the list waits and says so, the rest is free.");
                var card = rename.BuildCard;
                await Capture(image + ".reading.png");

                // A second selection while the first is at work joins it: one Stop ends both.
                RenameFiles(tree, new[] { files[0] });
                RenameFiles(tree, new[] { files[1] });
                Check(await WaitForPage(() => rename.BuildParts == 3 && card.BusyNames.Text.Split('\n').Length == 2) && rename.BuildCard == card,
                    "What is added meanwhile joins the same task, and the card counts it.");
                await Capture(image + ".waiting.png");
                card.BusyCancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                gate.Set();
                Check(await WaitForPage(() => rename.PreviewIdle && rename.BuildCard == null) && card.Stopping && rename.PreviewCount == 0 && calls < folders,
                    "Stop ends everything that was being added, and nothing that waited starts.");
                await Task.Delay(400);
                Check(rename.BuildCard == null && rename.PreviewIdle && rename.Invites && rename.StripText.Contains(Words.Get("Stopped. No items were added.")),
                    "After Stop the list is what it was before, and the page says what happened.");
                Check(!rename.SaysItWaits, "... and nothing says any longer that it waits for the items.");
                await Capture(image + ".stopped.png");

                // Something added right after Stop, while a worker is still held, is not stopped with the rest.
                Hold(folders / 4);
                Gather();
                Check(await WaitForPage(() => rename.BuildCard?.BusyProgress.Value == 0.25), "The same names can be added again.");
                rename.BuildCard.BusyCancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RenameFiles(tree, new[] { files[1] });
                gate.Set();
                Check(await WaitForPage(() => rename.PreviewIdle && rename.BuildCard == null) && rename.PreviewCount == 1 && !rename.StripText.Contains(Words.Get("Stopped. No items were added.")),
                    "What is added right after Stop comes, and only that.");
                rename.ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(await WaitForPage(() => rename.PreviewIdle && rename.PreviewCount == 0), "Clear list empties it.");

                Hold(folders / 4);
                Gather();
                Check(await WaitForPage(() => rename.BuildCard?.BusyProgress.Value == 0.25), "The same names can be added once more.");
                card = rename.BuildCard;
                var row = ToolActivities.Children.OfType<ToolActivity>().Single(r => r.Page == "rename");
                Point StopAt() => card.BusyCancel.TranslatePoint(new Point(), RootBorder);
                var stopAt = StopAt();
                card.BusyPause.IsChecked = true;
                gate.Set();
                await Task.Delay(200);
                Check(card.Pause.Paused && row.Paused && calls < folders / 2 && rename.PreviewCount == 0 && StopAt() == stopAt && row.Visibility == Visibility.Visible,
                    "Pause holds the workers without moving Stop or publishing partial results, and keeps the task listed.");
                await Capture(image + ".paused.png");
                ShowView("about");
                Check(await WaitForPage(() => row.Visibility == Visibility.Visible), "On another page the footer has the task.");
                Find<ToggleButton>(row, t => true).IsChecked = false;
                Check(await WaitForPage(() => rename.PreviewIdle && rename.PreviewCount == folders * each) &&
                    calls == folders && !ToolActivities.Children.Contains(row), "Resume in the footer completes the list once.");

                // Stopped from another page, a list that was there stays.
                Hold(0);
                RenameFiles(tree, new[] { files[0] });
                Check(await WaitForPage(() => calls > 0 && rename.BuildCard != null), "An addition to a list is one task of its own.");
                card = rename.BuildCard;
                ShowView("about");
                ShowView("rename");
                Check(await WaitForPage(() => rename.BuildCard == card && card.IsVisible), "Returning to Rename shows the same card.");
                ShowView("about");
                row = ToolActivities.Children.OfType<ToolActivity>().Single(r => r.Page == "rename");
                Find<ToggleButton>(row, t => true).IsChecked = true;
                Find<Button>(row, x => Equals(x.Content, Words.Get("Stop"))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                gate.Set();
                Check(await WaitForPage(() => rename.PreviewIdle) && card.Stopping && !ToolActivities.Children.Contains(row) &&
                    rename.PreviewCount == folders * each, "Stop from another page while paused preserves the existing preview.");
                File.AppendAllText(report, "RENAME IMPORT PASSED" + Environment.NewLine);
            }
            finally
            {
                gate.Set();
                rename.BeforeFolderForTest = null;
            }
        }
    }
}
