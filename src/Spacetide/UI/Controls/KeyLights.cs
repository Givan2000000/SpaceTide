using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What a chart's key can do: the color the mouse rests on is the only one on the chart, and a click keeps it so.  A second
    /// click, or a chart colored another way, shows all of them again.
    /// </summary>
    sealed class KeyLights
    {
        // (leaving one color and reaching the next is one step: the chart does not light up in between)
        readonly DispatcherTimer _rest = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(90) };
        readonly List<(uint Color, Border Chip)> _chips = new List<(uint, Border)>();
        IFolderChart _chart;
        object[] _meaning;
        uint? _over, _kept, _shown;

        internal KeyLights() => _rest.Tick += (s, e) => Show();

        /// <summary>The key is made anew.  The color that was kept stays so as long as it is still in it.</summary>
        /// <param name="meaning">What the colors stand for.</param>
        internal void Start(IFolderChart chart, params object[] meaning)
        {
            if (chart != _chart || !Same(meaning, _meaning))
            {
                _chart?.Spot(null);
                (_chart, _meaning, _kept, _shown) = (chart, meaning, null, null);
            }
            _chips.Clear();
            _over = null;
            Wait();
        }

        /// <summary>Value by value. (A tuple would do, but Windows needs milliseconds to prepare the code for a long one.)</summary>
        internal static bool Same(object[] one, object[] other)
        {
            if (one == null || other == null || one.Length != other.Length) return one == other;
            for (int i = 0; i < one.Length; i++)
                if (!Equals(one[i], other[i])) return false;
            return true;
        }

        /// <summary>A color of the key, with what it stands for and how much that is.</summary>
        internal Border Chip(uint color, FrameworkElement mark, string name, string much = null, string tip = null)
        {
            var chip = Plate(mark, name, much, over =>
            {
                _over = over ? color : null;
                Wait();
                Mark();
            }, () => Click(color));
            chip.ToolTip = (tip == null ? "" : tip + "\n") + Words.Get("Click to see only this color. Click again to see them all.");
            _chips.Add((color, chip));
            return chip;
        }

        /// <summary>A chip made earlier, which the key made anew has again.</summary>
        internal void Keep(uint color, Border chip)
        {
            _chips.Add((color, chip));
            Mark(color, chip);
        }

        /// <summary>A part of a key that can be pointed at and clicked.</summary>
        internal static Border Plate(FrameworkElement mark, string name, string much, Action<bool> over, Action click)
        {
            mark.Margin = new Thickness(0, 1, 6, 0);
            var words = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, Said(name, "Text", 0) } };
            if (much != null) words.Children.Add(Said(much, "Text2", 6));
            var chip = new LayoutBorder("ButtonCorners") { Child = words, Padding = new Thickness(7, 2, 7, 3), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            chip.SetResourceReference(Border.BackgroundProperty, "ActionBack");
            AutomationProperties.SetName(chip, much == null ? name : name + ", " + much);
            chip.MouseEnter += (s, e) =>
            {
                chip.SetResourceReference(Border.BackgroundProperty, "ActionOver");
                over(true);
            };
            chip.MouseLeave += (s, e) =>
            {
                chip.SetResourceReference(Border.BackgroundProperty, "ActionBack");
                over(false);
            };
            V.OnClick(chip, click);
            return chip;
        }

        static TextBlock Said(string text, string ink, double before)
        {
            var said = V.Text(text, size: 12, brush: Theme.Live(ink));
            (said.VerticalAlignment, said.MaxWidth, said.Margin) = (VerticalAlignment.Center, 150, new Thickness(before, 0, 0, 0));
            return said;
        }

        /// <summary>The color that is alone on the chart; null while all of them are.</summary>
        internal uint? Alone => _shown;

        internal bool Keeps(uint color) => color == _kept;

        internal void Click(uint color)
        {
            _kept = _kept == color ? null : color;
            _over = null;
            Show();
        }

        void Wait()
        {
            _rest.Stop();
            if ((_over ?? _kept) != _shown || _kept != null) _rest.Start();
        }

        void Show()
        {
            _rest.Stop();
            if (_kept is uint kept && !_chips.Exists(one => one.Color == kept)) _kept = null;
            Mark();
            if ((_over ?? _kept) == _shown) return;
            _shown = _over ?? _kept;
            _chart?.Spot(_shown);
        }

        void Mark()
        {
            foreach (var (color, chip) in _chips) Mark(color, chip);
        }

        void Mark(uint color, Border chip)
        {
            if (color == _kept) chip.SetResourceReference(Border.BackgroundProperty, "SegmentOn");
            else if (color == _over) chip.SetResourceReference(Border.BackgroundProperty, "ActionOver");
            else chip.SetResourceReference(Border.BackgroundProperty, "ActionBack");
        }

#if TESTS
        internal IReadOnlyList<(uint Color, Border Chip)> ChipsForTest => _chips;
        internal uint? ShownForTest => _shown;
        internal void PointForTest(uint? color) { _over = color; Show(); }
#endif
    }
}
