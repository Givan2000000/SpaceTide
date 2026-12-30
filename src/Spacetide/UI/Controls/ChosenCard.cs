using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>A figure of what is chosen: its value over the words for it, or over a bar where it is a share of something.</summary>
    internal sealed class Fact
    {
        internal readonly string Value, About;
        internal readonly double Share = -1;
        internal string Ink;   // of its bar; null for that of what is chosen
        internal double[] Course;   // how it came to that, drawn before it in the color of what it says

        internal Fact(string value, string about) => (Value, About) = (value, about);
        internal Fact(string value, double share) : this(value, null) => Share = share;
    }

    /// <summary>
    /// What is chosen on a page, at the left of the strip under it: its sign on a tile, its name over the folder it is in, then its
    /// figures in cells of their own, the one that says most first and as many as there is room for.  The tip has all of it.
    /// </summary>
    public sealed class ChosenCard : Panel
    {
        const double TileSize = 30, Gap = 10, Side = 14, LeastCell = 58, BarWidth = 112;
        const double CourseWidth = 36, CourseGap = 9;
        const double UsualName = 220, LeastName = 130;   // names of many lengths leave the figures where they are

        sealed class Cell
        {
            internal readonly TextBlock Value = new TextBlock(), About = new TextBlock();
            internal double Share, Left, Width;
            internal string Ink;
            internal double[] Course;
            internal double Before => Course == null ? 0 : CourseWidth + CourseGap;
        }

        readonly Border _tile = new Border { Opacity = 0.18 };
        readonly ItemIcon _sign = new ItemIcon();
        readonly NameText _name = new NameText();
        readonly PathText _under = new PathText { Ink = "Muted" };
        readonly List<Cell> _cells = new List<Cell>();
        readonly KindMix _mix = new KindMix { Visibility = Visibility.Collapsed };
        readonly TextBlock _aside = new TextBlock();
        bool _asideFits;
        bool _folded;            // a sentence that takes both lines: what stands under it is in the tip then
        string _tip;
        FrameworkElement _own;
        string _ink = "Text2";
        Brush _ownInk;   // a color that is not the theme's
        int _facts, _shown;      // cells with a figure, and how many of them there is room for
        double _start, _nameWidth, _mixWidth, _mixAt = -1, _above, _below;

        public ChosenCard()
        {
            _tile.SetResourceReference(Border.CornerRadiusProperty, "Radius6");
            TextElement.SetFontWeight(_name, FontWeights.SemiBold);
            TextElement.SetFontSize(_under, 11.5);
            _aside.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            foreach (UIElement part in new UIElement[] { _tile, _sign, _name, _under, _mix, _aside }) Children.Add(part);
            _mix.Changed += TellAll;
            // (a scan of the history can have been deleted meanwhile)
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible || _again == null) return;
                _trendAt = default;
                _again();
            };
        }

#if TESTS
        /// <summary>What it says in the room it has.</summary>
        internal string Text
        {
            get
            {
                UpdateLayout();
                return string.Join("    ", new[] { _name.NameOfItem, _under.Path }.Concat(_cells.Take(_shown).Select(cell => (cell.Value.Text + " " + cell.About.Text).Trim())).Concat(new[] { _asideFits ? _aside.Text : "" }).Where(text => text.Length > 0));
            }
        }
