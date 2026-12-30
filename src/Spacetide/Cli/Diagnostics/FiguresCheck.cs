#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// What the figures, maps and folded rows of the tools say, with the made-up files: the copies a row stands for on the map, the
        /// free space bars, the figures over the rename rules, and what is clean already.  Writes <c>&lt;output&gt;.figures.txt</c>, which ends with FIGURES PASSED.
        /// </summary>
        async Task<bool> CheckFigures(string output)
        {
            var report = new List<string>();
            bool passed = true;
            void Check(bool ok, string what)
            {
                passed &= ok;
                report.Add((ok ? "PASS " : "FAIL ") + what);
            }
            async Task Settle(int wait = 900)
            {
                await Task.Delay(wait);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            string folder = Path.Combine(Path.GetTempPath(), "SpaceTide-Figures-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                ShowView("dupes");
                var dupes = GetView<DuplicatesView>("dupes");
                dupes.PrepareForRender("demo");
                await Settle();
                dupes.CheckPointing(Check);

                ShowView("copy");
                await Settle();
                var copy = GetView<CopyView>("copy");
                copy.PrepareForRender("full");
                await Settle();
                var free = Descendants<Figure>(copy).Where(figure => figure.IsVisible).Select(figure => figure.Picture.PartsForTest).FirstOrDefault(parts => parts.Inks?.Contains(null) == true);
                Check(free.Values?.Length == 2 && free.Values.All(part => part > 0), "Copy / Move: more than fits has a part with room and one without in its figure");

                // (a half opaque bar that is in no clip is drawn in a layer as large as the window: a window drawn without the graphics card stutters)
                var bars = new FigurePicture { Visibility = Visibility.Visible };
                bars.Bars(new double[] { 5, 4, 3, 2, 1 }, 0);
                bars.Measure(new Size(200, 200));
                bars.Arrange(new Rect(0, 0, 200, 200));
                bool Loose(System.Windows.Media.DrawingGroup group) => group != null && group.ClipGeometry == null &&
                    (group.Opacity < 1 || group.Children.OfType<System.Windows.Media.DrawingGroup>().Any(Loose));
                var drawn = System.Windows.Media.VisualTreeHelper.GetDrawing(bars);
                Check(drawn != null && !Loose(drawn), "the half opaque bars of a figure are drawn in a clip");

                ShowView("clean");
                await Settle();
                await GetView<CleanupView>("clean").CheckClean(Check);

                Directory.CreateDirectory(folder);
                foreach (string name in new[] { "IMG_1.jpg", "IMG_2.jpg", "IMG_3.jpg", "notes.txt" }) File.WriteAllText(Path.Combine(folder, name), "made up");
                ShowView("rename");
                await Settle();
                var rename = GetView<RenameView>("rename");
                rename.PrepareForRender(folder + "|replace:IMG_=Lisbon ");
                await Settle();
                rename.CheckFigures(Check);
                Check(Directory.GetFiles(folder).Length == 4 && File.Exists(Path.Combine(folder, "IMG_1.jpg")), "Rename: looking at the figures renames nothing");
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
            return FinishCheck(output + ".figures.txt", report, "FIGURES", passed);
        }
    }
}
#endif
