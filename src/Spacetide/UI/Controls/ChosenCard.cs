using System;
using System.Collections.Generic;
using System.Linq;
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
        const double UsualName = 220, LeastName = 130;   // names of many lengths leave the figures where they are

        sealed class Cell
        {
            internal readonly TextBlock Value = new TextBlock(), About = new TextBlock();
            internal double Share, Left, Width;
        }

        readonly Border _tile = new Border { Opacity = 0.18 };
        readonly ItemIcon _sign = new ItemIcon();
        readonly NameText _name = new NameText();
        readonly PathText _under = new PathText { Ink = "Muted" };
        readonly List<Cell> _cells = new List<Cell>();
        FrameworkElement _own;
        string _ink = "Text2";
        int _facts, _shown;      // cells with a figure, and how many of them there is room for
        double _start, _nameWidth, _above, _below;

        public ChosenCard()
        {
            _tile.SetResourceReference(Border.CornerRadiusProperty, "Radius6");
            TextElement.SetFontWeight(_name, FontWeights.SemiBold);
            TextElement.SetFontSize(_under, 11.5);
            foreach (UIElement part in new UIElement[] { _tile, _sign, _name, _under }) Children.Add(part);
        }

#if TESTS
        /// <summary>What it says in the room it has.</summary>
        internal string Text
        {
            get
            {
                UpdateLayout();
                return string.Join("    ", new[] { _name.NameOfItem, _under.Path }.Concat(_cells.Take(_shown).Select(cell => (cell.Value.Text + " " + cell.About.Text).Trim())).Where(text => text.Length > 0));
            }
        }
