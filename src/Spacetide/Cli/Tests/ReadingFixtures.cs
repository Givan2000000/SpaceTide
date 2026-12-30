using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using Spacetide.Core;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>
    /// The direction pages and texts run in: which languages lay a page out from right to left, and that a name, a path or a
    /// size keeps its own order among the words of such a language, on a page, drawn, and in a window that Windows draws.
    /// </summary>
    static class ReadingFixtures
    {
        // In the samples ~ stands for a word from right to left, and < > stand around what is kept in one piece.
        const string Word = "\u0643\u0644\u0645\u0629";
        static string Real(string sample) => sample.Replace("~", Word);
        static string Sample(string text) => text.Replace(Word, "~").Replace("\u200E\u200F", ">").Replace('\u200E', '<');

        internal static void Run(Action<bool, string> check)
        {
            var odd = Words.Languages.Where(language => Words.FromRight(language.Code) != CultureInfo.GetCultureInfo(language.Code).TextInfo.IsRightToLeft)
                .Select(language => language.Code).ToArray();
            check(odd.Length == 0 && Words.Languages.Count(language => Words.FromRight(language.Code)) == 4,
                "Arabic, Hebrew, Persian and Urdu are read from right to left, every other display language from left to right" + (odd.Length > 0 ? ": not " + string.Join(", ", odd) : ""));
            bool was = Region.TextsFromRight;
            try
            {
                Region.TextsFromRight = false;
                const string plain = "~: C:\\Users\\me  \u2192  D:\\ (3)";
                check(TextRuns.Embedded(plain) == plain && TextRuns.Boxed(plain) == plain && Reading.Texts == null && Reading.Shapes == null &&
                    Reading.Flow == FlowDirection.LeftToRight && Reading.Runs(plain).Single().Text == plain && Reading.Along(System.Windows.Input.Key.Left) == System.Windows.Input.Key.Left,
                    "a page read from left to right has its texts and keys as they are");
                Region.TextsFromRight = true;
                Texts(check);
                Blocks(check);
                Headings(check);
            }
            finally { Region.TextsFromRight = was; }
        }

        static void Texts(Action<bool, string> check)
        {
            var directions = new (string Text, bool? Left)[]
            {
                ("C:\\Users\\me", true), ("12.3 MB", true), ("Windows 11", true), ("*.jpg", true), ("D:\\~\\~ 2024", true), ("D:\\~ 2024\\x.jpg", true),
                ("~ 5", false), ("C:\\Users ~", false), ("a.jpg  \u2192  D:\\Photos", false), ("3 files\r\n\u2192 D:\\Photos", false), ("1,234", null), ("5", null),
            };
            var turned = directions.Where(one => TextRuns.FromLeft(Real(one.Text)) != one.Left).Select(one => one.Text).ToArray();
            check(turned.Length == 0, "a name, a path or a size runs from left to right, a sentence and a step to a folder with the page" +
                (turned.Length > 0 ? ": not " + string.Join(" | ", turned) : ""));

            var samples = new[]
            {
                "~ <(12.3 MB)>", "~ <C:\\> ~", "~ <*.jpg>", "~ <46%> ~", "~ <Data (D:)> ~", "~ <1.2 GB>, 5 ~", "~ 5, <1.2 GB / 3.4 GB>", "~ <(2\u00D7)> ~", "~ <$&> ~", "~ <-5> ~",
                "~ <#1 [draft].txt>", "~ <D:\\~\\~ 2024\\x.jpg>", "~ <\\\\server\\share\\~>", "<SpaceTide> - 5 ~", "<a.jpg>  \u2192  D:\\Photos",
                // (as they are: nothing in them comes apart, or its other half stands among the words)
                "~ (2 ~ 5)", "~ 5 ~", "~ Windows 11 ~", "~ 12:30:05 ~", "~ C:\\Program Files (x86)\\App ~", "~ \"C:\\Users\\me\" ~.",
            };
            var apart = samples.Where(sample => Sample(TextRuns.Marked(Real(sample.Replace("<", "").Replace(">", "")))) != sample).ToArray();
            check(apart.Length == 0, "names, paths and figures stay in one piece among words from right to left" + (apart.Length > 0 ? ": not " + string.Join(" | ", apart) : ""));

            // The same for a window that Windows draws: [ ] stand for its marks. Each line by itself, and each of several texts sent as one.
            var embedded = new (string Text, string Marked)[]
            {
                ("~ (3)", "~ [(3)]>"), ("C:\\Users\\me", "[C:\\Users\\me]"), ("D:\\~\\~ 2024", "[D:\\<~\\<~ 2024]"), ("~", "~"), ("5", "5"),
                ("~\t12.3 MB\t~ (3)", "~\t[12.3 MB]\t~ [(3)]>"), ("~\r\n    C:\\x\r\n~", "~\r\n    [C:\\x]\r\n~"), ("~ C:\\  \u2192  D:\\", "~ [C:\\]>  \u2190  [D:\\]>"),
            };
            string Shown(string text) => text.Replace("\u202A\u200E", "[").Replace("\u200E\u202C", "]").Replace(Word, "~").Replace('\u200F', '>').Replace('\u200E', '<');
            var wrong = embedded.Where(one => Shown(TextRuns.Embedded(Real(one.Text))) != one.Marked)
                .Select(one => one.Text + " as " + Shown(TextRuns.Embedded(Real(one.Text)))).ToArray();
            check(wrong.Length == 0 && TextRuns.Embedded("") == "" && TextRuns.Embedded(null) == null &&
                TextRuns.Boxed(Real("~ (3)")) == "\u200F\u200F" + TextRuns.Embedded(Real("~ (3)")),
                "a text for a window that Windows draws has marks around them, and a message box is laid out from right to left" +
                (wrong.Length > 0 ? ": not " + string.Join(" | ", wrong) : ""));
        }

        // A text block that is bound and measured already: filled in with pieces of its own it keeps its text and its binding,
        // also when the same text comes once more.
        static void Blocks(Action<bool, string> check)
        {
            string first = Real("~ 12.3 MB (3)"), second = Real("~ *.jpg ~ 46% ~"), latin = "C:\\Users\\me";
            var from = new FrameworkElement { Tag = first };
            var block = new TextBlock { Style = Reading.Texts, FlowDirection = FlowDirection.RightToLeft };
            block.SetBinding(TextBlock.TextProperty, new Binding(nameof(FrameworkElement.Tag)) { Source = from });
            var steps = new List<string>();
            void Look(string text, int runs, FlowDirection flow)
            {
                block.Measure(new Size(400, 100));
                bool bound = BindingOperations.GetBindingExpression(block, TextBlock.TextProperty)?.Status == BindingStatus.Active;
                // (a text left whole is not divided into runs at all until somebody asks for them)
                int pieces = block.Inlines.OfType<Run>().Count(run => run.FlowDirection == FlowDirection.LeftToRight && run.FlowDirection != block.FlowDirection);
                if (block.Text.TrimEnd('\u200E') != text || !bound || pieces != runs || block.FlowDirection != flow)
                    steps.Add($"\"{Sample(text)}\" as \"{Sample(block.Text)}\", {pieces} pieces, {block.FlowDirection}{(bound ? "" : ", not bound any more")}");
            }
            Look(first, 1, FlowDirection.RightToLeft);
            from.Tag = second; Look(second, 2, FlowDirection.RightToLeft);
            from.Tag = new string(second.ToCharArray()); Look(second, 2, FlowDirection.RightToLeft);
            from.Tag = latin; Look(latin, 0, FlowDirection.LeftToRight);
            from.Tag = first; Look(first, 1, FlowDirection.RightToLeft);
            check(steps.Count == 0, "a text block keeps its text and its binding when a sentence in it is divided into pieces" + (steps.Count > 0 ? ": " + string.Join("; ", steps) : ""));

            var runs = Reading.Runs("Copying 3 files to C:\\").ToArray();
            check(runs.Length == 1 && runs[0].FlowDirection == FlowDirection.LeftToRight && Reading.Along(System.Windows.Input.Key.Left) == System.Windows.Input.Key.Right &&
                Reading.Side(ChartPosition.Left) == ChartPosition.Right && Reading.Side(ChartPosition.Bottom) == ChartPosition.Bottom,
                "a text from left to right is one run, and left and right change places for the arrow keys and the sides of a page");
        }

        // A column's heading that ends with a folder ("Original folder on D:\\") gets a mark at its end.
        static void Headings(Action<bool, string> check)
        {
            var wrong = new List<string>();
            foreach (string title in new[] { Real("~ ~ D:\\"), Real("~"), "D:\\", "" })
                foreach (string arrow in new[] { "", HeaderSort.Down, HeaderSort.Up })
                {
                    string shown;
                    try
                    {
                        var heading = new SortHeading { FlowDirection = FlowDirection.RightToLeft };
                        heading.Resources.Add(typeof(TextBlock), Reading.Texts);
                        heading.Text = Real("~");
                        heading.Measure(new Size(400, 100));
                        heading.Text = title + arrow;
                        shown = string.Concat(heading.Children.OfType<TextBlock>().Reverse().Select(block => block.Text)).Replace("\u200E", "").Replace("\u200F", "");
                    }
                    catch (ArgumentException e) { shown = e.GetType().Name; }
                    if (shown != title + arrow) wrong.Add($"\"{Sample(title + arrow)}\" as \"{Sample(shown)}\"");
                }
            check(wrong.Count == 0, "a column's heading from right to left keeps its words and its arrow, also with a folder in it" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""));
        }
    }
}
