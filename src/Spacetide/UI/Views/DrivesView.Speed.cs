using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Drives;

namespace Spacetide.UI.Views
{
    /// <summary>A speed as a bar, with a thin line where the previous test ended.</summary>
    sealed class SpeedBar : FrameworkElement
    {
        readonly double _share, _before;

        /// <param name="share">Of a full bar, 0 to 1; not a number while it is not measured.</param>
        internal SpeedBar(double share, double before)
        {
            (_share, _before) = (share, before);
            Height = 20;
            SnapsToDevicePixels = true;
            Loaded += (s, e) => Theme.Changed += InvalidateVisual;
            Unloaded += (s, e) => Theme.Changed -= InvalidateVisual;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double Along(double share) => Math.Round(ActualWidth * Math.Max(0, Math.Min(1, share)));
            dc.DrawRectangle(Theme.Live("Track"), null, new Rect(0, 0, ActualWidth, ActualHeight));
            if (_share >= 0) dc.DrawRectangle(Theme.Live("Muted"), null, new Rect(0, 0, Math.Max(2, Along(_share)), ActualHeight));
            if (_before > 0) dc.DrawRectangle(Theme.Live("Text"), null, new Rect(Math.Max(0, Along(_before) - 2), 0, 2, ActualHeight));
        }
    }

    /// <summary>The speed test of a drive: started from its page, one drive at a time, and kept (SpeedHistory) so
    /// the next result can be set beside it.</summary>
    public sealed partial class DrivesView
    {
        CancellationTokenSource _test;      // the test running, if one
        int _testing = -1;                  // the drive it runs on
        char _testLetter;
        int _step;                          // 0 to 6
        readonly double[] _measured = new double[7];

        /// <summary>The volume a test of the drive writes its file on: the one with the most room, if it has room.</summary>
        static DriveVolume TestVolume(DriveHealth d) =>
            d.Volumes.Where(v => v.Info.IsReady && SpeedTest.SizeFor(v.Info.FreeBytes) > 0).OrderByDescending(v => v.Info.FreeBytes).FirstOrDefault();

        bool CanTest(DriveHealth d) => _test == null && !_reading && TestVolume(d) != null;

        string WhyNoTest(DriveHealth d) => TestVolume(d) == null
            ? d.Volumes.Count == 0 ? Words.Get("A drive letter is required for the speed test.") : Words.Get("Too little free space for a test file.")
            : _reading ? Words.Get("Reading the drives…")
            : _test != null ? Words.Get("Wait for the current drive speed test to finish.")
            : Words.Get("The test file could overwrite deleted data. Recover any files you need before testing this drive.");

        void Speed_Click(object sender, RoutedEventArgs e) => AskSpeed(Chosen);

