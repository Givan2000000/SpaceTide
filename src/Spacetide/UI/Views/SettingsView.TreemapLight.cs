using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        DispatcherTimer _saveTimer;

        /// <summary>Saves a moment after the last change: a slider changes many times while it is dragged.</summary>
        void SaveSoon()
        {
            if (_saveTimer == null)
            {
                _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); S.Save(); };
            }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        /// <summary>A slider with its value beside it, in percent.  Every change is shown at once and saved a moment later.</summary>
        FrameworkElement Slide(string id, string name, int value, int min, int max, int step, Action<int> set)
        {
            var slider = new Slider
            {
                Minimum = min, Maximum = max, Value = value, Width = 190, SmallChange = step, LargeChange = step * 2,
                TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
            };
            var text = new TextBlock { Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Foreground = V.Res("Text2"), Text = Core.Format.Percent(value / 100.0, 0) };
            AutomationProperties.SetAutomationId(slider, "settings-" + id);
            AutomationProperties.SetName(slider, Words.Get(name));
            slider.ValueChanged += (s, e) =>
            {
                int v = (int)Math.Round(e.NewValue);
                text.Text = Core.Format.Percent(v / 100.0, 0);
                set(v);
                SaveSoon();
            };
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, text } };
        }

        /// <summary>A button showing a colour; empty (0) shows the theme's own, <paramref name="fallback"/>.</summary>
        Button ColourButton(string name, Func<uint> get, string fallback, Action<uint> set, bool named = false)
        {
            var chip = new LayoutBorder(3) { Width = 23, Height = 18, BorderThickness = new Thickness(1) };
            chip.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            var button = new Button { Width = named ? double.NaN : 31, Padding = new Thickness(3, 2, 3, 2) };
            if (named)
            {
                var label = V.Text(name);
                label.Margin = V.Space(left: 6, right: 4);
                label.VerticalAlignment = VerticalAlignment.Center;
                button.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { chip, label } };
            }
            else button.Content = chip;
            void Show()
            {
                uint colour = get();
                if (colour == 0) chip.SetResourceReference(Border.BackgroundProperty, fallback);
                else chip.Background = new SolidColorBrush(Visuals.FromArgb(colour));
                string label = colour == 0 ? string.Format(Words.Get("{0}, the theme's color"), name) : $"{name}  #{colour & 0xFFFFFF:X6}";
                button.ToolTip = label;
                AutomationProperties.SetName(button, label);
            }
            button.Click += (s, e) =>
            {
                uint current = get();
                if (current == 0 && Theme.Live(fallback) is SolidColorBrush theme)
                    current = (uint)theme.Color.A << 24 | (uint)theme.Color.R << 16 | (uint)theme.Color.G << 8 | theme.Color.B;
                var dialog = new ColourDialog { Colour = current != 0 ? current : 0xFFFFFFFF };
                if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
                set(dialog.Colour);
                Show();
                S.Save();
            };
            Show();
            return button;
        }

        /// <summary>
        /// The treemap's light: where it comes from (Glow and Cushion each keep their own), the brightness of every tile,
        /// how high the tiles rise and how much flatter each level inside is, a grid around the tiles and the colour of
        /// the selected tile's outline.  Returns what to do when the gradient changes.
        /// </summary>
        Action<TileGradient> AddLightingRows(ChartAppearance appearance, List<FrameworkElement> rows, Action refresh)
        {
            var light = appearance.Light;
            var pad = new LightPad();
            AutomationProperties.SetAutomationId(pad, "settings-treemap-light");
            AutomationProperties.SetName(pad, Words.Get("Treemap light direction"));
            pad.Moved += (x, y) =>
            {
                light.SetPad(appearance.Gradient, x, y);
                refresh();
                SaveSoon();
            };
            var resetLight = V.Button(Words.Get("Reset"), (s, e) =>
            {
                light.ResetLight(appearance.Gradient);
                var (x, y) = light.Pad(appearance.Gradient);
                pad.SetLight(x, y);
                refresh();
                S.Save();
            });
            AutomationProperties.SetName(resetLight, Words.Get("Reset light direction"));
            resetLight.VerticalAlignment = VerticalAlignment.Center;
            var direction = Pair(pad, resetLight);

            var height = Slide("treemap-height", "Treemap tile height", light.Height, 0, 100, 5, v => { light.Height = v; refresh(); });
            var falloff = Slide("treemap-falloff", "Treemap inner tile height", light.Falloff, TreemapLighting.MinFalloff, TreemapLighting.MaxFalloff, 2,
                v => { light.Falloff = v; refresh(); });

            void Gradient(TileGradient gradient)
            {
                bool lit = gradient != TileGradient.Flat;
                direction.IsEnabled = height.IsEnabled = falloff.IsEnabled = lit;
                if (lit)
                {
                    var (x, y) = light.Pad(gradient);
                    pad.SetLight(x, y);
                }
            }
            Gradient(appearance.Gradient);

            rows.Add(Row("Treemap light direction", "Drag the dot to where the light comes from.", direction));
            rows.Add(Row("Treemap brightness", null,
                Slide("treemap-brightness", "Treemap brightness", light.Brightness, TreemapLighting.MinBrightness, TreemapLighting.MaxBrightness, 5,
                    v => { light.Brightness = v; refresh(); })));
            rows.Add(Row("Treemap tile height", "A lower value looks flatter.", height));
            rows.Add(Row("Treemap inner tile height", "A lower value makes the folders stand out.", falloff));
            var gridColour = ColourButton(Words.Get("Grid color"), () => light.GridColour, "CardBg", v => { light.GridColour = v; refresh(); });
            gridColour.IsEnabled = light.Grid;
            var gridSwitch = Toggle(light.Grid, v => { light.Grid = v; gridColour.IsEnabled = v; refresh(); });
            AutomationProperties.SetName(gridSwitch, Words.Get("Treemap grid"));
            rows.Add(Row("Treemap grid", "A thin line between all boxes.", Pair(gridSwitch, gridColour)));
            rows.Add(Row("Treemap selection outline", null,
                ColourButton(Words.Get("Selection outline color"), () => light.SelectionColour, "Accent", v => { light.SelectionColour = v; refresh(); })));
            rows.Add(Row("Treemap lighting defaults", null,
                V.Button(Words.Get("Restore default lighting"), (s, e) =>
                {
                    light.Reset();
                    refresh();
                    S.Save();
                    Build();
                })));
            return Gradient;
        }
    }
}
