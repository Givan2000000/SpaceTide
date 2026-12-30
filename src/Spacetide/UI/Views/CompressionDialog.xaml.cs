using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Mode = Spacetide.Core.FileCompression.Mode;

namespace Spacetide.UI.Views
{
    internal partial class CompressionDialog : UserControl
    {
        readonly Window _window;
        readonly FileTree _tree;
        readonly IList<int> _nodes;
        readonly MainWindow _main;
        readonly Func<bool> _sameScan;
        CancellationTokenSource _stop;
        FileCompression.Plan _plan;
        Mode _mode;
        bool _busy, _changed;
        readonly HashSet<string> _changedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        RadioButton _ntfs;
        static string Unavailable => "LZNT1 · " + Words.Get("Unavailable");

        internal static void Show(MainWindow main, FileTree tree, IList<int> nodes, Mode mode)
        {
            var dialog = new CompressionDialog(main, tree, nodes, mode);
            Dialogs.ShowModal(dialog._window);
            if (dialog._changedFolders.Count > 0 && !main.IsClosed) main.RefreshAfterFileChanges(dialog._changedFolders);
        }

        internal CompressionDialog(MainWindow main, FileTree tree, IList<int> nodes, Mode mode)
        {
            InitializeComponent();
            _tree = tree;
            _main = main;
            _sameScan = FileStorageMenu.ScanGuard(tree);
            _nodes = nodes;
            bool sparse = mode == Mode.Sparse;
            _window = Dialogs.NewWindow(main, sparse ? Words.Get("Sparsify files") : Words.Get("File compression"));
            Heading.Content = Dialogs.Header(_window.Title, CloseOrStop);
            var room = Dialogs.Room(main);
            Width = Math.Min(660, room.Width + 48);
            MaxHeight = room.Height + 40;
            Dialogs.Card(_window, this).Padding = new Thickness();   // (the table goes from edge to edge)
            _window.KeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; CloseOrStop(); } };
            _window.Closing += (s, e) => { if (_busy) { e.Cancel = true; CloseOrStop(); } };
            _window.Closed += (s, e) => _stop?.Cancel();