#endif

        /// <summary>A file or folder of a scan.</summary>
        /// <param name="top">The folder looked at: its share is of that.</param>
        /// <param name="first">What the page knows of it besides, said before the rest.</param>
        internal void ShowItem(FileTree tree, int node, int top, Fact first = null)
        {
            bool set = tree.IsSet && node == tree.Root;
            string path = set ? "" : tree.GetPath(node), name = set ? Words.Label(tree.Target) : Views.ExploreView.ShortName(path), parts = set ? string.Join(", ", tree.Parts) : null;
            var sign = ItemSymbol.For(tree, node, name);
            var (total, free) = node == tree.Root ? tree.WholeCapacity() : tree.Capacity(node);
            if (total > 0)
            {
                Show(sign, name, parts, set, Used(total - free, total));
                return;
            }
            Show(sign, name, parts ?? path.Substring(0, Math.Max(0, path.TrimEnd('\\').Length - name.TrimEnd('\\').Length)), set, first, SizeOf(tree, tree.MetricOf(node)),
                node != top && tree.IsAncestorOrSelf(top, node) ? ShareOf(tree, tree.MetricOf(node), top) : null,
                tree.IsDir(node) ? new Fact(tree.Files[node].ToString("N0"), Words.Get("Files")) : new Fact(Words.Get(FileTypes.ShortName(FileTypes.Of(tree, node))), Words.Get("Kind")),
                tree.Modified[node] > 0 ? new Fact(Words.Age(tree.Modified[node]), Words.Get("Last change")) : null);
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
            total <= 0 ? null : new Fact(string.Format(Words.Get("{0} used of {1}"), Format.Bytes(used), Format.Bytes(total)), used / (double)total);

        /// <summary>A sign of its own in place of the tile, as an app has it: always the same one.</summary>
        internal void ShowOwn(FrameworkElement own, string name, string under, params Fact[] facts)
        {
            Show(ItemSymbol.File(FileCategory.Apps), name, under, facts);
            if (_own == null) Children.Add(_own = own);
            _own.Visibility = _tile.Visibility;
            _tile.Visibility = _sign.Visibility = Visibility.Collapsed;
        }

        /// <summary>Nothing is chosen: how to choose, or what there is.</summary>
        internal void Say(string words, params Fact[] facts) => Show(null, words, null, facts);

        internal void Show(ItemSymbol sign, string name, string under, params Fact[] facts) => Show(sign, name, under, false, facts);

        void Show(ItemSymbol sign, string name, string under, bool several, params Fact[] facts)
        {
            _sign.Symbol = sign;
            _ink = sign?.Ink ?? "Text2";
            _tile.SetResourceReference(Border.BackgroundProperty, _ink);
            _tile.Visibility = _sign.Visibility = sign == null || Settings.Current.ItemMarks == ItemMarks.None ? Visibility.Collapsed : Visibility.Visible;
            if (_own != null) _own.Visibility = Visibility.Collapsed;
            _name.NameOfItem = name ?? "";
            _name.SetResourceReference(TextElement.ForegroundProperty, sign == null ? "Text2" : "Text");
            TextElement.SetFontWeight(_name, sign == null ? FontWeights.Normal : FontWeights.SemiBold);
            _under.Plain = several;
            _under.Path = under ?? "";
            _facts = 0;
            foreach (var fact in facts)
                if (fact != null) Fill(_facts++, fact);
            for (int i = _facts; i < _cells.Count; i++) _cells[i].Value.Visibility = _cells[i].About.Visibility = Visibility.Collapsed;
            string whole = string.IsNullOrEmpty(under) ? name : under.EndsWith("\\", StringComparison.Ordinal) ? under + name : name + "\n" + under;
            ToolTip = sign == null ? null : string.Join("\n", new[] { whole }.Concat(facts.Where(fact => fact != null).Select(fact => fact.About == null ? fact.Value : fact.About + ": " + fact.Value)));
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
            (cell.Value.Text, cell.About.Text, cell.Share) = (fact.Value, fact.About ?? "", fact.Share);
            cell.Value.Visibility = Visibility.Visible;
            cell.About.Visibility = fact.About == null ? Visibility.Collapsed : Visibility.Visible;
        }

        protected override Size MeasureOverride(Size room)
        {
            var open = new Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (UIElement part in Children) part.Measure(open);
            _start = _tile.Visibility == Visibility.Visible || _own?.Visibility == Visibility.Visible ? TileSize + Gap : 0;   // (words alone begin over those of the status line)
            double cells = 0, left = Math.Max(0, room.Width - _start), wanted = Math.Max(_name.DesiredSize.Width, _under.DesiredSize.Width);
            for (int i = 0; i < _facts; i++)
            {
                var cell = _cells[i];
                double text = Math.Max(cell.Value.DesiredSize.Width, cell.About.DesiredSize.Width);
                cells += cell.Width = 2 * Side + Math.Ceiling(Math.Max(cell.Share < 0 ? LeastCell : BarWidth, text));
            }
            _shown = _facts;
            while (_shown > 0 && left - cells - Side < Math.Min(wanted, LeastName)) cells -= _cells[--_shown].Width;
            _nameWidth = Math.Min(left - cells, _shown == 0 ? wanted : Math.Max(Math.Ceiling(wanted) + Side, UsualName));
            var names = new Size(Math.Max(0, _shown == 0 ? _nameWidth : _nameWidth - Side), double.PositiveInfinity);
            _name.Measure(names);
            _under.Measure(names);
            _above = _name.DesiredSize.Height;
            _below = _under.Path.Length > 0 || _shown > 0 ? _under.DesiredSize.Height : 0;
            return new Size(Math.Min(room.Width, _start + _nameWidth + cells), Math.Max(TileSize, _above + _below));
        }

        protected override Size ArrangeOverride(Size final)
        {
            double top = Math.Round((final.Height - _above - _below) / 2), middle = Math.Round((final.Height - TileSize) / 2), at = _start + _nameWidth;
            _tile.Arrange(new Rect(0, middle, TileSize, TileSize));
            _sign.Arrange(new Rect((TileSize - 16) / 2, middle + (TileSize - 16) / 2, _sign.DesiredSize.Width, 16));
            _own?.Arrange(new Rect(0, middle, TileSize, TileSize));
            // (with no folder to name, the name stands in the middle of the tile, whatever the cells have)
            bool one = _under.Path.Length == 0;
            _name.Arrange(new Rect(_start, one ? Math.Round((final.Height - _above) / 2) : top, _name.DesiredSize.Width, _above));
            _under.Arrange(new Rect(_start, top + _above, _under.DesiredSize.Width, _below));
            for (int i = 0; i < _facts; i++)
            {
                var cell = _cells[i];
                cell.Left = Math.Round(at);
                bool shown = i < _shown;
                double x = shown ? cell.Left + Side : -10000;
                cell.Value.Arrange(new Rect(x, top, cell.Value.DesiredSize.Width, _above));
                cell.About.Arrange(new Rect(x, top + _above, cell.About.DesiredSize.Width, _below));
                if (shown) at += cell.Width;
            }
            return final;
        }

        // the lines between the cells, and the bars of the shares
        protected override void OnRender(DrawingContext dc)
        {
            double top = Math.Round((ActualHeight - _above - _below) / 2);
            for (int i = 0; i < _shown; i++)
            {
                var cell = _cells[i];
                dc.DrawRectangle(Theme.Live("Line"), null, new Rect(cell.Left, top + 2, 1, _above + _below - 4));
                if (cell.Share < 0) continue;
                double x = cell.Left + Side, y = Math.Round(top + _above + _below / 2) - 2, width = cell.Width - 2 * Side;
                LayoutMetrics.DrawBox(dc, Theme.Track, new Rect(x, y, width, 5), 2);
                if (cell.Share > 0) LayoutMetrics.DrawBox(dc, Theme.Live(_ink), new Rect(x, y, Math.Max(2, width * Math.Min(1, cell.Share)), 5), 2);
            }
        }
    }
}