        async void AskSpeed(DriveHealth d)
        {
            if (d == null || !CanTest(d)) return;
            var volume = TestVolume(d);
            char letter = volume.Info.Letter;
            long maximum = SpeedTest.SizeFor(volume.Info.FreeBytes);
            // the test file goes into free space, where deleted files may still be waiting to be recovered
            if (AppData.IsHeld(letter + @":\"))
            {
                Dialogs.Info(Window.GetWindow(this), string.Format(Words.Get("Recover is searching {0}:"), letter),
                    string.Format(Words.Get("The test file would go into the free space where the deleted files are. Recover what you need and leave Recover first, then test {0}:."), letter));
                return;
            }
            if (!Dialogs.Confirm(Window.GetWindow(this), string.Format(Words.Get("Test the speed of {0}:?"), letter), SpeedQuestion(d, letter, maximum),
                Words.Get("Test speed"), review: true)) return;
            await TestSpeedAsync(d, volume, maximum);
        }

        static string SpeedQuestion(DriveHealth d, char letter, long size) =>
            (d.Verdict == HealthVerdict.Bad ? Words.Get("This drive reports that it may fail soon. Copy your files first.") + "\n\n" : "") +
            string.Format(Words.Get("SpaceTide writes a {0} test file on {1}: for 15 to 30 seconds, then removes it."), Format.Bytes(size), letter) + "\n\n" +
            string.Format(Words.Get("The test file can overwrite deleted files on {0}: for good. If you want to recover anything from this drive, do that first."), letter);

        async Task TestSpeedAsync(DriveHealth d, DriveVolume volume, long maximum)
        {
            if (_test != null) return;
            char letter = volume.Info.Letter;
            using var loading = Loading.Begin(this, Words.Get("Testing drive speed"), report: false);
            using var cts = new CancellationTokenSource();
            BeginTest(cts, d, letter);
            string title = string.Format(Words.Get("Testing {0}:"), letter), detail = null, size = null;
            void Report()
            {
                _main.ShowToolActivity(this, "drives", title, cts.Cancel, cts.IsCancellationRequested, fraction: _step < 0 ? -1 : _step / 7.0, noPause: NoPause, done: detail);
                if (!cts.IsCancellationRequested) ShowStep(size);
            }
            using var turn = _main.ScheduleWork("drives", string.Format(Words.Get("Test drive speed on {0}:"), letter), cts.Token, "drives");
            using var stopping = cts.Token.Register(() =>
            {
                Work.Stopping();
                Report();
            });
            using var history = new ScanHistory.BackgroundRun("Drive speed test", letter + @":\");
            try
            {
                if (!await turn.Ready) { await history.FinishAsync("Stopped", "Removed from queue."); return; }
                Report();
                var r = await Task.Run(() =>
                {
                    void Show(Action change) => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_test != cts) return;
                        change();
                        if (Chosen?.Number == _testing) ShowSpeed();
                    }));
                    return SpeedTest.RunConfirmed(volume, maximum, 2.0, (i, what, bytes) => Show(() =>
                    {
                        (_step, _stepName, size) = (i, what, Format.Bytes(bytes));
                        detail = string.Format(Words.Get("{0} ({1} of 7)"), what, i + 1);
                        Report();
#if TESTS
                        _onStep?.Invoke(what + $" ({i + 1} of 7)");
#endif
                    }), cts.Token, Words.Get, (i, speed) => Show(() => _measured[i] = speed));
                });
                r.DriveKey = d.Key;
                if (r.Error == null)
                {
                    await Task.Run(() => SpeedHistory.Add(r));
                    _history.Add(r);
                }
                await history.FinishAsync(cts.IsCancellationRequested ? "Stopped" : r.Error != null ? "Failed" : "Completed",
                    r.Error ?? $"Read: {r.SeqRead:N1} MB/s\nWrite: {r.SeqWrite:N1} MB/s");
                if (r.Error != null && !cts.IsCancellationRequested) _main.Toast(string.Format(Words.Get("Speed test of {0}: not finished - {1}"), letter, r.Error), kind: NoteKind.Problem);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { await history.FinishAsync("Stopped", "Speed test stopped."); }
            catch (Exception ex) { await history.FinishAsync("Failed", ex.Message); _main.Toast(Words.Get("Speed test failed.") + " " + ex.Message, kind: NoteKind.Problem); }
            finally
            {
                _main.ShowToolActivity(this, "drives", null);
                EndTest();
                if (_drivesChanged && IsVisible) Read();
                else Build();
            }
        }

        static string NoPause => Words.Get("A speed test cannot pause: the drive would rest in the middle, and the result would not be its own speed.");
        string _stepName;

        void BeginTest(CancellationTokenSource test, DriveHealth d, char letter)
        {
            (_test, _testing, _testLetter, _step, _stepName) = (test, d.Number, letter, -1, null);
            for (int i = 0; i < _measured.Length; i++) _measured[i] = double.NaN;
            _chosen = _picked = d;
            Work.Begin(string.Format(Words.Get("Testing {0}:"), letter), test.Cancel, noPause: NoPause);
            ListStrip.Visibility = SideStrip.Visibility = Visibility.Collapsed;   // (its place is the test's meanwhile)
            _main.UpdateNavigation();
            Build();
        }

        void EndTest()
        {
            _test = null;
            _testing = -1;
            Work.End();
            ListStrip.Visibility = SideStrip.Visibility = Visibility.Visible;
            _main.UpdateNavigation();
        }

        void ShowStep(string size) => Work.Report(_stepName == null ? Words.Get("Starting…") : string.Format(Words.Get("{0} ({1} of 7)"), _stepName, _step + 1), _step < 0 ? -1 : _step / 7.0,
            size == null ? null : string.Format(Words.Get("{0} test file, deleted at the end"), size), NoPause);

