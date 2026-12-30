using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The line under a map: what one of its boxes is, and what its colours mean.  Every map has it in the same place; what
    /// matters least is left out where the room is short.
    /// </summary>
    public sealed class MapKey : OneLine
    {
        public MapKey()
        {
            Height = 28;
            Gap = 2;
            Margin = new Thickness(14, 0, 12, 0);
            VerticalAlignment = VerticalAlignment.Center;
        }

        /// <summary>Starts the line again, with what the boxes are.</summary>
        internal void Say(string words, int drop = 0)
        {
            Children.Clear();
            var line = Line(words);
            line.Margin = new Thickness(0, 0, 5, 0);
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            Put(line, drop);
        }

        /// <summary>One colour and what it stands for.</summary>
        internal void Add(Brush color, string name, int drop, bool outline = false)
        {
            var swatch = Swatch(null);
            if (outline) (swatch.BorderBrush, swatch.BorderThickness) = (color, new Thickness(2));
            else swatch.Background = color;
            Put(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Children = { swatch, Line(name) } }, drop);
        }

        /// <summary>A color that can be clicked (<see cref="KeyLights"/>).</summary>
        internal void Add(Border chip, int drop) => Put(chip, drop);

        internal static Border Swatch(Brush color) =>
            new LayoutBorder("SwatchCorners") { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 6, 0), Background = color };

        /// <summary>The box to tick for what the map shows around the files in color, at the end of the line. (No color beside it: that would
        /// look like a second box.)</summary>
        internal void AddRest(int drop, bool shown, Action<bool> turn) =>
            AddBox(drop, Words.Get("Everything else"), Words.Get("Show the other files too. Without them, the files in color fill the map."), shown, turn);

        /// <summary>The same for a part of what the map is of.</summary>
        internal void AddBox(int drop, string words, string tip, bool shown, Action<bool> turn)
        {
            var box = new CheckBox { Content = Line(words), IsChecked = shown, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right, ToolTip = tip };
            AutomationProperties.SetName(box, words);
            box.Click += (s, e) => turn(box.IsChecked == true);
            Put(box, drop);
        }

        void Put(UIElement part, int drop)
        {
            SetDrop(part, drop);
            Children.Add(part);
        }

        static TextBlock Line(string text)
        {
            var line = V.Text(text, size: 12, brush: V.Res("Text2"));
            line.VerticalAlignment = VerticalAlignment.Center;
            return line;
        }
    }
}
