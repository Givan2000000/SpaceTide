using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --render out.png --demo --view settings --action icon-check
        async Task<bool> CheckIconThemes(string output)
        {
            var report = new List<string>();
            void Check(bool ok, string message) => report.Add((ok ? "PASS " : "FAIL ") + message);
            Task Draw() => Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle).Task;
            var settings = GetView<SettingsView>("settings");
            settings.ShowCategory("theme");
            await Draw();
            var page = settings.Scroller;
            RadioButton Option(string name) => Descendants<RadioButton>(page).Single(r => r.IsVisible && (Equals(r.Content, name) || Equals(r.Tag, name)));
            var tree = AppState.I.Tree;
            var folder = ItemSymbol.ForPath("Sample", true);
            var files = FileTypes.All.Select(ItemSymbol.File).ToArray();
            var charts = Charts.All.Select(c => Visuals.Icon(c.Icon)).ToArray();
            bool Matches(Geometry shape, string key, IconTheme theme) => shape is GeometryGroup group &&
                group.Children.Count == 1 && ReferenceEquals(group.Children[0], IconThemes.Sample(theme, key)) && !group.Bounds.IsEmpty;
            foreach (var (theme, colors) in new[] { (IconTheme.Outline, SidebarColors.Multicolor),
                (IconTheme.Pixel, SidebarColors.Accent), (IconTheme.SpaceTide, SidebarColors.Neutral) })
            {
                Option(theme.ToString()).IsChecked = true;
                Option(colors.ToString()).IsChecked = true;
                await Draw();
                Check(Settings.Current.Icons == theme && Settings.Current.SidebarIcons == colors && AppState.I.Tree == tree &&
                    ReferenceEquals(NavHome.Tag, IconThemes.Sample(theme, "IcHome")), $"{theme} applies to the open window and keeps the scan");
                var general = Descendants<RadioButton>(settings).Single(b => AutomationProperties.GetAutomationId(b) == "settings-section-general");
                Check(ReferenceEquals(general.Tag, IconThemes.Sample(theme, "IcCog")), $"{theme} also reaches the Settings category list");
                Check(Matches(folder.Shape, "ItemFolder", theme) && FileTypes.All.Select((kind, i) =>
                    Matches(files[i].Shape, "Item" + kind, theme) && ReferenceEquals(files[i], ItemSymbol.File(kind))).All(x => x), $"{theme} updates cached file and folder icons");
                Check(Charts.All.Select((chart, i) => Matches(charts[i], chart.Icon, theme)).All(x => x), $"{theme} updates every chart shortcut");
                var home = (System.Windows.Shapes.Path)NavHome.Template.FindName("Ic", NavHome);
                Check(home.Fill == (colors == SidebarColors.Neutral ? NavHome.Foreground :
                    FindResource(colors == SidebarColors.Accent ? "AccentHover" : "ItemInkDocuments")), $"{colors} sidebar color");
                CheckIconPlaces(theme, Check);
                await Task.Delay(250);
                await Capture(output + "." + theme + ".png");
                if (theme == IconTheme.SpaceTide) continue;
                ShowView("explore");
                await Draw();
                await Task.Delay(250);
                await Capture(output + "." + theme + "-explore.png");
                ShowView("settings");
                await Draw();
                Check(Option(theme.ToString()).IsChecked == true, $"{theme} remains selected after returning to Settings");
            }
            // the same on every page as it stands, for the icons its markup places
            ShowUpdate(new UpdateCheck.Release { Version = new Version(9, 0, 0), Page = "" });   // (the title row's note of a newer version, too)
            var astray = new SortedSet<string>();
            int beside = 0;
            foreach (string view in _views.Keys.Concat(new[] { "home", "explore", "search", "rename", "files", "types", "apps", "dupes", "delete", "copy", "commander", "clean", "recover", "changes", "drives", "log", "about" }).Distinct().ToArray())
            {
                ShowView(view);
                await Draw();
                foreach (var sign in Descendants<System.Windows.Shapes.Path>(this).Where(p => p.IsVisible && p.Stretch == Stretch.Uniform && p.ActualWidth > 0))
                {
                    double Across(TextBlock t) => Math.Min(Math.Abs(t.TranslatePoint(new Point(), sign).X - sign.ActualWidth), Math.Abs(t.TranslatePoint(new Point(t.ActualWidth, 0), sign).X));
                    double Down(TextBlock t) => sign.ActualHeight / 2 - t.TranslatePoint(new Point(0, LettersMiddle(t)), sign).Y;
                    var words = VisualTreeHelper.GetParent(sign) is not Panel panel ? null : Descendants<TextBlock>(panel)
                        .Where(t => t.IsVisible && t.ActualHeight > 0 && t.ActualHeight < t.FontSize * 1.7 && t.Text.Length > 0 && Across(t) < 24 && Math.Abs(Down(t)) < 6).OrderBy(Across).FirstOrDefault();
                    if (words == null) continue;
                    beside++;
                    if (Math.Abs(Down(words)) > .55) astray.Add($"{view}: {Down(words):+0.0;-0.0} beside \"{words.Text}\"");
                }
            }
            Check(astray.Count == 0, $"On every page the {beside:N0} icons beside words stand on the middle of their letters" + (astray.Count == 0 ? "" : ", but not " + string.Join("; ", astray)));
            ShowView("settings");
            await Draw();
            settings.SearchField.Text = "Chomper";
            await Draw();
            RadioButton Moving(string group) => Descendants<RadioButton>(page).Single(r => r.IsVisible && r.GroupName.EndsWith(group) && Equals(r.Tag, "Chomper"));
            var tiles = new[] { Moving("taskanimation"), Moving("progress") };
            foreach (var tile in tiles) tile.IsChecked = true;
            await Draw();
            var faces = Descendants<Control>(page).Where(c => c.IsVisible && c.Template == FindResource("TaskChomper")).ToArray();
            Check(faces.Length == 2 && tiles.All(tile => faces.Count(tile.IsAncestorOf) == 1), "The task and progress choices share the Chomper template");
            async Task CheckMotion(Control face, bool sample)
            {
                var upper = (RotateTransform)face.Template.FindName("UpperJaw", face);
                var lower = (RotateTransform)face.Template.FindName("LowerJaw", face);
                var bite = (TranslateTransform)face.Template.FindName("BiteTravel", face);
                double minAngle = upper.Angle, maxAngle = upper.Angle, minX = bite.X, maxX = bite.X;
                bool paired = true;
                for (int i = 0; i < 15; i++)
                {
                    await Task.Delay(47);
                    minAngle = Math.Min(minAngle, upper.Angle);
                    maxAngle = Math.Max(maxAngle, upper.Angle);
                    minX = Math.Min(minX, bite.X);
                    maxX = Math.Max(maxX, bite.X);
                    paired &= Math.Abs(upper.Angle + lower.Angle) < 0.01;
                }
                bool source = PreviewMotion.GetSample(face) == sample &&
                    upper.HasAnimatedProperties == !sample && lower.HasAnimatedProperties == !sample && bite.HasAnimatedProperties == !sample;
                string kind = sample ? "preview" : "running task";
                Check(source && paired && maxAngle - minAngle > 20 && maxX - minX > 6,
                    $"The {face.ActualWidth:0}-unit Chomper moves both jaws and the dot in the {kind}");
            }
            foreach (var face in faces) await CheckMotion(face, true);
            await Capture(output + ".chomper.png");
            // Exercise the same templates with the storyboards used by a running task as well.
            foreach (var face in faces) face.SetCurrentValue(PreviewMotion.SampleProperty, false);
            await Draw();
            foreach (var face in faces) await CheckMotion(face, false);
            foreach (var face in faces) face.SetCurrentValue(PreviewMotion.SampleProperty, true);
            return FinishCheck(output + ".icons.txt", report, "ICON THEMES", report.All(line => line.StartsWith("PASS ")));
        }

        /// <summary>From the top of one line of text to the middle between the foot and the head of its capitals.</summary>
        static double LettersMiddle(TextBlock text) => Math.Round(text.BaselineOffset) - text.FontSize * .35;

        /// <summary>What is drawn of every icon has its middle on the middle of the letters beside it and of the room kept for it, whatever the shape of the sign.</summary>
        void CheckIconPlaces(IconTheme theme, Action<bool, string> check)
        {
            var off = new List<string>();
            double worst = 0;
            foreach (string key in IconThemes.Keys)
            {
                var row = (StackPanel)V.Button("H", (s, e) => { }, null, key).Content;
                row.UseLayoutRounding = true;
                row.Measure(new Size(200, 100));
                row.Arrange(new Rect(row.DesiredSize));
                var sign = (System.Windows.Shapes.Path)row.Children[0];
                var words = (TextBlock)row.Children[1];
                var ink = sign.TransformToAncestor(row).TransformBounds(sign.RenderedGeometry.Bounds);
                double left = sign.TranslatePoint(new Point(), row).X, across = ink.X + ink.Width / 2 - left - sign.Width / 2,
                    down = ink.Y + ink.Height / 2 - words.TranslatePoint(new Point(0, LettersMiddle(words)), row).Y;
                worst = Math.Max(worst, Math.Max(Math.Abs(across), Math.Abs(down)));
                if (Math.Abs(across) > .5 || Math.Abs(down) > .5) off.Add($"{key} {across:+0.0;-0.0} {down:+0.0;-0.0}");
            }
            check(off.Count == 0, $"{theme}: every icon stands in the middle of its room and on that of the letters beside it, {worst:0.00} units off at most" + (off.Count == 0 ? "" : ": " + string.Join("; ", off)));
        }
    }
}
