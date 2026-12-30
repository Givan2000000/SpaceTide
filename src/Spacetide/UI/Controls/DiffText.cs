using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Controls
{
    /// <summary>A name as a cell of a list shows it, in parts: what Rename changes, what Search found.</summary>
    public sealed class NameLine
    {
        public NamePart[] Parts;
        /// <summary>The name as it is now: its changed parts are what goes (faint, struck through).  Otherwise the new
        /// name: its changed parts are what comes (green).</summary>
        public bool Old;
        /// <summary>The theme's colour of the letters that stay, by its name.</summary>
        public string Ink;
        /// <summary>A few words after the name (why it cannot be given), in their own colour.</summary>
        public string Note, NoteInk;
        /// <summary>What is marked is in bold as well (Search: the eye goes to what was found).</summary>
        public bool Strong;
        /// <summary>A name too long for its column loses letters where nothing is marked or changed, so its start, its end and
        /// what matters in it stay in sight.</summary>
        public bool KeepInView;

        /// <summary>A name with what a search found in it marked; without a search the name alone.</summary>
        internal static NameLine Of(string name, NameSearch.Query query)
        {
            var parts = new List<NamePart>();
            int at = 0;
            if (query != null) foreach (var (start, length, mark) in NameSearch.Marks(name, query))
            {
                if (start > at) parts.Add(new NamePart { Text = name.Substring(at, start - at) });
                parts.Add(new NamePart { Text = name.Substring(start, length), Mark = mark });
                at = start + length;
            }
            if (at < name.Length) parts.Add(new NamePart { Text = name.Substring(at) });
            return new NameLine { Parts = parts.ToArray(), Strong = true, KeepInView = true };
        }
    }

    /// <summary>
    /// Shows a <see cref="NameLine"/> in a TextBlock: <c>c:DiffText.Line="{Binding ...}"</c>.  The colours are the
    /// theme's (DiffAdd and its text colour; MatchMark and GroupMark1 to 4 for what a pattern found), so
    /// the list follows a switch of theme.
    /// </summary>
    public static class DiffText
    {
        public static readonly DependencyProperty LineProperty =
            DependencyProperty.RegisterAttached("Line", typeof(NameLine), typeof(DiffText), new PropertyMetadata(null, OnLineChanged));

        public static void SetLine(DependencyObject d, NameLine value) => d.SetValue(LineProperty, value);
        public static NameLine GetLine(DependencyObject d) => (NameLine)d.GetValue(LineProperty);

        /// <summary>The letters left out now, from one place in the name to another (none: the TextBlock is not yet watched for its width).</summary>
        static readonly DependencyProperty CutProperty =
            DependencyProperty.RegisterAttached("Cut", typeof((int From, int To)?), typeof(DiffText), new PropertyMetadata(null));

        /// <summary>The theme's colour for a mark: 1 the match, 2 and up a group (four colours, then again).</summary>
        static Brush MarkBrush(int mark) => Theme.Live(mark <= 1 ? "MatchMark" : "GroupMark" + ((mark - 2) % 4 + 1));

        /// <summary>A group's line under its letters, in its hue at full strength: four tints alone are too alike.</summary>
        static TextDecoration GroupLine(int mark) =>
            new TextDecoration(TextDecorationLocation.Underline, new Pen(Theme.Live("GroupLine" + ((mark - 2) % 4 + 1)), 1.6), 1, TextDecorationUnit.FontRecommended, TextDecorationUnit.Pixel);

        static void OnLineChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is TextBlock tb)) return;
            var line = e.NewValue as NameLine;
            if (line != null && line.KeepInView && tb.GetValue(CutProperty) == null)
                tb.SizeChanged += (s, a) => Fit((TextBlock)s);   // a column made narrower or wider
            if (line?.Ink == null && (e.OldValue as NameLine)?.Ink != null) tb.ClearValue(TextBlock.ForegroundProperty);   // (a row drawn again for another file)
            Show(tb, line, (0, 0));
            if (line != null && line.KeepInView && tb.ActualWidth > 0) Fit(tb);
        }

        static void Show(TextBlock tb, NameLine line, (int From, int To)? cut)
        {
            if (line?.KeepInView == true) tb.SetValue(CutProperty, cut);
            if (line?.Ink != null) tb.SetResourceReference(TextBlock.ForegroundProperty, line.Ink);
            // most names have nothing to mark: one text is laid out in half the time of one with parts
            if (cut == (0, 0) && !Reading.FromRight && line?.Parts?.Length == 1 && string.IsNullOrEmpty(line.Note) && line.Parts[0] is { Mark: 0, Changed: false } plain)
            {
                tb.Text = plain.Text ?? "";
                return;
            }
            tb.Inlines.Clear();
            if (line?.Parts == null) return;
            var name = tb.Inlines;
            if (Reading.FromRight)
            {
                // the name in one piece, however many parts it has: a note in Arabic may follow
                var whole = new Span { FlowDirection = Reading.Of(string.Concat(System.Linq.Enumerable.Select(line.Parts, p => p.Text))) };
                name.Add(whole);
                name = whole.Inlines;
            }
            var (from, to) = cut.Value;
            int at = 0;
            foreach (var part in line.Parts)
            {
                string text = part.Text ?? "";
                int start = at, end = at += text.Length;
                // the letters before what is left out, the "…", and those after it
                if (start < to && end > from)
                {
                    if (start < from) Add(part, text.Substring(0, from - start));
                    if (start <= from) name.Add(Inked(new Run("…"), "Muted"));
                    if (end > to) Add(part, text.Substring(to - start));
                }
                else Add(part, text);
            }
            void Add(NamePart part, string text)
            {
                var run = new Run(text);
                if (part.Mark > 0)
                {
                    // what a pattern found: its colour behind the letters (a group of a rename rule: only a line under them), which
                    // stay the text's own - and struck through in the old name when the new one does not keep it
                    bool filled = line.Strong || part.Mark == 1;
                    if (filled) run.Background = MarkBrush(part.Mark);
                    if (filled) run.Foreground = Theme.Live("Text");
                    if (line.Strong) run.FontWeight = FontWeights.SemiBold;
                    var decorations = new TextDecorationCollection();
                    if (part.Mark >= 2) decorations.Add(GroupLine(part.Mark));
                    if (line.Old && part.Changed) decorations.Add(TextDecorations.Strikethrough);
                    if (decorations.Count > 0) run.TextDecorations = decorations;
                }
                else if (part.Changed)
                {
                    if (line.Old) Inked(run, "Muted").TextDecorations = TextDecorations.Strikethrough;
                    else (run.Background, run.Foreground) = (Theme.Live("DiffAdd"), Theme.Live("DiffAddText"));
                }
                name.Add(run);
            }
            if (string.IsNullOrEmpty(line.Note)) return;
            if (line.Parts.Length > 0) tb.Inlines.Add(new Run("   "));
            foreach (var run in Reading.Runs(line.Note)) tb.Inlines.Add(Inked(run, line.NoteInk));
        }

        static Run Inked(Run run, string ink)
        {
            run.SetResourceReference(TextElement.ForegroundProperty, ink);
            return run;
        }

        /// <summary>
        /// The name with letters left out of the longest stretch of it that is neither marked nor changed, as evenly between its
        /// start and its end as that allows.  Where that is not enough it is shortened at the front, so that the first marked or
        /// changed part is in the column, or after that part.  Measured as it is drawn.
        /// </summary>
        static void Fit(TextBlock tb)
        {
            var line = GetLine(tb);
            if (line?.Parts == null || !line.KeepInView) return;
            double room = tb.ActualWidth - 2;
            if (room <= 0) return;
            var all = new StringBuilder();
            int first = -1, firstEnd = -1, plain = 0, u = 0, v = 0;   // (u to v: the longest plain stretch)
            foreach (var part in line.Parts)
            {
                bool marked = part.Mark > 0 || part.Changed;
                if (marked)
                {
                    if (first < 0) first = all.Length;
                    if (firstEnd < 0 || firstEnd == all.Length) firstEnd = all.Length + (part.Text ?? "").Length;
                }
                all.Append(part.Text);
                if (marked) plain = all.Length;
                else if (all.Length - plain > v - u) (u, v) = (plain, all.Length);
            }
            string name = all.ToString();
            // how far each letter reaches: marked ones are drawn bold, and take more room
            LetterWidths thin = LetterWidths.Of(tb), bold = line.Strong ? LetterWidths.Of(tb, FontWeights.SemiBold) : thin;
            var reach = new double[name.Length + 1];
            int at = 0;
            foreach (var part in line.Parts)
                foreach (char letter in part.Text ?? "")
                {
                    reach[at + 1] = reach[at] + (part.Mark > 0 ? bold : thin)[letter];
                    at++;
                }
            double dots = thin['…'];
            // the width of the name up to a letter, without those left out
            double Width((int From, int To) cut, int until) =>
                reach[cut.From] + (cut.To > cut.From ? dots : 0) + reach[until] - reach[cut.To] + (until < name.Length ? dots : 0);
            (int From, int To) Without(int letters)
            {
                int from = System.Math.Max(u, System.Math.Min(v - letters, (name.Length - letters + 1) / 2));
                return (from, from + letters);
            }
            // the fewest letters that must go, found in halves
            static int Fewest(int most, System.Func<int, bool> fits)
            {
                int lo = 1, hi = most;
                while (lo < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (fits(mid)) hi = mid;
                    else lo = mid + 1;
                }
                return lo;
            }

            (int From, int To) cut = (0, 0);
            if (name.Length > 1 && Width((0, 0), name.Length) > room)
            {
                if (v - u > 2 && Width(Without(v - u), name.Length) <= room) cut = Without(Fewest(v - u, n => Width(Without(n), name.Length) <= room));
                else if (first > 0 && Width((0, 0), firstEnd) > room)
                {
                    int front = Fewest(first, n => Width((0, n), firstEnd) <= room);
                    // from the start of a word, if one starts a few letters on
                    for (int c = front; c <= first && c < front + 12; c++)
                        if (!char.IsLetterOrDigit(name[c - 1]) && char.IsLetterOrDigit(name[c]))
                        {
                            front = c;
                            break;
                        }
                    cut = (0, front);
                }
                else
                {
                    // changed all over: the middle goes all the same, after the first change
                    (u, v) = (System.Math.Max(0, firstEnd), name.Length);
                    if (v - u > 2) cut = Without(Fewest(v - u, n => Width(Without(n), name.Length) <= room));
                }
            }
            if (cut.To > 0) cut = (NameText.Whole(name, cut.From, -1), NameText.Whole(name, cut.To, 1));
            if (cut != ((int, int)?)tb.GetValue(CutProperty)) Show(tb, line, cut);
        }
    }
}
