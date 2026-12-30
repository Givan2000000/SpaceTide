using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>What a clean-up freed: each item with its share, the drive before and after, and what stayed because it is in use.</summary>
    internal partial class CleanupOutcome : UserControl
    {
        internal sealed class Line : FixedRow
        {
            readonly CleanRow _row;
            internal readonly long Freed;
            internal readonly int InUse;
            internal long Most;
            /// <summary>Entries of the registry that went.</summary>
            internal int Entries;

            /// <param name="why">What there is to say about it, on a line of its own: why it is still there.</param>
            internal Line(CleanRow row, long freed, int inUse, string why = null)
            {
                (_row, Freed, InUse, Why) = (row, freed, inUse, why);
                Icon = row.IconAs(true);
            }

            public string Name => _row.Name;
            public override string ToString() => Name;
            public string Path => _row.Path;
            public string Size => !_row.Keys ? Format.Bytes(Freed) : Entries == 0 ? "" : ToolList.Count(Entries, "entry", "entries");
            public string Kept => InUse == 0 ? "" : InUse.ToString("N0");
            public ItemSymbol Icon { get; }
            public string Why { get; }
            public string Ink => "Text2";
            public double BarShare => QueueRow.Share(Freed, Most);
            public Brush BarInk => _row.BarAs(true);
        }

        internal sealed class Result
        {
            internal readonly List<Line> Lines = new List<Line>();
            internal TimeSpan Took;
            internal bool Stopped;
            /// <summary>The drive most of it was on, and what it had free before.</summary>
            internal string Drive;
            internal long FreeBefore;
            /// <summary>More to say than how many files were in use.</summary>
            internal string More;
            /// <summary>Entries of the registry that went, and the backup of them.</summary>
            internal int Entries;
            internal string Backup;
            internal bool ChartsAreOld;
            internal long Freed => Lines.Sum(line => line.Freed);
            internal int InUse => Lines.Sum(line => line.InUse);
        }

        readonly HeaderSort _sort;
        readonly GridColumns _widths;
        Result _result;

        internal event Action Closed, RefreshWanted;

        public CleanupOutcome()
        {
            InitializeComponent();
            _sort = new HeaderSort(Rows, (key, down) => Order()).Column(NameColumn, "name", false).Column(FreedColumn, "size", true).Column(InUseColumn, "use", true);
            _sort.Set("size", true);
            _widths = new GridColumns(Rows, "clean.done").Add(NameColumn, "name", min: 110)
                .Add(FreedColumn, "size", min: 76, max: 130, texts: () => Rows.Items.Cast<Line>().Take(150).Select(line => line.Size), semiBold: true)
                .Add(InUseColumn, "use", min: 90, max: 160).Fill(NameColumn).BarsTo(FreedColumn);
            PathCopy.Attach<Line>(Rows, line => line.Path);
            SizeChanged += (s, e) => Fit();
            Rest.SizeChanged += (s, e) => Fit();
        }

        // The list is as high as its rows, and as the rest leaves it.
        void Fit() => Rows.MaxHeight = Math.Max(90, ActualHeight - Head.ActualHeight - Rest.ActualHeight - Rest.Margin.Top - Rest.Margin.Bottom);

        void Order()
        {
            var sorted = _result.Lines.ToList();
            sorted.Sort((a, b) =>
            {
                int compared = _sort.Key == "name" ? Core.Organize.Organizer.LogicalComparer.Instance.Compare(a.Name, b.Name) :
                    _sort.Key == "use" ? a.InUse.CompareTo(b.InUse) : a.Freed.CompareTo(b.Freed);
                return _sort.Descending ? -compared : compared;
            });
            Rows.ItemsSource = sorted;
        }

        internal void Show(Result result, DriveRoom drives)
        {
            _result = result;
            long freed = result.Freed;
            Heading.Text = freed == 0 && result.Entries > 0 && !result.Stopped ? ToolList.Say(result.Entries, "Removed 1 registry entry", "Removed {0} registry entries") :
                string.Format(Words.Get(result.Stopped ? "Stopped - {0} freed so far" : "Freed {0}"), Format.Bytes(freed));
            Spent.Show(result.Took);
            From.Text = Words.Alone(string.Format(Words.Get(result.Lines.Count == 1 ? "from {0} item" : "from {0} items"), result.Lines.Count.ToString("N0")));
            long most = result.Lines.Count == 0 ? 0 : result.Lines.Max(line => line.Freed);
            foreach (var line in result.Lines) line.Most = most;
            Order();
            _widths.ContentChanged();
            ShowDrive(drives);
            string says = freed == 0 && result.InUse == 0 && result.More == null && result.Entries == 0 ? Words.Get("Nothing could be removed.") :
                result.InUse > 0 ? ToolList.Say(result.InUse, "1 file was in use and was skipped.", "{0} files were in use and were skipped.") : null;
            Says.Text = says == null ? result.More : result.More == null ? says : says + "\n" + result.More;
            Saved.Visibility = result.Backup != null ? Visibility.Visible : Visibility.Collapsed;
            Notice.Visibility = Says.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Charts.Visibility = result.ChartsAreOld ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>The drive before and after: it answers a moment after the run.</summary>
        internal void ShowDrive(DriveRoom drives)
        {
            var drive = _result.Drive == null || _result.FreeBefore <= 0 || _result.Freed == 0 && _result.Entries > 0 ? null : drives.Of(_result.Drive);
            Drive.Visibility = drive != null ? Visibility.Visible : Visibility.Collapsed;
            if (drive == null) return;
            DriveName.Text = LocationButton.DriveName(drive.Root);
            DriveSays.Text = string.Format(Words.Get("{0} free, was {1}"), Format.Bytes(drive.FreeBytes), Format.Bytes(_result.FreeBefore));
            double won = Math.Max(0, drive.FreeBytes - _result.FreeBefore);
            Used.Width = new GridLength(Math.Max(0, drive.TotalBytes - drive.FreeBytes), GridUnitType.Star);
            Won.Width = new GridLength(won, GridUnitType.Star);
            Won.MinWidth = won > 0 ? 3 : 0;
            Free.Width = new GridLength(Math.Max(0, drive.FreeBytes - won), GridUnitType.Star);
        }

        void Close_Click(object sender, RoutedEventArgs e) => Closed?.Invoke();

        void Saved_Click(object sender, RoutedEventArgs e) => Actions.ShowInExplorer(_result.Backup);

        void Refresh_Click(object sender, RoutedEventArgs e) => RefreshWanted?.Invoke();
    }
}
