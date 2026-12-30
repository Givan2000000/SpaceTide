using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public partial class ExploreView
    {
        void AddExportSubmenu(ItemCollection items)
        {
            items.Add(new Separator());
            var export = new MenuItem { Header = Words.Get("Export") };
            AddExportItems(export.Items);
            items.Add(export);
        }

        void AddExportItems(ItemCollection items)
        {
            if (S.Tree == null || S.Folder < 0) return;
            void Images(ItemCollection choices, int pane)
            {
                Choice(choices, Words.Get("Save PNG…"), () => _ = SaveChart(pane, 1));
                Choice(choices, Words.Get("Save high-resolution PNG (2×)…"), () => _ = SaveChart(pane, 2));
                Choice(choices, Words.Get("Copy chart image"), () => _ = SaveChart(pane, 1, copy: true));
            }
            if (_panels.Count > 0 && _room != ChartRoom.Screen)
            {
                MenuHeading(items, Words.Get("Chart image"));
                for (int i = 0; i <= _panels.Count; i++)
                {
                    var info = Charts.Of(i == 0 ? _kind : _panels[i - 1].Kind);
                    var row = new MenuItem { Header = $"{i + 1}. {info.Name}", Icon = V.Icon(info.Icon, 15, Theme.Text2) };
                    Images(row.Items, i);
                    items.Add(row);
                }
            }
            else
            {
                MenuHeading(items, string.Format(Words.Get("{0} chart"), Charts.Of(VisibleChartKind).Name));
                Images(items, 0);
            }
            items.Add(new Separator());
            var view = Choice(items, Words.Get("Export current view to CSV…"), SaveView);
            var scan = Choice(items, Words.Get("Export full scan to CSV…"), () => _ = SaveScan((MainWindow)Owner));
            view.IsEnabled = scan.IsEnabled = S.Tree.LiveSession == null;
            ToolTipService.SetShowOnDisabled(view, true);
            ToolTipService.SetShowOnDisabled(scan, true);
            view.ToolTip = view.IsEnabled ? Words.Get("The current folder and everything under it that passes the filters of Disk usage.") :
                Words.Get("Wait for the scan to finish.");
            scan.ToolTip = scan.IsEnabled ? Words.Get("Everything that was scanned, also what your filters hide.") :
                Words.Get("Wait for the scan to finish.");
        }

        static string Destination(Window owner, string name, string extension)
        {
            var dialog = new SaveFileDialog
            {
                FileName = "SpaceTide " + Export.Safe(name) + " " + DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                DefaultExt = "." + extension, Filter = extension == "png" ? Words.Get("PNG image") + " (*.png)|*.png" : Words.Get("CSV file") + " (*.csv)|*.csv",
                AddExtension = true, OverwritePrompt = true
            };
            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }

        // Write beside the destination so even a failed or interrupted export preserves an existing report.
        internal static void WriteExport(string destination, Action<string> write)
        {
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination)), Path.GetRandomFileName());
            using (new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            bool written = false;
            try
            {
                write(temp);
                written = true;
                if (File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
            }
            finally
            {
                // A replace that fails after taking the old report away leaves the new one only under its temporary name:
                // put it in place rather than lose both
                if (written && File.Exists(temp) && !File.Exists(destination)) { try { File.Move(temp, destination); } catch { } }
                File.Delete(temp);
            }
        }

        void SaveView()
        {
            var view = S.Tree;
            int folder = S.ExploreRoot;
            if (view == null || folder < 0) return;
            bool includeEmpty = !Settings.Current.HideEmptyFolders;
            _ = SaveCsv((MainWindow)Owner, view, "current view",
                (version, path, stop) => Export.WriteView(view, version, folder, includeEmpty, path, stop));
        }

        internal static Task SaveScan(MainWindow owner)
        {
            var tree = AppState.I.Tree;
            return SaveCsv(owner, tree, "full scan", (version, path, stop) => Export.WriteScan(tree, version, path, stop));
        }

        internal static Task SaveMatches(MainWindow owner, FileTree tree, int total, Func<CancellationToken, IList<int>> readAll)
            => SaveCsv(owner, tree, "all matches",
                (version, path, stop) => Export.WriteMatches(tree, version, readAll, total, path, stop));

#if TESTS
        internal static string CsvPathForTest;
#endif
        static async Task SaveCsv(MainWindow owner, FileTree tree, string name, Func<int, string, CancellationToken, int> write)
        {
            if (tree == null || tree.LiveSession != null) return;
            int version = tree.Version, sourceVersion = tree.Source.Version;
            // "Exporting current view to CSV", "Exporting full scan to CSV", "Exporting all matches to CSV"
            await SaveText(owner, name, Words.Get("Exporting " + name + " to CSV"), (path, stop) => write(version, path, stop), () =>
            {
                if (tree.Source != AppState.I.Tree || version != tree.Version || sourceVersion != tree.Source.Version)
                    throw new IOException(Words.Get("The scan changed. Export the updated results again."));
            });
        }

        /// <summary>Asks where, and writes rows there while the window can be used.</summary>
        /// <param name="write">Writes the file and says how many rows it has.</param>
        /// <param name="check">Throws when what is to be written is not there any more, after the file was chosen.</param>
        internal static async Task SaveText(MainWindow owner, string name, string busy, Func<string, CancellationToken, int> write, Action check = null)
        {
            try
            {
#if TESTS
                string path = CsvPathForTest ?? Destination(owner, name, "csv");
#else
                string path = Destination(owner, name, "csv");
#endif
                if (path == null) return;
                check?.Invoke();
                if (AppData.IsHeld(path)) throw new IOException(Words.Get("Recover is searching that drive. Choose a different drive for the CSV."));
                using var stop = new CancellationTokenSource();
                var pause = new WorkPause();
                using var activity = owner.ShowBusy(owner.CurrentPage, busy, stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: pause);
                int count = await Task.Run(() => WorkPause.Run(pause, () => write(path, stop.Token)));
                owner.Toast(ToolList.Say(count, "Saved 1 row to {1}", "Saved {0} rows to {1}", Path.GetFileName(path)), kind: NoteKind.Done);
            }
            catch (OperationCanceledException) { if (!owner.IsClosed) owner.Toast(Words.Get("CSV export stopped.")); }
            catch (Exception ex) { if (!owner.IsClosed) Dialogs.Failure(owner, Words.Get("Could not export to CSV"), ex.Message); }
        }

        IFolderChart ExportChart(int pane) => pane == 0 ? VisibleChart : _panels[pane - 1].Chart;

        async Task SaveChart(int pane, int scale, bool copy = false)
        {
            var owner = Owner;
            if (S.Tree == null || S.Folder < 0) return;
            try
            {
                var image = ChartImage(scale, pane);
                if (copy)
                {
                    Clipboard.SetImage(image);
                    (owner as MainWindow)?.Toast(Words.Get("Chart image copied"), kind: NoteKind.Done);
                    return;
                }
                string path = Destination(owner, Charts.Of(KindOf(ExportChart(pane))).Name + " " + S.Tree.GetName(S.Folder), "png");
                if (path == null) return;
                using var activity = Loading.Begin(this, Words.Get("Saving chart image"));
                await Task.Run(() => WriteExport(path, temp => WritePng(image, temp)));
                (owner as MainWindow)?.Toast(string.Format(Words.Get("Saved {0} × {1} chart to {2}"), image.PixelWidth.ToString("N0"), image.PixelHeight.ToString("N0"), Path.GetFileName(path)), kind: NoteKind.Done);
            }
            catch (Exception ex) { Dialogs.Failure(owner, Words.Get("Could not export chart"), ex.Message); }
        }

        internal static void WritePng(BitmapSource image, string file)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(file);
            encoder.Save(stream);
        }

        internal BitmapSource ChartImage(int scale, int pane = 0)
        {
            var source = ExportChart(pane);
            var chart = (FrameworkElement)source;
            chart.UpdateLayout();
            double w = chart.ActualWidth, h = chart.ActualHeight;
            if (w < 1 || h < 1) throw new InvalidOperationException(Words.Get("Open a chart before exporting it."));
            const double pad = 18, header = 58;
            // The footer describes the first pane only and may be wider than that pane in a grid.
            bool hasKey = pane == 0 && Legend.IsVisible && Legend.Children.Count > 0 && Legend.Children[0] is not TextBlock;
            double legendHeight = hasKey ? Legend.ActualHeight : 0;
            double contentWidth = hasKey ? Math.Max(w, Legend.ActualWidth) : w;
            double width = contentWidth + 2 * pad, height = header + h + pad + (legendHeight > 0 ? legendHeight + 8 : 0);
            // Bound bitmap memory for unusually large desktops or UI scales.
            double zoom = Math.Min(scale, Math.Min(8192 / Math.Max(width, height), Math.Sqrt(24000000 / (width * height))));
            var result = new RenderTargetBitmap((int)Math.Ceiling(width * zoom), (int)Math.Ceiling(height * zoom),
                96 * zoom, 96 * zoom, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(ChartBody.Background, null, new Rect(0, 0, width, height));
                void TextLine(string text, double y, double fontSize, bool title)
                {
                    var face = title ? Reading.Strong : Reading.Plain;
                    var line = Reading.Drawn(text, face, fontSize, title ? Theme.Text : Theme.Text2, zoom, TextFormattingMode.Ideal);
                    line.MaxTextWidth = contentWidth;
                    line.MaxLineCount = 1;
                    line.Trimming = TextTrimming.CharacterEllipsis;
                    dc.Write(line, new Point(Reading.FromRight ? width - pad - line.Width : pad, y));
                }
                TextLine(Charts.Of(KindOf(source)).Name, 8, 18, true);
                TextLine(S.Tree.GetPath(S.Folder), 33, 12, false);
                void Paint(FrameworkElement element, Rect box)
                {
                    // Just the area it has on its page: by itself a brush also counts what is hidden there, and makes all of it
                    // smaller to fit.  It counts as the page does, so from right to left the picture is the other way round.
                    var place = element.TransformToVisual((Visual)VisualTreeHelper.GetParent(element)).TransformBounds(new Rect(element.RenderSize));
                    var brush = new VisualBrush(element) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = place, Stretch = Stretch.Uniform };
                    if (Reading.FromRight) dc.PushTransform(new ScaleTransform(-1, 1, box.X + box.Width / 2, 0));
                    dc.DrawRectangle(brush, null, box);
                    if (Reading.FromRight) dc.Pop();
                }
                Paint(chart, new Rect(Math.Round(pad + (contentWidth - w) / 2), header, w, h));
                if (legendHeight > 0)
                {
                    // In the toolbar the key is drawn on the card. Below the chart it shares the chart's background.
                    if (LegendArea.Parent != LegendBelow)
                        dc.DrawRectangle(Theme.Surface, null, new Rect(0, header + h, width, height - header - h));
                    Paint(Legend, new Rect(Math.Round(pad + (contentWidth - Legend.ActualWidth) / 2), header + h + 8, Legend.ActualWidth, legendHeight));
                }
            }
            result.Render(visual);
            result.Freeze();
            return result;
        }
    }
}
