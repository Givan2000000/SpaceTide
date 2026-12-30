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
        /// <summary>Where the colors of a chart come from, in a sentence.</summary>
        static string ColorSource(ChartKind kind)
        {
            var appearance = S.Appearance(kind);
            return !appearance.Chosen ? appearance.OfLook ? string.Format(Words.Get("Uses the colors of your theme, {0}."), Words.Get(Theme.Look.Name)) : Words.Get("This chart comes with its own colors.") :
                appearance.Theme == ChartTheme.Custom && appearance.SelectedPreset == null ? Words.Get("Uses your own colors instead of the theme’s.") :
                string.Format(Words.Get("Uses {0} instead of your theme’s colors."), appearance.SelectedPreset ?? Words.Get(appearance.Theme == ChartTheme.Contrast ? "High contrast" : appearance.Theme.ToString()));
        }

        /// <summary>Has the page of a chart draw it as it is now.</summary>
        void ChartChanged(ChartKind kind)
        {
            if (kind >= 0) _main.GetView<ExploreView>("explore").ChartAppearanceChanged(kind);
            else if (PageCharts.ShapeOf(kind) != null) TideLook.Tell();
            else if (!PageCharts.Of(kind).Map && Theme.Apply(S.Theme)) _main.Recolor();   // (a map looks when its page is opened)
        }

        /// <param name="lit">The rows for the shading and the light of a treemap.</param>
        /// <param name="shows">Those for what else is on it.</param>
        void AddPaletteRows(ChartKind kind, List<FrameworkElement> rows, List<FrameworkElement> lit, List<FrameworkElement> shows)
        {
            var chart = PageCharts.Of(kind);
            var appearance = S.Appearance(kind);
            string name = PageCharts.NameOf(kind);
            bool map = kind == ChartKind.Treemap || chart?.Map == true;
            var swatches = new WrapPanel { MaxWidth = 410 };
            var source = V.Text("", "Caption");   // (where the colors come from)
            source.FontSize = 12;
            source.TextWrapping = TextWrapping.Wrap;
            source.Margin = V.Space(top: -4, bottom: 10);
            void PaintSwatches()
            {
                var colours = appearance.EditorColours;
                FillSwatches(chart == null ? kind == ChartKind.FolderMap ? FolderMapChart.LevelCount : 12 : chart.ColorsIn(appearance.Coloring));
                for (int i = 0; i < swatches.Children.Count; i++)
                {
                    var button = (Button)swatches.Children[i];
                    var parts = (StackPanel)button.Content;
                    var image = (Image)parts.Children[0];
                    string part = chart?.PartName(appearance.Coloring, i);
                    // (a few parts have their names beside their colors)
                    var words = (TextBlock)parts.Children[1];
                    words.Visibility = part != null && swatches.Children.Count < 12 ? Visibility.Visible : Visibility.Collapsed;
                    words.Text = part;
                    if (map) image.Source = TreemapChart.Swatch(colours[i], appearance);
                    else
                    {
                        var ink = new SolidColorBrush(Visuals.FromArgb(colours[i]));
                        image.Source = new DrawingImage(new GeometryDrawing(ink, null, new RectangleGeometry(new Rect(0, 0, 23, 18), 2, 2)));
                    }
                    string slot = part ?? (kind == ChartKind.FolderMap ? string.Format(Words.Get("Level {0}"), i) :
                        appearance.Mode == ColorMode.Type ? ChartAppearance.SlotName(i, Words.Get) :
                        appearance.Mode == ColorMode.Age && i < Core.FileTypes.AgeBucketNames.Length ? Words.Get(Core.FileTypes.AgeBucketNames[i])
                        : string.Format(Words.Get("Palette color {0}"), i + 1));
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
                ChartChanged(kind);
                Repaint();
            }

            _refreshChartEditor = Repaint;
            // The colors a chart comes with are the first ones: those of the app's theme, but for the folder map, which has its own.
            var options = new List<(string Name, ChartTheme Theme)> { (Words.Get(kind == ChartKind.FolderMap ? "Default" : "Same as theme"), map ? ChartTheme.Tide : ChartTheme.Original) };
            if (!map && kind >= 0) options.Add((Words.Get("Tide"), ChartTheme.Tide));   // (on the pages it would be the first one again)
            options.AddRange(new[] { (Words.Get("Prism"), ChartTheme.Prism), (Words.Get("Lagoon"), ChartTheme.Lagoon), (Words.Get("Ember"), ChartTheme.Ember),
                (Words.Get("Rainbow"), ChartTheme.Rainbow), (Words.Get("Vivid"), ChartTheme.Vivid), (Words.Get("Aurora"), ChartTheme.Aurora), (Words.Get("Meadow"), ChartTheme.Meadow),
                (Words.Get("Autumn"), ChartTheme.Autumn), (Words.Get("Sandstone"), ChartTheme.Sandstone), (Words.Get("Pastel"), ChartTheme.Pastel), (Words.Get("Slate"), ChartTheme.Slate),
                (Words.Get("High contrast"), ChartTheme.Contrast), (Words.Get("Classic"), ChartTheme.Classic), (Words.Get("Custom"), ChartTheme.Custom) });
            FrameworkElement Sample(uint[] colors) => PaletteSample(colors, chart != null && appearance.Coloring == ChartColoring.Change ? chart.ColorsIn(ChartColoring.Change) : 0);
            var themes = Tiles("treemap-theme", 74, appearance.Theme, value =>
            {
                if (value == appearance.Theme && appearance.SelectedPreset == null) return;
                appearance.SelectTheme(value);
                RefreshChart();
            }, options.Select(o => (o.Name, o.Theme, Sample(o.Theme == ChartTheme.Custom ? appearance.EditorColours : appearance.ColoursOf(o.Theme)))), even: true);
            var custom = (RadioButton)themes.Children[themes.Children.Count - 1];

            var presetActions = PresetButtons(chart == null ? kind.ToString() : chart.Key.Replace('.', '-'), appearance.PresetNames, () => appearance.SelectedPreset,
                name => { appearance.SelectPreset(name); ShowNamedPalette(); }, name =>
                {
                    string error = appearance.SavePreset(name);
                    if (error == null) ShowNamedPalette();
                    return error;
                }, DeletePalette, out var showPreset, chart: true);

            // A color mode with colors of its own shows Custom, the others the theme of the chart; the first and the last sample follow the mode.
            showTheme = () =>
            {
                source.Text = ColorSource(kind);
                ((RadioButton)themes.Children[0]).Content = Sample(appearance.ColoursOf(options[0].Theme));
                custom.Content = Sample(appearance.EditorColours);
                for (int i = 0; i < options.Count; i++)
                    ((RadioButton)themes.Children[i]).IsChecked = appearance.SelectedPreset == null && options[i].Theme == appearance.Theme;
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
                foreach (var affected in changed) ChartChanged(affected);
                Repaint();
            }
            void FillSwatches(int count)   // (another color mode can have another number of them)
            {
                if (swatches.Children.Count == count) return;
                swatches.Children.Clear();
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    var words = V.Text("");
                    words.Margin = V.Space(left: 7, right: 5);
                    words.VerticalAlignment = VerticalAlignment.Center;
                    var button = new Button { MinWidth = 31, Height = 30, Padding = new Thickness(3), Margin = new Thickness(1),
                        Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Image { Width = 23, Height = 18, Stretch = Stretch.Fill }, words } } };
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
            }
            // (which chart they are for is said over them, and is searched for with them)
            void Add(FrameworkElement row, string page = null)
            {
                ((SettingRow)row).Keys += " " + name + " " + page;
                rows.Add(row);
            }
            showTheme();
            PaintSwatches();
            var colorings = Settings.ColoringsOf(kind).ToArray();
            if (colorings.Length > 1)
            {
                Add(Row("Color by", "What the colors stand for in this chart.",
                    Choice("chart-coloring", S.ChartColoringFor(kind), value =>
                    {
                        if (kind >= 0) _main.GetView<ExploreView>("explore").ChangeChartColoring(kind, value);
                        else
                        {
                            S.SetChartColoring(kind, value);
                            ChartChanged(kind);
                        }
                        Repaint();
                    }, colorings)));
            }
            Add(Wide("Colors", new StackPanel { Children = { source, themes } }), PageCharts.NameOfPage(PageCharts.PageOf(kind)));
            Add(Row("Single colors", kind == ChartKind.FolderMap
                ? "One color for each folder level. Click one to change it."
                : "Click a color to change it.", swatches));
            Add(Row("Shared color presets", "Save the colors you like and use them for any chart.", presetActions));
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
            lit.Add(Row("Treemap gradient", "How the boxes are shaded.", gradients));
            lit.Add(Row("Treemap gradient strength", null, strength));
            lighting = AddLightingRows(appearance, lit, RefreshChart);
            shows.Add(Row("Treemap folder names", "Gives folder names a line of their own above their files.",
                Toggle(appearance.Headings, v => { appearance.Headings = v; RefreshChart(); })));
            if (kind == PageCharts.Changed) return;   // (what changed is no whole drive)
            shows.Add(Row("Treemap free space", "Shows how much room is left when you look at a whole drive.",
                Toggle(appearance.FreeSpace, v => { appearance.FreeSpace = v; RefreshChart(); })));
            shows.Add(Row("Treemap unaccounted space", "Space Windows uses outside your files, such as restore points.",
                Toggle(appearance.OtherSpace, v => { appearance.OtherSpace = v; RefreshChart(); })));
            if (kind < 0) return;
            shows.Add(Row("Treemap legend", "Shows what each color means.",
                Toggle(S.TreemapLegend, v => { S.TreemapLegend = v; RefreshChart(); })));
        }

        /// <param name="parts">So many colors, the first ones, are all that is used; 0: some of the twelve.</param>
        static FrameworkElement PaletteSample(uint[] colors, int parts = 0)
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(top: 7, bottom: 7) };
            int first = parts == 0 ? 1 : 0, count = parts == 0 ? 5 : Math.Min(parts, 6);
            for (int i = first; i < first + count; i++) strip.Children.Add(new Border { Width = 60 / count, Height = 20, Background = new SolidColorBrush(Visuals.FromArgb(colors[i])) });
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
