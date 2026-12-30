using System;
using System.Globalization;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Xps;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>A list on paper: what it is of on top of each page, then its lines.  Each page is made when the printer wants it.</summary>
    internal sealed class ListPaper : DocumentPaginator
    {
        const double Edge = 48, Line = 17, Head = 60, Letters = 11.5;
        static readonly Typeface Plain = new Typeface("Segoe UI"), Strong = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        readonly string _title, _place, _note;
        readonly string[] _heads;
        readonly Func<int, string[]> _line;
        readonly int _count;
        readonly double[] _widths;      // of the columns after the name, which has the rest
        int _first;

        internal ListPaper(string title, string place, string note, string[] heads, int count, Func<int, string[]> line, Size page)
        {
            (_title, _place, _note, _heads, _count, _line, PageSize) = (title, place, note, heads, count, line, page);
            // (as wide as they need, by some of the lines from all over the list)
            var some = Enumerable.Range(0, Math.Min(count, 300)).Select(i => line((int)((long)i * count / Math.Min(count, 300)))).Prepend(heads).ToArray();
            _widths = Enumerable.Range(1, heads.Length - 1).Select(column => Math.Min(150, some.Max(texts => Text(texts[column], Plain).Width)) + 18).ToArray();
        }

        int PerPage => Math.Max(1, (int)((PageSize.Height - 2 * Edge - Head - Line) / Line));
        int All => Math.Max(1, (_count + PerPage - 1) / PerPage);
        public override int PageCount => Math.Max(1, Last - _first);
        int Last => Math.Min(All, _last);
        int _last = int.MaxValue;
        public override bool IsPageCountValid => true;
        public override Size PageSize { get; set; }
        public override IDocumentPaginatorSource Source => null;

        internal void Only(int from, int to) => (_first, _last) = (Math.Max(0, from - 1), Math.Max(from, to));

        static FormattedText Text(string text, Typeface face, double most = 0)
        {
            var made = new FormattedText(text ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, Letters, Brushes.Black, 1) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            if (most > 0) made.MaxTextWidth = most;
            return made;
        }

        public override DocumentPage GetPage(int page)
        {
            page += _first;
            var sheet = new DrawingVisual();
            using (var dc = sheet.RenderOpen())
            {
                double width = PageSize.Width - 2 * Edge, name = Math.Max(80, width - _widths.Sum()), y = Edge;
                var title = Text(_title, Strong, width - 80);
                title.SetFontSize(15);
                dc.DrawText(title, new Point(Edge, y));
                var number = Text($"{page + 1} / {All}", Plain);
                dc.DrawText(number, new Point(Edge + width - number.Width, y + 3));
                var note = Text(_note, Plain);
                dc.DrawText(note, new Point(Edge + width - note.Width, y + 24));
                dc.DrawText(Text(_place, Plain, Math.Max(80, width - note.Width - 24)), new Point(Edge, y + 24));
                y += Head;
                void Row(string[] texts, Typeface face)
                {
                    dc.DrawText(Text(texts[0], face, name - 8), new Point(Edge, y));
                    double x = Edge + name;
                    for (int i = 1; i < texts.Length; i++)
                    {
                        // (sizes end where they end on the page: under one another)
                        var text = Text(texts[i], face, _widths[i - 1] - 8);
                        dc.DrawText(text, new Point(i == 1 ? x + _widths[0] - 18 - text.Width : x, y));
                        x += _widths[i - 1];
                    }
                    y += Line;
                }
                Row(_heads, Strong);
                dc.DrawRectangle(Brushes.Gray, null, new Rect(Edge, y - 1, width, .75));
                y += 2;
                for (int i = page * PerPage; i < Math.Min(_count, (page + 1) * PerPage); i++) Row(_line(i), Plain);
            }
            return new DocumentPage(sheet, PageSize, new Rect(PageSize), new Rect(PageSize));
        }

        /// <summary>Asks which printer and which pages, and prints; the list can be used meanwhile.</summary>
        internal static void Print(MainWindow main, DependencyObject page, string title, string place, string note, string[] heads, int count, Func<int, string[]> line)
        {
            Loading busy = null;
            try
            {
                var asks = new PrintDialog { UserPageRangeEnabled = true, MinPage = 1 };
                asks.MaxPage = (uint)new ListPaper(title, place, note, heads, count, line, Sheet(asks)).PageCount;
                if (asks.ShowDialog() != true) return;
                var paper = new ListPaper(title, place, note, heads, count, line, Sheet(asks));
                if (asks.PageRangeSelection == PageRangeSelection.UserPages) paper.Only(asks.PageRange.PageFrom, asks.PageRange.PageTo);
                asks.PrintQueue.CurrentJobSettings.Description = title;
                var writer = PrintQueue.CreateXpsDocumentWriter(asks.PrintQueue);
                busy = Loading.Begin(page, Words.Get("Printing the list"), report: false);
                writer.WritingCompleted += (s, e) =>
                {
                    busy.Dispose();
                    if (e.Error != null) Failed(e.Error);
                };
                writer.WriteAsync(paper, asks.PrintTicket);
            }
            catch (Exception ex) when (ex is PrintSystemException or PrintDialogException or System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException)
            {
                busy?.Dispose();
                Failed(ex);
            }
            void Failed(Exception why) => main.Toast(Words.Get("Could not print the list") + ": " + why.Message, kind: NoteKind.Failure);
        }

        static Size Sheet(PrintDialog asks) => asks.PrintableAreaWidth > 200 && asks.PrintableAreaHeight > 200 ? new Size(asks.PrintableAreaWidth, asks.PrintableAreaHeight) : new Size(794, 1123);
    }
}
