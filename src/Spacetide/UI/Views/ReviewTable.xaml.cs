using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The items a question asks about, as the app's lists show items: the name with its mark, its size and last change or what it
    /// becomes (a new name, where it moves), and where it is.  Delete, Copy / Move and Rename ask with it alike, and an undo
    /// says with it what did not go back.  Rows are made only as they come into view, so a question about a hundred thousand
    /// items opens as fast as one about three.
    /// </summary>
    public partial class ReviewTable : UserControl
    {
        public sealed class Row : FixedRow, IPickedItem
        {
            readonly FileCategory _kind;
            readonly ItemSymbol _icon;
            /// <summary>The place of its color among those of the boxes in a map, where the page it comes from has one.</summary>
            internal int Box = -1;
            /// <summary>Its sign, where it is neither a file nor a folder.</summary>
            internal ItemSymbol Sign;
            internal int Place;
            internal long Largest;

            /// <param name="detail">Its new name or where it moves; or why it stays as it is.</param>
            /// <param name="stays">The item stays as it is: the detail says why, in grey.</param>
            /// <param name="why">What needs a second look, on a line of its own under the name.</param>
            /// <param name="name">What it is called, where that is not the name of its folder: all of the path is shown then.</param>
            internal Row(string path, bool folder, string detail, bool stays = false, long bytes = -1, long modified = 0, string why = null, string name = null)
            {
                Path = path;
                IsFolder = folder;
                Detail = detail;
                Bytes = bytes;
                Modified = modified;
                Why = why;
                DetailInk = stays ? "Muted" : why != null ? "Warning" : "Text";
                string trimmed = path.Length > 3 ? path.TrimEnd('\\') : path;
                int cut = trimmed.LastIndexOf('\\');
                Name = cut < 0 || cut == trimmed.Length - 1 ? trimmed : trimmed.Substring(cut + 1);
                Location = cut < 0 || cut == trimmed.Length - 1 ? "" : trimmed.Substring(0, cut == 2 ? 3 : cut);
                if (name != null) (Name, Location) = (name, trimmed);
                _kind = QueueRow.KindOf(this, out _icon);
            }

            internal Row(IPickedItem item) : this(item.Path, item.IsFolder, null, bytes: item.Bytes, modified: item.Modified) { }

            public string Path { get; }
            public string Name { get; }
            public override string ToString() => Name;
            public string Location { get; internal set; }
            public string Detail { get; }
            public string DetailInk { get; internal set; }
            public string Why { get; }
            public string Ink { get; internal set; } = "Text2";
            public bool IsFolder { get; }
            public long Bytes { get; }
            public long FileCount { get; internal set; } = -1;
            public long Modified { get; }
            public string Contents => null;
            public string Size => Bytes < 0 ? "" : Format.Bytes(Bytes);
            public string Files => FileCount < 0 ? "" : FileCount.ToString("N0");
            public string Changed => Modified > 0 ? Settings.Current.LastChange(Modified) : "";
            public ItemSymbol Icon => Sign ?? (Box >= 0 ? ItemSymbol.InBoxColor(Box) : _icon);
            public double BarShare => QueueRow.Share(Bytes, Largest);
            public Brush BarInk => !ShareBars.BehindRows ? null : Box >= 0 ? ShareBars.Box(Box, Modified) : ShareBars.Row(0, _kind, Modified);
        }

        /// <summary>What a question lists: the rows, and what the detail column is called (in the reader's language).</summary>
        public sealed class Items
        {
            readonly Func<int, Row> _row;

            /// <param name="detailIsSize">The items are told by their sizes: there is no detail beside them.</param>
            internal Items(int count, Func<int, Row> row, string detailTitle, bool detailIsSize)
            {
                Count = count;
                _row = row;
                DetailTitle = detailIsSize ? null : detailTitle;
                Largest = detailIsSize ? 0 : -1;
            }

            internal int Count { get; }
            internal string DetailTitle { get; }
            /// <summary>The size a full bar stands for.  Below zero there are no sizes to show.</summary>
            internal long Largest { get; set; }
            /// <summary>The question in one line of bold words, over the rest; what to mind, under the rows; what there is to say
            /// beside the answers.</summary>
            internal string Summary, Warning, Aside;
            /// <summary>Over the places of the rows, where those are no folders.</summary>
            internal string PlaceTitle;
            /// <summary>Each row stands for this many files, instead of the day it last changed.</summary>
            internal bool Counted;
            /// <summary>The sizes are what they take on the drive.</summary>
            internal bool OnDisk;
            /// <summary>How long it took to work out.</summary>
            internal TimeSpan? Took;
            /// <summary>Rows that can be shown by themselves: they stand together.</summary>
            internal readonly List<(string Title, int Start, int Count)> Parts = new List<(string, int, int)>();

            internal LazyRows<Row> Rows(int start, int count) => new LazyRows<Row>(count, i =>
            {
                var row = _row(start + i);
                (row.Place, row.Largest) = (i, Largest);
                return row;
            }, row => row.Place);
        }

        internal ReviewTable(Items items)
        {
            InitializeComponent();
            bool sizes = items.Largest >= 0, detail = items.DetailTitle != null;
            var columns = ((GridView)List.View).Columns;
            var widths = new GridColumns(List, sizes ? detail ? "review-moves" : "review-sizes" : "review-changes").Add(NameColumn, "name", min: 120);
            var (second, unused) = items.Counted ? (FilesColumn, ChangedColumn) : (ChangedColumn, FilesColumn);
            columns.Remove(unused);
            if (sizes) widths.Add(SizeColumn, "size", min: 76, longest: GridColumns.LongSize).Add(second, items.Counted ? "files" : "changed", min: items.Counted ? 66 : 90);
            else { columns.Remove(SizeColumn); columns.Remove(second); }
            // (what it becomes is what the question is about: it gets the room it needs before the place does)
            if (detail) widths.Add(DetailColumn, "detail", min: 90, max: 330, texts: Details);
            else columns.Remove(DetailColumn);
            DetailColumn.Header = items.DetailTitle;
            if (items.PlaceTitle != null) FolderColumn.Header = items.PlaceTitle;
            if (items.OnDisk) SizeColumn.Header = Words.Get("On disk");
            // the place takes the room the others leave, then the name gives up room: nothing scrolls sideways
            widths.Add(FolderColumn, "location", min: 90).Fill(FolderColumn, NameColumn).BarsTo(SizeColumn);

            Spent.Show(items.Took);
            Parts.Visibility = items.Parts.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            Head.Visibility = items.Parts.Count > 1 || items.Took != null ? Visibility.Visible : Visibility.Collapsed;
            IEnumerable<string> Details()
            {
                for (int i = 0; List.ItemsSource is LazyRows<Row> rows && i < rows.Count; i++) yield return rows[i].Detail;
            }
            void Show(int start, int count)
            {
                LazyRows.ScrollBy(List, count);
                List.ItemsSource = items.Rows(start, count);
                widths.ContentChanged();
                GridColumns.ScrollOf(List)?.ScrollToTop();
            }
            if (items.Parts.Count < 2) { Show(0, items.Count); return; }
            foreach (var (title, start, count) in items.Parts)
            {
                var tab = new RadioButton { Content = title + "  " + count.ToString("N0"), Style = V.StyleOf("Segment"), Padding = V.Space(left: 12, right: 12, top: 4, bottom: 5) };
                tab.Checked += (s, e) => Show(start, count);
                Tabs.Children.Add(tab);
            }
            ((RadioButton)Tabs.Children[0]).IsChecked = true;
        }
    }
}
