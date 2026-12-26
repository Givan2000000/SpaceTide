#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Recover;

namespace Spacetide.UI.Views
{
    public partial class RecoverView
    {
        async Task<bool> CheckTwoSources(string folder, RecoverySource first, List<string> report)
        {
            // Both indexes have exactly the same record numbers. Give the second resident file different bytes.
            var scan = Spacetide.Cli.RestoreFixtures.SampleDrive(out var original);
            scan.Files.Root = "Y:";
            int record = Enumerable.Range(0, scan.Files.Count).Single(i => scan.Files.NameOf(i) == "tiny.txt");
            scan.Files.Inline[scan.Files.InlineStart[record]] ^= 1;
            var otherBytes = (byte[])original["tiny.txt"].Clone();
            otherBytes[0] ^= 1;
            string path = scan.Files.PathOf(record, out _);
            var vol = new VolumeInfo { Root = @"Y:\", Letter = 'Y', FileSystem = "NTFS", IsReady = true };
            var second = new RecoverySource(vol, new[] { Path.GetDirectoryName(path) }) { Search = DeletedSearch.From(scan) };
            try
            {
                second.Collect(CancellationToken.None);
                _sources = new[] { first, second };
                _target = ScanSet.Canonical(_sources.SelectMany(s => s.Paths));
                Locations.SetTarget(_target);
                first.ClearChecks();
                first.Restored.Clear();
                second.Bin.Items.Add(new RecycleBinList.Item { Original = path, Present = true });
                second.Bin.Items.Add(new RecycleBinList.Item { Original = @"Y:\Other\not-in-scope.txt", Present = true });
                ShowBin.IsChecked = true;
                Rebuild();
                bool bins = _shown.Count == 3 && Rows().Any(r => r.Source == second && r.BinItem.Original == path)
                    && Rows().All(r => r.BinItem.Original != @"Y:\Other\not-in-scope.txt");
                // a mark is of the item: it outlasts a filter, a new list and a sort, and goes with Clear marks
                Rows().Single(r => r.Source == second).Marked = true;
                Search.Text = "no such name";
                _searchDelay.Stop();
                Rebuild();
                bool binMarks = _shown.Count == 0 && AllMarked().Files == 1 && RestoreBtn.IsEnabled && RowsToRestore().Single().BinItem.Original == path;
                Search.Text = "";
                _searchDelay.Stop();
                Rebuild();
                binMarks &= Rows().Single(r => r.Marked).BinItem.Original == path;
                ClearMarks();
                binMarks &= !Rows().Any(r => r.Marked) && RowsToRestore().Count == 3;
                ShowDeleted.IsChecked = true;
                Search.Text = "tiny.txt";
                _searchDelay.Stop();
                Rebuild();
                var both = Rows();
                var (one, two) = (both[0], both[1]);
                bool sameKeys = one.Source != two.Source && one.Key == two.Key;
                one.Marked = true;
                sameKeys &= one.Source.Marked == 1 && two.Source.Marked == 0 && !two.Marked && RowsToRestore().Single() == one;
                ClearMarks();
                StartCheck(both);
                await _checkTask;
                bool checkedBoth = both.Count == 2 && both.All(r => r.State == RecoverState.Whole && r.Source.HasOutcome(r.Key));
                bool destinations = IsSourceDrive(first.Volume.Root) && IsSourceDrive(second.Volume.Root) && !IsSourceDrive(folder);
                var written = await RestoreRows(both, Path.Combine(folder, "two-drives"), false);
                bool bytes = written.Restored == 2 && both.All(r => File.ReadAllBytes(r.Source.Outcomes[r.Key].Path)
                    .SequenceEqual(r.Source == first ? original["tiny.txt"] : otherBytes));
                bool folders = !second.WholeDrive && second.Candidates.All(i => second.Includes(scan.Files.PathOf(i, out _))) &&
                    !second.Includes(@"Y:\Other\outside.txt") && !second.Includes(second.Paths[0] + @"-sibling\outside.txt");
                _sources = new[] { second };
                UpdateFreeSpaceButton();
                folders &= !LostBtn.IsEnabled;
                _sources = new[] { first, second };
                Search.Text = "";
                _searchDelay.Stop();
                Rebuild();
                report.Add($"Two volumes with identical file IDs: merged bins {bins}, Recycle Bin marks {binMarks}, marks by drive {sameKeys}, folder boundaries {folders}, both checked {checkedBoth}, source drives protected {destinations}, both restored byte for byte {bytes}.");
                return bins && binMarks && sameKeys && folders && checkedBoth && destinations && bytes;
            }
            finally
            {
                if (!_sources.Contains(second)) second.ClearSearch();
            }
        }
    }
}
#endif
