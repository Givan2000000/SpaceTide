using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>What the program is, what it runs on and whom it owes, over the size of the open drive in the recorded scans.</summary>
    public sealed class AboutView : UserControl
    {
        const double Side = 21;

        readonly Course _course = new Course { VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
        readonly Grid _pc = new Grid();

        public AboutView(MainWindow main)
        {
            _pc.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _pc.ColumnDefinitions.Add(new ColumnDefinition());
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(left: 26) };
            name.Children.Add(V.Text(Branding.AppName, size: 30, weight: FontWeights.SemiBold));
            name.Children.Add(V.Text(Words.Get(Branding.Tagline), size: 14));
            var version = V.Text(string.Format(Words.Get("Version {0}"), typeof(AboutView).Assembly.GetName().Version.ToString(3)), brush: V.Res("Muted"));
            version.VerticalAlignment = VerticalAlignment.Center;
            version.Margin = new Thickness(0, -2, 0, 2);   // (on one line with the words of the button)
            var news = Link(Words.Get("What’s new"), Branding.NewsIn(Words.Code), null, "RowChip");
            var guide = Link(Words.Get("Guide"), Branding.GuideIn(Words.Code), null, "RowChip");
            var tip = Link(Words.Get("Leave a tip"), Branding.SupportIn(Words.Code), null, "RowChip");
            news.Focusable = guide.Focusable = tip.Focusable = true;   // (not in a list, whose rows have the keyboard)
            name.Children.Add(new WrapPanel { Margin = V.Space(top: 6), Children = { version, news, guide, tip } });
            FrameworkElement logo = TrayIcon.AppPicture() is ImageSource picture ? new Image { Width = 76, Height = 76, Source = picture } : V.Icon("IcLogo", 76, V.Res("Water"));
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(right: 24, bottom: 18), Children = { logo, name } };
            var links = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(bottom: 18),
                Children = { Share(), Link(Words.Get("Report a problem"), Branding.IssuesUrl, "IcAlert"), Link(Words.Get("Source code"), Branding.RepoUrl, "IcCode") } };
            // the links stand at the end of the title's line, or under it where that has no room for both
            var head = new WrapPanel { Children = { title, links } };
            head.SizeChanged += (s, e) =>
            {
                double left = head.ActualWidth - title.DesiredSize.Width - links.ActualWidth;
                links.Margin = V.Space(left: left > 0 ? (int)left : -10, bottom: 18);   // (-10: what stands before the first link)
            };

            var parts = new Parts("about-sheet", new[] { "This PC", "How scanning works", "Source code", "Credits" },
                Part("This PC", _pc),
                Part("How scanning works", Prose("Fast scan reads the drive's own list of files, which is by far the quickest way. It needs administrator rights. " +
                    "Without them, SpaceTide goes through your folders instead.")),
                Part("Source code", Prose("SpaceTide is open source under the GNU General Public License (GPL-3.0). " +
                    "You can report bugs and suggest changes on GitHub.")),
                Part("Credits", Prose("Icons from Material Design Icons by Pictogrammers (Apache License 2.0). xxHash by Yann Collet (BSD 2-Clause). ChainHash by Thomas Dybdahl Ahle (MIT).",
                    "Cleaning lists winapp2.ini and winapp3.ini by the Winapp2 project (CC BY-SA 4.0).")))
            { Margin = V.Space(top: 14) };

            var page = new StackPanel { Margin = new Thickness(Side, 30, Side, 24), MaxWidth = 940, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Children = { head, parts } };
            // the course keeps to the room under the words, and stays away where there is none
            void Fit() { double room = ActualHeight - page.ActualHeight - 30 - 24; _course.Height = room < 100 ? 0 : Math.Min(440, room); }
            SizeChanged += (s, e) => Fit();
            page.SizeChanged += (s, e) => Fit();
            Content = new Grid { Children = { _course, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page, Focusable = false } } };
            Loaded += (s, e) => Refresh();
            Refresh();
        }

        async void Refresh()
        {
            var t = AppState.I.Tree;
            _pc.Children.Clear();
            _pc.RowDefinitions.Clear();
            if (UpdateDownload.Owner(App.DataDir, UpdateDownload.Folder) is string owner) Fact("Licensed to", owner);
            Fact("System", string.Format(Words.Get("{0} ({1}), {2} logical CPUs"), OsVersion.FriendlyName, Words.Get(Environment.Is64BitProcess ? "64-bit" : "32-bit"), Environment.ProcessorCount));
            Fact("Access", Words.Get(MainWindow.FastScanOn ? "Running as administrator (Fast scan on)"
                 : Elevation.IsAdministrator ? "Running as administrator (Fast scan off)"
                 : "Standard user (Fast scan requires administrator rights)"));
            if (t != null)
                Fact("Last scan", string.Join(", ", t.RootPath, Words.Get(Format.ScanName(t.ScanMethod)), Format.Duration(t.Elapsed), ToolList.Count(t.Files[t.Root], "file", "files")));
            Fact("Data folder", App.DataDir);
            if (t == null || _course.Of == t.RootPath) return;
            string root = _course.Of = t.RootPath;
            var scans = await Task.Run(() => Snapshots.List(root));
            if (_course.Of == root) _course.Show(scans);
        }

        /// <summary>A line of what is known of this PC: what it is, and the fact.</summary>
        void Fact(string name, string value)
        {
            int row = _pc.RowDefinitions.Count;
            _pc.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var said = V.Text(Words.Get(name), brush: V.Res("Muted"));
            var fact = new TextBlock { Text = value, Foreground = V.Res("Text"), TextWrapping = TextWrapping.Wrap };
            foreach (var text in new[] { said, fact })
            {
                text.Margin = new Thickness(0, row == 0 ? 0 : 7, 24, 0);
                Grid.SetRow(text, row);
                _pc.Children.Add(text);
            }
            Grid.SetColumn(fact, 1);
        }

        static TextBlock Prose(params string[] texts) => new TextBlock { Text = string.Join(" ", texts.Select(text => Words.Get(text))), Foreground = V.Res("Text2"), TextWrapping = TextWrapping.Wrap, LineHeight = 20 };

        /// <summary>A line of the sheet: its name at the left, what there is to say beside it.</summary>
        static FrameworkElement Part(string title, FrameworkElement body)
        {
            var name = V.Text(Words.Get(title), weight: FontWeights.SemiBold);
            name.Width = 190;
            name.TextWrapping = TextWrapping.Wrap;
            name.Padding = V.Space(right: 20);
            DockPanel.SetDock(name, Dock.Left);
            return new Border { BorderBrush = V.Res("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 14, 0, 16), Child = new DockPanel { Children = { name, body } } };
        }

        /// <summary>One click puts a few words and the address on the clipboard, to be pasted into any message.</summary>
        static Button Share()
        {
            var b = V.Button(Words.Get("Share with a friend"), (s, e) =>
            {
                var window = Window.GetWindow((Button)s);
                if (Actions.CopyText(Words.Get("I use SpaceTide to look after my files and drives on Windows. It’s small and really fast:") + " " + Branding.SiteUrl, window))
                    (window as MainWindow)?.Toast(Words.Get("Copied. Paste it into a message to your friend."));
            }, "Quiet", "IcShare");
            b.ToolTip = Words.Get("Copies a short message with the link.");
            b.Margin = V.Space(left: 8);
            return b;
        }

        static Button Link(string text, string url, string icon, string style = "Quiet")
        {
            var b = V.Button(text, (s, e) => ShellOps.OpenWithShell(url), style, icon);
            b.ToolTip = url;
            b.Margin = V.Space(left: 8);
            return b;
        }

        /// <summary>The lines of the sheet, one under another; Arrange layout moves them.</summary>
        sealed class Parts : Grid
        {
            internal Parts(string key, string[] names, params FrameworkElement[] parts)
            {
                SectionMoves moves = null;
                void Place() { for (int i = 0; i < parts.Length; i++) SetRow(parts[i], moves.Position(i)); }
                foreach (var part in parts)
                {
                    RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Children.Add(part);
                }
                moves = new SectionMoves(this, key, parts, names, Place);
                Place();
                MainWindow.RegisterLayout(this, on => moves.Show(on), () => { moves.Reset(); Place(); });
            }
        }

        /// <summary>The size of a location in its recorded scans, from edge to edge under the page.</summary>
        sealed class Course : FrameworkElement
        {
            internal string Of;
            (DateTime Time, long Size)[] _points = Array.Empty<(DateTime, long)>();

            internal void Show(List<Snapshots.Info> scans)
            {
                bool drive = ScanSet.IsDriveRoot(Of) && scans.All(s => s.UsedBytes > 0);   // (a folder's scans know what its whole drive holds)
                _points = scans.OrderBy(s => s.Taken).Select(s => (s.Taken, drive ? s.UsedBytes : s.TotalAlloc)).ToArray();
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext dc)
            {
                double w = ActualWidth, h = ActualHeight;
                if (_points.Length < 2 || w <= 0 || h <= 0) return;
                var (first, last) = (_points[0], _points[_points.Length - 1]);
                if (Format.Bytes(first.Size) == Format.Bytes(last.Size)) return;   // nothing has changed that could be told
                double span = Math.Max(1, (last.Time - first.Time).TotalSeconds);
                long least = _points.Min(p => p.Size), most = _points.Max(p => p.Size);
                Point At(int i) => new Point(w * (_points[i].Time - first.Time).TotalSeconds / span,
                    h * (0.78 - 0.76 * (_points[i].Size - least) / Math.Max(1.0, most - least)));
                StreamGeometry Shape(bool filled)
                {
                    var shape = new StreamGeometry();
                    using (var to = shape.Open())
                    {
                        to.BeginFigure(filled ? new Point(0, h) : At(0), filled, filled);
                        for (int i = filled ? 0 : 1; i < _points.Length; i++) to.LineTo(At(i), !filled, true);
                        if (filled) to.LineTo(new Point(w, h), false, false);
                    }
                    shape.Freeze();
                    return shape;
                }
                var ink = ((SolidColorBrush)V.Res("Muted")).Color;
                Color Faint(byte much) => Color.FromArgb(much, ink.R, ink.G, ink.B);
                dc.DrawGeometry(new LinearGradientBrush(Faint(76), Faint(0), 90), null, Shape(true));
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Faint(190)), 1.5) { LineJoin = PenLineJoin.Round }, Shape(false));
                void Say(string text, bool end)
                {
                    var words = Reading.Drawn(text, Reading.Plain, 12, V.Res("Text2"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    if (w > 2 * (Side + words.Width)) dc.Write(words, new Point(end ? w - Side - words.Width : Side, h - 32));
                }
                Say(LocationButton.Label(Of) + ", " + Format.FullDay(first.Time) + ": " + Format.Bytes(first.Size), false);
                Say(Format.FullDay(last.Time) + ": " + Format.Bytes(last.Size), true);
            }
        }
    }
}
