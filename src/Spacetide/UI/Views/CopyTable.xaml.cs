using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>A copy that is to go, or went: which one of its set stays for it, and what became of it.</summary>
    public sealed class GoingCopy
    {
        internal readonly DuplicateGroup Group;
        internal readonly DupFile Copy, Keeper;
        /// <summary>What it gives back on its drive.</summary>
        internal readonly long Bytes;
        /// <summary>What was done with it, in the reader's language; null while it is still to go.</summary>
        internal string Done;
        internal bool Recycled;
        /// <summary>Why nothing was done with it.</summary>
        internal string Problem;
        internal long Most;

        internal GoingCopy(DuplicateGroup group, DupFile copy, DupFile keeper, long bytes) => (Group, Copy, Keeper, Bytes) = (group, copy, keeper, bytes);

        FileCategory Kind => FileTypes.OfPath(Copy.Path);
        public ItemSymbol Icon => ItemSymbol.File(Kind);
        public string Path => Copy.Path;
        public string Size => Format.Bytes(Bytes);
        public string Changed => Settings.Current.LastChange(Copy.Modified);
        public string Stays => Keeper.Path;
        public string Result => Problem != null ? Words.Sentence(Problem) : Done == null ? "" : "✓ " + Done;
        public string ResultInk => Problem == null ? "Success" : "Warning";
        public double BarShare => QueueRow.Share(Bytes, Most);
        public double BarWithin => 0;
        public Brush BarInk => ShareBars.Row(0, Kind, Copy.Modified);
        public override string ToString() => string.IsNullOrEmpty(Result) ? Path : Path + ", " + Result;
    }

    /// <summary>The copies a question is about, or that a run dealt with, each with the one that stays: in the questions of the Duplicates page and in what it shows after.</summary>
    public partial class CopyTable : UserControl
    {
        readonly HeaderSort _sort;
        readonly List<GoingCopy> _copies;
        readonly LastAsked _matching = new LastAsked();
        GoingCopy[] _sorted;
        SearchBox _filter;
        internal event Action Filtered;

        /// <summary>In a question, its names stand under the words over it.</summary>
        public System.Windows.Thickness Edge { get; }

        /// <param name="results">What became of each copy, in place of when it was last changed.</param>
        internal CopyTable(IEnumerable<GoingCopy> copies, bool results)
        {
            Edge = V.Space(left: results ? 0 : 10);
            InitializeComponent();
            var columns = ((GridView)List.View).Columns;
            columns.Remove(results ? ChangedColumn : ResultColumn);
            if (results) CopyColumn.Header = Words.Get("Extra copy");
            _copies = copies.ToList();
            bool problems = _copies.Any(c => c.Problem != null);
            if (problems) (ResultColumn.Width, StaysColumn.Width) = (230, 210);   // room for the reasons
            _ = new GridColumns(List, problems ? "copies-skipped" : results ? "copies-done" : "copies-going").Add(CopyColumn, "copy", min: 180).Add(SizeColumn, "size", min: 78, longest: GridColumns.LongSize)
                .Add(results ? ResultColumn : ChangedColumn, "about", min: 120).Add(StaysColumn, "stays", min: 120, max: 1200).Fill(CopyColumn, StaysColumn, ResultColumn).BarsTo(SizeColumn);
            _sort = new HeaderSort(List, (key, descending) => Show()).Column(CopyColumn, "copy", false).Column(SizeColumn, "size", true)
                .Column(ChangedColumn, "changed", true).Column(ResultColumn, "result", true).Column(StaysColumn, "stays", false);
            _sort.Set(problems ? "result" : "size", true);
            long most = _copies.Count == 0 ? 0 : _copies.Max(c => c.Bytes);
            foreach (var copy in _copies) copy.Most = most;
            Show();
        }

        void Show()
        {
            int sign = _sort.Descending ? -1 : 1;
            Comparison<GoingCopy> by = _sort.Key switch
            {
                "copy" => (a, b) => string.Compare(a.Path, b.Path, StringComparison.CurrentCultureIgnoreCase),
                "stays" => (a, b) => string.Compare(a.Stays, b.Stays, StringComparison.CurrentCultureIgnoreCase),
                "changed" => (a, b) => a.Copy.Modified.CompareTo(b.Copy.Modified),
                "result" => (a, b) => (a.Problem != null).CompareTo(b.Problem != null),   // (what went wrong first)
                _ => (a, b) => a.Bytes.CompareTo(b.Bytes),
            };
            var order = ParallelSort.Positions(_copies.Count);
            ParallelSort.Sort(order, (a, b) => by(_copies[a], _copies[b]) is int c && c != 0 ? sign * c : _copies[b].Bytes.CompareTo(_copies[a].Bytes) is int s && s != 0 ? s : a.CompareTo(b));
            _sorted = Array.ConvertAll(order, i => _copies[i]);
            ApplyFilter();
        }

        internal void UseFilter(SearchBox box)
        {
            _filter = box;
            box.LeadsTo(List, () => _matching.Working);
            box.FilterChanged += (s, e) => ApplyFilter();
        }

        void ApplyFilter()
        {
            var rows = _sorted;
            if (string.IsNullOrWhiteSpace(_filter?.Text))
            {
                _matching.Drop();
                List.ItemsSource = rows;
                Filtered?.Invoke();
                return;
            }
            var query = _filter.ReadQuery();
            _matching.Ask(rows.Length, stop => NameSearch.Matching(query, rows.Length, (i, regex) =>
            {
                var file = rows[i];
                var row = new NameSearch.Row { Text = file.Path, Size = file.Bytes, Modified = file.Copy.Modified };
                if (NameSearch.Matches(row, query, regex)) return true;
                row.Text = file.Stays;
                return NameSearch.Matches(row, query, regex);
            }, stop), matches =>
            {
                List.ItemsSource = Array.ConvertAll(matches, i => rows[i]);
                Filtered?.Invoke();
            });
        }

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(List, e)?.Content is GoingCopy copy) Actions.ShowInExplorer(copy.Done == null ? copy.Path : copy.Stays);
        }
    }
}
