using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        void AddPaletteRows(ChartKind kind, List<FrameworkElement> rows)
        {
            var appearance = S.Appearance(kind);
            var info = Charts.Of(kind);
            string name = info.Name;
            bool map = kind == ChartKind.Treemap;
            var swatches = new WrapPanel { MaxWidth = 410 };
            void PaintSwatches()
            {
                var colours = appearance.EditorColours;
                for (int i = 0; i < swatches.Children.Count; i++)
                {
                    var button = (Button)swatches.Children[i];
                    var image = (Image)button.Content;
                    if (map) image.Source = TreemapChart.Swatch(colours[i], appearance);
                    else
                    {
                        var ink = new SolidColorBrush(Visuals.FromArgb(colours[i]));
                        image.Source = new DrawingImage(new GeometryDrawing(ink, null, new RectangleGeometry(new Rect(0, 0, 23, 18), 2, 2)));
                    }
                    string slot = kind == ChartKind.FolderMap ? string.Format(Words.Get("Level {0}"), i) :
                        appearance.Mode == ColorMode.Type ? ChartAppearance.SlotName(i, Words.Get) :
                        appearance.Mode == ColorMode.Age && i < Core.FileTypes.AgeBucketNames.Length ? Words.Get(Core.FileTypes.AgeBucketNames[i])
                        : string.Format(Words.Get("Palette color {0}"), i + 1);
                    string label = $"{slot}  #{colours[i] & 0xFFFFFF:X6}";
                    button.ToolTip = label;
                    AutomationProperties.SetName(button, label);
                }
            }

            Action showTheme = null;
            void Repaint()
            {
                showTheme?.Invoke();
                PaintSwatches();
                RefreshPreview();
            }

            void RefreshChart()
            {
                Repaint();
                _main.GetView<ExploreView>("explore").ChartAppearanceChanged(kind);
            }

            _refreshChartEditor = Repaint;
            // The colors a chart comes with are the first ones, under the same name for every chart.
            var options = new List<(string, ChartTheme)> { (Words.Get("Default"), map ? ChartTheme.Tide : ChartTheme.Original) };
            if (!map) options.Add((Words.Get("Tide"), ChartTheme.Tide));
            options.AddRange(new[] { (Words.Get("Prism"), ChartTheme.Prism), (Words.Get("Lagoon"), ChartTheme.Lagoon), (Words.Get("Ember"), ChartTheme.Ember),
                (Words.Get("Rainbow"), ChartTheme.Rainbow), (Words.Get("Vivid"), ChartTheme.Vivid), (Words.Get("Aurora"), ChartTheme.Aurora), (Words.Get("Meadow"), ChartTheme.Meadow),
                (Words.Get("Autumn"), ChartTheme.Autumn), (Words.Get("Sandstone"), ChartTheme.Sandstone), (Words.Get("Pastel"), ChartTheme.Pastel), (Words.Get("Slate"), ChartTheme.Slate),
                (Words.Get("High contrast"), ChartTheme.Contrast), (Words.Get("Classic"), ChartTheme.Classic), (Words.Get("Custom"), ChartTheme.Custom) });
            var themes = Tiles("treemap-theme", 74, appearance.Theme, value =>
            {
                if (value == appearance.Theme && appearance.SelectedPreset == null) return;
                appearance.SelectTheme(value);
                RefreshChart();
            }, options.Select(o => (o.Item1, o.Item2, PaletteSample(o.Item2 == ChartTheme.Custom ? appearance.EditorColours : appearance.ColoursOf(o.Item2)))), even: true);
            var defaultTheme = (RadioButton)themes.Children[0];
            var custom = (RadioButton)themes.Children[themes.Children.Count - 1];

            var presetActions = PresetButtons(kind.ToString(), appearance.PresetNames, () => appearance.SelectedPreset,
                name => { appearance.SelectPreset(name); ShowNamedPalette(); }, name =>
                {
                    string error = appearance.SavePreset(name);
                    if (error == null) ShowNamedPalette();
                    return error;
                }, DeletePalette, out var showPreset, chart: true);

            // A color mode with colors of its own shows Custom, the others the theme of the chart; the first and the last sample follow the mode.
            showTheme = () =>
            {
                defaultTheme.Content = PaletteSample(appearance.ColoursOf(options[0].Item2));
                custom.Content = PaletteSample(appearance.EditorColours);
                for (int i = 0; i < options.Count; i++)
                    ((RadioButton)themes.Children[i]).IsChecked = appearance.SelectedPreset == null && options[i].Item2 == appearance.Theme;
                showPreset();
            };

            void ShowNamedPalette()
            {
                RefreshChart();
                S.Save();
            }

            void DeletePalette(string presetName)
            {
                var changed = S.DeleteChartPreset(presetName);
                S.Save();
                Repaint();
                if (changed.Count == 0) return;
                var explore = _main.GetView<ExploreView>("explore");
                foreach (var affected in changed) explore.ChartAppearanceChanged(affected);
            }
            for (int i = 0; i < (kind == ChartKind.FolderMap ? FolderMapChart.LevelCount : 12); i++)
            {
                int index = i;
                var button = new Button { Width = 31, Height = 30, Padding = new Thickness(3), Margin = new Thickness(1),
                    Content = new Image { Width = 23, Height = 18, Stretch = Stretch.Fill } };
                button.Click += (sender, args) =>
                {
                    var dialog = new ColourDialog { Colour = appearance.EditorColours[index] };
                    if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
                    appearance.SetColour(index, dialog.Colour);
                    RefreshChart();
                    S.Save();
                };
                swatches.Children.Add(button);
            }
            if (appearance.SelectedPreset != null) custom.IsChecked = false;
            PaintSwatches();
            if (kind != ChartKind.FolderMap)
            {
                rows.Add(Row(string.Format(Words.Get("{0} color mode"), name), "What the colors stand for in this chart.",
                    Choice("chart-coloring", S.ChartColoringFor(kind), value =>
                    {
                        _main.GetView<ExploreView>("explore").ChangeChartColoring(kind, value);
                        Repaint();
                    }, Settings.ColoringsOf(kind).ToArray())));
            }
            rows.Add(Wide(string.Format(Words.Get("{0} theme"), name), themes, "Only for this chart."));
            rows.Add(Row(string.Format(Words.Get("{0} colors"), name), kind == ChartKind.FolderMap
                ? "One color for each folder level. Click one to change it."
                : "Click a color to change it.", swatches));
            rows.Add(Row("Shared color presets", string.Format(Words.Get("Save the colors you like and use them on {0} or any other chart."), name),
                presetActions));
            if (!map) return;
            var strength = Choice("treemap-strength", appearance.Strength, value =>
            {
                appearance.Strength = value;
                RefreshChart();
            }, (Words.Get("Strong"), GradientStrength.Strong), (Words.Get("Medium"), GradientStrength.Medium), (Words.Get("Soft"), GradientStrength.Soft));

            Action<TileGradient> lighting = null;
            var gradients = Choice("treemap-gradient", appearance.Gradient, value =>
            {
                appearance.Gradient = value;
                strength.IsEnabled = value != TileGradient.Flat;
                lighting?.Invoke(value);
                RefreshChart();
            }, (Words.Get("Fade"), TileGradient.Fade), (Words.Get("Glow"), TileGradient.Glow), (Words.Get("Cushion"), TileGradient.Cushion), (Words.Get("Flat"), TileGradient.Flat));

            strength.IsEnabled = appearance.Gradient != TileGradient.Flat;
            rows.Add(Row("Treemap folder names", "Gives folder names a line of their own above their files.",
                Toggle(S.TreemapHeadings, v => { S.TreemapHeadings = v; RefreshChart(); })));
            rows.Add(Row("Treemap free space", "Shows how much room is left when you look at a whole drive.",
                Toggle(S.TreemapFreeSpace, v => { S.TreemapFreeSpace = v; RefreshChart(); })));
            rows.Add(Row("Treemap unaccounted space", "Space Windows uses outside your files, such as restore points.",
                Toggle(S.TreemapOtherSpace, v => { S.TreemapOtherSpace = v; RefreshChart(); })));
            rows.Add(Row("Treemap legend", "Shows what each color means.",
                Toggle(S.TreemapLegend, v => { S.TreemapLegend = v; RefreshChart(); })));
            rows.Add(Row("Treemap gradient", "How the boxes are shaded.", gradients));
            rows.Add(Row("Treemap gradient strength", null, strength));
            lighting = AddLightingRows(appearance, rows, RefreshChart);
        }

        static FrameworkElement PaletteSample(uint[] colors)
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(top: 7, bottom: 7) };
            for (int i = 1; i <= 5; i++) strip.Children.Add(new Border { Width = 12, Height = 20, Background = new SolidColorBrush(Visuals.FromArgb(colors[i])) });
            return strip;
        }

        // Themes and chart palettes have separate libraries with the same picker, naming and deletion controls.
        FrameworkElement PresetButtons(string id, IEnumerable<string> names, Func<string> selectedName, Action<string> choose,
            Func<string, string> save, Action<string> delete, out Action repaint, bool chart = false)
        {
            var presetLabel = new TextBlock { Style = V.StyleOf("OwnInk"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var presets = new Button();
            var presetArrow = V.SignOn(presets, "IcChevronDown", 9);
            presetArrow.Margin = V.Space(left: 8, top: 1, bottom: -1);
            presets.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { presetLabel, presetArrow } };
            presets.SetResourceReference(Button.BackgroundProperty, "SegmentHostBg");
            AutomationProperties.SetAutomationId(presets, id + "Presets");
            var deletePreset = new Button { Content = Words.Get("Delete preset…") };
            AutomationProperties.SetAutomationId(deletePreset, id + "DeletePreset");

            void ShowPreset()
            {
                string selected = selectedName();
                presets.IsEnabled = names.Any();
                presetLabel.Text = selected ?? Words.Get(presets.IsEnabled ? "Choose preset" : "No saved presets");
                presetLabel.MaxWidth = selected == null ? double.PositiveInfinity : 160;   // (a name can have any length)
                presets.ToolTip = selected;
                AutomationProperties.SetName(presets, selected == null ? presetLabel.Text : string.Format(Words.Get("Choose preset, selected {0}"), selected));
                deletePreset.IsEnabled = presets.IsEnabled;
            }

            deletePreset.Click += (s, e) =>
            {
                string name = ConfirmPresetDeletion(names, selectedName(), chart);
                if (name != null) delete(name);
            };
            presets.Click += (sender, args) => ButtonMenu.Toggle(presets, () =>
            {
                var menu = new ContextMenu { MaxHeight = 320 };
                foreach (string name in names)
                {
                    var item = new MenuItem { Header = name.Replace("_", "__"), IsCheckable = true, IsChecked = name == selectedName() };
                    item.Click += (s, e) => choose(name);
                    menu.Items.Add(item);
                }
                return menu;
            });
            var savePreset = V.Button(Words.Get("Save preset…"), (s, e) =>
            {
                NamePreset(save, chart);
            });
            AutomationProperties.SetAutomationId(savePreset, id + "SavePreset");
            repaint = ShowPreset;
            ShowPreset();

            presets.Margin = V.Space(right: 8);
            deletePreset.Margin = V.Space(right: 14);
            return new WrapPanel { Children = { presets, deletePreset, savePreset } };
        }

        string ConfirmPresetDeletion(IEnumerable<string> names, string selected, bool chart)
        {
            string title = chart ? Words.Get("Delete color preset?") : Words.Get("Delete preset?");
            var window = Dialogs.NewWindow(Window.GetWindow(this), title);
            var message = new TextBlock { Text = Words.Get("Delete a preset from all chart types. Any chart using it will return to its original colors."),
                Foreground = V.Res("Text2"), TextWrapping = TextWrapping.Wrap };
            var choices = new ListBox { ItemsSource = names, MaxHeight = 200, Margin = V.Space(top: 10) };
            ScrollViewer.SetHorizontalScrollBarVisibility(choices, ScrollBarVisibility.Auto);
            choices.SelectedItem = selected ?? (choices.Items.Count == 1 ? choices.Items[0] as string : null);
            AutomationProperties.SetName(choices, Words.Get("Preset to delete"));
            var delete = V.Button(Words.Get("Delete preset"), (s, e) => window.DialogResult = choices.SelectedItem is string, "Danger");
            delete.IsEnabled = choices.SelectedItem != null;
            choices.SelectionChanged += (s, e) => delete.IsEnabled = choices.SelectedItem != null;
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => window.DialogResult = false);
            cancel.IsCancel = true;
            cancel.IsDefault = true;
            Dialogs.Fill(window, 350, chart ? new UIElement[] { message, choices } : new UIElement[] { choices }, new[] { cancel, delete });
            window.Loaded += (s, e) =>
            {
                if (choices.SelectedItem != null) choices.ScrollIntoView(choices.SelectedItem);
                cancel.Focus();
            };
            return Dialogs.ShowModal(window) == true ? choices.SelectedItem as string : null;
        }

        void NamePreset(Func<string, string> savePreset, bool chart)
        {
            string title = chart ? Words.Get("Save color preset") : Words.Get("Save preset");
            var window = Dialogs.NewWindow(Window.GetWindow(this), title);
            var name = new TextBox { MaxLength = ChartAppearance.PresetNameLimit };
            var label = V.Text(Words.Get("Preset name"));
            label.Margin = V.Space(bottom: 5);
            AutomationProperties.SetLabeledBy(name, label);
            var error = new TextBlock { Foreground = V.Res("DangerBrush"), TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed, Margin = V.Space(top: 8) };
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => window.DialogResult = false);
            cancel.IsCancel = true;
            var save = V.Button(Words.Get("Save preset"), (s, e) =>
            {
                string problem = S.PortablePresetProblem(name.Text) ?? savePreset(name.Text);
                if (problem == null) window.DialogResult = true;
                else
                {
                    error.Text = problem;
                    error.Visibility = Visibility.Visible;
                    name.Focus();
                }
            }, "Primary");
            save.IsDefault = true;
            Dialogs.Fill(window, 340, new UIElement[] { label, name, error }, new[] { cancel, save });
            window.Loaded += (s, e) => name.Focus();
            Dialogs.ShowModal(window);
        }
    }
}
