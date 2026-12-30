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
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>The speed test of a drive: started from its page, one drive at a time, and kept (SpeedHistory) so
    /// the next result can be set beside it.</summary>
    public sealed partial class DrivesView
    {
        CancellationTokenSource _test;      // the test running, if one
        int _testing = -1;                  // the drive it runs on
        char _testLetter;
        SpeedPlan _plan;                    // what it is to do
        int _step;                          // which of its steps it is at, from 0
        SpeedResult _live;                  // what it measured so far
        SpeedResult _older;                 // the earlier test that is shown in place of the last one

        /// <summary>The volume a test of the drive writes its file on: the one with the most room, if it has room.</summary>
        static DriveVolume TestVolume(DriveHealth d) => TestVolumes(d).FirstOrDefault();

        static IEnumerable<DriveVolume> TestVolumes(DriveHealth d) =>
            d.Volumes.Where(v => v.Info.IsReady && SpeedTest.SizeFor(v.Info.FreeBytes) > 0).OrderByDescending(v => v.Info.FreeBytes);

        bool CanTest(DriveHealth d) => _test == null && !_reading && TestVolume(d) != null;

        string WhyNoTest(DriveHealth d) => TestVolume(d) == null
            ? d.Volumes.Count == 0 ? Words.Get("A drive letter is required for the speed test.") : Words.Get("Too little free space for a test file.")
            : _reading ? Words.Get("Reading the drives…")
            : _test != null ? Words.Get("Wait for the current drive speed test to finish.")
            : Words.Get("The test file could overwrite deleted data. Recover any files you need before testing this drive.");

        void Speed_Click(object sender, RoutedEventArgs e) => AskSpeed(Chosen);

        void AskSpeed(DriveHealth d)
        {
            if (d == null || !CanTest(d)) return;
            new SpeedDialog(Window.GetWindow(this), d, TestVolumes(d).ToList(), SpeedHistory.Of(d.Key, _history).FirstOrDefault(), StartSpeed).Show();

            async void StartSpeed(DriveVolume volume, SpeedPlan plan)
            {
                // the test file goes into free space, where deleted files may still be waiting to be recovered
                char letter = volume.Info.Letter;
                if (plan.Rows.Length > 0 && AppData.IsHeld(letter + @":\"))
                    Dialogs.Info(Window.GetWindow(this), string.Format(Words.Get("Recover is searching {0}:"), letter),
                        string.Format(Words.Get("The test file could overwrite deleted files. Recover what you need and leave Recover first, then test {0}:."), letter));
                else if (CanTest(d)) await TestSpeedAsync(d, volume, plan);
            }
        }

        async Task TestSpeedAsync(DriveHealth d, DriveVolume volume, SpeedPlan plan)
        {
            if (_test != null) return;
            char letter = volume.Info.Letter;
            using var loading = Loading.Begin(this, Words.Get("Testing drive speed"), report: false);
            using var cts = new CancellationTokenSource();
            BeginTest(cts, d, letter, plan);
            string title = string.Format(Words.Get("Testing {0}:"), letter), detail = null, size = null;
            void Report()
            {
                _main.ShowToolActivity(this, "drives", title, cts.Cancel, cts.IsCancellationRequested, fraction: Done, noPause: NoPause, done: detail);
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
                    return SpeedTest.RunConfirmed(volume, plan, (i, what, bytes) => Show(() =>
                    {
                        (_step, _stepName, size) = (i, what, bytes == 0 ? null : Format.Bytes(bytes));
                        detail = StepText;
                        Report();
#if TESTS
                        _onStep?.Invoke(what + $" ({i + 1} of {plan.Steps})");
#endif
                    }), cts.Token, Words.Get, now =>
                    {
                        var copy = now.Copy();
                        Show(() => _live = copy);
                    });
                });
                r.DriveKey = d.Key;
                if (r.Error == null)
                {
                    await Task.Run(() => SpeedHistory.Add(r));
                    _history.Add(r);
                    _older = null;
                }
                await history.FinishAsync(cts.IsCancellationRequested ? "Stopped" : r.Error != null ? "Failed" : "Completed",
                    r.Error ?? Cli.DriveReport.Speeds(r));
                if (r.Error != null && !cts.IsCancellationRequested) _main.Toast(string.Format(Words.Get("The speed test of {0}: did not finish. {1}"), letter, r.Error), kind: NoteKind.Failure);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { await history.FinishAsync("Stopped", "Speed test stopped."); }
            catch (Exception ex) { await history.FinishAsync("Failed", ex.Message); _main.Toast(Words.Get("Speed test failed.") + " " + ex.Message, kind: NoteKind.Failure); }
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

        string StepText => string.Format(Words.Get("{0} ({1} of {2})"), _stepName, (_step + 1).ToString("N0"), _plan.Steps.ToString("N0"));
        double Done => _step < 0 ? -1 : _step / (double)_plan.Steps;

        void BeginTest(CancellationTokenSource test, DriveHealth d, char letter, SpeedPlan plan)
        {
            (_test, _testing, _testLetter, _plan, _step, _stepName, _live) = (test, d.Number, letter, plan, -1, null, new SpeedResult());
            _chosen = _picked = d;
            _came.Clear();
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

        void ShowStep(string size) => Work.Report(_stepName == null ? Words.Get("Starting…") : StepText, Done,
            size == null ? null : string.Format(Words.Get("{0} test file, deleted at the end"), size), NoPause);

        // ------------------------------------------------------------------ the results

        void ShowSpeed()
        {
            var d = Chosen;
            if (d == null) return;
            if (_older?.DriveKey != d.Key) _older = null;
            var tests = SpeedHistory.Of(d.Key, _history);
            bool testing = _test != null && _testing == d.Number;
            int shown = testing ? -1 : Math.Max(0, tests.IndexOf(_older));
            SpeedResult r = testing ? _live : tests.ElementAtOrDefault(shown), before = r == null ? null : testing ? tests.FirstOrDefault() : tests.Skip(shown + 1).FirstOrDefault(r.Shares);
            SpeedTook.Text = testing || !(r?.Seconds > 0) ? "" : string.Format(Words.Get("{0} s"), Math.Round(r.Seconds).ToString("N0"));
            SpeedWhen.Text = Words.Alone(testing ? string.Format(Words.Get("testing {0}: now"), _testLetter)
                : r == null ? Words.Get("not tested yet") : string.Format(Words.Get("tested {0} on {1}:"), Format.Day(r.When), r.Letter));
            SpeedWhen.ToolTip = testing || r == null ? null : string.Format(Words.Get("Tested {0} on {1}:"), Format.Moment(r.When), r.Letter) + "\n" + SetUp(r);
            SpeedRows.Visibility = r == null ? Visibility.Collapsed : Visibility.Visible;
            LatestBtn.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
            SpeedView.Visibility = tests.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            SpeedBtn.Content = Words.Get(tests.Count > 0 ? "Test again…" : "Test speed…");
            SpeedBtn.IsEnabled = CanTest(d);
            SpeedBtn.ToolTip = WhyNoTest(d);
            if (r == null)
            {
                UsualLine.Visibility = CacheNote.Visibility = Visibility.Collapsed;
                SpeedNote.Visibility = Visibility.Visible;
                SpeedNote.Text = TestVolume(d)?.Info is VolumeInfo volume
                    ? string.Format(Words.Get("Writes a {0} test file on {1}: for 15 to 30 seconds, then removes it."), Format.Bytes(SpeedTest.SizeFor(volume)), volume.Letter) : WhyNoTest(d);
                return;
            }
            var usual = UsualSpeed.Of(d);
            var rows = Enumerable.Range(0, SpeedRow.All.Length).Where(row => testing ? _plan.Rows.Contains(row) : r.Has(row)).ToArray();
            SpeedRows.Children.Clear();
            SpeedRows.RowDefinitions.Clear();
            ShowSpeedRows(rows, r, before, usual, testing);
            ShowCurve(d, r, before, testing);
            ShowCourse(tests, shown, testing);
            ShowUsual(rows, r, usual, testing);
            var said = new List<string>();
            if (Settings.Current.SpeedIn is SpeedUnit.Time or SpeedUnit.Requests && rows.Length > 0) said.Add(Words.Get("The bars show the speed."));
            if (rows.Length > 1) said.Add(Words.Get("The scales differ from row to row."));
            SpeedNote.Text = string.Join(" ", said);
            SpeedNote.Visibility = said.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            CacheNote.Visibility = r.FromMemory ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>"Test file: 1.00 GB. 3 times, the best counts."</summary>
        static string SetUp(SpeedResult r) => (r.FileBytes > 0 ? Words.Get("Test file") + ": " + Format.Bytes(r.FileBytes) + ". " : "") +
            (r.Runs > 1 ? string.Format(Words.Get("{0} times, the best counts"), r.Runs) + "." : "");

        void Put(FrameworkElement part, int row, int column, int span = 1)
        {
            Grid.SetRow(part, row);
            Grid.SetColumn(part, column);
            Grid.SetColumnSpan(part, span);
            SpeedRows.Children.Add(part);
        }

        /// <summary>Adds a line with its name before it, or over it where the pane is narrow, and returns its row.</summary>
        int AddLine(TextBlock name, double least = 0)
        {
            if (_stacked) Put(name, AddRow(0), 0, 4);
            int row = AddRow(least);
            if (!_stacked) Put(name, row, 0);
            return row;
        }

        int AddRow(double least)
        {
            SpeedRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = least });
            return SpeedRows.RowDefinitions.Count - 1;
        }

        TextBlock Named(string label, string aside, string tip)
        {
            var name = new TextBlock { ToolTip = tip, Style = (Style)FindResource("Quietly"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Top, Margin = V.Space(top: 3, right: 6) };
            name.Inlines.Add(new System.Windows.Documents.Run(label));
            if (aside != null) name.Inlines.Add(new System.Windows.Documents.Run("\u2002"));
            if (aside != null) name.Inlines.Add(new System.Windows.Documents.Run(aside.Replace(' ', '\u00A0')) { FontSize = 11, FlowDirection = FlowDirection.LeftToRight, Foreground = V.Res("Muted") });
            return name;
        }

        /// <summary>In a sentence whether the drive is as fast as others of its kind, with the sign that the slower ones have as well.</summary>
        void ShowUsual(int[] rows, SpeedResult r, UsualSpeed usual, bool testing)
        {
            bool slow = UsualSpeed.AnySlower(usual, rows, r);
            bool told = !testing && usual != null && rows.Any(row => usual.For(row) != null) && (slow || !r.FromMemory);    // (how fast the drive is behind a cache, nobody knows)
            UsualLine.Visibility = told ? Visibility.Visible : Visibility.Collapsed;
            if (!told) return;
            (UsualSign.Mark, UsualText.Text) = slow ? (SignMark.Dot, Words.Get("The marked speeds are lower than usual for a drive like this."))
                : (SignMark.Full, Words.Get("As fast as usual for a drive like this."));
            UsualSign.SetResourceReference(StateSign.InkProperty, slow ? "Warning" : "Success");
        }

        void ShowSpeedRows(int[] rows, SpeedResult r, SpeedResult before, UsualSpeed usual, bool testing)
        {
            var now = testing ? _plan.At(_step) : (Row: -3, Writes: false);
            // lines of one kind of blocks have one scale, so that they can be told apart by their length too
            double Longest(int row) => Math.Max(r.Read[row].Mbps, r.Write[row].Mbps);
            double FullOf(int row) => Math.Max(usual?.Full(row) ?? 0, rows.Where(other => UsualSpeed.Kind(other) == UsualSpeed.Kind(row)).Max(Longest));
            for (int i = 0; i < rows.Length; i++)
            {
                int row = rows[i];
                var x = SpeedRow.All[row];
                double full = Math.Max(0.001, FullOf(row));
                int under = _stacked || i == rows.Length - 1 ? 0 : SpeedCell.Gap;
                var name = Named(Words.Get(x.Name), _codes ? x.Code : null, Words.Get(x.About));
                (name.Margin, name.VerticalAlignment) = _stacked ? (V.Space(top: i == 0 ? 0 : 7, bottom: 3), VerticalAlignment.Top) : (V.Space(right: 12, bottom: under), VerticalAlignment.Center);
                int line = AddLine(name);
                for (int way = 0; way < 2; way++)
                {
                    bool writes = way == 1;
                    SpeedPoint point = writes ? r.Write[row] : r.Read[row], last = (writes ? before?.Write[row] : before?.Read[row]) ?? default;
                    bool there = point.Mbps > 0, running = now.Row == row && (x.Mixed || now.Writes == writes), slow = !testing && UsualSpeed.Slower(usual, row, writes, point);
                    var (from, to) = UsualSpeed.Range(usual, row, writes);
                    string head = Words.Get(writes ? "Write" : "Read"), text = there ? Shown(x, point) : running ? Words.Get("Testing…") : testing ? Words.Get("Waiting") : "";
                    string tip = Words.Get(x.About) + (there ? "\n" + Told(x, point) : "") + (to > 0 ? "\n" + Words.Get(usual.Words) + ": " + Speed(from) + " \u2013 " + Speed(to) : "") +
                        (last.Mbps > 0 ? "\n" + string.Format(Words.Get("Previous test ({0}): {1}"), Format.Day(before.When), Speed(last.Mbps)) : "");
                    var cell = new SpeedCell(Words.Get(x.Name) + ", " + head + ": " + text, writes, there ? point.Mbps / full : double.NaN, text, there || running, i == 0 ? head : null,
                        i == 0 && there && last.Mbps > 0 ? string.Format(Words.Get("{0} since {1}"), Change(Amount(x, point) / Amount(x, last) - 1), Format.Day(before.When)) : null)
                        { ToolTip = tip, Margin = V.Space(bottom: under) };
                    Put(cell, line, writes ? 3 : 1);
                    if (testing && there && Settings.Current.Animations && !App.Unattended)
                    {
                        if (!_came.TryGetValue((row, writes), out int since)) _came[(row, writes)] = since = Environment.TickCount;
                        int time = Settings.Current.Moves(420), gone = unchecked(Environment.TickCount - since);
                        if (gone < time) cell.Grow(time, gone);
                    }
                    if (!slow) continue;
                    var sign = new StateSign { Mark = SignMark.Dot, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(right: 11, bottom: under), IsHitTestVisible = false };
                    sign.SetResourceReference(StateSign.InkProperty, "Warning");
                    Put(sign, line, writes ? 3 : 1);
                }
            }
        }

        readonly Dictionary<(int Row, bool Writes), int> _came = new Dictionary<(int, bool), int>();     // when each number of this test came: its bar runs out to its length then

        /// <summary>"+3%", "\u22124%"; "0%" where it is the same.</summary>
        internal static string Change(double share)
        {
            share = Math.Round(share, 2, MidpointRounding.AwayFromZero);
            return (share > 0 ? "+" : share < 0 ? "\u2212" : "") + Format.Percent(Math.Abs(share), 0);
        }

        /// <summary>The speed over the whole disk, under the rows.</summary>
        void ShowCurve(DriveHealth d, SpeedResult r, SpeedResult before, bool testing)
        {
            if (r.Curve == null && !(testing && _plan.Places > 0)) return;
            bool first = SpeedRows.RowDefinitions.Count == 0;
            var name = Named(Words.Get("Across the whole disk"), null, Words.Get("Reads at 100 places from the start of the disk to its end. A hard disk is fastest at its start; a sharp drop is a place it has trouble reading."));
            name.Margin = V.Space(top: first ? 0 : 12, right: 12, bottom: 3);
            int row = AddLine(name);
            FrameworkElement picture = r.Curve != null ? new CurvePicture(r.Curve, before?.Curve, d.Bytes, Speed)
                : new TextBlock { Text = Words.Get(_plan.At(_step).Row == -2 ? "Testing…" : "Waiting"), Style = (Style)FindResource("Quietly") };
            picture.VerticalAlignment = VerticalAlignment.Top;
            picture.Margin = V.Space(top: first || _stacked ? 0 : 12);
            Put(picture, row, 1, 3);
        }

        /// <summary>All tests of the drive, in time: what large blocks reached in each, under the bars of the same.</summary>
        void ShowCourse(List<SpeedResult> tests, int shown, bool testing)
        {
            var large = tests.Where(test => test.SeqRead > 0).Reverse().ToList();
            if (testing || large.Count < 2) return;
            int at = large.IndexOf(tests[shown]);
            var name = Named(Words.Get("Large blocks over time"), string.Format(Words.Get("{0} tests"), large.Count.ToString("N0")), Words.Get("Each column is a test. Click one to see all of it."));
            name.Margin = V.Space(top: 12, right: 12, bottom: 3);
            int row = AddLine(name);
            double full = large.Max(test => Math.Max(test.SeqRead, test.SeqWrite));
            for (int way = 0; way < 2; way++)
            {
                bool writes = way == 1;
                double Of(SpeedResult test) => writes ? test.SeqWrite : test.SeqRead;
                Put(new CoursePicture(large.Select(test => (Of(test) / full, Format.Moment(test.When) + "\n" + Speed(Of(test)))).ToList(), at, writes, i => ShowTest(large[i])) { Margin = V.Space(top: _stacked ? 0 : 12) }, row, writes ? 3 : 1);
            }
        }

        void ShowTest(SpeedResult test)
        {
            _older = test == null || test == SpeedHistory.Of(test.DriveKey, _history).FirstOrDefault() ? null : test;
            ShowSpeed();
        }

        void Latest_Click(object sender, RoutedEventArgs e) => ShowTest(null);

        void FillSpeedView(PageMenu menu)
        {
            menu.Heading(Words.Get("Show results in"));
            foreach (var (text, unit) in new[] { ("MB/s", SpeedUnit.Megabytes), ("GB/s", SpeedUnit.Gigabytes), (Words.Get("Blocks a second"), SpeedUnit.Requests), (Words.Get("Response time"), SpeedUnit.Time) })
                menu.Choice(text, Settings.Current.SpeedIn == unit, () =>
                {
                    Settings.Current.SpeedIn = unit;
                    Settings.Current.Save();
                    ShowSpeed();
                });
            if (Chosen == null) return;
            var tests = SpeedHistory.Of(Chosen.Key, _history);
            if (tests.Count > 1)
            {
                menu.Line();
                menu.Heading(Words.Get("Tests of this drive"));
                const int most = 12;
                foreach (var test in tests.Take(most))
                    menu.Choice(Format.Moment(test.When) + (test.SeqRead > 0 ? "   " + Speed(test.SeqRead) : ""), test == (_older ?? tests[0]), () => ShowTest(test));
            }
            menu.Line();
            menu.Add(Words.Get("Copy results"), () => { if (Actions.CopyText(SpeedText(Chosen, _older ?? tests[0]), _main)) _main.Toast(Words.Get("Results copied."), kind: NoteKind.Done); }, "IcCopy", enabled: tests.Count > 0);
        }

        /// <summary>A test as text: a table with what every line reached, and the PC it ran on.</summary>
        static string SpeedText(DriveHealth d, SpeedResult r)
        {
            var text = new System.Text.StringBuilder();
            text.AppendLine(DriveRow.NameOf(d) + (d.Link.Length > 0 ? ", " + d.Link : ""));
            text.AppendLine(Words.Get("This PC") + ": " + ThisPc.Text(Words.Get));
            AddSpeeds(text, r);
            return text.ToString();
        }

        /// <summary>When and how it ran, what each line reached, and the way across the disk.</summary>
        static void AddSpeeds(System.Text.StringBuilder text, SpeedResult r)
        {
            text.AppendLine(string.Format(Words.Get("Tested {0} on {1}:"), Format.Moment(r.When), r.Letter) + " " + SetUp(r).TrimEnd());
            var table = new List<string[]> { new[] { "", Words.Get("Read"), "", "", Words.Get("Write"), "", "" } };
            for (int i = 0; i < SpeedRow.All.Length; i++)
            {
                if (!r.Has(i)) continue;
                var x = SpeedRow.All[i];
                string[] Cells(SpeedPoint point) => point.Mbps > 0 ? new[] { Speed(point.Mbps), Requests(x, point), Time(x, point) } : new[] { "", "", "" };
                table.Add(new[] { Words.Get(x.Name) + " (" + x.Code + ")" }.Concat(Cells(r.Read[i])).Concat(Cells(r.Write[i])).ToArray());
            }
            var widths = Enumerable.Range(0, table[0].Length).Select(c => table.Max(row => row[c].Length)).ToArray();
            foreach (var row in table) text.AppendLine(string.Join("  ", row.Select((cell, c) => c == 0 ? cell.PadRight(widths[c]) : cell.PadLeft(widths[c]))).TrimEnd());
            if (r.Curve != null)
            {
                var (all, start, end) = CurvePicture.Speeds(r.Curve);
                text.AppendLine(Words.Get("Across the whole disk") + ": " + string.Join(", ", string.Format(Words.Get("{0} at the start"), Speed(start)), string.Format(Words.Get("{0} on average"), Speed(all)), string.Format(Words.Get("{0} at the end"), Speed(end))));
            }
            if (r.FromMemory) text.AppendLine(Words.Get("Small blocks this fast come from a cache in memory, such as Momentum Cache. The drive itself is slower."));
        }

        // ------------------------------------------------------------------ in words

        static string Shown(SpeedRow row, SpeedPoint point) => Settings.Current.SpeedIn switch
        {
            // (small blocks of a hard disk would be 0.00 GB/s)
            SpeedUnit.Gigabytes when point.Mbps >= 100 => (point.Mbps / 1000).ToString("N2") + " GB/s",
            SpeedUnit.Requests => Requests(row, point),
            SpeedUnit.Time => Time(row, point),
            _ => Speed(point.Mbps),
        };

        static string Requests(SpeedRow row, SpeedPoint point) => row.PerSecond(point.Mbps).ToString("N0") + "/s";
        static string Time(SpeedRow row, SpeedPoint point) => Micros(MicrosOf(row, point));
        static double MicrosOf(SpeedRow row, SpeedPoint point) => point.Micros > 0 ? point.Micros : row.MicrosAt(point.Mbps);

        /// <summary>What <see cref="Shown"/> says, as a number: a shorter response time is a smaller one.</summary>
        static double Amount(SpeedRow row, SpeedPoint point) => Settings.Current.SpeedIn == SpeedUnit.Time ? MicrosOf(row, point) : point.Mbps;

        internal static string Micros(double micros) => micros < 99.5 ? micros.ToString("N1") + " \u00B5s" : micros < 999.5 ? micros.ToString("N0") + " \u00B5s"
            : micros < 99_950 ? (micros / 1000).ToString("N1") + " ms" : (micros / 1000).ToString("N0") + " ms";

        /// <summary>All of what a line reached: how much, how many blocks, and how long each one took.</summary>
        static string Told(SpeedRow row, SpeedPoint point) =>
            Speed(point.Mbps) + ", " + string.Format(Words.Get("{0} blocks a second"), row.PerSecond(point.Mbps).ToString("N0")) + "\n" +
            (point.Slowest > 0 ? string.Format(Words.Get("Each answered in {0} on average, 99 of 100 within {1}"), Time(row, point), Micros(point.Slowest))
                : string.Format(Words.Get("Each answered in {0} on average"), Time(row, point)));

        // what a line is, its reading and its writing; where the pane is narrow, the names stand over the figures
        void SpeedHead_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            double width = SpeedHead.ActualWidth, label = Math.Min(340, Math.Floor(width * 0.36));
            bool stacked = width > 0 && width < 640, codes = stacked || label >= 300;      // (the short names, as other speed tests have them, need room)
            if (stacked) label = 0;
            if (SpeedRows.ColumnDefinitions.Count == 0) for (int i = 0; i < 4; i++) SpeedRows.ColumnDefinitions.Add(new ColumnDefinition());
            var widths = new[] { new GridLength(label), new GridLength(1, GridUnitType.Star), new GridLength(SpeedCell.Gap), new GridLength(1, GridUnitType.Star) };
            for (int i = 0; i < 4; i++) SpeedRows.ColumnDefinitions[i].Width = widths[i];
            SpeedTitle.Margin = new Thickness(0, 0, SpeedActions.ActualWidth + 8, 0);
            if ((stacked, codes) == (_stacked, _codes)) return;
            (_stacked, _codes) = (stacked, codes);
            Dispatcher.BeginInvoke(new Action(ShowSpeed));
        }

        bool _codes;    // there is room for the short names of the lines, as other speed tests have them
        bool _stacked;  // the names of the lines stand over them

#if TESTS   // the developer copy only: the page's own speed test, run for a check
        Action<string> _onStep;
        internal static readonly List<string> RenderReport = new List<string>();

        /// <summary>--action "test|F": the page's own speed test of the drive F: is on, started the way its button
        /// starts it.  What each step showed and the result go to out.png.drives.txt, which ends with DRIVES PAGE
        /// TEST PASSED; the picture (after --delay) shows the page with its result.  Anything else poses the page for a picture
        /// with the made-up drives (<see cref="Pose"/>), such as "D+testing": nothing is run.</summary>
        public void PrepareForRender(string action) => RenderSteps = RunSteps(action);

        internal Task<bool> RenderSteps { get; private set; } = Task.FromResult(true);

        async Task<bool> RunSteps(string action)
        {
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (action != null && (_drives == null || _reading) && wait.ElapsedMilliseconds < 15000) await Task.Delay(20);
            if (action?.StartsWith("test|") != true)
            {
                if (_drives != null && _drives.Count > 0)
                    foreach (string part in (action ?? "").Split('+')) Pose(part);
                return true;
            }
            char letter = action.Length > 5 ? char.ToUpperInvariant(action[5]) : ' ';
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var d = _drives?.FirstOrDefault(x => x.Volumes.Any(v => v.Info.Letter == letter));
            if (d == null) { RenderReport.Add("No drive has " + letter + ":" + Environment.NewLine + "DRIVES PAGE TEST FAILED"); return false; }
            int steps = 0;
            _onStep = text => { steps++; RenderReport.Add($"{sw.Elapsed.TotalSeconds,5:0.0} s  {text}"); };
            int before = SpeedHistory.Of(d.Key, _history).Count;
            var volume = d.Volumes.First(v => v.Info.Letter == letter);
            var plan = new SpeedPlan { Rows = SpeedPlan.RowsFor(d), Bytes = SpeedTest.SizeFor(volume.Info) };
            if (SpeedPlan.CanCurve(d)) (plan.Places, plan.Disk) = (SpeedPlan.CurvePlaces, d.Number);
            await TestSpeedAsync(d, volume, plan);
            _onStep = null;
            var tests = SpeedHistory.Of(d.Key, _history);
            var r = tests.Count > before ? tests[0] : null;
            bool gone = !System.IO.File.Exists(SpeedTest.FileFor(letter));
            bool shown = r != null && Chosen == d && Shows("Large blocks") && Shows(Speed(r.SeqRead)) && (string)SpeedBtn.Content == "Test again…" && SpeedBtn.IsEnabled && _test == null && !Work.IsVisible && CanRefresh;
            RenderReport.Add(r == null ? "no result" : $"{sw.Elapsed.TotalSeconds,5:0.0} s  {letter}: {Cli.DriveReport.Speeds(r)}");
            RenderReport.Add($"steps shown: {steps} of {plan.Steps}; the result on the page, with \"Test again\": {shown}; the test file removed: {gone}");
            bool passed = r != null && steps == plan.Steps && shown && gone && plan.Rows.All(r.Has) && (plan.Places == 0 || r.Curve != null);
            RenderReport.Add(passed ? "DRIVES PAGE TEST PASSED" : "DRIVES PAGE TEST FAILED");
            return passed;
        }

        bool Shows(string text) => SpeedRows.Children.OfType<SpeedCell>().Any(cell => cell.Said == text) ||
            SpeedRows.Children.OfType<TextBlock>().Any(block => block.Text == text || block.Inlines.FirstInline is System.Windows.Documents.Run { Text: var first } && first == text);

        /// <summary>The speed part, what grew since an earlier reading, Windows' checks and the copied text, with the made-up drives.</summary>
        internal void CheckReadings(Action<bool, string> check)
        {
            var saved = (_drives, _chosen, _picked, _volumeRoots, _history, _record, _older);
            var unit = Settings.Current.SpeedIn;
            try
            {
                var drives = Cli.DemoDrives.Make(DateTime.Now);
                (_drives, _volumeRoots, _older, _history, _record) = (drives, null, null, Cli.DemoDrives.Tests(DateTime.Now, drives), Cli.DemoDrives.Record(DateTime.Now, drives));
                Settings.Current.SpeedIn = SpeedUnit.Megabytes;
                Build();
                DriveHealth ssd = drives[0], hdd = drives[1], usb = drives[2];
                Choose(ssd);
                UpdateLayout();
                var tests = SpeedHistory.Of(ssd.Key, _history);
                var course = SpeedRows.Children.OfType<CoursePicture>().ToList();
                check(tests.Count == 11 && course.Count == 2 && course.All(one => one.Children.Count == 11), "Every test of a drive has its column in the history, for reading and for writing.");
                check(Shows(Speed(tests[0].SeqRead)) && LatestBtn.Visibility != Visibility.Visible, "The latest test is shown, and nothing offers to go to it.");
                ShowTest(tests[4]);
                UpdateLayout();
                check(Shows(Speed(tests[4].SeqRead)) && !Shows(Speed(tests[0].SeqRead)) && LatestBtn.IsVisible, "An older test chosen in the history is shown, with a way back to the latest.");
                check(TextOf(ssd).Contains(Speed(tests[4].SeqRead)), "Copy readings has the speeds of the test that is shown.");
                Choose(hdd);
                Choose(ssd);
                check(Shows(Speed(tests[0].SeqRead)), "Another drive and back shows the latest test again.");
                Settings.Current.SpeedIn = SpeedUnit.Time;
                ShowSpeed();
                var cells = SpeedRows.Children.OfType<SpeedCell>().ToList();
                check(cells.Count > 0 && cells.All(cell => cell.Said.EndsWith("\u00B5s") || cell.Said.EndsWith(" ms")), "Response times are shown when they are chosen.");
                Settings.Current.SpeedIn = SpeedUnit.Megabytes;
                ShowSpeed();
                cells = SpeedRows.Children.OfType<SpeedCell>().ToList();
                SpeedPoint Large(bool writes) => writes ? tests[0].Write[SpeedRow.Large8] : tests[0].Read[SpeedRow.Large8];
                check(cells.Count == 2 * Enumerable.Range(0, SpeedRow.All.Length).Count(tests[0].Has) && cells.All(cell => cell.Bar.Share > 0 && cell.Bar.Share <= 1) && cells.Count(cell => cell.Bar.Large) == 2 &&
                    cells.Where(cell => cell.Bar.Large).All(cell => cell.Said == Speed(Large(cell.Bar.Writes).Mbps)) &&
                    Math.Abs(cells[0].Bar.Share / cells[1].Bar.Share - Large(false).Mbps / Large(true).Mbps) < 0.001, "Every speed has one bar with its number on it, as long as it is fast.");
                int Marks() => SpeedRows.Children.OfType<StateSign>().Count();
                check(Marks() == 0 && UsualLine.Visibility == Visibility.Visible && UsualText.Text == Words.Get("As fast as usual for a drive like this."), "Usual speeds are said to be usual, and none is marked.");
                double small = tests[0].Read[SpeedRow.Small1].Mbps;
                tests[0].Read[SpeedRow.Small1].Mbps = 21;
                ShowSpeed();
                check(Marks() == 1 && UsualText.Text == Words.Get("The marked speeds are lower than usual for a drive like this."), "A speed lower than usual is marked, and the line over the bars says so.");
                tests[0].Read[SpeedRow.Small1].Mbps = small;
                ShowSpeed();
                check(CacheNote.Visibility != Visibility.Visible, "Usual speeds say nothing of a cache in memory.");
                double real = tests[0].Read[SpeedRow.Small1].Mbps;
                tests[0].Read[SpeedRow.Small1].Mbps = 805;
                ShowSpeed();
                check(CacheNote.Visibility == Visibility.Visible && UsualLine.Visibility != Visibility.Visible, "Small blocks faster than a drive can answer say that a cache in memory was tested, and not that the drive is as fast as usual.");
                tests[0].Read[SpeedRow.Small1].Mbps = real;
                Choose(hdd);
                UpdateLayout();
                var rows = PartsOf(hdd).SelectMany(part => part.Rows).ToList();
                var replaced = rows.Find(row => row.Label == Words.Get("Replaced sectors"));
                check(replaced.Value == "8" && replaced.Note == string.Format(Words.Get("{0} more since {1}"), "3", Format.Day(DateTime.Now.Date.AddDays(-32))), "A count that grew says by how much and since when.");
                check(rows.Find(row => row.Label == Words.Get("Cable errors")).Note == Words.Get("Check the cable"), "A count that stayed the same gives its usual advice.");
                var last = rows.Find(row => row.Label == Words.Get("Last check (chkdsk)"));
                check(last?.Act != null && last.Note == null && last.Value.Contains(Words.Get("no problems")) && rows.Exists(row => row.Label == Words.Get("Last repaired")),
                    "A volume says when Windows last checked it and how that ended, when it last repaired it, and has the report.");
                hdd.Volumes[0].Checks[0].Result = CheckResult.NotRepaired;
                check(PartsOf(hdd).SelectMany(part => part.Rows).First(row => row.Label == last.Label).Note == Words.Alone(Words.Get("could not be repaired")), "A check that could not repair the volume stands out.");
                check(!PartsOf(ssd).SelectMany(part => part.Rows).Any(row => row.Label == last.Label), "A volume without a report says nothing of a check.");
                check(SpeedRows.Children.OfType<CurvePicture>().Count() == 1, "A hard disk tested from start to end shows its curve.");
                check(_smartRows.Find(row => row.Id == 5).LimitText == "140" && _smartRows.Find(row => row.Id == 9).LimitText == "", "SMART limits are shown where the drive has one.");
                bool Left(DriveHealth d) => Shown().Contains(d);
                Search.Text = Words.Get("SMART attributes");
                check(Left(hdd) && Chosen == hdd && _smartRows.Count == hdd.Attributes.Count() && _parts.Count == 0, "The heading of the SMART readings finds all of them, and nothing else.");
                Search.Text = Words.Get("Errors");
                check(Left(hdd) && _parts.Exists(part => part.Title == Words.Get("Errors") && part.Rows.Count == PartsOf(hdd).Find(one => one.Title == part.Title).Rows.Count), "The heading of a part finds all of its readings.");
                Search.Text = "";
                foreach (var d in drives)
                {
                    Choose(d);
                    UpdateLayout();
                    var names = Figures.Children.OfType<Figure>().Where(figure => figure.Visibility == Visibility.Visible).Select(figure => figure.Caption).Append(Words.Get("Speed")).ToList();
                    var missed = names.Where(name => { Search.Text = name; return !Left(d) || Chosen != d || NoReading.IsVisible; }).ToList();
                    Search.Text = "";
                    check(missed.Count == 0, DriveRow.NameOf(d) + " is found by what stands over its readings: " + string.Join(", ", names) + (missed.Count == 0 ? "" : "; not by " + string.Join(", ", missed)));
                }
                Choose(hdd);
                UpdateLayout();
                string text = TextOf(hdd);
                check(text.Contains(ThisPc.Text(Words.Get)) && text.Contains("SEQ1M Q8T1") && text.Contains("140") && !text.Contains(hdd.Serial), "Copy readings has the PC, the speeds and the limits, and not the serial number.");
                Choose(usb);
                UpdateLayout();
                check(SpeedRows.Visibility != Visibility.Visible && !TextOf(usb).Contains("SEQ1M"), "A drive without a test shows none.");
            }
            finally
            {
                Settings.Current.SpeedIn = unit;
                (_drives, _chosen, _picked, _volumeRoots, _history, _record, _older) = saved;
                if (_drives != null) Build();
            }
        }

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
        /// drive has anything), "one", "none", "ask" (the question before a speed test), "unit:Time", "earlier:2" (an older test), "place:40" on the whole disk, "view" (its menu), "cached" (a cache in memory answered), "slow" (slower than usual), "full" (85 % of it), "report" (Windows' checks of its volume), "text" (what Copy readings copies, into the report), "rights" (only an administrator can read the USB disk), "case" (the hard disk in a USB case),
        /// "silent" (the hard disk did not answer), "early" (it is still waited for), "testing",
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
            else if (part == "rights")
            {
                var usb = _drives.Find(x => x.IsUsb);
                usb.NeedsAdministrator = true;
                Build();
                Choose(usb);
            }
            else if (part == "case" && hdd != null)   // (as one is read through the chip of its case)
            {
                (hdd.Bus, hdd.LinkGen, hdd.LinkMaxGen, hdd.TempWarnC) = ("USB", 0, 0, null);
                hdd.Judge();
                Build();
                Choose(hdd);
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
            else if (part == "ask") AskSpeed(Chosen);
            else if (part.StartsWith("unit:")) { Settings.Current.SpeedIn = (SpeedUnit)Enum.Parse(typeof(SpeedUnit), part.Substring(5)); ShowSpeed(); }
            else if (part.StartsWith("earlier:")) ShowTest(SpeedHistory.Of(Chosen.Key, _history)[int.Parse(part.Substring(8))]);
            else if (part.StartsWith("place:")) SpeedRows.Children.OfType<CurvePicture>().First().PointForTest(int.Parse(part.Substring(6)));
            else if (part == "cached") { var fast = _history.Last(test => test.DriveKey == Chosen.Key); fast.Read[SpeedRow.Small1].Mbps = 805; ShowSpeed(); }
            else if (part == "moving") { foreach (var cell in SpeedRows.Children.OfType<SpeedCell>()) cell.Grow(60000, 12000); }     // (in the middle of running out to their length)
            else if (part == "safe") { Settings.Current.ColorBlind = true; Theme.Apply(Settings.Current.Theme); }
            else if (part == "slow") { var weak = _history.Last(test => test.DriveKey == Chosen.Key); (weak.Read[SpeedRow.Small1].Mbps, weak.Write[SpeedRow.Large8].Mbps) = (Chosen.Ssd == true ? 21 : 0.2, 61); ShowSpeed(); }
            else if (part == "full") { Chosen.Volumes[0].Info.FreeBytes = Chosen.Volumes[0].Info.TotalBytes * 3 / 20; Build(); }     // (after "slow": what that test has to do with it)
            else if (part == "text") RenderReport.Add(TextOf(Chosen));
            else if (part == "report") CheckDialog.Show(_main, Chosen.Volumes[0].Info.Letter, Chosen.Volumes[0].Checks);
            else if (part == "view") CleanupView.DrawMenu(ButtonMenu.MenuOf(SpeedView)(), SpeedView.TranslatePoint(new Point(SpeedView.ActualWidth - 230, SpeedView.ActualHeight + 4), Dialogs.PictureIn));
            else if (part == "one") { _drives.RemoveRange(1, _drives.Count - 1); Build(); }
            else if (part == "none") { _drives.Clear(); Build(); }
            else if (part == "testing" && _drives[0] is DriveHealth d)
            {
                if (Chosen?.IsSata == true) d = Chosen;
                var last = SpeedHistory.Of(d.Key, _history).First();
                var plan = new SpeedPlan { Rows = SpeedPlan.RowsFor(d), Places = d.Ssd == false ? SpeedPlan.CurvePlaces : 0 };
                BeginTest(new CancellationTokenSource(), d, d.Volumes[0].Info.Letter, plan);
                (_step, _stepName) = (6, Words.Get(SpeedRow.All[SpeedRow.Small32].Writing));
                (_live.Read[0], _live.Write[0], _live.Read[1], _live.Write[1], _live.Read[2]) = (last.Read[0], last.Write[0], last.Read[1], last.Write[1], last.Read[2]);
                ShowStep("1.00 GB");
                ShowSpeed();
            }
        }
#endif

        static string Speed(double mbps) => (mbps >= 100 ? mbps.ToString("N0") : mbps.ToString("N1")) + " MB/s";
    }
}
