using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI;
using Spacetide.UI.Controls;

namespace Spacetide.Cli
{
    /// <summary>The line that says what is chosen, or how to choose: with room for all of it, it is drawn whole and in one line, however large the interface is.</summary>
    static class SentenceFixtures
    {
        // how large Windows shows everything, and how large SpaceTide is in it (the size in Settings)
        static readonly (double Windows, double Own)[] Sizes = new[] { 1, 1.25, 1.5, 1.75, 2 }.SelectMany(windows => new[] { 0.9, 1, 1.1, 1.25, 1.4, 1.5, 1.75, 1.875, 2 }.Select(own => (windows, own))).ToArray();

        internal static void Run(Action<bool, string> check)
        {
            if (Theme.Muted == null) Theme.Apply(Theme.Mode);
            var sentences = new[] { "Nothing marked", "Hold Ctrl or Shift and click to choose several", "219 files, 37.5 GB", "No files", "1 file marked, 12 KB" }
                .Concat(Enumerable.Range(1, 8).Select(count => count * 37 + " files, " + count * 1.7 + " GB")).ToArray();
            var cut = new List<string>();
            foreach (var letters in new[] { TextFormattingMode.Ideal, TextFormattingMode.Display })
                foreach (var size in Sizes)
                    foreach (string sentence in sentences)
                        foreach (var fact in new[] { null, new Fact("4.05 GB", "Largest") })
                        {
                            string drawn = Drawn(sentence, fact, size, 1200, letters);
                            if (!drawn.Contains(sentence)) cut.Add(size + ": " + drawn.Replace("\n", " / "));
                        }
            check(cut.Count == 0, "a sentence with room for it is drawn whole and in one line at every size of the interface" + (cut.Count > 0 ? ": not " + cut.Count + ", as " + string.Join(" | ", cut.Take(4)) : ""));

            var lost = Sizes.Select(size => (size, text: Drawn(sentences[1], null, size, 200, TextFormattingMode.Ideal))).Where(one => one.text.Replace("\n", "").Replace(" ", "") != sentences[1].Replace(" ", "")).ToArray();
            check(lost.Length == 0, "without room in one line it goes on in a second one" + (lost.Length > 0 ? ": not " + string.Join(" | ", lost.Select(one => one.size + " " + one.text)) : ""));
        }

        static string Drawn(string sentence, Fact fact, (double Windows, double Own) size, double width, TextFormattingMode letters)
        {
            var card = new ChosenCard { HorizontalAlignment = HorizontalAlignment.Left };
            // (enlarged as the window does it: MainWindow.ApplyScale)
            var page = new Grid { Children = { card }, LayoutTransform = new ScaleTransform(size.Own, size.Own) };
            var host = new Border { UseLayoutRounding = true, Child = page };
            VisualTreeHelper.SetRootDpi(host, new DpiScale(size.Windows, size.Windows));
            TextElement.SetFontFamily(host, Reading.Font);
            TextOptions.SetTextFormattingMode(host, letters);
            card.Say(sentence, fact);
            host.Measure(new Size(width * size.Own, 40 * size.Own));
            host.Arrange(new Rect(0, 0, width * size.Own, 40 * size.Own));
            return string.Join("\n", Texts(card));
        }

        // every line of letters in it, as drawn
        static IEnumerable<string> Texts(Visual visual)
        {
            if (VisualTreeHelper.GetDrawing(visual) is DrawingGroup drawing)
                foreach (var line in Letters(drawing).GroupBy(run => Math.Round(run.BaselineOrigin.Y))) yield return string.Concat(line.SelectMany(run => run.Characters));
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
                if (VisualTreeHelper.GetChild(visual, i) is Visual child)
                    foreach (string text in Texts(child)) yield return text;
        }

        static IEnumerable<GlyphRun> Letters(Drawing drawing) =>
            drawing is GlyphRunDrawing glyph ? new[] { glyph.GlyphRun } : drawing is DrawingGroup group ? group.Children.SelectMany(Letters) : Enumerable.Empty<GlyphRun>();
    }
}
