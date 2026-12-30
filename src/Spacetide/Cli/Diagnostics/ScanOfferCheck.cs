#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--view home --action scan-offer-check: the card that offers a scan comes where a search would be slow and nowhere else, once for each
        /// drive, takes no focus, and is gone for good when it is told so.  Writes <c>&lt;output&gt;.offer.txt</c>, which ends with OFFER PASSED.</summary>
        async Task<bool> CheckScanOffer(string output)
        {
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            VolumeInfo Drive(char letter, long usedGB, DriveKind kind = DriveKind.Fixed) => new VolumeInfo
            {
                Root = letter + @":\", Letter = letter, Label = "Disk " + letter, FileSystem = "NTFS", Kind = kind, TotalBytes = 2000L << 30, FreeBytes = 2000 - usedGB << 30, IsReady = true,
            };
            async Task<bool> Comes(Action asks)
            {
                asks();
                for (int i = 0; i < 40 && _scanCard == null; i++) await Task.Delay(20);
                UpdateLayout();
                return _scanCard != null;
            }
            Button Of(string words, string drive = null)
            {
                string caption = drive == null ? Words.Get(words) : string.Format(Words.Get(words), drive);
                return Descendants<Button>(_scanCard).Single(b => (b.Content as string ?? System.Windows.Automation.AutomationProperties.GetName(b)).TrimEnd('\u200E') == caption);
            }
            // Reading adds an invisible end mark to text with names or numbers in the other direction.
            bool Says(string words) => Descendants<TextBlock>(_scanCard).Any(t => t.IsVisible && t.Text.TrimEnd('\u200E') == words);
            void Press(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            void Tick(CheckBox box) { box.IsChecked = box.IsChecked != true; Press(box); }
            List<CheckBox> Boxes() { UpdateLayout(); return Descendants<CheckBox>(_scanCard).Where(b => b.IsVisible).ToList(); }
            List<CheckBox> Drives() => Boxes().Where(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Disk ")).ToList();   // (not the one for administrator rights)
            void Cross() { Press(Descendants<Button>(_scanCard).Single(b => b.Style == V.StyleOf("CloseButton"))); UpdateLayout(); }
            async Task<bool> Until(Func<bool> done)
            {
                for (int i = 0; i < 200 && !done(); i++) await Task.Delay(20);
                return done();
            }

            var state = AppState.I;
            (_scanOfferPause, _scansOfferedForTest, OffersScansForTest) = (20, new List<string>(), true);
            HomeView.FakeDrives = new List<VolumeInfo> { Drive('Q', 400), Drive('R', 900), Drive('S', 3), Drive('T', 60, DriveKind.Removable), Drive('U', 50) };
            HomeView.StandardRights = false;
            state.SetTree(null);
            state.Trees.Clear();
            Action start = () => _ = OfferScanAtStart(null);
            Check(await Comes(start) && Drives().Count == 0 && Says(Words.Get("This PC")) && Of("Scan This PC").IsEnabled, "a start without a scan: This PC, the drives folded away");
            Check(!_scanCard.IsKeyboardFocusWithin, "it leaves the keyboard to the page");
            Point corner = StatusBar.TranslatePoint(new Point(StatusBar.ActualWidth, 0), this), its = _scanCard.TranslatePoint(new Point(_scanCard.ActualWidth, _scanCard.ActualHeight), this);
            Check(Math.Abs(corner.X - its.X) < 0.6 && Math.Abs(corner.Y - its.Y) < 0.6, $"in the corner, on the status line: {its.X:0.#} {its.Y:0.#} of {corner.X:0.#} {corner.Y:0.#}");
            Press(Of("Choose drives"));
            Check(Drives().Count == 5 && Drives().All(b => b.IsChecked == true), "Choose drives: all of them, ticked");
            foreach (var box in Drives()) Tick(box);
            Check(!Of("Scan now").IsEnabled, "no drive ticked: nothing to scan");
            foreach (var box in Drives().Take(2)) Tick(box);
            Check(Says(@"Q:, R:") && Says(string.Format(Words.Get("{0} used of {1}"), Format.Bytes(1300L << 30), Format.Bytes(4000L << 30))), "the figures are those of the ticked drives");
            Press(Of("Choose drives"));
            Check(Drives().Count == 0, "folded again");
            Press(Of("Scan now"));
            Check(_scanCard == null && string.Join(" ", _scansOfferedForTest) == @"Q:\|R:\", "only the ticked drives are scanned: " + string.Join(" ", _scansOfferedForTest));
            Check(!await Comes(() => OfferScanOf(@"U:\Games")), "a drive that was left out is not offered again at once");

            _scanOffers.Clear();
            HomeView.StandardRights = true;
            AdminNotice.Visibility = Visibility.Visible;
            Check(await Comes(start) && AdminNotice.IsVisible && Boxes().Count == 1 && Boxes()[0].IsChecked == false && Says(Words.Get("SpaceTide is running without administrator rights.")),
                "without administrator rights the card says so, and so does the line over the page");
            double At(FrameworkElement part, double share) => part.TranslatePoint(new Point(part.ActualWidth * share, 0), _scanCard).X;
            double sign = At(Descendants<System.Windows.Shapes.Path>(_scanCard).First(p => p.IsVisible && p.Data == Visuals.Icon("IcShield")), 0.5), box0 = At((FrameworkElement)Boxes()[0].Template.FindName("Box", Boxes()[0]), 0.5);
            // A left-to-right caption in a mirrored card has its own origin at the far end.
            double Leading(TextBlock text) => At(text, text.FlowDirection == _scanCard.FlowDirection ? 0 : 1);
            double says = Leading(Descendants<TextBlock>(_scanCard).Single(t => t.Text.TrimEnd('\u200E') == Words.Get("Drive scans can take longer."))), offers = Leading(Descendants<TextBlock>(Boxes()[0]).Single());
            Check(Math.Abs(sign - box0) < 0.3 && Math.Abs(says - offers) < 0.3, $"its box stands under the sign, and the words under each other: {sign:0.##} {box0:0.##}, {says:0.##} {offers:0.##}");
            Cross();
            Check(_scanCard != null && Of("Show again") != null, "the cross asks whether to show it again");
            Press(Of("Show again"));
            _scanOffers.Clear();
            Check(_scanCard == null && Settings.Current.AskToScan, "Show again: closed for now");

            // it waits for a window that asks something, and for nothing that only lies there
            HomeView.StandardRights = false;
            var tip = new ToolTip { Content = "x", PlacementTarget = StatusBar, IsOpen = true };
            await Task.Delay(100);
            bool over = PopupOpen(), came = await Comes(start);
            tip.IsOpen = false;
            Check(over && came, "a tip that is open does not keep it away");
            EndScanOffer();
            _scanOffers.Clear();
            _scanOfferPause = 1500;
            bool early = false;
            var question = new Window { Owner = this, Left = Left, Top = Top, Width = 200, Height = 100, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            question.Loaded += async (s, e) =>
            {
                await Task.Delay(2500);
                early = _scanCard != null;
                question.Close();
            };
            start();
            question.ShowDialog();
            var closed = System.Diagnostics.Stopwatch.StartNew();
            await Until(() => _scanCard != null);
            Check(!early && closed.ElapsedMilliseconds is > 300 and < 1200, $"after a window that asked something it comes within a moment: {closed.ElapsedMilliseconds} ms");
            EndScanOffer();
            _scanOfferPause = 20;

            // the drives, while they are listed: one that is slow to wake, one that is plugged in, one that is taken out
            List<CheckBox> Rows() => Boxes().FindAll(b => System.Windows.Automation.AutomationProperties.GetName(b) != Words.Get("Restart as administrator for Fast scan (recommended)"));
            string Listed() => string.Join(", ", Rows().Select(b => System.Windows.Automation.AutomationProperties.GetName(b) + (b.IsChecked == true ? " +" : " -")));
            const string five = "Disk Q (Q:) +, Disk R (R:) +, Disk S (S:) +, Disk T (T:) +, Disk U (U:) +";
            var later = new TaskCompletionSource<VolumeInfo>();
            DriveWatch.SlowForTest = new Dictionary<string, TaskCompletionSource<VolumeInfo>> { [@"V:\"] = later };
            _scanOffers.Clear();
            came = await Comes(start);
            Press(Of("Choose drives"));
            Check(came && Listed() == five + @", V:\ +" && Says(Words.Get("Reading the drive…")) && Of("Scan This PC").IsEnabled, "a drive that is still to answer is there, and ticked: " + Listed());
            HomeView.FakeDrives.Add(Drive('V', 70));
            DriveWatch.SlowForTest = null;
            later.SetResult(HomeView.FakeDrives.Last());
            await Until(() => Listed().Contains("Disk V"));
            Check(Listed() == five + ", Disk V (V:) +" && !Says(Words.Get("Reading the drive…")), "it has its name and how full it is once it answers: " + Listed());
            HomeView.FakeDrives.Add(Drive('W', 20));
            DriveWatch.Tell();
            await Until(() => Listed().Contains("Disk W"));
            Check(Listed() == five + ", Disk V (V:) +, Disk W (W:) +" && Of("Scan This PC").IsEnabled, "one that is plugged in comes, ticked as all the others are: " + Listed());
            Tick(Rows().Last());
            HomeView.FakeDrives.RemoveAt(6);
            DriveWatch.Tell();
            await Until(() => !Listed().Contains("Disk W"));
            string without = Listed();
            HomeView.FakeDrives.Add(Drive('W', 20));
            DriveWatch.Tell();
            await Until(() => Listed().Contains("Disk W"));
            Check(without == five + ", Disk V (V:) +" && Listed() == without + ", Disk W (W:) -" && Of("Scan now").IsEnabled, "one that was left out stays so when it is plugged in again: " + Listed());
            HomeView.FakeDrives.RemoveAll(drive => drive.Letter >= 'V');
            DriveWatch.Tell();
            await Until(() => !Listed().Contains("Disk V"));
            _scansOfferedForTest.Clear();
            Press(Of("Scan This PC"));
            Check(string.Join(" ", _scansOfferedForTest) == @"Q:\|R:\|S:\|T:\|U:\", "one that is taken out is not scanned: " + string.Join(" ", _scansOfferedForTest));

            // with a single drive there is nothing to choose, until a second one comes
            var five5 = HomeView.FakeDrives;
            HomeView.FakeDrives = new List<VolumeInfo> { Drive('Q', 400) };
            HomeView.FakeDrives[0].FileSystem = "ReFS";
            HomeView.StandardRights = true;
            _scanOffers.Clear();
            came = await Comes(start);
            Check(came && !Of("Choose drives").IsVisible && Boxes().Count == 0 && Of("Scan {0}", "Q:").IsEnabled, "a single drive: nothing to choose, and no box for rights that would not help with it");
            HomeView.FakeDrives.Add(Drive('R', 900));
            DriveWatch.Tell();
            await Until(() => Boxes().Count > 0);
            Check(Of("Choose drives").IsVisible && Boxes().Count == 1 && Of("Scan This PC").IsEnabled, "a second one is plugged in: both, and the box for administrator rights, which help with it");
            EndScanOffer();
            HomeView.FakeDrives = five5;
            _scanOffers.Clear();

            bool one = await Comes(() => OfferScanOf(@"R:\Games\Old"));
            Check(one && Boxes().Count == 1 && Says(string.Format(Words.Get("Searches on {0} are slow until you scan it"), "R:")), "a folder of a drive without a scan: that drive");
            Cross();
            Cross();
            Check(_scanCard == null && !await Comes(() => OfferScanOf(@"R:\")), "closed with the cross twice: not again for this drive");
            Check(!await Comes(() => OfferScanOf(@"S:\")) && !await Comes(() => OfferScanOf(@"T:\")), "not for a drive with little on it, nor for a stick");
            Check(!await Comes(() => OfferScanOf(null)) && !await Comes(() => OfferScanOf(@"\\server\share")), "not for This PC, nor for a folder of another PC");
            Check(await Comes(() => OfferScanOf(@"U:\")), "another drive: offered as well");
            ShowView("commander");
            UpdateLayout();
            var strip = Descendants<Border>((DependencyObject)ViewHost.Content).First(b => b.Style == V.StyleOf("PageStrip"));
            its = _scanCard.TranslatePoint(new Point(_scanCard.ActualWidth, _scanCard.ActualHeight), strip);
            Check(Math.Abs(its.X - strip.ActualWidth) < 0.6 && Math.Abs(its.Y) < 0.6, $"in File manager it stands on the strip with its buttons: {its.X:0.#} {its.Y:0.#} of {strip.ActualWidth:0.#} 0");
            ShowView("home");
            CreateLiveScan(@"U:\").Clear();
            Check(_scanCard == null, "gone as soon as a scan begins");

            var tree = Cli.DemoTree.Make(DateTime.Now);
            string root = tree.VolumeRoot;
            HomeView.FakeDrives.Add(Drive(root[0], 300));
            state.Trees[tree.Target] = tree;
            _scanOffers.Clear();
            Check(!await Comes(() => OfferScanOf(root)), "not for a drive with an open scan");
            state.Trees.Clear();
            ScanCache.Save(tree);
            _scanOffers.Clear();
            Check(!await Comes(() => OfferScanOf(root)) && !await Comes(start), "nor with a saved one, and then not at a start either");

            tree.ScannedAt = DateTime.Now.AddDays(-10);
            Check(!IsOld(tree), "a scan of ten days is not old");
            tree.ScannedAt = DateTime.Now.AddDays(-75);
            Check(await Comes(() => _ = OfferScanAtStart(tree, "x")) && Of("Scan again") != null, "one of 75 days that cannot be brought up to date quickly is");
            EndScanOffer();
            tree.ScannedAt = DateTime.Now;

            // a scan that was cut off: no end in its record, or stopped because the program ends
            void Run(string kind, string target, string status, string detail = "")
            {
                using var run = new ScanHistory(kind, target);
                ScanHistory.Closing = status == "closing";
                if (status != null) run.Finish(status == "closing" ? "Stopped" : status, detail);
                ScanHistory.Closing = false;
            }
            async Task<bool> Finishes(FileTree open)
            {
                _scanOffers.Clear();
                return await Comes(() => _ = OfferScanAtStart(open, "x"));
            }
            string set = ScanSet.Canonical(new[] { root, @"Q:\", @"R:\" });
            state.Trees[tree.Target] = tree;
            Run(ScanHistory.Asked, set, "Stopped");
            Check(!await Finishes(tree), "a scan stopped by hand is left alone");
            Run(ScanHistory.Asked, set, "closing");
            Check(await Finishes(tree) && Says(string.Format(Words.Get("Still missing: {0}. What was already scanned is kept."), "Q:, R:")), "one that ended with the program: what is missing is named");
            _scansOfferedForTest.Clear();
            Press(Of("Finish the scan"));
            Check(_scansOfferedForTest.SequenceEqual(new[] { set }), "Finish the scan: all of it, for what is there is taken from the scan before");
            Check(!await Comes(() => OfferScanOf(@"R:\")), "a drive named there is not offered in File manager as well");
            // the part of it that was done is saved, and not the scan that is open
            var (parts, requested) = (tree.Parts, tree.RequestedPath);
            (tree.Parts, tree.RequestedPath, tree.MissingParts) = (new[] { root }, set, new[] { @"Q:\", @"R:\" });
            ScanCache.Save(tree);
            (tree.Parts, tree.RequestedPath, tree.MissingParts) = (parts, requested, Array.Empty<string>());
            Run(ScanHistory.Asked, set, "closing", "Standard scan. 1 files\r\nUnavailable: Q:\\, R:\\\r\nC:\\  1 s");
            Check(await Finishes(tree) && Says(string.Format(Words.Get("Still missing: {0}. What was already scanned is kept."), "Q:, R:")), "so is what is missing from the part that was saved");
            EndScanOffer();
            Run(ScanHistory.Asked, @"Q:\", null);
            Check(await Finishes(tree) && Of("Scan again") != null && Says("Disk Q (Q:)"), "one that broke off with nothing saved: again");
            EndScanOffer();
            Run(ScanHistory.Again, tree.Target, null);
            Check(!await Finishes(tree), "a refresh that was cut off leaves nothing to say");
            Run(ScanHistory.Asked, tree.Target, null);
            tree.ScannedAt = DateTime.Now.AddHours(-3);
            Check(await Finishes(tree) && Of("Scan again") != null, "a new scan cut off while an earlier one is there: that is said");
            EndScanOffer();
            Run(ScanHistory.Asked, @"Q:\", "Completed");
            Check(!await Finishes(tree), "a later scan that ended well: over");

            // a drive the open scan lacks is not taken for scanned because its name is on the saved one
            tree.MissingParts = new[] { @"R:\" };
            state.Trees[tree.Target] = tree;
            Check(!await HasScan(@"R:\") && await HasScan(root), "a drive missing from the scan that is open counts as not scanned");
            tree.MissingParts = Array.Empty<string>();

            _scanOffers.Clear();
            Check(await Comes(() => OfferScanOf(@"R:\")), "offered once more");
            Cross();
            Press(Of("Don’t show again"));
            _scanOffers.Clear();
            Check(!Settings.Current.AskToScan && _scanCard == null && !await Comes(() => OfferScanOf(@"R:\")) && !await OfferScanAtStart(null), "Don’t show again: no more of them");

            var clock = System.Diagnostics.Stopwatch.StartNew();
            Settings.Current.AskToScan = true;
            _scanOffers.Add(@"R:\");
            for (int i = 0; i < 100000; i++) OfferScanOf(@"R:\Games\Old");
            report.Add($"      a folder opened on a drive that was looked at: {clock.Elapsed.TotalMilliseconds * 10:N0} ns");

            bool passed = !report.Exists(line => line.StartsWith("FAIL"));
            report.Add(passed ? "OFFER PASSED" : "OFFER FAILED");
            File.WriteAllLines(output + ".offer.txt", report);
            return passed;
        }
    }
}
#endif
