using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>The name of a file or folder in a list, or a path.  Where there is no room for all of it, its middle goes: names that start
    /// alike are told apart by how they end.</summary>
    public sealed class NameText : Decorator
    {
        /// <summary>The whole name; the text inside is as much of it as there is room for.</summary>
        public static readonly DependencyProperty NameOfItemProperty = DependencyProperty.Register(nameof(NameOfItem), typeof(string), typeof(NameText),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));
        public string NameOfItem { get => (string)GetValue(NameOfItemProperty); set => SetValue(NameOfItemProperty, value); }

        /// <summary>A color of the theme for its letters, by its name; null for that of the text around it.</summary>
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(string), typeof(NameText), new PropertyMetadata(null, (d, e) =>
        {
            var text = ((NameText)d)._text;
            if (e.NewValue is string ink) text.SetResourceReference(TextBlock.ForegroundProperty, ink);
            else text.ClearValue(TextBlock.ForegroundProperty);
        }));
        public string Ink { get => (string)GetValue(InkProperty); set => SetValue(InkProperty, value); }

        /// <summary>It is a sentence, not a name: where one line has no room for it, it goes on in a second one, and nothing in its middle goes.</summary>
        internal bool Sentence;

        /// <summary>With room for fewer letters than this a cut in the middle says nothing: the end goes instead.</summary>
        const int Least = 9;

        readonly TextBlock _text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };

        public NameText() => Child = _text;

        protected override Size MeasureOverride(Size room)
        {
            string name = NameOfItem ?? "";
            _text.TextWrapping = TextWrapping.NoWrap;
            _text.MaxHeight = double.PositiveInfinity;
            if (Sentence)
            {
                // (its own width is rounded to whole pixels: told to wrap at just that, it can miss a part of one and be cut)
                var line = Fit(name, new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (line.Width <= room.Width + 0.01) return line;
                _text.TextWrapping = TextWrapping.Wrap;
                _text.MaxHeight = Math.Ceiling(2 * line.Height);
                return Fit(name, room);
            }
            var free = new Size(double.PositiveInfinity, room.Height);
            var size = Fit(name, free);
            double letter = size.Width / Math.Max(1, name.Length);
            // as many letters as the room is worth on average, then fewer until they fit
            for (int keep = name.Length; size.Width > room.Width; size = Fit(Cut(name, keep), free))
            {
                keep -= Math.Max(1, (int)((size.Width - room.Width) / letter));
                if (keep < Least) return Fit(name, room);
            }
            return size;
        }

        Size Fit(string text, Size room)
        {
            _text.Text = text;
            _text.Measure(room);
            return _text.DesiredSize;
        }

        /// <summary>The name as it is, or cut to this many letters where it is longer.</summary>
        internal static string Shorter(string name, int most) => name.Length <= most ? name : Cut(name, most - 1);

        /// <summary>The name with only this many of its letters: the ending with a few before it, the rest from its start.</summary>
        static string Cut(string name, int keep)
        {
            int dot = name.LastIndexOf('.'), end = Math.Min(keep / 2, Math.Max(keep / 3, dot < 0 ? 0 : name.Length - dot + 3)), start = keep - end;
            return name.Substring(0, Whole(name, start, -1)) + "…" + name.Substring(Whole(name, name.Length - end, 1));
        }

        /// <summary>This place in the name, or the next one before or after it that is between two characters: an emoji, or a
        /// letter with its accent, takes several places and stays whole or goes whole.</summary>
        internal static int Whole(string name, int at, int way)
        {
            const char Joiner = '\u200D';
            while (at > 0 && at < name.Length && (char.IsLowSurrogate(name[at]) || name[at] == Joiner || name[at - 1] == Joiner ||
                   char.GetUnicodeCategory(name[at]) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark ||
                   name[at] == '\uD83C' && at + 1 < name.Length && name[at + 1] >= '\uDFFB' /* the tone of a skin */)) at += way;
            return at;
        }
    }
}
