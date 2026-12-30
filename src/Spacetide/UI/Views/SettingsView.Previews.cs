using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // What the settings of each section change, as it is now: drawn with the parts the program itself is made of, and made
    // again after each change. Nothing in it is a setting, and nothing of it is kept while it is not seen.
    public sealed partial class SettingsView
    {
        /// <summary>One thing the settings change, in a frame, under its name.</summary>
        static FrameworkElement Scene(string name, FrameworkElement content, FrameworkElement action = null, bool besideAction = false)
        {
            var parts = new DockPanel { Margin = V.Space(bottom: 6) };
            if (name != null)
            {
                var head = new DockPanel { Height = 30 };
                if (action != null || besideAction) head.Margin = V.Space(bottom: 6);   // keep frames in the same row level below Play
                if (action != null)
                {
                    DockPanel.SetDock(action, Dock.Right);
                    head.Children.Add(action);
                }
                var title = V.Text(Words.Get(name), "Caption");
                title.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(title);
                DockPanel.SetDock(head, Dock.Top);
                parts.Children.Add(head);
            }
            content.IsHitTestVisible = content is LookPreview;   // (its tabs are clicked)
            KeyboardNavigation.SetTabNavigation(content, KeyboardNavigationMode.None);
            var frame = new SceneFrame { Background = V.Res("Bg"), BorderThickness = new Thickness(1), Child = new Decorator { Child = content } };
            frame.SetResourceReference(Border.BorderBrushProperty, "WindowEdge");
            parts.Children.Add(frame);
            return parts;
        }

        // The tray, sample rows and other full-width fills must stop inside the curved outline.
        sealed class SceneFrame : LayoutBorder
        {
            internal SceneFrame() : base(8) { }

            protected override Size ArrangeOverride(Size size)
            {
                var result = base.ArrangeOverride(size);
                double radius = Math.Max(0, CornerRadius.TopLeft - BorderThickness.Left);
                var bounds = new Rect(Child.RenderSize);
                if (Child.Clip is not RectangleGeometry clip || clip.Rect != bounds || clip.RadiusX != radius)
                    Child.Clip = new RectangleGeometry(bounds, radius, radius);
                return result;
            }
        }

        /// <summary>Under each other beside the settings, or side by side over them.</summary>
        static FrameworkElement Scenes(bool small, params FrameworkElement[] scenes)
        {
            Panel all = small ? new UniformGrid { Rows = 1, Margin = V.Space(right: -14) } : new StackPanel();
            foreach (var scene in scenes)
            {
                if (scene == null) continue;
                if (small) scene.Margin = V.Space(right: 14);
                all.Children.Add(scene);
            }
            return all;
        }

        /// <summary>A few rows of a list: a sign and a name, and figures at the end. Without a sign: the names of the columns.</summary>
        static Grid Table(IEnumerable<(ItemSymbol Symbol, string Name, string[] Figures)> rows, bool compact = false)
        {
            var grid = new Grid { Margin = V.Space(14, 4, 14, 6) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            void Cell(FrameworkElement part, int column)
            {
                part.VerticalAlignment = VerticalAlignment.Center;
                while (grid.ColumnDefinitions.Count <= column) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(part, grid.RowDefinitions.Count - 1);
                Grid.SetColumn(part, column);
                grid.Children.Add(part);
            }
            foreach (var (symbol, name, figures) in rows)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(25) });
                var words = V.Text(name, symbol == null ? "Caption" : null);
                if (symbol == null) Cell(words, 0);
                else
                {
                    var icon = new ItemIcon { Symbol = symbol, Margin = V.Space(right: 7) };
                    Cell(new DockPanel { Children = { icon, words } }, 0);
                }
                for (int i = 0; i < figures.Length; i++)
                {
                    var figure = V.Text(figures[i], symbol == null ? "Caption" : "Sub");
                    if (symbol == null) figure.MaxWidth = 170;
                    figure.HorizontalAlignment = HorizontalAlignment.Right;
                    figure.Margin = V.Space(left: compact ? 7 : 18);
                    Cell(figure, i + 1);
                }
            }
            return grid;
        }

        static TextBlock Quiet(string text)
        {
            var quiet = V.Text(text, "Sub");
            quiet.TextWrapping = TextWrapping.Wrap;
            quiet.Margin = V.Space(14, 10, 14, 12);
            return quiet;
        }

        /// <summary>A task as the footer shows it. Without a share nobody knows yet how long it takes, or it has not begun.</summary>
        static FrameworkElement TaskCard(string title, double done, bool waits = false)
        {
            var name = V.Text(Words.Get(title), weight: FontWeights.SemiBold);
            name.Margin = V.Space(left: 10);
            var end = V.Text(waits ? Words.Get("Waiting") : done > 0 ? Format.Percent(done / 100, 0) : "", brush: V.Res("Text2"));
            DockPanel.SetDock(end, Dock.Right);
            var sign = waits ? (FrameworkElement)V.Icon("IcClock", 16, V.Res("Muted")) : PreviewMotion.Show(new Control { Style = V.StyleOf("TaskIndicator") });
            sign.Width = sign.Height = 18;
            var bar = PreviewMotion.Show(new ProgressBar { Value = done, IsIndeterminate = done == 0 && !waits, Margin = V.Space(top: 8) });
            AutomationProperties.SetName(bar, Words.Get("Progress bar preview"));
            return new Border { Padding = V.Space(14, 9, 14, 11), Child = new StackPanel { Children = { new DockPanel { Children = { sign, end, name } }, bar } } };
        }

        // ------------------------------------------------------------------ General

        FrameworkElement GeneralPreview(bool small)
        {
            var now = DateTime.Now;
            var day = V.Text(Format.FullDay(now), size: small ? 14 : 18, weight: FontWeights.SemiBold);
            var figures = V.Text(string.Join("     ", new[] { Format.Clock(now), 1234.56.ToString("N2"), Format.Bytes(1_325_379_584), Format.Percent(0.425, 1) }.Take(small ? 2 : 4)), brush: V.Res("Text2"));
            figures.Margin = V.Space(top: 4, bottom: 6);
            var region = V.Text(Region.InText(CultureInfo.CurrentCulture.NativeName), "Caption");
            var written = new StackPanel { Margin = V.Space(14, 10, 14, 10), Children = { day, figures, region } };
            var tasks = new StackPanel { Children = { TaskCard("Copying", 62), TaskCard("Scanning", 0, waits: S.TasksAtOnce == 1) } };
            return Scenes(small, Scene("Regional format", written), Scene("Background work", tasks), Scene("System tray and alerts", TrayCorner(now, small)));
        }

        /// <summary>The corner of the screen with the clock, SpaceTide's icon beside it, and the card that comes up there.</summary>
        FrameworkElement TrayCorner(DateTime now, bool small)
        {
            var corner = new StackPanel();
            if (S.SpaceAlerts && !small)
            {
                // (by the settings, of a made-up drive that just fell under the limit)
                const long total = 1L << 40;
                long free = S.LowSpaceOf(total) / 10 * 9;
                var share = V.Text(Format.Percent(1 - free / (double)total, 0), weight: FontWeights.SemiBold);
                (share.HorizontalAlignment, share.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
                var says = V.Text(Format.Naming(Words.Get("{0} is almost full"), "D:"), weight: FontWeights.SemiBold);
                says.TextWrapping = TextWrapping.Wrap;
                var room = V.Text(string.Format(Words.Get("{0} free of {1}"), Format.Bytes(free), Format.Bytes(total)), brush: V.Res("Text2"));
                (room.TextWrapping, room.Margin) = (TextWrapping.Wrap, V.Space(top: 2));
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(left: 12), Children = { says, room } };
                corner.Children.Add(new LayoutBorder(6)
                {
                    Background = V.Res("Elevated"), Padding = V.Space(12, 11, 16, 11), Margin = V.Space(14, 12, 14, 12), HorizontalAlignment = HorizontalAlignment.Right,
                    Child = new DockPanel { Children = { new WaterGauge('D', 1 - free / (double)total, share) { Width = 48, Height = 48 }, words } }
                });
            }
            var clock = V.Text(Format.Clock(now) + "\n" + Format.Day(now), size: 11.5);
            clock.TextAlignment = TextAlignment.Right;
            clock.Margin = V.Space(left: 12);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { V.Icon("IcChevronUp", 9, V.Res("Text2")) } };
            if (S.TrayMode || S.ShowTrayIcon)
            {
                var icon = V.Icon("IcLogo", 17, V.Res("Accent"));
                icon.Margin = V.Space(left: 12);
                row.Children.Add(icon);
            }
            row.Children.Add(clock);
            corner.Children.Add(new Border { Background = V.Res("Elevated"), Padding = V.Space(14, 5, 14, 6), Child = row });
            corner.VerticalAlignment = VerticalAlignment.Bottom;
            return corner;
        }

        static FrameworkElement RightClickMenu()
        {
            var menu = new StackPanel { Margin = V.Space(top: 5, bottom: 5), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var (icon, word) in new[] { ("IcFolderOpen", Words.Get("Open")), ("IcLogo", "SpaceTide…"), ("IcCopy", Words.Get("Copy")) })
            {
                var name = V.Text(word);
                name.Margin = V.Space(left: 11);
                var line = new Border { Padding = V.Space(14, 5, 14, 6), Child = new DockPanel { Children = { V.Icon(icon, 14, V.Res(icon == "IcLogo" ? "Accent" : "Text2")), name } } };
                if (icon == "IcLogo") line.SetResourceReference(Border.BackgroundProperty, "HoverOverlay");
                menu.Children.Add(line);
            }
            return menu;
        }

        // ------------------------------------------------------------------ File Explorer

        /// <summary>The window of a paste in File Explorer in its theme and with its bar, and the command in the menu there.</summary>
        FrameworkElement ExplorerPreview(bool small)
        {
            var look = S.PasteTheme == TransferTheme.App ? Theme.Look : Theme.Looks(!S.DarkTransfer)[0];
            Brush Ink(uint color) => new SolidColorBrush(Visuals.FromArgb(color));
            TextBlock Say(string text, uint color, double size = 12.5, bool strong = false) =>
                V.Text(text, size: size, brush: Ink(color), weight: strong ? FontWeights.SemiBold : FontWeights.Normal);
            var speed = Say(1.84.ToString("0.00") + " GB/s", look.Accent, strong: true);
            speed.VerticalAlignment = VerticalAlignment.Bottom;
            speed.Margin = V.Space(bottom: small ? 2 : 3);   // (on the line of the larger figure)
            DockPanel.SetDock(speed, Dock.Right);
            var title = Say(string.Format(Words.Get("To {0}"), @"D:\Archive"), look.Text, 13.5, true);
            title.Margin = V.Space(left: 9);
            var bar = PreviewMotion.Show(new ProgressBar { Value = 62, Height = 9, Margin = V.Space(top: 7, bottom: small ? 8 : 12) });
            Loading.SetMotion(bar, S.ShownBar switch { TransferBar.Blocks => BarMotion.Blocks, TransferBar.Chomper => BarMotion.Chomper, TransferBar.Still or TransferBar.System => BarMotion.Still, _ => BarMotion.Sweep });
            bool windows = S.ShownBar == TransferBar.System;   // (the system's own bar is green and has no round ends)
            bar.Foreground = windows ? Ink(0xFF06B025) : new LinearGradientBrush(Visuals.FromArgb(look.PrimaryA), Visuals.FromArgb(look.PrimaryB), 0);
            bar.Background = windows ? Ink(0xFFE6E6E6) : Ink(look.Track);
            if (windows) foreach (string round in new[] { "Radius3", "Radius9" }) bar.Resources[round] = new CornerRadius(0);
            var (back, line) = Theme.PlateOf(look, look.Shape == ButtonShape.Plain ? ButtonShape.Solid : look.Shape);
            Border Plate(string word) => new Border
            {
                Background = back, BorderBrush = line, BorderThickness = new Thickness(1), Padding = V.Space(13, 3, 13, 5), Margin = V.Space(left: 8),
                CornerRadius = new CornerRadius(S.TransferSquare ? 0 : look.Shape == ButtonShape.Pill ? 12 : look.Corner), Child = Say(Words.Get(word), look.Text)
            };
            var buttons = new Border { Background = Ink(look.Bar), Padding = V.Space(16, 8, 16, 9), Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { Plate("Pause"), Plate("Cancel") } } };
            DockPanel.SetDock(buttons, Dock.Bottom);
            var window = new DockPanel
            {
                Background = Ink(look.Bg),
                Children =
                {
                    buttons,
                    new StackPanel
                    {
                        Margin = V.Space(16, small ? 8 : 12, 16, 0),
                        Children = { new DockPanel { Children = { V.Icon("IcCopy", 14, Ink(look.Accent)), title } }, new DockPanel { Children = { speed, Say(Format.Percent(0.62, 0), look.Text, small ? 17 : 24) } }, bar }
                    }
                }
            };
            return Scenes(small, Scene("Copy window", window), _scanShortcuts != ShellIntegration.MenuState.On ? null : Scene("Right-click menu", RightClickMenu()));
        }

        // ------------------------------------------------------------------ Copy / Move

        /// <summary>What happens to each file on the way, and how many are on it at once.</summary>
        FrameworkElement TransfersPreview(bool small)
        {
            FrameworkElement Way(string name, bool check, bool delete)
            {
                var way = new StackPanel { Orientation = Orientation.Horizontal };
                void Step(string icon, string word, bool done, string ink = "Text")
                {
                    if (way.Children.Count > 0)
                    {
                        var arrow = V.Icon("IcChevronRight", 8, V.Res("Muted"));
                        arrow.Margin = V.Space(left: 9, right: 9);
                        way.Children.Add(arrow);
                    }
                    var step = new StackPanel { Orientation = Orientation.Horizontal, Children = { V.Icon(done ? icon : "IcClose", done ? 13 : 9, V.Res(ink)) } };
                    if (!small)
                    {
                        var says = V.Text(Words.Get(word), brush: V.Res(ink));
                        says.Margin = V.Space(left: 6);
                        if (!done) says.TextDecorations = TextDecorations.Strikethrough;
                        step.Children.Add(says);
                    }
                    way.Children.Add(step);
                }
                Step("IcCopy", "Copying", true);
                Step("IcCheck", "Verifying", check, check ? "Success" : "Muted");
                // (without the check, and more so without waiting for the drive, the only good copy can be lost)
                if (delete) Step("IcTrash", "Removing the originals", true, check ? "Text" : S.SkipMoveFlush ? "DangerText" : "Warning");
                // (a long language smaller rather than cut)
                var steps = new Viewbox { Child = way, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = V.Space(top: 5) };
                return new StackPanel { Margin = V.Space(14, 7, 14, 8), Children = { V.Text(Words.Get(name), weight: FontWeights.SemiBold), steps } };
            }
            return Scenes(small, Scene("Checking copies", new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Way("Copy", S.PasteVerify, false), Way("Move", S.VerifyMoves, true) } }),
                Scene("Files copied at once", CopyLanes(small)));
        }

        /// <summary>A bar for each file on its way at once, as far along as files of different sizes are.</summary>
        static FrameworkElement CopyLanes(bool small)
        {
            int lanes = S.CopyThreads > 0 ? S.CopyThreads : 8, across = lanes > 8 ? 4 : lanes > 2 ? 2 : 1;
            if (small) lanes = Math.Min(lanes, across * 4);
            var bars = new UniformGrid { Columns = across, Margin = V.Space(8, 10, 8, 10), VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < lanes; i++)
            {
                var kind = LaneKinds[i % LaneKinds.Length];
                var bar = PreviewMotion.Show(new ProgressBar { Value = 12 + i * 37 % 83, Height = 5, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(left: 8), Foreground = V.Res("ItemInk" + kind) });
                Loading.SetMotion(bar, BarMotion.Still);
                bars.Children.Add(new DockPanel { Height = 22, Margin = V.Space(left: 7, right: 7), Children = { new ItemIcon { Symbol = ItemSymbol.File(kind) }, bar } });
            }
            return bars;
        }

        static readonly FileCategory[] LaneKinds = { FileCategory.Images, FileCategory.Video, FileCategory.Documents, FileCategory.Archives, FileCategory.Audio, FileCategory.Code };

        // ------------------------------------------------------------------ Layout

        /// <summary>The whole window, small: where the pages stand, how many there are, the notes, the dividers and the status line.</summary>
        FrameworkElement LayoutPreview(bool small)
        {
            var window = small ? new DockPanel { LayoutTransform = new ScaleTransform(0.76, 0.76) } : new DockPanel { Width = 900, Height = 470 };
            void Edge(Dock side, FrameworkElement part)
            {
                DockPanel.SetDock(part, side);
                window.Children.Add(part);
            }
            var pages = new StackPanel { Orientation = S.PagesAtSide ? Orientation.Vertical : Orientation.Horizontal };
            for (int i = 0; i < (S.Simple ? 3 : LookPreview.Pages.Length); i++)
                pages.Children.Add(LookPreview.Tab(i, i == 1, S.PagesAtSide));
            var more = V.Text(Words.Get("More tools"), brush: V.Res("Text2"));
            more.Margin = V.Space(12, S.PagesAtSide ? 8 : 0, 12, 0);
            more.VerticalAlignment = VerticalAlignment.Center;
            pages.Children.Add(more);
            var sign = V.Icon("IcLogo", 14, V.Res("Accent"));
            sign.HorizontalAlignment = HorizontalAlignment.Left;
            sign.Margin = V.Space(left: 12);
            Edge(Dock.Top, new Border { Height = 34, Background = V.Res("TitleFill"), Child = S.PagesAtSide ? sign : (FrameworkElement)pages });
            Border Hard(double thick) => new Border { Width = thick, Height = thick, Background = V.Res("SectionLine") };
            void Across(Dock side)
            {
                var line = Hard(Pane.Line);
                line.Width = double.NaN;
                Edge(side, line);
            }
            Across(Dock.Top);
            var usage = MemoryReadout.ReadUsage();
            var status = new DockPanel { Margin = V.Space(left: 12, right: 12) };
            if (S.ShowMemory)
            {
                var memory = V.Text(MemoryReadout.Written(usage.Own, S.MemoryAsShare), weight: FontWeights.SemiBold);
                memory.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(memory, Dock.Right);
                status.Children.Add(memory);
            }
            var free = V.Text(string.Format(Words.Get("{0} free"), Format.Bytes(412L << 30)), brush: V.Res("Text2"));
            free.VerticalAlignment = VerticalAlignment.Center;
            status.Children.Add(free);
            Edge(Dock.Bottom, new Border { Height = 28, Child = status });
            Across(Dock.Bottom);
            void Upright(Dock side, double thick)
            {
                var line = Hard(thick);
                line.Height = double.NaN;
                Edge(side, line);
            }
            if (S.PagesAtSide)
            {
                Edge(Dock.Left, new Border { Width = S.SidebarWidth, Background = V.Res("Panel"), Child = pages });
                Upright(Dock.Left, Pane.Line);
            }
            if (S.ShowNotes)
            {
                var words = V.Text(Words.Get("Small tips on some pages. ✕ hides one until next time."));
                words.Margin = V.Space(left: 10);
                Edge(Dock.Top, new Border { Height = 32, Background = V.Res("Elevated"), Padding = V.Space(left: 12, right: 12), Child = new DockPanel { Children = { V.Icon("IcInfo", 14, V.Res("Accent")), words } } });
                words.VerticalAlignment = VerticalAlignment.Center;
                Across(Dock.Top);
            }
            double divider = Application.Current.TryFindResource("Divider.explore") is double whole ? DividerSizes.Room(whole) : Pane.Line;
            Edge(Dock.Right, new Border { Width = 340, Child = new ChartPreview(ChartKind.Treemap) { Height = double.NaN, Margin = V.Space(8, 8, 8, 6) } });
            Upright(Dock.Right, divider);
            window.Children.Add(new Pane { Child = LookPreview.Rows(small ? 4 : 6) });
            return Scene(null, small ? window : (FrameworkElement)new Viewbox { Child = window });
        }

        // ------------------------------------------------------------------ Motion

        int _played = -1;

        FrameworkElement MotionPreview(bool small)
        {
            bool above = _room.ActualWidth < PreviewBeside;
            // the picture of Copy / Move, with the light that runs along its bands
            RoutePicture.Box Box(string name, FileCategory kind, long gigabytes) => new RoutePicture.Box { Name = Words.Get(name), Note = Format.Bytes(gigabytes << 30), Bytes = gigabytes << 30, Kind = kind };
            var route = new RoutePicture
            {
                From = "C:", To = "D:", Left = above ? new[] { Box("Videos", FileCategory.Video, 62) } : new[] { Box("Videos", FileCategory.Video, 62), Box("Pictures", FileCategory.Images, 24) },
                Drive = new VolumeInfo { Root = @"D:\", Letter = 'D', Label = Words.Get("Data"), TotalBytes = 1L << 40, FreeBytes = 600L << 30 }, Added = (above ? 62L : 86) << 30,
            };
            var bands = new Grid { Margin = V.Space(12, 4, 12, 8), Children = { route, new Ripples { Over = route, Runs = () => true } } };
            var tasks = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { TaskCard("Copying", 62), TaskCard("Scanning", 0) } };
            var note = new AnimationSample { MinHeight = 124 };
            int time = S.MovementTime;
            if (time > 0 && _played >= 0 && _played != time) note.Loaded += (s, e) => note.Play();
            _played = time;
            var play = V.Button(Words.Get("Play"), (s, e) => note.Play(), "Chip", "IcPlay");
            play.IsEnabled = time > 0;
            var animation = Scene("Animations", note, play);
            var work = Scene("While a task is running", tasks, besideAction: true);
            if (above)
            {
                bands.Width = 280;
                bands.Height = 150;
                return Scenes(true, animation, Scene("Moving charts", new Viewbox { Child = bands }, besideAction: true), work);
            }

            // Give the charts the space left by the text. In a shorter pane the two small
            // samples share a row, keeping the moving chart at the full width of the pane.
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(small ? 0 : 2, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.Children.Add(animation);
            grid.Children.Add(work);
            void Across(FrameworkElement scene, int row)
            {
                Grid.SetRow(scene, row);
                Grid.SetColumnSpan(scene, 2);
                grid.Children.Add(scene);
            }
            grid.SizeChanged += (s, e) =>
            {
                bool pair = e.NewSize.Height < 710;
                // (whole pixels: half of an odd width would cut the last line of the second one)
                double fine = VisualTreeHelper.GetDpi(grid).DpiScaleX;
                grid.ColumnDefinitions[0].Width = new GridLength(Math.Floor(e.NewSize.Width / 2 * fine) / fine);
                Grid.SetColumnSpan(animation, pair ? 1 : 2);
                animation.Margin = V.Space(right: pair ? 7 : 0, bottom: 6);
                Grid.SetColumn(work, pair ? 1 : 0);
                Grid.SetColumnSpan(work, pair ? 1 : 2);
                Grid.SetRow(work, pair ? 0 : 3);
                work.Margin = V.Space(left: pair ? 7 : 0, bottom: 6);
            };
            Across(Scene("Moving charts", bands), 1);
            if (small) return grid;
            var wash = new Washing(new[] { ("Temporary files (Windows)", 1430L), ("Thumbnail cache", 610L), ("Windows Update download cache", 940L) }.Select((item, i) => (Words.Get(item.Item1), item.Item2 << 20, true, i)).ToArray())
            {
                Margin = V.Space(12, 10, 12, 10), Again = true, Runs = () => S.WashAway, Drive = new VolumeInfo { Root = @"C:\", Letter = 'C', TotalBytes = 256L << 30, FreeBytes = 31L << 30 },
            };
            foreach (int item in new[] { 0, 1, 2 }) wash.Take(item, 2L << 30);
            Across(Scene("Cleanup", wash), 2);
            return grid;
        }

        /// <summary>A page with a note that slides into view over it, as long as Settings says it takes.</summary>
        sealed class AnimationSample : Grid
        {
            readonly FrameworkElement _rows = LookPreview.Rows(2);
            readonly Border _note;
            readonly TranslateTransform _slide = new TranslateTransform();

            internal AnimationSample()
            {
                AutomationProperties.SetName(this, Words.Get("Animations"));
                ClipToBounds = true;
                var words = new TextBlock { Text = Words.Get("Done"), FontWeight = FontWeights.SemiBold };
                words.VerticalAlignment = VerticalAlignment.Center;
                words.Margin = V.Space(bottom: 1);
                var undo = new Button { Content = Words.Get("Undo"), Style = V.StyleOf("Chip") };
                undo.Margin = V.Space(left: 16);
                _rows.VerticalAlignment = VerticalAlignment.Top;
                var content = new StackPanel { Orientation = Orientation.Horizontal, Children = { words, undo } };
                content.SetResourceReference(StyleProperty, "ToastContent");
                _note = new Plate
                {
                    Style = V.StyleOf("ToastPlate"), Padding = V.Space(14, 6, 8, 7), Margin = V.Space(12, 0, 12, 16),   // (with its shadow)
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = _slide,
                    Child = content
                };
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                RowDefinitions.Add(new RowDefinition());
                var example = new Viewbox
                {
                    Child = _note, StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                };
                SetRow(example, 1);
                Children.Add(_rows);
                Children.Add(example);
            }

            protected override AutomationPeer OnCreateAutomationPeer() => new PicturePeer(this);

            /// <summary>Away for a moment, then as it comes in the program.</summary>
            internal void Play()
            {
                var pause = TimeSpan.FromMilliseconds(350);
                AnimationTimeline From(double start, double end, int usual)
                {
                    var frames = new DoubleAnimationUsingKeyFrames { KeyFrames = { new DiscreteDoubleKeyFrame(start, TimeSpan.Zero), new DiscreteDoubleKeyFrame(start, pause) } };
                    int time = S.Moves(usual);
                    frames.KeyFrames.Add(time == 0 ? new DiscreteDoubleKeyFrame(end, pause)
                        : (DoubleKeyFrame)new EasingDoubleKeyFrame(end, pause + TimeSpan.FromMilliseconds(time), new CubicEase { EasingMode = EasingMode.EaseOut }));
                    return frames;
                }
                _rows.BeginAnimation(OpacityProperty, From(0, 1, 80));
                _note.BeginAnimation(OpacityProperty, From(0, 1, 200));
                _slide.BeginAnimation(TranslateTransform.YProperty, From(40, 0, 260));
            }
        }

        // ------------------------------------------------------------------ Sizes and dates

        FrameworkElement SizesPreview(bool small)
        {
            var today = DateTime.Today;
            var files = new (string Name, FileCategory Kind, long Size, long Disk, DateTime Changed)[]
            {
                ("Holiday.mp4", FileCategory.Video, 18_253_611_008L, 18_253_611_008L, DateTime.Now.AddHours(-2)),
                ("Project.bin", FileCategory.Other, 4_523_260_928L, 1_325_379_584L, today.AddDays(-4).Add(new TimeSpan(14, 35, 20))),
                ("Coast.jpg", FileCategory.Images, 4_812_044L, 0L, today.AddDays(-200).AddHours(9.3)),
                ("Notes.pdf", FileCategory.Documents, 61_204L, 65_536L, today.AddDays(-1100).AddHours(17.7)),
            };
            var rows = files.Take(small ? 3 : 4).Select(f => (ItemSymbol.File(f.Kind), f.Name, new[] { Format.Bytes(S.LogicalSize ? f.Size : f.Disk), S.LastChange(f.Changed.ToFileTimeUtc()) }));
            return Scenes(small, Scene("File list", Table(rows.Prepend((null, Words.Get("Name"), new[] { Words.Get(S.LogicalSize ? "Logical size" : "Size on disk"), Words.Get("Last change") })))));
        }

        // ------------------------------------------------------------------ Explore

        FrameworkElement ExplorePreview(bool small)
        {
            const long gb = 1L << 30;
            long files = 412 * gb, other = S.TreeUnaccounted ? 23 * gb : 0, free = S.TreeFreeSpace ? 496 * gb : 0, all = files + other + free;
            (ItemSymbol, string, string[]) Line(ItemSymbol symbol, string name, long bytes) => (symbol, name, new[] { Format.Bytes(bytes), Format.Percent(bytes / (double)all) });
            var drive = new List<(ItemSymbol, string, string[])> { Line(ItemSymbol.ForPath(@"C:\", true), "Windows (C:)", all), Line(ItemSymbol.FolderFilledWith(FileCategory.Video), "Users", files) };
            if (S.TreeUnaccounted) drive.Add(Line(ItemSymbol.Unaccounted, Words.Get("Unaccounted space"), other));
            if (S.TreeFreeSpace) drive.Add(Line(ItemSymbol.FreeSpace, Words.Get("Free space"), free));
            drive.Add(Line(S.TreeHardLinks ? ItemSymbol.HardLink : ItemSymbol.File(FileCategory.System), "library.dll", 6 * gb / 1024));
            return Scenes(small, Scene(Charts.Of(S.Chart).Name, new ChartPreview(S.Chart) { Height = small ? double.NaN : 220 }), Scene("Folder list", FolderSample(small)), Scene("Drive details", Table(drive, small)));
        }

        /// <summary>Folders in each other with their bars, compared and marked as chosen, and an empty one where those are listed.</summary>
        static FrameworkElement FolderSample(bool small)
        {
            var folders = new List<(string Name, double Share)> { ("Pictures", 1), ("Photos", 0.42), ("Trips", 0.21), ("Summer", 0.07) };
            if (small) folders.RemoveAt(3);
            if (!S.HideEmptyFolders) folders.Add((Words.Get("Empty folder"), 0));
            // (beside each other in a small window there is room for the share the bars show)
            bool parents = !small || S.CompareBars != BarComparison.Location, locations = !small || S.CompareBars != BarComparison.Parent;
            string[] Figures(string ofParent, string ofLocation) => new[] { parents ? ofParent : null, locations ? ofLocation : null }.Where(figure => figure != null).ToArray();
            double Parent(int i) => i == 0 ? 1 : folders[i].Share / folders[i - 1].Share;
            var grid = Table(folders.Select((folder, i) => (ItemSymbol.FolderFilledWith(folder.Share == 0 ? FileCategory.Folder : FileCategory.Images), folder.Name,
                Figures(i == 0 ? Format.Unknown : Format.Percent(Parent(i)), Format.Percent(folder.Share)))).Prepend((null, Words.Get("Example folders"), Figures(Words.Get("Of parent"), Words.Get("Of location")))), small);
            bool behind = ShareBars.BehindRows;
            for (int i = 0; i < folders.Count; i++)
            {
                double share = folders[i].Share, parent = Parent(i);
                var name = grid.Children.OfType<DockPanel>().ElementAt(i);
                name.Margin = V.Space(left: (share == 0 ? 1 : i) * (small ? 7 : 14));
                ((TextBlock)name.Children[1]).FontWeight = S.FolderWeight(share);
                FrameworkElement bar = behind
                    ? new RowBar { Share = S.CompareBars == BarComparison.Parent ? parent : share, Within = S.CompareBars == BarComparison.Both ? parent : 0, Ink = ShareBars.Row(i, FileCategory.Images, ShareBars.Example(i)), Margin = V.Space(left: -14, right: -14) }
                    : new FolderShareBar { CompareFolders = true, Depth = i, Kind = FileCategory.Images, Changed = ShareBars.Example(i), Fraction = parent, TotalFraction = share, Height = 16, Width = 110, HorizontalAlignment = HorizontalAlignment.Right };
                Grid.SetRow(bar, i + 1);
                if (behind) Grid.SetColumnSpan(bar, 3);
                grid.Children.Insert(0, bar);
            }
            return grid;
        }

        // ------------------------------------------------------------------ Scanning

        /// <summary>Each drive of this PC with the way it will be read, and how the open scan went.</summary>
        FrameworkElement ScanningPreview(bool small)
        {
            var drives = new Border { MinHeight = 40 };
            Fill();
            var tree = AppState.I.Tree;
            return Scenes(small, Scene("How drives are scanned", drives),
                tree == null || tree.LiveSession != null ? null : Scene("Last scan", Quiet(MainWindow.ScannedNote(tree, null))));

            async void Fill()
            {
                var found = HomeView.FakeDrives;
                if (found == null)
                    try { found = await Task.Run(ScanSet.LocalDrives); }   // (a sleeping drive does not hold up the page)
                    catch (Exception ex) { App.WriteCrash("reading drives for Settings", ex); return; }
                string why = null;
                var rows = new List<(ItemSymbol, string, string[])>();
                foreach (var drive in found)
                {
                    string slow = ScanEngine.WhyNotFast(drive, S.ScanOptionsFor(drive.Root).Method, say: Words.Get);
                    why ??= slow;
                    string way = Words.Get(slow == null ? "Fast scan" : "Standard scan");
                    if (rows.Count < (small ? 4 : 10)) rows.Add((ItemSymbol.ForPath(drive.Root, true), drive.DisplayNameIn(Words.Get), small ? new[] { way } : new[] { drive.FileSystemName, way }));
                }
                var parts = new StackPanel { Children = { Table(rows) } };
                if (why != null && !small)
                {
                    var reason = Quiet(why + ".");
                    reason.Margin = V.Space(14, 2, 14, 12);
                    parts.Children.Add(reason);
                }
                drives.Child = parts;
            }
        }

        // ------------------------------------------------------------------ Scheduled scans

        // A static clock face per preview, drawn once. No timers or live controls.
        sealed class ScanDial : FrameworkElement
        {
            readonly DateTime _at;
            readonly Brush _ink;
            public ScanDial(DateTime at, Brush ink)
            {
                _at = at;
                _ink = ink;
                Width = Height = 28;
                FlowDirection = FlowDirection.LeftToRight;
            }
            protected override void OnRender(DrawingContext dc)
            {
                dc.PushTransform(new ScaleTransform(Width / 34, Height / 34));
                var center = new Point(17, 17);
                Point At(double turns, double radius) => center + new Vector(Math.Sin(turns * 2 * Math.PI) * radius,
                    -Math.Cos(turns * 2 * Math.PI) * radius);
                var hand = new Pen(_ink, 2) { EndLineCap = PenLineCap.Round };
                dc.PushOpacity(0.13);
                dc.DrawEllipse(_ink, null, center, 17, 17);
                dc.Pop();
                var tick = new Pen(_ink, 1.2);
                for (int i = 0; i < 12; i++)
                    dc.DrawLine(tick, At(i / 12.0, i % 3 == 0 ? 12 : 14), At(i / 12.0, 15));
                dc.DrawLine(hand, center, At(_at.TimeOfDay.TotalHours / 12, 6.5));
                dc.DrawLine(hand, center, At(_at.Minute / 60.0, 10));
                dc.DrawEllipse(_ink, null, center, 2, 2);
                dc.Pop();
            }
        }

        FrameworkElement SchedulePreview(bool small)
        {
            var schedule = S.Schedule;
            DateTime now = DateTime.Now;
            var first = schedule.NextDue(now, now);
            bool saved = !S.ScheduleSelected && !S.ScheduleAllDrives;
            var content = new Border { MinHeight = 60 };
            if (first == null) SayNone(schedule.IsOff ? "Off" : "Choose at least one day.");
            else if (S.SchedulesNothing) SayNone("Choose at least one location.");
            else
            {
                Fill(null);
                // each location has a clock of its own then, and which there are is read from the saved scans and the drives
                if ((schedule.Kind == ScheduleKind.Every || saved) && BackgroundTasks.HasPlan) FillFromPlan();
            }
            return Scenes(small, Scene("Disk changes", RecordSample(small)), Scene("Next three scheduled times", content));

            void SayNone(string why)
            {
                var none = Quiet(Words.Get(why));
                none.VerticalAlignment = VerticalAlignment.Center;
                content.Child = new DockPanel { Margin = V.Space(14, 8, 0, 8), Children = { new ScanDial(DateTime.Today, V.Res("Text2")), none } };
            }

            async void FillFromPlan() => Fill(await BackgroundTasks.Plan());

            void Fill(List<BackgroundTasks.Planned> plan)
            {
                if (saved && plan?.Count == 0)
                {
                    SayNone("Nothing scanned yet");
                    return;
                }
                DateTime[] Following(DateTime next)
                {
                    var second = schedule.NextDue(next, next).Value;
                    return new[] { next, second, schedule.NextDue(second, second).Value };
                }
                var panel = new StackPanel { Margin = V.Space(14, 8, 14, 10) };
                var times = Following(first.Value);
                if (plan != null && schedule.Kind == ScheduleKind.Every)
                {
                    var locations = plan.Where(item => item.Due.HasValue).OrderBy(item => item.Due).ToList();
                    if (locations.Count > 0) times = locations.SelectMany(item => Following(item.Due.Value)).Distinct().OrderBy(time => time).Take(3).ToArray();
                    foreach (var location in S.ScheduleSelected ? Enumerable.Empty<BackgroundTasks.Planned>() : locations.Take(small ? 1 : 8))   // (the list of the selected ones says it)
                    {
                        var at = V.Text(BackgroundTasks.When(location.Due.Value, now), "Sub");
                        at.Margin = V.Space(left: 10);
                        DockPanel.SetDock(at, Dock.Right);
                        var name = V.Text(Words.Label(location.Target), "Sub");
                        name.TextTrimming = TextTrimming.CharacterEllipsis;
                        panel.Children.Add(new DockPanel { Margin = V.Space(top: 5), Children = { at, name } });
                    }
                }
                // (under each other: a time and its day have room in every language)
                for (int i = 0; i < times.Length; i++)
                {
                    var ink = V.Res(i == 0 ? "Accent2" : "Text2");
                    var clock = new ScanDial(times[i], ink) { Margin = V.Space(right: 10) };
                    var day = V.Text(Format.ShortDay(times[i], weekday: true), "Sub");
                    day.TextWrapping = TextWrapping.Wrap;
                    day.VerticalAlignment = VerticalAlignment.Center;
                    day.Margin = V.Space(left: 10);
                    DockPanel.SetDock(day, Dock.Right);
                    var time = V.Text(schedule.Kind == ScheduleKind.Every ? Format.Clock(times[i]) : schedule.Clock, size: 16, brush: ink, weight: FontWeights.SemiBold);
                    time.VerticalAlignment = VerticalAlignment.Center;
                    panel.Children.Insert(i, new DockPanel { Margin = V.Space(top: 3, bottom: 3), Children = { clock, day, time } });
                }
                content.Child = panel;
            }
        }

        FrameworkElement ChangesPreview(bool small) => Scenes(small, Scene("Disk changes", RecordSample(small)));

        /// <summary>A made-up drive in Disk changes, drawn as it is chosen there, with a point for each of its scans, as far apart as they are now.</summary>
        internal static FrameworkElement RecordSample(bool small, bool files = true, TideShape? shape = null)
        {
            const long gb = 1L << 30;
            var schedule = S.Schedule;
            var apart = schedule.Kind == ScheduleKind.Every ? TimeSpan.FromHours(schedule.Hours)
                : TimeSpan.FromDays(schedule.Kind == ScheduleKind.Daily ? 1 : schedule.Kind == ScheduleKind.Monthly ? 30 : 7);
            var form = shape ?? TideLook.Shape;
            var look = S.Tide(form);
            // (as far as bars of a day or a month need it, to be told apart)
            if (form == TideShape.Changes && look.Bars != TideBars.Auto)
            {
                var third = TimeSpan.FromHours(look.Bars switch { TideBars.Hour => 0.34, TideBars.Day => 8, TideBars.Week => 56, _ => 243 });
                if (apart < third) apart = third;
            }
            var colors = S.Appearance(PageCharts.Of(form)).ColoursFor(ChartColoring.FileTypes);
            TideChart.Layer Folder(string name, FileCategory kind, params int[] sizes) => new TideChart.Layer
            {
                Name = name, Color = kind == FileCategory.Other ? ((SolidColorBrush)Theme.Muted).Color : Visuals.FromArgb(colors[ChartAppearance.Slot(kind)]), Sizes = Array.ConvertAll(sizes, size => size * gb),
            };
            var folders = new[]
            {
                Folder(Words.Get("Everything else"), FileCategory.Other, 44, 44, 44, 45, 45, 45, 45, 45, 46, 46, 46, 46),
                Folder("Pictures", FileCategory.Images, 45, 45, 46, 46, 47, 48, 48, 49, 50, 50, 51, 52),
                Folder("Videos", FileCategory.Video, 40, 40, 41, 44, 44, 45, 45, 46, 46, 47, 47, 47),
                Folder("Downloads", FileCategory.Archives, 32, 34, 35, 37, 39, 42, 44, 47, 49, 53, 14, 15),
                Folder("Games", FileCategory.Apps, 30, 30, 30, 30, 32, 32, 32, 32, 32, 33, 33, 33),
                Folder("Music", FileCategory.Audio, 18, 18, 18, 18, 18, 19, 19, 19, 19, 19, 19, 19),
                Folder("Documents", FileCategory.Documents, 14, 14, 14, 14, 14, 14, 15, 15, 15, 15, 15, 15),
                Folder("Projects", FileCategory.Code, 11, 11, 11, 12, 12, 12, 12, 12, 12, 13, 13, 13),
                Folder("Mail", FileCategory.Data, 9, 9, 9, 9, 9, 9, 9, 10, 10, 10, 10, 10),
                Folder("Backups", FileCategory.System, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 9, 9),
            };
            // (the others are in the one for everything else)
            var layers = folders.Take(1 + look.Folders).ToArray();
            foreach (var other in folders.Skip(layers.Length))
                for (int i = 0; i < other.Sizes.Length; i++) layers[0].Sizes[i] += other.Sizes[i];
            int last = layers[0].Sizes.Length - 1;
            var points = Enumerable.Range(0, last + 1).Select(i => new TideChart.Pt
            {
                Time = DateTime.Now - TimeSpan.FromTicks(apart.Ticks * (last - i)), Value = layers.Sum(layer => layer.Sizes[i]), IsNow = i == last
            }).ToList();
            TideChart.Jump Moved(TideChart.Layer layer, int at) => new TideChart.Jump { Point = at, Name = layer.Name, Change = layer.Sizes[at] - layer.Sizes[at - 1], Within = layer };
            var (videos, downloads) = (Moved(layers[2], 3), Moved(layers[3], 10));
            var chart = new TideChart { Margin = V.Space(4, 4, 8, 2), Shape = form, Sample = true };
            chart.SetPoints(points, -1, -1);
            chart.Room = 400 * gb;
            chart.Ahead = new TideChart.Outlook { Full = chart.Room, When = DateTime.Now + TimeSpan.FromTicks(apart.Ticks * 7), Pace = "" };
            chart.SetLayers(layers, new[] { videos, downloads });
            if (small) return chart;
            chart.Height = 190;
            if (!files) return chart;
            string When(int at) => Format.ShortDay(points[at].Time, weekday: true);
            var list = Table(new (ItemSymbol, string, string[])[]
            {
                (null, Words.Get("Name"), new[] { Words.Get("Change"), Words.Get("When") }),
                (ItemSymbol.File(FileCategory.Video), "Holiday.mp4", new[] { Format.SignedBytes(videos.Change), When(videos.Point) }),
                (ItemSymbol.File(FileCategory.Archives), "Backup.zip", new[] { Format.SignedBytes(downloads.Change), When(downloads.Point) }),
                (ItemSymbol.File(FileCategory.Images), "Coast.jpg", new[] { Words.Alone(Words.Get("new")), When(last) }),
            });
            return new StackPanel { Children = { chart, list } };
        }
    }
}
