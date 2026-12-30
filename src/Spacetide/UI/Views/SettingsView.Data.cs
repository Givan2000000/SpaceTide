using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Organize;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        TextBlock _historyUse, _savedUse, _undoUse, _transferUse;
        Button _deleteSaved, _deleteHistory;
        StackPanel _drives;

        /// <summary>History and data: the snapshots the Disk changes page compares, and everything else SpaceTide keeps on
        /// this PC, each with the way to clear it.</summary>
        void AddData(Panel page)
        {
            // ---------------------------------------------------------------- history
            _historyUse = V.Text("", "Caption");
            _historyUse.VerticalAlignment = VerticalAlignment.Center;
            _deleteHistory = V.Button(Words.Get("Delete history"), (s, e) =>
            {
                if (!Dialogs.Confirm(Window.GetWindow(this), Words.Get("Delete the whole scan history?"),
                        string.Format(Words.Get("Permanently delete all snapshots ({0}) from Disk changes?"), _historyUse.Text) + " " +
                        Words.Get("You can record new snapshots with your next scan."), Words.Get("Delete history"), danger: true)) return;
                InHistory(() => { Snapshots.DeleteAll(); Snapshots.TotalBytes(out int left); return left; }, Words.Get("Scan history deleted"), _deleteHistory);
            }, "QuietDanger");
            _drives = new StackPanel();
            page.Children.Add(Section("Scan history",
                Row("Record every scan", "Lets you see on the Disk changes page what grew.",
                    Toggle(S.KeepHistory, v => S.KeepHistory = v)),
                Row("History on this PC", null, Pair(_historyUse, _deleteHistory)),
                More("history", "What is kept, and for how long", S.HistoryThin || S.HistoryKeepDays != 0,
                Row("Older snapshots", "Fewer means one a day, and one a week after a month.",
                    Choice("thin", S.HistoryThin, v =>
                    {
                        if (v && !Dialogs.Confirm(Window.GetWindow(this), Words.Get("Keep fewer of the older snapshots?"),
                                Words.Get("After the first day, only one snapshot per day will remain. After the first month, only one per week will remain. This permanently deletes the others."), Words.Get("Keep fewer snapshots"), danger: true))
                        {
                            Dispatcher.BeginInvoke(new Action(Build));
                            return;
                        }
                        S.HistoryThin = v;
                        S.Apply();
                        if (v) InHistory(() => { Snapshots.ApplyRetention(); return 0; });
                    }, (Words.Get("Every scan"), false), (Words.Get("Fewer older scans"), true))),
                Row("Delete snapshots older than", null,
                    Choice("keep", S.HistoryKeepDays, v =>
                    {
                        int before = S.HistoryKeepDays;
                        bool shorter = v != 0 && (before == 0 || v < before);
                        // a shorter period deletes scans: ask first, and put the choice back if the answer is no
                        if (shorter && !Dialogs.Confirm(Window.GetWindow(this), Words.Get("Delete older snapshots?"),
                                Words.Get("Snapshots older than the new limit are deleted now. This cannot be undone."), Words.Get("Delete them"), danger: true))
                        {
                            Dispatcher.BeginInvoke(new Action(Build));
                            return;
                        }
                        S.HistoryKeepDays = v;
                        S.Apply();
                        if (shorter) InHistory(() => { Snapshots.ApplyRetention(); return 0; });
                    }, (Words.Get("Never"), 0), (Words.Get("1 year"), 365), (Words.Get("3 months"), 92), (Words.Get("1 month"), 31))),
                Wide("Recorded drives and folders", _drives))));

            // ---------------------------------------------------------------- storage
            _savedUse = V.Text("", "Caption");
            _savedUse.VerticalAlignment = VerticalAlignment.Center;
            var deleteSaved = _deleteSaved = V.Button(Words.Get("Delete saved scans"), (s, e) =>
            {
                long bytes = ScanCache.TotalBytes();
                if (bytes == 0 || !Dialogs.Confirm(Window.GetWindow(this), Words.Get("Delete all saved scans?"),
                        string.Format(Words.Get("Remove {0} of saved scan results from this PC?"), Format.Bytes(bytes)) + " " +
                        Words.Get("You'll need to scan these locations again to reopen their results. Your snapshots on the Disk changes page are kept."), Words.Get("Delete saved scans"), danger: true)) return;
                _main.DropHeldSave();
                ScanCache.DeleteAll();
                UpdateUsage();
                _main.Toast(_deleteSaved.IsEnabled ? Words.Get("Some saved scans could not be deleted") : Words.Get("Saved scans deleted"), kind: _deleteSaved.IsEnabled ? NoteKind.Failure : NoteKind.Done);
            }, "QuietDanger");
            var openData = V.Button(Words.Get("Open folder"), (s, e) => Actions.OpenFolder(App.DataDir));
            // the searches the Search page offers again while its box is empty
            int searches = Settings.Current.RecentSearches.Count;
            var searchCount = V.Text(searches == 0 ? Words.Get("None") : searches == 1 ? Words.Get("1 search") : string.Format(Words.Get("{0} searches"), searches), "Caption");
            searchCount.VerticalAlignment = VerticalAlignment.Center;
            Button clearSearches = null;
            clearSearches = V.Button(Words.Get("Clear searches"), (s, e) =>
            {
                if (!Dialogs.Confirm(Window.GetWindow(this), Words.Get("Clear recent searches?"), string.Format(Words.Get("Remove {0} from the suggestions of the search box?"), searchCount.Text), Words.Get("Clear searches"), danger: true)) return;
                RecentSearches.Clear();
                searchCount.Text = Words.Get("None");
                clearSearches.IsEnabled = false;
                _main.Toast(Words.Get("Recent searches cleared"), kind: NoteKind.Done);
            });
            clearSearches.IsEnabled = searches > 0;
            // the Drive health page's speed tests, kept so a drive's next test can be set beside them
            int tests = Core.Drives.SpeedHistory.Load().Count;
            var testCount = V.Text(tests == 0 ? Words.Get("None") : tests == 1 ? Words.Get("1 test") : string.Format(Words.Get("{0} tests"), tests), "Caption");
            testCount.VerticalAlignment = VerticalAlignment.Center;
            Button clearTests = null;
            clearTests = V.Button(Words.Get("Clear results"), (s, e) =>
            {
                if (!Dialogs.Confirm(Window.GetWindow(this), Words.Get("Clear speed test results?"), string.Format(Words.Get("Remove the results of {0} from Drive health? The error counts noted for each drive are removed too."), testCount.Text), Words.Get("Clear results"), danger: true)) return;
                Core.Drives.SpeedHistory.Clear();
                Core.Drives.HealthRecord.Clear();
                testCount.Text = Words.Get("None");
                clearTests.IsEnabled = false;
                _main.Toast(Words.Get("Speed tests cleared"), kind: NoteKind.Done);
            });
            clearTests.IsEnabled = tests > 0;
            page.Children.Add(Section("Stored on this PC",
                PreferencesRow(),
                Row(ImportHistory, HistoryDetails, V.Button(Words.Get("Browse…"), ImportScans, icon: "IcFolder")),
                Row("Saved scan results", "Open your last results without scanning again.",
                    Pair(_savedUse, deleteSaved)),
                Row("Remember recent searches", "Shows your last searches in the search box.",
                    Toggle(S.RememberSearches, v => S.RememberSearches = v)),
                Row("Recent searches", null,
                    Pair(searchCount, clearSearches)),
                Row("Speed test results", "Shows how a drive's speed changes over time.",
                    Pair(testCount, clearTests)),
                Row("Data folder", App.DataDir, openData)));

            _transferUse = V.Text("", "Caption");
            _undoUse = V.Text("", "Caption");
            page.Children.Add(Section("Action log and Undo",
                Row("Action log", "Everything you copied, moved, renamed or deleted, with Undo where it is possible.",
                    Pair(V.Button(Words.Get("Open action log"), (s, e) => _main.ShowView("log"), icon: "IcHistory"),
                        Pair(V.Button(Words.Get("Copies"), (s, e) => _main.ShowLog("log", (int)ActionSource.Did.Copied)),
                            V.Button(Words.Get("Moves"), (s, e) => _main.ShowLog("log", (int)ActionSource.Did.Moved))))),
                Row("Keep Undo history for moves", "Lets you undo a move later on.",
                    Toggle(S.KeepMoveUndo, v => S.KeepMoveUndo = v)),
                Row("Transfer history", "How many copies and moves the log keeps.",
                    Pair(_transferUse, TransferHistoryOptions())),
                Row("Undo history", "How far back you can undo renames and moves.",
                    Pair(_undoUse, UndoHistoryOptions()))));
        }

        /// <summary>The page is made again: what the last one showed of the history is not updated any more.</summary>
        void ForgetUsage()
        {
            _historyUse = _savedUse = _undoUse = _transferUse = null;
            _drives = null;
            _deleteSaved = _deleteHistory = null;
        }

        /// <summary>Deletes from the scan history.  Thousands of scans take their time, and one that is being recorded is waited for:
        /// neither holds up the window.</summary>
        /// <param name="delete">Returns how many are left of what was to go.</param>
        /// <param name="pressed">Its button, which is not pressed twice.</param>
        async void InHistory(Func<int> delete, string done = null, Button pressed = null)
        {
            if (pressed != null) pressed.IsEnabled = false;
            bool failed = false;
            using (Loading.Begin(this, Words.Get("Deleting snapshots"), delayBar: true))
                try
                {
                    int left = await Task.Run(delete);
                    if (left > 0) (done, failed) = (Words.Get("Some snapshots could not be deleted"), true);
                }
                catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    done = Words.Get("Some snapshots could not be deleted") + ". " + Words.Get(ex.Message);
                    failed = true;
                }
                finally { if (!_main.IsClosed) UpdateUsage(); }   // (its button too)
            if (done != null && !_main.IsClosed) _main.Toast(done, kind: failed ? NoteKind.Failure : NoteKind.Done);
        }

        void UpdateUsage()
        {
            if (_historyUse == null) return;
            long history = Snapshots.TotalBytes(out int count);
            _historyUse.Text = count == 0 ? Words.Get("Nothing recorded yet") : (count == 1 ? Words.Get("1 scan") : string.Format(Words.Get("{0} scans"), count.ToString("N0"))) + ", " + Format.Bytes(history);
            _deleteHistory.IsEnabled = count > 0;
            _drives.Children.Clear();
            foreach (var d in Snapshots.Drives())
            {
                var g = new Grid { Margin = V.Space(top: 4, bottom: 4) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                bool set = ScanSet.IsSet(d.RootPath);
                g.Children.Add(V.Icon(set ? "IcFiles" : d.RootPath.Length <= 3 ? "IcDrive" : "IcFolder", 15, set ? V.Res("Accent") : d.RootPath.Length <= 3 ? V.Res("Text2") : Visuals.FolderBrush));
                var text = new StackPanel { Margin = V.Space(left: 12, right: 12), VerticalAlignment = VerticalAlignment.Center };
                var name = V.Text(set ? string.Format(Words.Get("{0} (together)"), Words.Label(d.RootPath)) : d.RootPath, weight: FontWeights.SemiBold);
                if (set) name.ToolTip = string.Join(Environment.NewLine, ScanSet.Parts(d.RootPath));
                text.Children.Add(name);
                var cap = V.Text(d.Count == 1 ? Words.Get("1 scan") + ", " + Format.ShortDay(d.First) + " (" + Format.Bytes(d.Bytes) + ")"
                    : string.Format(Words.Get("{0} scans from {1} to {2} ({3})"), d.Count.ToString("N0"), Format.ShortDay(d.First), Format.ShortDay(d.Last), Format.Bytes(d.Bytes)), "Caption");
                cap.Margin = V.Space(top: 2);
                text.Children.Add(cap);
                Grid.SetColumn(text, 1);
                g.Children.Add(text);
                string root = d.RootPath;
                string shown = set ? string.Format(Words.Get("{0} together"), Words.Label(d.RootPath)) : root;
                int n = d.Count;
                Button del = null;
                del = V.Button(Words.Get("Delete"), (o, e) =>
                {
                    if (!Dialogs.Confirm(Window.GetWindow(this), string.Format(Words.Get("Delete the history of {0}?"), shown),
                            string.Format(Words.Get("Permanently delete {0} recorded snapshots for {1}?"), n.ToString("N0"), shown) +
                            (set ? " " + Words.Get("Each location keeps its individual history.") : "") +
                            " " + Words.Get("You can still reopen the latest saved scan."), Words.Get("Delete"), danger: true)) return;
                    InHistory(() => { Snapshots.DeleteDrive(root); return Snapshots.List(root).Count; }, string.Format(Words.Get("History of {0} deleted"), shown), del);
                }, "QuietDanger");
                del.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(del, 2);
                g.Children.Add(del);
                _drives.Children.Add(g);
            }
            if (_drives.Children.Count == 0) _drives.Children.Add(V.Text(Words.Get("No snapshots recorded yet."), "Caption"));
            long saved = ScanCache.TotalBytes();
            _savedUse.Text = saved == 0 ? Words.Get("None") : Format.Bytes(saved);
            if (_deleteSaved != null) _deleteSaved.IsEnabled = saved > 0;
            ShowHistoryUse();
            RefreshPreview();
        }

        /// <summary>What SpaceTide keeps on this PC, and how far back its snapshots go with the choices made.</summary>
        FrameworkElement DataPreview(bool small)
        {
            var total = V.Text("", "H3");
            var bar = new Grid { Height = 14, Margin = V.Space(top: 10, bottom: 8) };
            var legend = new WrapPanel();
            Fill();
            return Scenes(small, Scene("Stored on this PC", new StackPanel { Margin = V.Space(16, 12, 16, 8), Children = { total, bar, legend } }),
                Scene("Older snapshots", new KeptSnapshots { MinHeight = 118 }));

            async void Fill()
            {
                var (saved, history, undo, all) = await Task.Run(() =>
                {
                    long bytes = 0;
                    try { foreach (var file in new DirectoryInfo(App.DataDir).EnumerateFiles("*", SearchOption.AllDirectories)) bytes += file.Length; }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (a file that went meanwhile: what was counted is shown)
                    long records = OrganizeRun.HistoryBytes(out long unpacked);
                    return (ScanCache.TotalBytes(), Snapshots.TotalBytes(out _), records, bytes - unpacked);
                });
                long rest = Math.Max(0, all - saved - history);
                total.Text = Format.Bytes(saved + history + undo + rest);
                V.Composition(bar, legend, new[]
                {
                    (Words.Get("Saved results"), saved, V.Res("Water"), (Action)null), (Words.Get("Snapshots"), history, Visuals.FolderBrush, null),
                    (Words.Get("Undo history"), undo, V.Res("Accent"), null),
                    (Words.Get("Everything else"), rest, V.Res("Muted"), null)
                }.Where(part => part.Item2 > 0).ToList());
            }
        }

        /// <summary>A line for each scan of a year with three a day, as many of them as are kept.</summary>
        sealed class KeptSnapshots : FrameworkElement
        {
            public KeptSnapshots() => FlowDirection = FlowDirection.LeftToRight;   // (time runs from left to right, as in the charts)

            protected override void OnRender(DrawingContext dc)
            {
                // each part is as wide as the next, however long: the last day, the month before it and the rest of the year
                var parts = new[] { (Words.Get("1 year"), 365.0), (Words.Get("1 month"), 31.0), (Words.Get("24 hours"), 1.0) };
                double width = (ActualWidth - 32) / parts.Length, bottom = ActualHeight - 32;
                Brush ink = V.Res("Accent"), faint = V.Res("Line");
                for (int i = 0; i < parts.Length; i++)
                {
                    var (name, days) = parts[i];
                    double left = 16 + i * width;
                    int shown = i == 2 ? 3 : 31;
                    for (int k = 0; k < shown; k++)
                    {
                        double age = days * (shown - k) / shown;
                        bool kept = S.KeepHistory && (S.HistoryKeepDays == 0 || age <= S.HistoryKeepDays) && (!S.HistoryThin || i == 2 || i == 1 && k % 3 == 0 || k % 6 == 0);
                        dc.DrawRectangle(kept ? ink : faint, null, new Rect(Math.Round(left + (k + 0.5) * width / shown) - 1, 16, 2, bottom - 16));
                    }
                    var words = new FormattedText(name, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection, new Typeface(System.Windows.Documents.TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11.5, V.Res("Muted"), VisualTreeHelper.GetDpi(this).PixelsPerDip)
                        { MaxTextWidth = Math.Max(1, width - 6), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
                    dc.DrawText(words, new Point(left + 3, bottom + 8));
                }
            }
        }
    }
}