        // ------------------------------------------------------------------ the results

        void ShowSpeed()
        {
            var d = Chosen;
            if (d == null) return;
            var tests = SpeedHistory.Of(d.Key, _history);
            bool testing = _test != null && _testing == d.Number;
            SpeedResult r = testing ? Measured() : tests.FirstOrDefault(), before = testing ? tests.FirstOrDefault() : tests.Skip(1).FirstOrDefault();
            SpeedTook.Text = testing || !(r?.Seconds > 0) ? "" : string.Format(Words.Get("{0} s"), Math.Round(r.Seconds).ToString("N0"));
            SpeedWhen.Text = testing ? string.Format(Words.Get("testing {0}: now"), _testLetter)
                : r == null ? Words.Get("not tested yet") : string.Format(Words.Get("tested {0} on {1}:"), Format.Day(r.When), r.Letter);
            SpeedWhen.ToolTip = testing || r == null ? null : string.Format(Words.Get("Tested {0} on {1}:"), Format.Moment(r.When), r.Letter);
            SpeedRows.Visibility = r == null ? Visibility.Collapsed : Visibility.Visible;
            PlaceSpeedHeads();
            SpeedBtn.Content = Words.Get(tests.Count > 0 ? "Test again…" : "Test speed…");
            SpeedBtn.IsEnabled = CanTest(d);
            SpeedBtn.ToolTip = WhyNoTest(d);
            if (r == null)
            {
                SpeedNote.Text = TestVolume(d)?.Info is VolumeInfo volume
                    ? string.Format(Words.Get("Writes a {0} test file on {1}: for 15 to 30 seconds, then removes it."), Format.Bytes(SpeedTest.SizeFor(volume.FreeBytes)), volume.Letter) : WhyNoTest(d);
                return;
            }
            // a full bar: what a drive like this one reaches, or the fastest there is to show
            double usual = d.IsNvme ? d.LinkMBps : d.IsSata && d.Ssd == true ? 550 : d.Ssd == false ? 280 : 0;
            double fastest = new[] { r, before }.Where(x => x != null).SelectMany(x => new[] { x.SeqRead, x.SeqWrite, x.Rnd32Read, x.Rnd32Write, x.Rnd1Read, x.Rnd1Write })
                .Where(speed => !double.IsNaN(speed)).DefaultIfEmpty(0).Max();
            double full = Math.Max(1, Math.Max(usual, fastest));
            ShowSpeedRows(r, before, full, testing);
            string text = usual <= 0 || fastest > usual ? string.Format(Words.Get("A full bar is {0}, the fastest result here."), Speed(full))
                : d.IsNvme ? string.Format(Words.Get("A full bar is {0}, about what its connection carries."), Speed(full))
                : string.Format(Words.Get("A full bar is {0}."), Speed(full));
            if (!d.IsNvme && usual > 0) text += " " + Words.Get(d.Ssd == true ? "A SATA SSD reads up to about 550 MB/s" : "A hard disk reads about 100 to 280 MB/s, fastest at its start") + ".";
            if (before != null) text += " " + string.Format(Words.Get("Thin lines: the previous test ({0}), {1} and {2} for large blocks."), Format.Day(before.When), Speed(before.SeqRead), Speed(before.SeqWrite));
            SpeedNote.Text = text;
        }

        SpeedResult Measured() => new SpeedResult
        {
            SeqRead = _measured[1], SeqWrite = _measured[2], Rnd32Read = _measured[3], Rnd32Write = _measured[4], Rnd1Read = _measured[5], Rnd1Write = _measured[6],
        };