#endif

        /// <summary>A file or folder of a scan.</summary>
        /// <param name="top">The folder looked at: its share is of that.</param>
        /// <param name="first">What the page knows of it besides, said before the rest.</param>
        /// <param name="colors">The colors the items have on the chart, where the list has them.</param>
        internal void ShowItem(FileTree tree, int node, int top, Fact first = null, Func<int, uint?> colors = null)
        {
            bool set = tree.IsSet && node == tree.Root;
            var grown = node == tree.Root && KindsNamed != null ? TrendOf(tree) : null;
            string path = set ? "" : tree.GetPath(node), name = set ? Words.Label(tree.Target) : Views.ExploreView.ShortName(path), parts = set ? string.Join(", ", tree.Parts) : null;
            var sign = ItemSymbol.In(colors, node, ItemSymbol.For(tree, node, name));
            var (total, free) = node == tree.Root ? tree.WholeCapacity() : tree.Capacity(node);
            if (total > 0)
            {
                Show(sign, name, parts, set, Used(total - free, total), Grown(grown));
                MixUnlessNamed();
                return;
            }
            Show(sign, name, parts ?? path.Substring(0, Math.Max(0, path.TrimEnd('\\').Length - name.TrimEnd('\\').Length)), set, first, SizeOf(tree, tree.MetricOf(node)),
                node != top && tree.IsAncestorOrSelf(top, node) ? ShareOf(tree, tree.MetricOf(node), top) : null,
                tree.IsDir(node) ? new Fact(tree.Files[node].ToString("N0"), Words.Get("Files")) : new Fact(Words.Get(FileTypes.ShortName(FileTypes.Of(tree, node))), Words.Get("Kind")),
                tree.Modified[node] > 0 ? new Fact(Words.Alone(Words.Age(tree.Modified[node])), Words.Get("Last change")) : null, Grown(grown));
            MixUnlessNamed();

            void MixUnlessNamed()
            {
                bool whole = node == tree.Root && KindsNamed != null;
                _named = whole && KindsNamed();
                if (whole) _again = () => ShowItem(tree, node, top, first, colors);
                if (!_named || grown == null && !_reading) Mix(tree, new[] { node });
            }
        }

        // ---- a whole scan: how it came to its size

        /// <summary>
        /// Set by the pages that say it: whether the kinds of files are named there already, in the key of a chart or in the list.  Then
        /// they are not repeated here where the earlier scans have something to tell.
        /// </summary>
        internal Func<bool> KindsNamed;
        bool _named, _reading;
        Action _again;           // shows the same scan once more; null while something else is shown
        WeakReference<FileTree> _trendOf;
        (DateTime, int) _trendAt;
        Snapshots.Trend _trend;

        /// <summary>The kinds are named on the page now, or no longer.</summary>
        internal void NamingChanged()
        {
            if (_again != null && KindsNamed() != _named) _again();
        }

        Snapshots.Trend TrendOf(FileTree tree)
        {
            if (tree.LiveSession != null) return null;
            bool same = _trendOf != null && _trendOf.TryGetTarget(out var known) && known == tree;
            if (same && _trendAt == (tree.ScannedAt, tree.Version)) return _trend;
            if (!same) _trend = null;   // (else the last one stays until it is read again)
            (_trendOf, _trendAt) = (new WeakReference<FileTree>(tree), (tree.ScannedAt, tree.Version));
            _ = Read(tree, _trendAt);
            return _trend;
        }

        async Task Read(FileTree tree, (DateTime, int) at)
        {
            _reading = true;
            Snapshots.Trend trend = null;
            try { trend = await Task.Run(() => Snapshots.TrendOf(tree, 30, CancellationToken.None)); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { }   // (then nothing is said of it)
            if (_trendAt != at) return;
            (_trend, _reading) = (trend, false);
            _again?.Invoke();
        }

        static Fact Grown(Snapshots.Trend trend)
        {
            if (trend == null) return null;
            string full = trend.Change > 0 ? Views.GrowthView.FullIn(trend.WeeksLeft) : null;
            return new Fact(string.Format(Words.Get("{0} in {1} days"), Format.SignedBytes(trend.Change), trend.Days.ToString("N0")),
                full == null ? Words.Alone(string.Format(Words.Get("since the scan of {0}"), Format.MonthDay(trend.From))) : Words.Alone(full))
            {
                Course = trend.Sizes.Select(size => (double)size).ToArray(), Ink = full == null || trend.WeeksLeft > 26 ? null : "Warning",
            };
        }

        void Mix(FileTree tree, IReadOnlyList<int> nodes)
        {
            _mix.Show(tree, nodes);
            TellAll();
            InvalidateMeasure();
        }

        void TellAll() => ToolTip = _tip == null ? null : _mix.Any && _mix.Whole.Length > 0 ? _tip + "\n\n" + _mix.Whole : _tip;

        internal void ShowMatches(FileTree tree, Views.SearchView.Found found, int top)
        {
            string scope = top == tree.Root && tree.IsSet ? Words.Label(tree.Target) : tree.GetPath(top);
            Show(ItemSymbol.Sign("IcSearch", "Text"), Words.Get("Search results"), scope,
                ShareOf(tree, found.Bytes, top),
                found.Folders == 0 && found.Files > 0 ? new Fact(Format.Bytes(found.Bytes / found.Files), Words.Get("Average")) : null,
                found.Largest >= 0 ? new Fact(Format.Bytes(tree.MetricOf(found.Largest)), Words.Get("Largest")) : null);
            _mix.Show(found.Kinds);
            TellAll();
        }

        internal void ShowSeveral(FileTree tree, IEnumerable<int> nodes, int count, long bytes, int top) =>
            Show(ItemSymbol.Sign("IcFiles", "Text"), string.Format(Words.Get("{0} selected"), count.ToString("N0")),
                string.Join(", ", nodes.Take(3).Select(tree.GetName)) + (count > 3 ? ", …" : ""), true, SizeOf(tree, bytes), ShareOf(tree, bytes, top));

        static Fact SizeOf(FileTree tree, long bytes) => new Fact(Format.Bytes(bytes), Words.Get(tree.Metric == SizeMetric.Logical ? "Size" : "On disk"));

        static Fact ShareOf(FileTree tree, long bytes, int top)
        {
            double share = bytes / (double)Math.Max(1, tree.MetricOf(top));
            string of = top == tree.Root && tree.IsSet ? Words.Get("all locations") : Views.ExploreView.ShortName(tree.GetPath(top));
            return new Fact(string.Format(Words.Get("{0} of {1}"), Format.Percent(share), of), share);
        }

        /// <summary>How full a drive is, or several.</summary>
        internal static Fact Used(long used, long total) =>
            total <= 0 ? null : new Fact(string.Format(Words.Get("{0} used of {1}"), Format.Bytes(used), Format.Bytes(total)), used / (double)total) { Ink = VolumeInfo.IsFull(used / (double)total) ? "Warning" : null };

        /// <summary>A sign of its own in place of the tile, as an app has it: always the same one.</summary>
        internal void ShowOwn(FrameworkElement own, string name, string under, params Fact[] facts)
        {
            Show(ItemSymbol.File(FileCategory.Apps), name, under, facts);
            if (_own == null) Children.Add(_own = own);
            _own.Visibility = _tile.Visibility;
            _tile.Visibility = _sign.Visibility = Visibility.Collapsed;
        }

        /// <summary>Nothing is chosen: the place the page is of, and at the right end how to choose where there is room for it.</summary>
        internal void ShowPlace(FileTree tree, int folder, string how = null)
        {
            ShowItem(tree, folder, folder);
            _aside.Text = how ?? "";
            if (_again != null) _again = () => ShowPlace(tree, folder, how);
        }

        /// <summary>Nothing is chosen: how to choose, or what there is.</summary>
        internal void Say(string words, params Fact[] facts) => Show(null, words, null, facts);

        internal void Show(ItemSymbol sign, string name, string under, params Fact[] facts) => Show(sign, name, under, false, facts);

        void Show(ItemSymbol sign, string name, string under, bool several, params Fact[] facts)
        {
            _sign.Symbol = sign;
            _ownInk = sign?.Color != null ? sign.Fill : null;
            _ink = sign?.Ink ?? "Text2";
            if (_ownInk != null) _tile.Background = _ownInk;
            else _tile.SetResourceReference(Border.BackgroundProperty, _ink);
            _again = null;
            _named = false;
            _tile.Visibility = _sign.Visibility = sign == null || Settings.Current.ItemMarks == ItemMarks.None ? Visibility.Collapsed : Visibility.Visible;
            if (_own != null) _own.Visibility = Visibility.Collapsed;
            _name.Sentence = sign == null;
            _name.NameOfItem = name ?? "";
            _name.SetResourceReference(TextElement.ForegroundProperty, sign == null ? "Text2" : "Text");
            TextElement.SetFontWeight(_name, sign == null ? FontWeights.Normal : FontWeights.SemiBold);
            _under.Plain = several;
            _under.Path = under ?? "";
            _aside.Text = "";
            _facts = 0;
            foreach (var fact in facts)
                if (fact != null) Fill(_facts++, fact);
            for (int i = _facts; i < _cells.Count; i++) _cells[i].Value.Visibility = _cells[i].About.Visibility = Visibility.Collapsed;
            string whole = string.IsNullOrEmpty(under) ? name : under.EndsWith("\\", StringComparison.Ordinal) ? under + name : name + "\n" + under;
            _mix.Clear();
            ToolTip = _tip = string.Join("\n", new[] { whole }.Concat(facts.Where(fact => fact != null).Select(fact => fact.About == null ? fact.Value : fact.About + ": " + fact.Value)));
            InvalidateMeasure();
            InvalidateVisual();
        }

        void Fill(int at, Fact fact)
        {
            if (at == _cells.Count)
            {
                var made = new Cell();
                made.About.Style = (Style)FindResource("Caption");
                Children.Add(made.Value);
                Children.Add(made.About);
                _cells.Add(made);
            }
            var cell = _cells[at];
            (cell.Value.Text, cell.About.Text, cell.Share, cell.Ink, cell.Course) = (fact.Value, fact.About ?? "", fact.Share, fact.Ink, fact.Course);
            if (fact.Course != null && fact.Ink != null) cell.About.SetResourceReference(TextBlock.ForegroundProperty, fact.Ink);
            else cell.About.ClearValue(TextBlock.ForegroundProperty);
            cell.Value.Visibility = Visibility.Visible;
            cell.About.Visibility = fact.About == null ? Visibility.Collapsed : Visibility.Visible;
        }

        protected override Size MeasureOverride(Size room)
        {
            var open = new Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (UIElement part in Children) part.Measure(open);
            double line = _name.DesiredSize.Height;
            _start = _tile.Visibility == Visibility.Visible || _own?.Visibility == Visibility.Visible ? TileSize + Gap : 0;   // (words alone begin over those of the status line)
            double cells = 0, left = Math.Max(0, room.Width - _start), wanted = Math.Max(_name.DesiredSize.Width, _under.DesiredSize.Width);
            for (int i = 0; i < _facts; i++)
            {
                var cell = _cells[i];
                double text = Math.Max(cell.Value.DesiredSize.Width, cell.About.DesiredSize.Width);
                cells += cell.Width = 2 * Side + cell.Before + Math.Ceiling(Math.Max(cell.Share < 0 ? LeastCell : BarWidth, text));
            }
            _shown = _facts;
            while (_shown > 0 && left - cells - Side < Math.Min(wanted, LeastName)) cells -= _cells[--_shown].Width;
            _mixWidth = _mix.Any && _shown == _facts && _facts > 0 ? Math.Min(KindMix.Most, left - cells - 2 * Side - Math.Max(Math.Min(Math.Ceiling(wanted), 2 * UsualName), UsualName)) : 0;
            double aside = _aside.Text.Length > 0 ? _aside.DesiredSize.Width + 2 * Side : 0, name = Math.Max(Math.Ceiling(wanted) + Side, UsualName);
            if (aside > 0 && _mixWidth >= KindMix.Least) _mixWidth = Math.Min(_mixWidth, Math.Max(KindMix.Least, left - cells - 2 * Side - name - aside));
            if (_mixWidth < KindMix.Least) _mixWidth = 0;
            else
            {
                cells += _mixWidth + 2 * Side;
                TextElement.SetFontSize(_mix, _cells[0].Value.FontSize);
                _mix.Measure(new Size(_mixWidth, double.PositiveInfinity));
            }
            _nameWidth = Math.Min(left - cells, _shown == 0 ? wanted : name);
            _asideFits = aside > 0 && _start + _nameWidth + cells + aside <= room.Width;
            var names = new Size(Math.Max(0, _shown == 0 ? _nameWidth : _nameWidth - Side), double.PositiveInfinity);
            _name.Measure(names);
            _under.Measure(names);
            _above = _name.DesiredSize.Height;
            _folded = _name.Sentence && _above > 1.5 * line;
            _below = !_folded && (_under.Path.Length > 0 || _shown > 0) ? _under.DesiredSize.Height : 0;
            if (_name.Sentence) ToolTip = _folded || _shown < _facts ? _tip : null;   // (else all of it is read already)
            return new Size(Math.Min(room.Width, _start + _nameWidth + cells + (_asideFits ? aside : 0)), Math.Max(TileSize, _above + _below));
        }

        protected override Size ArrangeOverride(Size final)
        {
            double top = Math.Round((final.Height - _above - _below) / 2), middle = Math.Round((final.Height - TileSize) / 2), at = _start + _nameWidth;
            _tile.Arrange(new Rect(0, middle, TileSize, TileSize));
            _sign.Arrange(new Rect((TileSize - 16) / 2, middle + (TileSize - 16) / 2, _sign.DesiredSize.Width, 16));
            _own?.Arrange(new Rect(0, middle, TileSize, TileSize));
            // (with no folder to name, the name stands in the middle of the tile, whatever the cells have)
            bool one = _folded || _under.Path.Length == 0;
            _name.Arrange(new Rect(_start, one ? Math.Round((final.Height - _above) / 2) : top, _name.DesiredSize.Width, _above));
            _under.Arrange(new Rect(_folded ? -10000 : _start, top + _above, _under.DesiredSize.Width, _below));
            for (int i = 0; i < _facts; i++)
            {
                var cell = _cells[i];
                cell.Left = Math.Round(at);
                bool shown = i < _shown;
                double x = shown ? cell.Left + Side + cell.Before : -10000;
                cell.Value.Arrange(new Rect(x, top, cell.Value.DesiredSize.Width, _above));
                cell.About.Arrange(new Rect(x, top + _above, cell.About.DesiredSize.Width, _below));
                if (shown) at += cell.Width;
            }
            _mixAt = _mixWidth > 0 ? Math.Round(at) : -1;
            _aside.Arrange(new Rect(_asideFits ? final.Width - _aside.DesiredSize.Width : -10000, Math.Round((final.Height - _aside.DesiredSize.Height) / 2), _aside.DesiredSize.Width, _aside.DesiredSize.Height));
            _mix.Arrange(new Rect(_mixWidth > 0 ? _mixAt + Side : -10000, top, _mixWidth, _above + _below));
            return final;
        }

        // the lines between the cells, and the bars of the shares
        protected override void OnRender(DrawingContext dc)
        {
            double top = Math.Round((ActualHeight - _above - _below) / 2);
            if (_mixAt >= 0) dc.DrawRectangle(Theme.Live("Line"), null, new Rect(_mixAt, top + 2, 1, _above + _below - 4));
            for (int i = 0; i < _shown; i++)
            {
                var cell = _cells[i];
                dc.DrawRectangle(Theme.Live("Line"), null, new Rect(cell.Left, top + 2, 1, _above + _below - 4));
                if (cell.Course is { Length: > 1 } course)
                {
                    var box = new Rect(cell.Left + Side, Math.Round((ActualHeight - 20) / 2), CourseWidth, 20);
                    var color = Theme.Live(course[course.Length - 1] > course[0] ? "DangerText" : course[course.Length - 1] < course[0] ? "Success" : "Text2");
                    if (Reading.FromRight) dc.PushTransform(new ScaleTransform(-1, 1, box.X + box.Width / 2, 0));   // (time goes from left to right in every language)
                    FigurePicture.DrawCourse(dc, box, course, new Pen(color, 1.5) { LineJoin = PenLineJoin.Round });
                    if (Reading.FromRight) dc.Pop();
                }
                if (cell.Share < 0) continue;
                double x = cell.Left + Side, y = Math.Round(top + _above + _below / 2) - 2, width = cell.Width - 2 * Side;
                LayoutMetrics.DrawBox(dc, Theme.Track, new Rect(x, y, width, 5), 2);
                if (cell.Share > 0) LayoutMetrics.DrawBox(dc, cell.Ink == null && _ownInk != null ? _ownInk : Theme.Live(cell.Ink ?? _ink), new Rect(x, y, Math.Max(2, width * Math.Min(1, cell.Share)), 5), 2);
            }
        }
    }
}
