using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>To a screen reader one picture: what looks like a button in it is none.</summary>
    sealed class PicturePeer : FrameworkElementAutomationPeer
    {
        internal PicturePeer(FrameworkElement picture) : base(picture) { }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override List<AutomationPeer> GetChildrenCore() => null;
    }

    /// <summary>A small SpaceTide made of the parts the real one is made of, so it always looks as the theme set now does.</summary>
    sealed class LookPreview : DockPanel
    {
        /// <summary>The page that shows; kept while the app runs, for the next look at a theme.</summary>
        static int _page = 1;
#if TESTS
        /// <summary>Its tab is clicked: 0 Overview, 1 Disk usage, -1 Disk changes.</summary>
        internal void ClickForTest(int page) => Show(page);
#endif
        readonly bool _small;

        /// <summary>The first pages, as the title row and the list at the side name them, with the colors of Page icon colors.</summary>
        internal static readonly (string Name, string Icon, string Ink)[] Pages =
        {
            ("Overview", "IcHome", "ItemInkDocuments"), ("Disk usage", "IcTreemap", "ItemInkCode"), ("Rename", "IcLabel", "ItemInkDocuments"),
            ("Copy / Move", "IcCopy", "ItemInkCode"), ("Delete", "IcTrash", "ItemInkVideo"), ("Cleanup", "IcBroom", "ItemInkArchives"),
        };
        const int Changes = -1;

        public LookPreview(bool small)
        {
            _small = small;
            SetResourceReference(BackgroundProperty, "Bg");
            AutomationProperties.SetName(this, Words.Get("Preview"));
            Show(_page);
        }

        /// <summary>The first of its tabs, Disk usage and the page Disk changes: what the theme's colors do in each.</summary>
        void Show(int page)
        {
            _page = page;
            Children.Clear();
            bool small = _small;
            void Add(FrameworkElement part)
            {
                SetDock(part, Dock.Top);
                part.IsHitTestVisible = Children.Count == 0;   // (of all of it only the tabs, the first line, are clicked)
                Children.Add(part);
            }
            var place = V.Text("Windows (C:)", weight: FontWeights.SemiBold);
            place.Margin = V.Space(left: 8, right: 8);
            var drive = V.Icon("ItemDrive", 14, V.Res("Text2"));
            drive.Margin = V.Space(top: 1, bottom: -1);   // (on the middle of the letters)
            var bar = Line(null, drive, place, Menu("Filters", "IcFilter"), Menu("Columns", "IcColumns"));
            var copy = V.Button(Words.Get("Copy"), (s, e) => { }, "Primary");
            copy.Margin = V.Space(left: 8);
            copy.VerticalAlignment = VerticalAlignment.Center;
            Border Open(int at)
            {
                var tab = Tab(at, at == page);
                tab.Cursor = System.Windows.Input.Cursors.Hand;
                if (tab.Background == null) tab.Background = Brushes.Transparent;   // (all of it takes the click)
                tab.MouseLeftButtonDown += (s, e) => { if (at != _page) Show(at); };
                return tab;
            }
            Add(Line("TitleFill", Open(0), Open(1), Open(Changes)));
            if (page == 0)
            {
                Add(Lined(new UniformGrid { Rows = 1, Children = { Tank('C', 0.31, "Windows (C:)"), Tank('D', 0.68, "Data (D:)"), Tank('E', 0.93, "Backup (E:)") } }, new Thickness(0, Pane.Line, 0, 0)));
                return;
            }
            if (page == Changes)
            {
                Add(Lined(SettingsView.RecordSample(small), new Thickness(0, Pane.Line, 0, 0)));
                return;
            }
            var settings = Settings.Current;
            var chart = new ChartPreview(settings.Chart, settings.ChartDisplays[0]?[(int)settings.Chart] ?? default);
            if (small)
            {
                // the same, the map beside the rows and no more than there is room for
                var map = Map(chart);
                Grid.SetColumn(map, 1);
                Add(new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() }, Children = { Section(true, bar, Rows(3)), map } });
            }
            else
            {
                Add(Section(false, bar, Rows(5)));
                chart.Height = 176;
                Add(Map(chart));
                Add(Lined(Line("TitleFill", V.Text(Words.Get("Examples"), weight: FontWeights.SemiBold)), new Thickness(0, Pane.Line, 0, 0)));
                var values = V.Segments("preview", 0, v => { }, (Words.Get("Size"), 0), (Words.Get("Files"), 1));
                var on = new CheckBox { IsChecked = true, Content = Words.Get("Selected"), Margin = V.Space(right: 16) };
                Add(Line(null, on, new CheckBox { Content = Words.Get("Not selected"), Margin = V.Space(right: 16) }, values));
                Add(PreviewMotion.Show(new ProgressBar { Value = 47, Margin = V.Space(12, 4, 12, 4) }));
                TextBlock Word(string text, string ink)
                {
                    var word = V.Text(text, brush: V.Res(ink));
                    word.Margin = V.Space(right: 14);
                    return word;
                }
                Add(Line(null, PreviewMotion.Show(new Control { Style = V.StyleOf("TaskIndicator"), Width = 16, Height = 16, Margin = V.Space(right: 8) }),
                    Word(Format.Percent(0.47, 0), "Text"), Word("138 MB/s", "Text2"), Word("+" + 51.0.ToString("0.0") + " GB", "DangerText"), Word(8.49.ToString("0.00") + " GB", "Success"), Word("2", "Warning")));
                Add(Line(null, V.Button(Words.Get("Cancel"), (s, e) => { }), copy));
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new PicturePeer(this);

        /// <summary>A drive as Overview shows it: how full it is, in the colors of the water.</summary>
        static FrameworkElement Tank(char letter, double used, string name)
        {
            var share = V.Text(Format.Percent(used, 0), size: 15, weight: FontWeights.SemiBold);
            share.HorizontalAlignment = HorizontalAlignment.Center;
            share.VerticalAlignment = VerticalAlignment.Center;
            var label = V.Text(name);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = V.Space(top: 8);
            return new StackPanel { Margin = V.Space(8, 14, 8, 12), Children = { new WaterGauge(letter, used, share) { Width = 96, Height = 96 }, label } };
        }

        /// <summary>A section of the page: its parts under each other, and the dark lines that end it.</summary>
        static Pane Section(bool beside, params FrameworkElement[] parts)
        {
            var all = new DockPanel();
            foreach (var part in parts)
            {
                if (part != parts[parts.Length - 1]) SetDock(part, Dock.Top);
                all.Children.Add(part);
            }
            return new Pane { Child = Lined(all, new Thickness(0, Pane.Line, beside ? Pane.Line : 0, 0)) };
        }

        static Border Lined(UIElement part, Thickness lines)
        {
            var frame = new Border { BorderThickness = lines, Child = part };
            frame.SetResourceReference(Border.BorderBrushProperty, "SectionLine");
            return frame;
        }

        /// <summary>The map on the ground of the page, a slim edge round it.</summary>
        static Border Map(ChartPreview chart)
        {
            chart.Margin = new Thickness(8);
            return Lined(chart, new Thickness(0, Pane.Line, 0, 0));
        }

        /// <summary>A list with its icons, bars and row height, the second row chosen.</summary>
        internal static StackPanel Rows(int count)
        {
            var rows = new StackPanel();
            foreach (var (name, kind, share, size, folder) in new[]
            {
                ("Users", FileCategory.Folder, 1, 206, true), ("Videos", FileCategory.Video, 0.62, 128, true), ("Pictures", FileCategory.Images, 0.24, 49.4, true),
                ("Budget.xlsx", FileCategory.Documents, 0.11, 22.7, false), ("Songs.zip", FileCategory.Archives, 0.06, 12.4, false), ("Games", FileCategory.Apps, 0.03, 6.2, true),
            })
                if (rows.Children.Count < count) rows.Children.Add(Row(name, kind, share, size, kind == FileCategory.Video, folder));
            return rows;
        }

        /// <summary>Parts side by side.  What has no room is not there, instead of cut: it stands on a second line, out of sight.</summary>
        static Border Line(string back, params FrameworkElement[] parts)
        {
            double height = back == "TitleFill" ? 30 : 40;
            var row = new WrapPanel { ItemHeight = height, VerticalAlignment = VerticalAlignment.Top };
            foreach (var part in parts)
            {
                part.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(part);
            }
            var line = new Border { Height = height, Padding = V.Space(left: back == "TitleFill" ? 0 : 12, right: 4), Child = row };
            if (back != null) line.SetResourceReference(Border.BackgroundProperty, back);
            return line;
        }

        internal static Border Tab(int page, bool open, bool atSide = false)
        {
            var (word, icon, ink) = page == Changes ? ("Disk changes", "IcHistory", "ItemInkDocuments") : Pages[page];
            var name = V.Text(Words.Get(word), brush: V.Res(open ? "OnPick" : "Text2"), weight: open ? FontWeights.SemiBold : FontWeights.Normal);
            name.VerticalAlignment = VerticalAlignment.Center;
            var parts = new StackPanel { Orientation = Orientation.Horizontal, Children = { name } };
            if (atSide || Settings.Current.TabIcons)
            {
                name.Margin = V.Space(left: 7);
                var colors = Settings.Current.SidebarIcons;
                parts.Children.Insert(0, V.Icon(icon, 14, V.Res(open ? "OnPick" : colors == SidebarColors.Neutral ? "Text2" : colors == SidebarColors.Accent ? "AccentHover" : ink)));
            }
            var tab = new Border { Padding = V.Space(left: 12, right: 12), Height = 30, Child = parts };
            if (open) tab.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
            return tab;
        }

        static Button Menu(string word, string icon)
        {
            var menu = V.Button(Words.Get(word), (s, e) => { }, "HeadMenu");
            menu.SetResourceReference(TagProperty, icon);
            return menu;
        }

        static Border Row(string name, FileCategory kind, double share, double size, bool chosen, bool folder)
        {
            long changed = ShareBars.Example((int)kind % 4);
            var content = new DockPanel { Margin = V.Space(8, 2, 12, 2) };
            var figure = V.Text(size.ToString("0.0") + " GB", weight: FontWeights.SemiBold);
            figure.MinWidth = 58;
            figure.TextAlignment = TextAlignment.Right;
            DockPanel.SetDock(figure, Dock.Right);
            content.Children.Add(figure);
            if (!ShareBars.BehindRows)
            {
                var column = new FolderShareBar { TotalFraction = share, Kind = kind, Depth = folder ? 1 : 2, Changed = changed, Width = 90, Height = 16, Margin = V.Space(left: 10, right: 14) };
                DockPanel.SetDock(column, Dock.Right);
                content.Children.Add(column);
            }
            // The sample Users folder has mostly small documents, with no one type dominating its size.
            var contents = kind == FileCategory.Folder && Settings.Current.FolderColors == FolderColoring.Count ? FileCategory.Documents : kind;
            content.Children.Add(new ItemIcon { Symbol = folder ? ItemSymbol.FolderFilledWith(contents) : ItemSymbol.File(kind), Margin = V.Space(right: 6) });
            content.Children.Add(V.Text(Words.Get(name)));
            var room = new Border { Child = content };
            room.SetResourceReference(Border.PaddingProperty, "RowPadding");
            var bar = new RowBar { Share = share };
            if (!ShareBars.BehindRows) bar.Visibility = Visibility.Collapsed;
            else if (chosen) bar.SetResourceReference(RowBar.InkProperty, "PickShare");
            else bar.Ink = ShareBars.Row(folder ? 1 : 2, kind, changed);
            var row = new Border { Child = new Grid { Children = { bar, room } } };
            if (chosen)
            {
                row.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
                row.SetResourceReference(StyleProperty, "PickedRow");
            }
            return row;
        }
    }

    /// <summary>A look at the size of a stamp: its title row, a list with one row chosen, and a map.</summary>
    sealed class LookSample : FrameworkElement
    {
        readonly Theme.Palette _look;

        public LookSample(Theme.Palette look)
        {
            _look = look;
            Height = 76;
            HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        protected override Size MeasureOverride(Size room) => new Size(double.IsInfinity(room.Width) ? 104 : room.Width, Height);

        protected override void OnRender(DrawingContext dc)
        {
            var p = _look;
            double width = ActualWidth, height = ActualHeight, list = Math.Round(width * 0.56);
            void Fill(uint color, double x, double y, double w, double h, double round = 0) =>
                dc.DrawRoundedRectangle(new SolidColorBrush(Visuals.FromArgb(color)), null, new Rect(x, y, Math.Max(0, w), h), round, round);
            Fill(p.Bg, 0, 0, width, height);
            Fill(p.Accent, 5, 3, 4, 4, 2);
            Fill(p.Bar, 26, 0, 22, 10);
            Fill(p.Text, 30, 4, 14, 2);
            Fill(p.Muted, 54, 4, 14, 2);
            Fill(p.Bar, 0, 10, width, 12);
            Fill(p.Text, 5, 15, 20, 2);
            Fill(p.Well, 32, 12, width - 62, 8, Math.Min(p.Corner, 3));
            var (back, line) = Theme.PlateOf(p, p.Shape);
            double corner = p.Shape == ButtonShape.Pill ? 4 : Math.Min(p.Corner, 3);
            dc.DrawRoundedRectangle(back, new Pen(line, 1), new Rect(width - 24.5, 12.5, 19, 7), corner, corner);
            Fill(p.Text2, width - 21, 15, 12, 2);
            Fill(p.Card, 0, 22, list, height - 22);
            var kinds = new[] { FileCategory.Other, FileCategory.Video, FileCategory.Images, FileCategory.Archives, FileCategory.Documents };
            double[] shares = { 0.9, 0.62, 0.4, 0.26, 0.12 };
            for (int i = 0; i < kinds.Length; i++)
            {
                double y = 23 + i * 10.6;
                bool chosen = i == 1;
                uint color = p.Of(kinds[i]);
                if (chosen) Fill(p.Selection, 0, y, list, 10);
                Fill(chosen ? p.PickShare : Theme.BarGround(p, color, p.Light ? 0.26 : 0.34), 0, y, list * shares[i], 10);
                Fill(Theme.ItemInk(p, kinds[i]), 5, y + 3, 5, 4);
                Fill(chosen ? p.OnPick : p.Text2, 13, y + 4, 22 - i * 2, 2);
                Fill(chosen ? p.OnPick : p.Text2, list - 16, y + 4, 11, 2);
            }
            // the map, and the page's main button under it
            double at = list + 5, room = width - at - 5, half = Math.Round(room * 0.58);
            Fill(p.Of(FileCategory.Video), at, 26, half - 1, 33);
            Fill(p.Of(FileCategory.Images), at + half, 26, room - half, 17);
            Fill(p.Of(FileCategory.Archives), at + half, 44, room - half, 15);
            Fill(p.ButtonFill, at + room - 26, height - 13, 26, 8, corner);
            Fill(p.ButtonInk, at + room - 21, height - 10, 16, 2);
        }
    }

    /// <summary>A folder and two files as they are marked in a list.</summary>
    sealed class MarkSample : FrameworkElement
    {
        readonly ItemMarks _marks;

        public MarkSample(ItemMarks marks)
        {
            _marks = marks;
            Width = marks == ItemMarks.None ? 50 : 62;
            Height = 16;
            FlowDirection = FlowDirection.LeftToRight;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_marks == ItemMarks.None)
            {
                foreach (double y in new[] { 3d, 11 }) dc.DrawRoundedRectangle(V.Res("Text2"), null, new Rect(0, y, y < 5 ? 50 : 34, 3), 1.5, 1.5);
                return;
            }
            var symbols = new[] { ItemSymbol.ForPath("Sample", true), ItemSymbol.File(FileCategory.Images), ItemSymbol.File(FileCategory.Documents) };
            for (int i = 0; i < symbols.Length; i++)
            {
                dc.PushTransform(new TranslateTransform(i * 23, 0));
                ItemIcon.Draw(dc, symbols[i], symbols[i].Fill, _marks);
                dc.Pop();
            }
        }
    }

    /// <summary>A row of a list with the size of its item shown one way.</summary>
    sealed class BarSample : FrameworkElement
    {
        readonly RowBars _kind;

        public BarSample(RowBars kind)
        {
            _kind = kind;
            Width = 72;
            Height = 22;
        }

        protected override void OnRender(DrawingContext dc)
        {
            const double share = 48;
            if (_kind == RowBars.Column) dc.DrawRoundedRectangle(V.Res("ItemInkVideo"), null, new Rect(40, 8, 26, 6), 3, 3);
            else RowBar.Draw(dc, _kind, V.Res(_kind == RowBars.Line ? "ItemInkVideo" : "RowBarVideo"), share, 0, 22);
            dc.DrawRoundedRectangle(V.Res("Text"), null, new Rect(6, 9.5, _kind == RowBars.Column ? 26 : 34, 3), 1.5, 1.5);
        }
    }
}
