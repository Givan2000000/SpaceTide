using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--view explore --action undo-check: an Undo stays in reach until it is used, closed, followed by another or its page is left.</summary>
        async Task CheckUndoNote(string output)
        {
            var report = new List<string>();
            void Check(bool pass, string what) => report.Add((pass ? "PASS " : "FAIL ") + what);
            async Task Idle() => await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            async Task<bool> Until(Func<bool> holds)
            {
                for (int i = 0; i < 100 && !holds(); i++) await Task.Delay(50);
                await Idle();
                return holds();
            }
            void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            string undo = Words.Get("Undo"), folder = output + ".undo";
            Button Part(bool cross) => Descendants<Button>(UndoNote).Single(b => Equals(b.Content, undo) != cross);
            try
            {
                int used = 0, gone = 0;
                void Offer(string text = "Moved 3 items (1.2 GB) to the Recycle Bin") => Toast(text, undo, () => used++, () => gone++);

                Offer();
                await Idle();
                Check(UndoNote.IsVisible && StatusBar.IsAncestorOf(UndoNote) && ToastHost.Visibility != Visibility.Visible && !_toastTimer.IsEnabled,
                    "What can be undone stands in the status line, over nothing, and no clock takes it away");
                Toast("Checked again. The list is up to date.");
                await Idle();
                Check(UndoNote?.IsVisible == true && ToastHost.IsVisible && _toastTimer.IsEnabled, "A message that goes by itself leaves it there");
                ToastClose_Click(null, null);
                Check(UndoNote?.IsVisible == true, "So does closing that message");
                Offer("Pinned Documents.");
                await Idle();
                Check(gone == 1 && used == 0 && _undoText.Text == "Pinned Documents.", "The next thing that can be undone takes its place, and lets go of what the first one held");
                Click(Part(true));
                Check(UndoNote == null && gone == 2 && used == 0, "The cross closes it and undoes nothing");
                Offer();
                await Idle();
                Click(Part(false));
                Check(UndoNote == null && gone == 2 && used == 1, "Undo is used once and closes it");

                Offer();
                await Idle();
                ApplicationCommands.Undo.Execute(null, ViewHost);
                Check(UndoNote == null && used == 2, "Ctrl+Z does the same");
                Check(!ApplicationCommands.Undo.CanExecute(null, ViewHost), "Without an Undo in the line, Ctrl+Z has nothing to do");
                Offer();
                var search = Descendants<TextBox>(this).First(box => box.IsVisible && box.IsEnabled && !box.IsReadOnly);
                string typed = search.Text;
                search.Focus();
                search.SelectedText = "a";
                await Idle();
                ApplicationCommands.Undo.Execute(null, search);
                Check(UndoNote != null && used == 2 && search.Text == typed, "In a text box, Ctrl+Z first takes back what was typed there");

                double width = Width;
                Width = MinWidth;
                (IgnoredText.Text, IgnoredBtn.Visibility) = (Words.Get("Ignore list") + ": " + HiddenFiles(12345, 1320000000), Visibility.Visible);
                FitStatus();
                await Idle();
                Check(Shown(Part(true)) && Shown(Part(false)) && _undoText.ActualWidth + 1 >= Needs(_undoText) && !Overlaps(UndoNote, ActivityButton),
                    $"In the smallest window its words are whole beside the tasks and the sign for hidden files ({_undoText.ActualWidth:0} of {Needs(_undoText):0} units)");
                Width = width;
                UpdateStatus();
                await Idle();

                ShowView("files");
                await Idle();
                Check(UndoNote == null && gone == 3 && used == 2, "It goes with the page it was offered on");

                Directory.CreateDirectory(folder);
                var files = new[] { "first.txt", "second.txt" }.Select(name => Path.Combine(folder, name)).ToArray();
                foreach (string file in files) File.WriteAllText(file, "made up");
                foreach (string page in new[] { "copy", "delete", "rename" })
                {
                    ShowView(page);
                    await Idle();
                    var view = (FrameworkElement)ViewHost.Content;
                    void Add(string path) { if (view is CopyView copy) _ = copy.AddPaths(new[] { path }); else if (view is DeleteFilesView delete) _ = delete.AddPaths(new[] { path }); else ((RenameView)view).AddPaths(new[] { path }); }
                    ListView list = view is RenameView rename ? rename.List : Descendants<QueueList>(view).First().Files;
                    Add(files[0]);
                    bool added = await Until(() => list.Items.Count == 1);
                    Click(view is RenameView names ? names.ClearBtn : Descendants<QueueList>(view).First().ClearList);
                    bool cleared = await Until(() => list.Items.Count == 0) && UndoNote != null;
                    Add(files[1]);
                    bool another = await Until(() => list.Items.Count == 1) && UndoNote != null;
                    ApplicationCommands.Undo.Execute(null, ViewHost);
                    Check(added && cleared && another && await Until(() => list.Items.Count == 2) && UndoNote == null, $"{page}: Undo brings a cleared list back beside what was added since");
                }

                ShowView("explore");
                await Idle();
                GetView<ExploreView>("explore").FullButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Idle();
                Offer();
                await Idle();
                bool over = StatusBar.Visibility != Visibility.Visible && ToastHost.IsVisible && Equals(ToastAction.Content, undo);
                ToastAction_Click(null, null);
                Check(over && used == 3 && UndoNote == null, "Where a chart fills the window, it is offered over the chart");
                GetView<ExploreView>("explore").LeaveFull();
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            report.Add(report.All(line => line.StartsWith("PASS ")) ? "UNDO PASSED" : "UNDO FAILED");
            File.WriteAllLines(output + ".undo.txt", report);

            bool Shown(FrameworkElement part) => part.IsVisible && part.ActualWidth > 0 && new Rect(StatusFacts.RenderSize).Contains(part.TransformToAncestor(StatusFacts).TransformBounds(new Rect(part.RenderSize)));
            bool Overlaps(FrameworkElement one, FrameworkElement other) =>
                one.TransformToAncestor(this).TransformBounds(new Rect(one.RenderSize)).IntersectsWith(other.TransformToAncestor(this).TransformBounds(new Rect(other.RenderSize)));
            double Needs(TextBlock text)
            {
                var whole = new TextBlock { Text = text.Text, FontSize = text.FontSize, FontFamily = text.FontFamily, FontWeight = text.FontWeight };
                whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return whole.DesiredSize.Width;
            }
        }
    }
}