            bool folders = nodes.Any(tree.IsDir);
            if (nodes.Count == 1) Target.ShowPath(tree.GetPath(nodes[0]));
            else Target.Show(null, string.Format(Words.Get("{0} items selected"), nodes.Count.ToString("N0")));
            Target.ToolTip = string.Join(Environment.NewLine, nodes.Take(8).Select(tree.GetPath)) + (nodes.Count > 8 ? "\n…" : "");
            Scope.Text = folders ? Words.Get("Only files listed in this scan are included. Folder settings stay the same.") :
                Words.Get("Files stay in place and keep their names and contents.");
            Nested.Visibility = folders ? Visibility.Visible : Visibility.Collapsed;
            Nested.Click += (s, e) => _ = Review();
            if (sparse)
            {
                Table.Visibility = Visibility.Collapsed;
                Choose(mode);
            }
            else foreach (var choice in FileStorageMenu.Choices)
            {
                var line = new Grid();
                var radio = new RadioButton { Content = line, Style = (Style)FindResource("Method") };
                foreach (var (text, width) in new[] { (choice.Title, 160.0), (choice.Use, 0), (choice.Method, 104) })
                {
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = width > 0 ? new GridLength(width) : new GridLength(1, GridUnitType.Star) });
                    var cell = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = V.Space(right: 10) };
                    cell.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Foreground)) { Source = radio });
                    Grid.SetColumn(cell, line.Children.Count);
                    line.Children.Add(cell);
                }
                if (choice.Mode == Mode.Ntfs) _ntfs = radio;
                radio.IsEnabled = FileCompression.Supported(choice.Mode, OsVersion.Version.Major);
                AutomationProperties.SetName(radio, choice.Title + " " + choice.Method);
                AutomationProperties.SetHelpText(radio, choice.Use);
                radio.Checked += (s, e) => Choose(choice.Mode);
                Methods.Children.Add(radio);
                radio.IsChecked = choice.Mode == mode;
            }
            Loaded += async (s, e) => await Review();
        }

        void Choose(Mode mode)
        {
            _mode = mode;
            Apply.Content = mode == Mode.Remove ? Words.Get("Decompress") : mode == Mode.Sparse ? Words.Get("Sparsify") : Words.Get("Compress");
            Explanation.Text = mode switch
            {
                Mode.Sparse => Words.Get("Frees the space used by empty areas inside files. This helps most with virtual machine disks. The contents of the files stay the same."),
                Mode.Remove => Words.Get("Windows will expand compressed files in place. Allow enough free space for their full size."),
                Mode.Ntfs => Words.Get("The files work as before and take less space. Photos, videos and archives save little."),
                _ => Words.Get("Best for files that rarely change, such as programs and games. A file you edit goes back to its full size.")
            };
            Limits.Text = Words.Get("Close these files first. Protected, encrypted and cloud-only files are skipped.") +
                (mode == Mode.Remove ? "" : " " + Words.Get("Files that are already compressed, or whose empty parts take no space, are left alone."));
            if (_plan != null) ShowPlan();
        }

        void ShowPlan()
        {
            bool unavailable = _mode == Mode.Ntfs && _ntfs?.IsEnabled == false;
            Count.Text = unavailable ? Unavailable : _plan.Files.Count == 0 ? Words.Get("No eligible files in this selection") :
                ToolList.Count(_plan.Files.Count, "file", "files") + " (" + Format.Bytes(_plan.Bytes) + ")";
            if (_plan.Skipped > 0) Count.Text += "    " + string.Format(Words.Get("{0} skipped"), _plan.Skipped.ToString("N0"));
            Apply.IsEnabled = !unavailable && _plan.Files.Count > 0;
        }

        internal async Task Review()
        {
            _stop?.Cancel();
            using var stop = _stop = new CancellationTokenSource();
            Apply.IsEnabled = false;
            _plan = null;
            Count.Text = Words.Get("Counting files in the scan…");
            bool nested = Nested.IsChecked == true;
            try
            {
                var (plan, ntfs) = await Task.Run(() => (FileCompression.Review(_tree, _nodes, nested, stop.Token),
                    _ntfs == null || _tree.IsSet || FileCompression.OffersNtfs(_tree.VolumeRoot)));
                if (stop.IsCancellationRequested) return;
                _plan = plan;
                if (_ntfs != null) OfferNtfs(ntfs);
                ShowPlan();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!stop.IsCancellationRequested) Count.Text = CopyStatus.Sentence(ex.Message); }
            finally { if (_stop == stop) _stop = null; }
        }

        void OfferNtfs(bool available)
        {
            _ntfs.IsEnabled = available;
            _ntfs.ToolTip = available ? null : Unavailable;
            ToolTipService.SetShowOnDisabled(_ntfs, true);
        }

        void Cancel_Click(object sender, RoutedEventArgs e) => CloseOrStop();

        void CloseOrStop()
        {
            if (!_busy) { _window.Close(); return; }
            _stop.Cancel();
            Cancel.IsEnabled = false;
            Cancel.Content = Words.Get("Stopping…");
            Notes.Text = Words.Get("Waiting for Windows to finish the current operation. Completed changes will remain.");
        }

        async void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || !Apply.IsEnabled || _plan == null) return;
            if (!_sameScan() || _plan.Version != _tree.Version)
            {
                Apply.IsEnabled = false;
                Count.Text = Words.Get("The scan changed. Select the items again.");
                return;
            }
            _busy = true;
            using var stop = _stop = new CancellationTokenSource();
            using var history = Actions.History("Compress");
            string stored = _mode == Mode.Sparse ? FileHistory.Sparsified : _mode == Mode.Remove ? FileHistory.Decompressed : FileHistory.Compressed;
            if (stored == FileHistory.Compressed) history.Method = FileStorageMenu.Choices.First(choice => choice.Mode == _mode).Method;
            var result = new FileCompression.Result { Stored = (path, size) => history.Record(stored, path, size) };
            Apply.Visibility = Options.Visibility = Nested.Visibility = Visibility.Collapsed;
            Cancel.Content = Words.Get("Stop");
            Running.Visibility = Visibility.Visible;
            Progress.Maximum = _plan.Files.Count;
            bool singleRead = _mode == Mode.Sparse && _plan.Files.Count == 1;
            if (singleRead) Progress.Maximum = _plan.Bytes;
            Progress.IsIndeterminate = !singleRead && _plan.Files.Count == 1;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            timer.Tick += (s, a) =>
            {
                Current.Text = result.Current;
                if (singleRead)
                {
                    long read = Interlocked.Read(ref result.CheckedBytes);
                    Progress.Value = read;
                    Count.Text = string.Format(Words.Get("{0} of {1} checked"), Format.Bytes(read), Format.Bytes(_plan.Bytes));
                    return;
                }
                Progress.Value = result.Done;
                Count.Text = string.Format(Words.Get("{0} of {1} files"), result.Done.ToString("N0"), _plan.Files.Count.ToString("N0"));
            };
            try
            {
                using var turn = _main.ScheduleWork(_main.CurrentPage, _window.Title, stop.Token, resource: MainWindow.WorkResource.FileChanges);
                if (turn.Waiting) Status.Text = Words.Get("Waiting in the queue…");
                if (!await turn.Ready || stop.IsCancellationRequested) result.Stopped = true;
                else if (!_sameScan())
                {
                    result.Stopped = true;
                    result.Notes.Add("The scan changed. Select the items again.");
                }
                else
                {
                    Status.Text = _mode == Mode.Sparse ? Words.Get("Checking for empty stretches…") : _mode == Mode.Remove ? Words.Get("Decompressing…") : Words.Get("Compressing…");
                    timer.Start();
                    await Task.Run(() => FileCompression.Run(_plan, _mode, result, stop.Token));
                }
            }
            catch (Exception ex) { result.Failed++; result.Stopped = true; result.Notes.Insert(0, ex.Message); }
            finally
            {
                timer.Stop();
                _changed = result.Touched;
                _changedFolders.UnionWith(result.ChangedFolders);
                _busy = false;
                _stop = null;
            }
            (history.Stopped, history.Freed, history.Left) = (result.Stopped, result.Released, _plan.Files.Count - result.Done + result.Failed);
            Status.Text = result.Stopped ? Words.Get("Stopped") : result.Failed > 0 ? Words.Get("Finished with errors") : Words.Get("Finished");
            if (result.Released != 0) Status.Text += result.Released > 0
                ? "   " + string.Format(Words.Get("{0} freed"), Format.Bytes(result.Released)) : "   " + string.Format(Words.Get("{0} added"), Format.Bytes(-result.Released));
            Progress.Visibility = Visibility.Collapsed;
            Current.Text = string.Format(Words.Get("{0} changed, {1} skipped, {2} failed"), result.Changed.ToString("N0"),
                (result.Skipped + _plan.Skipped).ToString("N0"), result.Failed.ToString("N0"));
            // (a note is a path, three spaces and why, as Core gives it in English)
            Notes.Text = string.Join(Environment.NewLine, result.Notes.Select(note =>
            {
                int at = note.LastIndexOf("   ", StringComparison.Ordinal);
                if (at < 0) return CopyStatus.Sentence(note);
                string reason = note.Substring(at + 3);
                return note.Substring(0, at + 3) + (reason == FileCompression.NtfsUnavailable ? Unavailable : CopyStatus.Sentence(reason));
            }));
            Count.Text = _changed ? Words.Get("Close to refresh the scan.") : Words.Get("No files changed.");
            Cancel.IsEnabled = true;
            Cancel.Content = Words.Get("Close");
            Cancel.Focus();
        }
    }
}
