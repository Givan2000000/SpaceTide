using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        internal static readonly uint[] AccentChoices = { 0xFF6FB0E6, 0xFF8F93FF, 0xFFC792FF, 0xFFFF8CC6, 0xFFFFB054, 0xFF7BE38E, 0xFF5FE0E0 };

        /// <summary>Theme: its colors and shapes, what someone changes about them, and the icons.</summary>
        void AddTheme(Panel page)
        {
            page.Children.Add(Section("Choose a theme",
                Row("My presets", null, PresetButtons("Theme", S.ThemePresets.Keys, () => S.SelectedThemePreset, name =>
                {
                    bool wasClassic = S.UseClassicLayout;
                    S.SelectThemePreset(name);
                    S.Save();
                    if (wasClassic != S.UseClassicLayout) _main.ApplyLayout(redraw: false);
                    ThemeChanged();
                }, name =>
                {
                    string error = S.SaveThemePreset(name);
                    if (error == null) { S.Save(); Dispatcher.BeginInvoke(new Action(Rebuild)); }
                    return error;
                }, name =>
                {
                    S.ThemePresets.Remove(name);
                    S.Save();
                    Rebuild();
                }, out _)),
                Row("Light or dark", null,
                    Choice("theme", S.Theme, v =>
                    {
                        bool wasClassic = S.UseClassicLayout;
                        S.Theme = v;
                        S.ThemeChosen = true;
                        if (wasClassic != S.UseClassicLayout) _main.ApplyLayout(redraw: false);
                        ThemeChanged();   // the themes to choose from are the dark ones or the light ones
                    }, (Words.Get("Dark"), ThemeMode.Dark), (Words.Get("Light"), ThemeMode.Light), (Words.Get("Classic"), ThemeMode.Classic), (Words.Get("Classic dark"), ThemeMode.ClassicDark), (Words.Get("Same as Windows"), ThemeMode.System))),
                // those of the side that shows (both when Windows decides)
                S.Theme == ThemeMode.Light || S.WindowsTheme ? null : Wide("Dark theme", Looks(false)),
                S.Theme == ThemeMode.Dark || S.WindowsTheme ? null : Wide("Light theme", Looks(true)),
                Row("Color-blind mode", "Files, charts and warnings in colors that are easy to tell apart.", Toggle(S.ColorBlind, v =>
                {
                    S.ColorBlind = v;
                    S.Save();
                    ThemeChanged();
                }))));

            page.Children.Add(Section("Where your theme’s colors are used", ThemeUses()));

            Theme.Palette look = Theme.Look, plain = Theme.PlainLook;
            var reset = V.Button(Words.Get("Use the theme’s own"), (s, e) =>
            {
                S.OwnAccent = S.OwnPick = S.OwnShallow = S.OwnDeep = 0;
                S.OwnShape = S.OwnCorner = -1;
                S.Save();
                ThemeChanged();
            });
            reset.IsEnabled = S.OwnLook;
            page.Children.Add(Section("Change this theme",
                Wide("Accent color", Swatches("accent", "AccentColor", S.OwnAccent, v => S.OwnAccent = v, null, plain.Accent, AccentChoices), "For progress bars and main buttons."),
                Wide("Selected items", Swatches("pick", "SelectionColor", S.OwnPick, v => S.OwnPick = v, "Aa", plain.Selection,
                    0xFF1D4A76, 0xFF433672, 0xFF6A2F55, 0xFF1F5440, 0xFF19545C, 0xFF414B57, 0xFFE9EEF3), "The color of whatever you select."),
                Wide("Shallow water", Swatches("shallow", "ShallowColor", S.OwnShallow, v => S.OwnShallow = v, null, Theme.Shallow,
                    0xFF81CAFF, 0xFF84D9ED, 0xFF82DCC4, 0xFFA6A8FF, 0xFFFFBE79), "Wave color on Overview when a drive is nearly empty."),
                Wide("Deep water", Swatches("deep", "DeepColor", S.OwnDeep, v => S.OwnDeep = v, null, Theme.Deep,
                    0xFF145790, 0xFF086E85, 0xFF126558, 0xFF534392, 0xFFFF6024, 0xFFE33828), "The waves shift toward this color as the drive fills."),
                Wide("Buttons", Tiles("buttons", 92, look.Shape, v => { S.OwnShape = (int)v; ThemeChanged(); }, new[]
                {
                    (Words.Get("Words"), ButtonShape.Plain), (Words.Get("Plates"), ButtonShape.Solid), (Words.Get("Outlined"), ButtonShape.Frame),
                    (Words.Get("Raised"), ButtonShape.Bevel), (Words.Get("Round"), ButtonShape.Pill),
                }.Select(o => (o.Item1, o.Item2, ButtonSample(o.Item2))))),
                S.UseClassicLayout ? null : Row("Corners", null, Choice("corners", new[] { 0d, 3, 5, 9 }.OrderBy(v => Math.Abs(v - look.Corner)).First(), v =>
                {
                    S.OwnCorner = (int)v;
                    ThemeChanged();
                }, (Words.Get("Square"), 0), (Words.Get("Small"), 3), (Words.Get("Normal"), 5), (Words.Get("Large"), 9))),
                Row("Original colors and shapes", null, reset)));

            page.Children.Add(Section("Icons",
                Wide("Icon theme", Tiles("icons", 92, S.Icons, v =>
                {
                    S.Icons = v;
                    IconThemes.Apply(v);
                }, ((IconTheme[])Enum.GetValues(typeof(IconTheme))).Select(v => (Words.Get(v.ToString()), v, IconSample(v))), even: true), null),
                Wide("Symbols before names", Tiles("marks", 92, S.ItemMarks, v => { S.ItemMarks = v; _main.RedrawRows(); }, new[]
                {
                    (Words.Get("Icons"), ItemMarks.Icons), (Words.Get("Badges"), ItemMarks.Badges), (Words.Get("Tiles"), ItemMarks.Tiles), (Words.Get("Dots"), ItemMarks.Dots),
                    (Words.Get("Diamonds"), ItemMarks.Diamonds), (Words.Get("None"), ItemMarks.None),
                }.Select(o => (o.Item1, o.Item2, (FrameworkElement)new MarkSample(o.Item2))), even: true), null),
                FolderColors(),
                Row("Icons of the pages", null,
                    Toggle(S.TabIcons, v =>
                    {
                        S.TabIcons = v;
                        _main.ApplySidebarColors();
                    })),
                Row("Page icon colors", null,
                    Choice("sidebaricons", S.SidebarIcons, v =>
                    {
                        S.SidebarIcons = v;
                        _main.ApplySidebarColors();
                    }, (Words.Get("Neutral"), SidebarColors.Neutral), (Words.Get("Accent"), SidebarColors.Accent), (Words.Get("Multicolor"), SidebarColors.Multicolor)))));

            page.Children.Add(Section("Rows of a list",
                S.UseClassicLayout ? null : Wide("Size bars", Tiles("rowbars", 92, S.RowBars, v => { S.RowBars = v; _main.RedrawRows(); }, new[]
                {
                    (Words.Get("Behind the row"), RowBars.Behind), (Words.Get("Line below"), RowBars.Line), (Words.Get("Striped"), RowBars.Stripes),
                    (Words.Get("Own column"), RowBars.Column), (Words.Get("None"), RowBars.None),
                }.Select(o => (o.Item1, o.Item2, (FrameworkElement)new BarSample(o.Item2)))), "The bars behind the names in lists."),
                Row("Bar color", null,
                    Choice("bars", S.Bars, v =>
                    {
                        S.Bars = v;
                        _main.RedrawRows();
                        Dispatcher.BeginInvoke(new Action(Rebuild));   // the levels' colors are only asked for while they show
                    }, (Words.Get("By kind"), BarColoring.Kinds),
                        (Words.Get("By size"), BarColoring.Size), (Words.Get("By age"), BarColoring.Age), (Words.Get("By folder level"), BarColoring.Levels),
                        (S.WindowsTheme ? Words.Get("Theme colors") : Words.Get("Accent color"), BarColoring.Accent))),
                S.Bars != BarColoring.Levels ? null : Row("Level colors", "The first one is for the top folder.", LevelColors()),
                Row("Row height", null, Choice("rowroom", S.RowRoom, v =>
                {
                    S.RowRoom = v;
                    LayoutMetrics.Apply();
                }, (Words.Get("Compact"), RowRoom.Compact), (Words.Get("Standard"), RowRoom.Standard), (Words.Get("Roomy"), RowRoom.Roomy)))));
        }

        /// <summary>What takes its colors from the theme unless it is given others, each with the way to where that is done.</summary>
        FrameworkElement[] ThemeUses()
        {
            var charts = S.PagesWithOwnColors.ToArray();
            void Edit(ChartKind kind)
            {
                _editingChart = kind;
                ShowCard("charts", "Customize a chart");
            }
            return new[]
            {
                ColorsOf("Charts", charts.Length > 0, () => Edit(charts.Length > 0 ? charts[0] : S.Chart), string.Join(", ", charts.Select(kind => PageCharts.NameOfPage(PageCharts.PageOf(kind))))),
                ColorsOf("Size bars", S.Bars == BarColoring.Levels && ShareBars.Save(S.BarLevels) != null, () => ShowCard("theme", "Rows of a list")),
                ColorsOf("Text", S.OwnText != 0 || S.OwnChartText != 0, () => ShowCard("text", "Text colors")),
                ColorsOf("Copy window", S.PasteTheme != TransferTheme.App, () => ShowCard("transfers", "Copy window")),
            };
        }

        /// <summary>One line that says whether something has the theme's colors, and the way to change that.</summary>
        FrameworkElement ColorsOf(string name, bool other, Action change, string which = null) => Leads(name,
            !other ? Words.Get("Same as theme") : string.IsNullOrEmpty(which) ? Words.Get("Other colors") : string.Format(Words.Get("Other colors: {0}"), which), change);

        FrameworkElement FolderColors()
        {
            string hint = S.FolderColors switch
            {
                FolderColoring.Contents => "Folders use the color of the file type that takes up the most space (at least 45%).",
                FolderColoring.Count => "Folders use the color of the most common file type (at least 45% of files).",
                _ => null,
            };
            var choice = Choice("folders", S.FolderColors, v =>
            {
                S.FolderColors = v;
                AppState.I.NotifyDataChanged();
                Dispatcher.BeginInvoke(new Action(Rebuild));
            }, (Words.Get("Size"), FolderColoring.Contents), (Words.Get("File count"), FolderColoring.Count), (Words.Get("One color"), FolderColoring.One));
            choice.HorizontalAlignment = HorizontalAlignment.Left;
            var colors = new WrapPanel { Margin = V.Space(top: 6) };
            void Update()
            {
                if (Theme.Apply(S.Theme)) _main.Recolor();
                AppState.I.NotifyDataChanged();
                RefreshPreview();
            }
            void Swatch(FileCategory kind)
            {
                bool plain = kind == FileCategory.Folder;
                string label = Words.Get(plain ? "Folder icon" : FileTypes.ShortName(kind));
                var chip = ColourButton(label, () => S.FolderInks[(int)kind], plain || kind == FileCategory.Other ? "FolderIcon" : "ItemInk" + kind,
                    ink => { S.FolderInks[(int)kind] = ink; Update(); }, named: true);
                AutomationProperties.SetAutomationId(chip, "FolderInk-" + kind);
                chip.Margin = V.Space(right: 4, bottom: 4);
                colors.Children.Add(chip);
            }
            Swatch(FileCategory.Folder);
            if (S.FolderColors != FolderColoring.One)
                foreach (var kind in FileTypes.All) Swatch(kind);
            var reset = V.Button(Words.Get("Reset"), (s, e) =>
            {
                if (S.FolderColors == FolderColoring.One) S.FolderInks[(int)FileCategory.Folder] = 0;
                else Array.Clear(S.FolderInks, 0, S.FolderInks.Length);
                Update();
                S.Save();
                Build();
            });
            AutomationProperties.SetAutomationId(reset, "ResetFolderColors");
            reset.Margin = V.Space(left: 10);
            var options = new WrapPanel { Children = { choice, reset } };
            return Wide("Folder colors", new StackPanel { Children = { options, colors } }, hint, aboutBelow: true);
        }

        /// <summary>The color of each level of folders, and the way back to the theme's own.</summary>
        FrameworkElement LevelColors()
        {
            var levels = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < ShareBars.LevelCount; i++)
            {
                int level = i;
                levels.Children.Add(ColourButton(ShareBars.LevelName(level), () => ShareBars.LevelColour(level), "Accent", color =>
                {
                    ShareBars.SetLevel(level, color);
                    _main.RedrawRows();
                    RefreshPreview();
                }));
            }
            var reset = V.Button(Words.Get("Reset"), (s, e) =>
            {
                ShareBars.ResetLevels();
                _main.RedrawRows();
                S.Save();
                Build();
            });
            AutomationProperties.SetName(reset, Words.Get("Reset level colors"));
            return Pair(levels, reset);
        }

        /// <summary>Puts the theme as it is set now in place, and makes this page again: its samples are drawn in the theme.</summary>
        void ThemeChanged()
        {
            if (Theme.Apply(S.Theme)) _main.Recolor();   // every page takes the new colors where it is, this one too
            Dispatcher.BeginInvoke(new Action(Rebuild));
        }

        FillPanel Looks(bool light)
        {
            string chosen = Theme.Find(light, light ? S.LightTheme : S.DarkTheme).Name;
            var tiles = Tiles(light ? "looklight" : "lookdark", 104, chosen, name =>
            {
                if (light) S.LightTheme = name; else S.DarkTheme = name;
                S.Save();   // hands the names to Theme as well
                ThemeChanged();
            }, Theme.Looks(light).Select(look => (Words.Get(look.Name), look.Name, (FrameworkElement)new LookSample(look))), even: true);
            for (int i = 0; i < tiles.Children.Count; i++) ((FrameworkElement)tiles.Children[i]).ToolTip = Words.Get(Theme.Looks(light)[i].About);
            return tiles;
        }

        /// <summary>Colors to choose from, each always in its place: some that go with every theme (ocean blue first), those somebody added,
        /// and last the theme's own where it is none of them.</summary>
        FrameworkElement Swatches(string group, string setting, uint current, Action<uint> set, string letters, uint own, params uint[] colors)
        {
            var row = new WrapPanel();
            S.AddedColors.TryGetValue(setting, out var added);
            added ??= new uint[0];
            bool Offered(uint color) => color == own || Array.IndexOf(colors, color) >= 0;
            void Keep(uint color)   // (the oldest goes when there is no more room)
            {
                if (Offered(color) || Array.IndexOf(added, color) >= 0) return;
                S.AddedColors[setting] = added = added.Skip(Math.Max(0, added.Length + 1 - Settings.MostAdded)).Concat(new[] { color }).ToArray();
            }
            // A preset may supply a color the user removed from the library. Show it while active without saving it again.
            var visible = current != 0 && !Offered(current) && !added.Contains(current)
                ? added.Concat(new[] { current }) : added;
            void Choose(uint color)
            {
                set(color);
                S.Save();
                ThemeChanged();
            }
            RadioButton Add(uint color, string name)
            {
                uint value = color == own ? 0 : color;
                var swatch = new RadioButton { Style = V.StyleOf("Swatch"), GroupName = "settings-" + group, Background = new SolidColorBrush(Visuals.FromArgb(color)), IsChecked = color == (current == 0 ? own : current), ToolTip = name };
                if (letters != null) swatch.Content = new TextBlock { Text = letters, FontWeight = FontWeights.SemiBold, Foreground = Theme.LettersOn(color) };
                AutomationProperties.SetName(swatch, name);
                swatch.Checked += (s, e) => Choose(value);
                row.Children.Add(swatch);
                return swatch;
            }
            string Name(uint color) => "#" + (color & 0xFFFFFF).ToString("X6");
            string Said(uint color) => color == own ? Words.Get("The theme’s own") : Name(color);
            foreach (uint color in colors) Add(color, Said(color));
            foreach (uint color in visible)
            {
                if (Array.IndexOf(colors, color) >= 0) continue;
                var swatch = Add(color, Said(color));
                void Remove()
                {
                    S.AddedColors[setting] = added.Where(c => c != color).ToArray();
                    Choose(color == current ? 0 : current);
                }
                swatch.ToolTip = Name(color) + "\n" + Words.Get("Right-click to remove it.");
                var remove = new MenuItem { Header = Words.Get("Remove this color"), InputGestureText = Words.Get("Del"), Icon = V.Icon("IcTrash", 14, V.Res("Text2")) };
                remove.Click += (s, e) => Remove();
                swatch.ContextMenu = new ContextMenu { Items = { remove } };
                swatch.KeyDown += (s, e) =>
                {
                    if (e.Key != System.Windows.Input.Key.Delete) return;
                    e.Handled = true;
                    Remove();
                };
            }
            if (!colors.Contains(own) && !added.Contains(own)) Add(own, Said(own));
            var other = V.Button(null, (s, e) =>
            {
                var dialog = new ColourDialog { Colour = current != 0 ? current : own };
                if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
                Keep(dialog.Colour);
                Choose(dialog.Colour == own ? 0 : dialog.Colour);
            }, "IconButton", "IcPlus");
            other.ToolTip = Words.Get("Choose any color…");
            AutomationProperties.SetName(other, Words.Get("Choose any color…"));
            AutomationProperties.SetAutomationId(other, setting + "Add");
            row.Children.Add(other);
            return row;
        }

        static FrameworkElement ButtonSample(ButtonShape shape)
        {
            var (back, line) = Theme.PlateOf(Theme.Look, shape);
            var arrow = V.Icon("IcChevronDown", 9, V.Res("Text2"));
            arrow.Margin = V.Space(left: 6, top: 1, bottom: -1);
            return new Border
            {
                Background = back, BorderBrush = line, BorderThickness = new Thickness(shape == ButtonShape.Pill ? 0 : 1), Padding = V.Space(9, 2, 8, 4), Margin = V.Space(6, 7, 6, 7),
                CornerRadius = new CornerRadius(shape == ButtonShape.Pill ? 12 : S.UseClassicLayout ? 0 : Theme.Look.Corner),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { V.Text(Words.Get("Sort")), arrow } },
            };
        }

        static FrameworkElement IconSample(IconTheme style)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight };
            foreach (var (key, ink) in new[] { ("IcHome", "Text2"), ("ItemFolder", "FolderIcon"), ("ItemImages", "ItemInkImages"), ("IcTrash", "Text2") })
                row.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = IconThemes.Sample(style, key), Width = 16, Height = 16, Stretch = Stretch.Uniform, Fill = V.Res(ink), Margin = V.Space(3, 0, 3, 0)
                });
            return row;
        }
    }
}