        void ShowSpeedRows(SpeedResult r, SpeedResult before, double full, bool testing)
        {
            var rows = new (string Label, string Tip, double Read, double Write, double ReadBefore, double WriteBefore, bool Small)[]
            {
                (Words.Get("Large blocks"), Words.Get("1 MB at a time, 8 waiting, one after another: copying big files (SEQ1M Q8T1)"), r.SeqRead, r.SeqWrite, before?.SeqRead ?? 0, before?.SeqWrite ?? 0, false),
                (Words.Get("Small blocks, 32 at a time"), Words.Get("4 KB anywhere in the file, 32 waiting: many small files at once (RND4K Q32T1)"), r.Rnd32Read, r.Rnd32Write, before?.Rnd32Read ?? 0, before?.Rnd32Write ?? 0, true),
                (Words.Get("Small blocks, one at a time"), Words.Get("4 KB anywhere in the file, one after another: starting a program, opening small files (RND4K Q1T1)"), r.Rnd1Read, r.Rnd1Write, before?.Rnd1Read ?? 0, before?.Rnd1Write ?? 0, true),
            };
            SpeedRows.Children.Clear();
            SpeedRows.RowDefinitions.Clear();
            void Put(UIElement part, int row, int column)
            {
                Grid.SetRow(part, row);
                Grid.SetColumn(part, column);
                SpeedRows.Children.Add(part);
            }
            for (int i = 0; i < rows.Length; i++)
            {
                var x = rows[i];
                SpeedRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                Put(new TextBlock { Text = x.Label, ToolTip = x.Tip, Style = (Style)FindResource("Quietly") }, i, 0);
                for (int way = 0; way < 2; way++)
                {
                    double speed = way == 0 ? x.Read : x.Write;
                    Put(new SpeedBar(speed / full, (way == 0 ? x.ReadBefore : x.WriteBefore) / full) { ToolTip = x.Tip }, i, way == 0 ? 1 : 4);
                    bool now = testing && _step == 1 + i * 2 + way;
                    var text = new TextBlock
                    {
                        Text = !double.IsNaN(speed) ? Speed(speed) : Words.Get(now ? "Testing…" : "Waiting"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = double.IsNaN(speed) ? FontWeights.Normal : FontWeights.SemiBold, Foreground = V.Res(!double.IsNaN(speed) ? "Text" : now ? "Text" : "Text2"),
                        ToolTip = x.Small && !double.IsNaN(speed) ? string.Format(Words.Get("{0} blocks a second"), SpeedResult.Iops(speed).ToString("N0")) : null,
                    };
                    Put(text, i, way == 0 ? 2 : 5);
                }
            }
        }

        // the head and the rows under it have the same columns: what, bar and speed for reading, bar and speed for writing
        void SpeedHead_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            double width = SpeedHead.ActualWidth, label = Math.Max(170, Math.Floor(width * 0.36)), speed = 88, between = width < 700 ? 16 : 50;
            foreach (var grid in new[] { SpeedHead, SpeedWays, SpeedRows })
            {
                if (grid.ColumnDefinitions.Count == 0) for (int i = 0; i < 6; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
                double[] fixedWidths = { label, 0, speed, between, 0, speed };
                for (int i = 0; i < 6; i++) grid.ColumnDefinitions[i].Width = fixedWidths[i] > 0 ? new GridLength(fixedWidths[i]) : new GridLength(1, GridUnitType.Star);
            }
            PlaceSpeedHeads();
        }

        // Read and Write stand in the title's line, or right over the figures where that line has no room for them
        void PlaceSpeedHeads()
        {
            bool tested = SpeedRows.Visibility == Visibility.Visible, beside = tested && SpeedHead.ActualWidth >= 560;
            ReadHead.Visibility = WriteHead.Visibility = beside ? Visibility.Visible : Visibility.Collapsed;
            SpeedWays.Visibility = tested && !beside ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumnSpan(SpeedTitle, beside ? 1 : 6);
            SpeedTitle.Margin = new Thickness(0, 0, beside ? 8 : SpeedBtn.ActualWidth + 8, 0);
        }

#if TESTS   // the developer copy only: the page's own speed test, run for a check
        Action<string> _onStep;
        internal static readonly List<string> RenderReport = new List<string>();

        /// <summary>--action "test|F": the page's own speed test of the drive F: is on, started the way its button
        /// starts it.  What each step showed and the result go to out.png.drives.txt, which ends with DRIVES PAGE
        /// TEST PASSED; the picture (after --delay) shows the page with its result.  Anything else poses the page for a picture
        /// with the made-up drives (<see cref="Pose"/>), such as "D+testing": nothing is run.</summary>
        public void PrepareForRender(string action) => RenderSteps = RunSteps(action);

        internal Task RenderSteps { get; private set; } = Task.CompletedTask;

        async Task RunSteps(string action)
        {
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (action != null && (_drives == null || _reading) && wait.ElapsedMilliseconds < 15000) await Task.Delay(20);
            if (_drives == null || _drives.Count == 0) return;
            if (action?.StartsWith("test|") != true)
            {
                foreach (string part in (action ?? "").Split('+')) Pose(part);
                return;
            }
            char letter = action.Length > 5 ? char.ToUpperInvariant(action[5]) : ' ';
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var d = _drives?.FirstOrDefault(x => x.Volumes.Any(v => v.Info.Letter == letter));
            if (d == null) { RenderReport.Add("No drive has " + letter + ":" + Environment.NewLine + "DRIVES PAGE TEST FAILED"); return; }
            int steps = 0;
            _onStep = text => { steps++; RenderReport.Add($"{sw.Elapsed.TotalSeconds,5:0.0} s  {text}"); };
            int before = SpeedHistory.Of(d.Key, _history).Count;
            var volume = d.Volumes.First(v => v.Info.Letter == letter);
            await TestSpeedAsync(d, volume, SpeedTest.SizeFor(volume.Info.FreeBytes));
            _onStep = null;
            var tests = SpeedHistory.Of(d.Key, _history);
            var r = tests.Count > before ? tests[0] : null;
            bool gone = !System.IO.File.Exists(SpeedTest.FileFor(letter));
            bool shown = r != null && Chosen == d && Shows("Large blocks") && Shows(Speed(r.SeqRead)) && (string)SpeedBtn.Content == "Test again…" && SpeedBtn.IsEnabled && _test == null && !Work.IsVisible && CanRefresh;
            RenderReport.Add(r == null ? "no result" : $"{sw.Elapsed.TotalSeconds,5:0.0} s  {letter}: {Cli.DriveReport.Speeds(r)}");
            RenderReport.Add($"steps shown: {steps} of 7; the result on the page, with \"Test again\": {shown}; the test file removed: {gone}");
            RenderReport.Add(r != null && steps == 7 && shown && gone ? "DRIVES PAGE TEST PASSED" : "DRIVES PAGE TEST FAILED");
        }

        bool Shows(string text) => SpeedRows.Children.OfType<TextBlock>().Any(block => block.Text == text);

        internal void CheckDriveChoice(Action<bool, string> check)
        {
            var saved = (_drives, _chosen, _picked, _volumeRoots);
            List<DriveHealth> Twins()
            {
                var drives = Cli.DemoDrives.Make(DateTime.Now).Skip(1).ToList();
                foreach (var d in drives)
                {
                    (d.Model, d.Serial, d.Bus) = ("USB disk", "", "USB");
                    d.DevicePath = "demo-device-" + d.Number;
                    d.Volumes[0].VolumeName = "demo-volume-" + d.Number;
                }
                return drives;
            }
            bool On(DriveHealth d) => Chosen == d && (List.SelectedItem as DriveRow)?.Drive == d &&
                TestVolume(Chosen) == d.Volumes.Single();
            try
            {
                _drives = Twins();
                var first = _drives[0];
                var second = _drives[1];
                Build();
                List.SelectedItem = List.Items.Cast<DriveRow>().Single(row => row.Drive == second && !row.IsDrive);
                check(first.Key == second.Key && On(second), "Choosing a volume on the second of two identical drives selects that drive for details and speed tests.");
                _volumeRoots = new HashSet<string> { first.Volumes[0].Info.Root };
                Build();
                check(On(first), "Filtering out a drive with the same model and no serial number selects the visible drive.");
                _volumeRoots = null;
                _drives = Twins();
                Build();
                check(On(_drives[1]), "The chosen drive returns after clearing the filter and reading the drives again.");
                _drives = Twins();
                (_drives[0].Number, _drives[1].Number) = (_drives[1].Number, _drives[0].Number);
                (_drives[0].DevicePath, _drives[1].DevicePath) = (_drives[1].DevicePath, _drives[0].DevicePath);
                Build();
                check(On(_drives[1]), "The choice follows its volume when identical drives exchange disk numbers.");
                _drives = new List<DriveHealth> { new DriveHealth { Number = -1, DevicePath = "pending" }.Unanswered() };
                Build();
                check(Chosen == _drives[0] && !SpeedBtn.IsEnabled && SpeedRows.Visibility == Visibility.Collapsed &&
                    !DriveRow.NameOf(Chosen).Contains("-1"), "A drive still waiting for its number is shown without offering or reporting a speed test.");
            }
            finally
            {
                (_drives, _chosen, _picked, _volumeRoots) = saved;
                Build();
            }
        }

        /// <summary>One step towards a picture, with the made-up drives: the letter of the drive to choose, "warning", "hot", "hotnow", "hotfull", "asleep", "plain" (no
        /// drive has anything), "one", "none", "silent" (the hard disk did not answer), "early" (it is still waited for), "testing",
        /// "find:words", "top" / "end" of the readings, "nohelp", "over:C" for the pointer over that volume.</summary>
        void Pose(string part)
        {
            var hdd = _drives.Find(x => x.Ssd == false && x.IsSata);
            if (part.Length == 1) Choose(_drives.Find(x => x.Volumes.Any(v => v.Info.Letter == part[0])));
            else if (part.StartsWith("find:")) Search.Text = part.Substring(5);
            else if (part.StartsWith("over:")) Point(Enumerable.Range(0, _rows.Count).First(i => !_rows[i].IsDrive && _rows[i].Name.Contains("(" + part[5] + ":)")));
            else if (part == "end")
            {
                UpdateLayout();
                Scroll.ScrollToEnd();
            }
            else if (part == "nohelp") ShowHelpPane(false);
            else if (part == "volume") ShowDrives(@"D:\Photos");
            else if (part == "nowhere") ShowDrives(@"C:\");
            else if (part == "menus") { List_ContextMenuOpening(List, null); Cli.MenuText.Write(this, List); }
            else if (part == "warning" && hdd != null)
            {
                (hdd.FailurePredicted, hdd.Pending, hdd.TempC) = (true, 214, 61);
                hdd.Judge();
                Build();
            }
            else if (part.StartsWith("hot"))   // "hot": it was once; "hotnow"; "hotfull": it is well, and nearly full
            {
                var ssd = _drives.Find(x => x.IsNvme);
                if (part == "hotfull") ssd.Volumes[0].Info.FreeBytes = ssd.Volumes[0].Info.TotalBytes / 40;
                else if (part == "hotnow") ssd.TempC = 84;
                else (ssd.MinutesOverWarning, ssd.MinutesOverCritical) = (1_226, 413);
                Build();
                Choose(ssd);
            }
            else if (part == "asleep")
            {
                var usb = _drives.Find(x => x.IsUsb);
                if (usb != null) usb.Asleep = true;
                Build();
            }
            else if (part == "silent" && hdd != null)
            {
                var silent = hdd.Unanswered();
                silent.Volumes.AddRange(hdd.Volumes.Select(v => new DriveVolume { Info = new VolumeInfo { Root = v.Info.Root, Letter = v.Info.Letter, Kind = DriveKind.Fixed } }));
                _drives[_drives.IndexOf(hdd)] = silent;
                Build();
                Choose(silent);
            }
            else if (part == "early" && hdd != null)
            {
                var some = _drives.Where(d => d != hdd).ToList();
                (_drives, _reading) = (null, true);
                ShowEarly(some, new List<DriveHealth> { hdd }, _history, _windowsSendsTrim);
                _main.UpdateNavigation();
            }
            else if (part == "one") { _drives.RemoveRange(1, _drives.Count - 1); Build(); }
            else if (part == "none") { _drives.Clear(); Build(); }
            else if (part == "testing" && _drives[0] is DriveHealth d)
            {
                if (Chosen?.IsSata == true) d = Chosen;
                var last = SpeedHistory.Of(d.Key, _history).First();
                BeginTest(new CancellationTokenSource(), d, d.Volumes[0].Info.Letter);
                (_step, _stepName) = (4, "Writing small blocks, 32 at a time");
                (_measured[1], _measured[2], _measured[3]) = (last.SeqRead, last.SeqWrite, last.Rnd32Read);
                ShowStep("1.00 GB");
                ShowSpeed();
            }
        }
#endif

        static string Speed(double mbps) => (mbps >= 100 ? mbps.ToString("N0") : mbps.ToString("N1")) + " MB/s";
    }
}
