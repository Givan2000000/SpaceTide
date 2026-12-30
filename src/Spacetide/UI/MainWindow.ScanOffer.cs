using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The main window: a card in the corner that offers a scan where searches are slow without one: at a start with no scan at all or
    // after one that was cut off, for a drive opened in File manager that no scan has, and for an old scan that only a new one brings up to date.
    // It goes by the scans that are open or saved, once for each drive; no drive is read for it.  It takes no focus and holds nothing up.
    public partial class MainWindow
    {
        const long WorthScanning = 10L << 30;   // (a drive with less on it is gone through in a moment)
        const int OldAfterDays = 30;

        /// <summary>What the card says, and what its button does.</summary>
        sealed class ScanOffer
        {
            internal string Title, Text, Do;
            internal List<VolumeInfo> Drives;
            internal DriveWatch Watch;   // where these are the drives of this PC, to be ticked
            internal string Target;      // what is scanned; null for the drives that are ticked
            internal Action<string> Scan;
        }

        readonly HashSet<string> _scanOffers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // the drives that were looked at
        int _scanOfferPause = 1500;
        FrameworkElement _scanCard;
        DriveWatch _scanDrives;   // while the card is there

        static bool OffersScans => Settings.Current.AskToScan && Settings.Current.ReopenLastScan && App.OneMore == null && (!Settings.Disabled
#if TESTS
            || OffersScansForTest
#endif
            );

        static string AfterOneScan => Words.Get("After one scan, searches are instant and you see what takes up space.");

        /// <summary>A start: with a scan that was cut off, an old one or none at all.  Not in a window that goes on where the one before it was.</summary>
        /// <param name="tree">The scan it opens with; null for none.</param>
        /// <returns>Whether the card comes.</returns>
        async Task<bool> OfferScanAtStart(FileTree tree, string age = null)
        {
            if (!OffersScans || _args.Contains(Elevation.AfterSwitch) && !Elevation.IsAdministrator) return false;
            var offer = await CutScanOffer(tree, age);
            if (offer == null && tree != null && IsOld(tree))
            {
                string target = tree.Target;
                offer = new ScanOffer
                {
                    Title = Words.Get("Time for a new scan"), Text = string.Format(Words.Get("The scan of {0} is from {1}. A lot may have changed since."), Words.Label(target), age), Do = Words.Get("Scan again"),
                    Drives = await Task.Run(() => ScanSet.Parts(target).Where(ScanSet.IsDriveRoot).Select(DriveOf).Where(drive => drive?.IsReady == true).ToList()), Target = target, Scan = ScanOverview,
                };
            }
            else if (offer == null && tree == null && BackgroundTasks.LastSaved() == null)
            {
                var watch = new DriveWatch();
                await watch.Began;
                if (watch.Ready.Count > 0) offer = new ScanOffer { Title = Words.Get("Searches are slow until you scan"), Text = AfterOneScan, Drives = watch.Ready, Watch = watch, Scan = ScanOverview };
                else watch.Close();
            }
            if (offer == null) return false;
            _scanOffers.UnionWith(offer.Drives.Select(drive => drive.Root));
            _ = OfferScan(offer);
            return true;
        }

        /// <summary>The last scan someone asked for, where SpaceTide ended before it did and something is still missing for it.</summary>
        async Task<ScanOffer> CutScanOffer(FileTree tree, string age)
        {
            var run = await Task.Run(() => LastRuns().Find(one => one.Kind == ScanHistory.Asked || one.Kind == ScanHistory.Again));
            if (run?.Status != "Interrupted") return null;
            var parts = ScanSet.Parts(run.Target).Where(ScanSet.IsDriveRoot).ToList();
            var left = new List<string>();
            foreach (string part in parts)
                if (!await HasScan(part)) left.Add(part);
            // (where all of them have an earlier scan, a refresh that was cut off is no loss)
            bool before = left.Count == 0 && run.Kind == ScanHistory.Asked && tree != null && tree.ScannedAt < run.Start && string.Equals(tree.Target, run.Target, StringComparison.OrdinalIgnoreCase);
            var drives = await Task.Run(() => (before ? parts : left).Select(DriveOf).Where(drive => drive?.IsReady == true).ToList());
            if (drives.Count == 0) return null;
            bool some = !before && left.Count < parts.Count;
            return new ScanOffer
            {
                Title = Words.Get("Your last scan was interrupted"),
                Text = before ? string.Format(Words.Get("The scan of {0} is from {1}. A lot may have changed since."), Words.Label(run.Target), age)
                    : some ? string.Format(Words.Get("Still missing: {0}. What was already scanned is kept."), drives.Count == 1 ? drives[0].DisplayNameIn(Words.Get) : PlaceNames(drives.ConvertAll(drive => drive.Root))) : AfterOneScan,
                Do = Words.Get(some ? "Finish the scan" : "Scan again"), Drives = drives, Target = run.Target, Scan = target => _ = FinishScan(target),
            };
        }

        /// <summary>A folder is opened in File manager: the first time on a drive that no scan has, that drive.</summary>
        internal async void OfferScanOf(string folder)
        {
            if (folder == null || folder.Length < 3 || folder[1] != ':' || !OffersScans) return;
            string root = folder.Substring(0, 3);
            if (!_scanOffers.Add(root) || await HasScan(root)) return;
            var drive = await Task.Run(() => DriveOf(root));
            if (IsClosed || drive == null || !drive.IsReady || drive.Kind != DriveKind.Fixed || drive.FromProgram || drive.UsedBytes < WorthScanning) return;
            await OfferScan(new ScanOffer
            {
                Title = string.Format(Words.Get("Searches on {0} are slow until you scan it"), ScanSet.ShortName(root)), Text = AfterOneScan, Do = string.Format(Words.Get("Scan {0}"), ScanSet.ShortName(root)),
                Drives = new List<VolumeInfo> { drive }, Target = root, Scan = target => _ = FullScanOf(target),
            });
        }

        static List<ScanHistory.Entry> LastRuns()
        {
            try { return ScanHistory.Read(0, 40); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return new List<ScanHistory.Entry>(); }
        }

        /// <summary>Whether a scan has this drive, open or saved.</summary>
        static async Task<bool> HasScan(string root)
        {
            if (PlaceFinder.Held(root).Tree != null) return true;
            var open = AppState.I.Trees.Values.Where(tree => tree.MissingParts.Contains(root, StringComparer.OrdinalIgnoreCase)).Select(tree => tree.Target).ToList();
            return await Task.Run(() =>
            {
                List<ScanHistory.Entry> runs = null;
                // (a saved scan of several drives does not say which of them it lacks, but its record does)
                bool Lacks(string target)
                {
                    if (!ScanSet.IsSet(target)) return false;
                    if (open.Contains(target, StringComparer.OrdinalIgnoreCase)) return true;
                    runs ??= LastRuns();
                    return runs.Find(one => (one.Status == "Completed" || one.Missing.Length > 0) && string.Equals(one.Target, target, StringComparison.OrdinalIgnoreCase))
                        ?.Missing.Contains(root, StringComparer.OrdinalIgnoreCase) == true;
                }
                return ScanCache.List(removeObsolete: false).Any(saved => ScanSet.Parts(saved.Target).Any(part => ScanSet.Contains(part, root)) && !Lacks(saved.Target));
            });
        }

        /// <summary>What changed since this scan cannot be taken in quickly, and that is long ago.</summary>
        static bool IsOld(FileTree tree) =>
            (DateTime.Now - tree.ScannedAt).TotalDays >= OldAfterDays && !QuickToUpdate(tree) && Settings.Current.Schedule.IsOff && !Wsl.Touches(tree.Target);

        static bool FastScanHelps(List<VolumeInfo> drives) => Settings.Current.ScanWith != ScanMethod.Enumerate && drives.Exists(ScanEngine.CanFastScanIfElevated) && (
#if TESTS
            HomeView.StandardRights ||
#endif
            !Elevation.IsAdministrator && Elevation.CanElevateWithConsent);

        async Task OfferScan(ScanOffer offer)
        {
            // (never under a click that is on its way, nor beside another question; whoever is at work already needs no hint)
            int pause = _scanOfferPause;
            do
            {
                await Task.Delay(pause);
                if (ComponentDispatcher.IsThreadModal)
                {
                    // (SpaceTide Free opens with a window of its own: half a second after that one)
                    await QuestionClosed();
                    await Task.Delay(pause = Math.Min(pause, 500));
                }
                if (IsClosed || !IsVisible || Works || _scanCard != null)
                {
                    offer.Watch?.Close();
                    return;
                }
                pause = Math.Min(pause, 250);
            }
            while (WorkRunning() || Mouse.Captured != null || PopupOpen(tips: false) || _updateCard?.IsOpen == true || StatusBar.Visibility != Visibility.Visible || unchecked((uint)(Environment.TickCount - _usedAt)) < 500);
            ShowScanOffer(offer);
        }

        /// <summary>Once no window of SpaceTide asks for an answer any more.</summary>
        static Task QuestionClosed()
        {
            var closed = new TaskCompletionSource<bool>();
            ComponentDispatcher.LeaveThreadModal += Left;
            return closed.Task;

            void Left(object sender, EventArgs e)
            {
                ComponentDispatcher.LeaveThreadModal -= Left;
                closed.TrySetResult(true);
            }
        }

        void ShowScanOffer(ScanOffer offer)
        {
            const double width = 460, side = 20, tank = 104;
            var card = new Plate
            {
                Style = V.StyleOf("PopCard"), Padding = default, Width = width, CornerRadius = new CornerRadius(10, 0, 0, 0), BorderThickness = new Thickness(1, 1, 0, 0), RenderTransform = new TranslateTransform(),
            };
            AutomationProperties.SetName(card, offer.Title);
            var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var left = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // (unticked by hand)
            CheckBox fast = null;   // (once a drive is there that it helps with)

            // how full they are, as Overview draws it
            var water = new Decorator { Width = tank, Height = tank, Margin = V.Space(right: 18), VerticalAlignment = VerticalAlignment.Top };
            var name = V.Text(null, size: 16, weight: FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var used = V.Text(null);
            used.Margin = V.Space(top: 4);
            var which = V.Text(null, "Sub");
            which.Margin = V.Space(top: 4);
            which.TextTrimming = TextTrimming.CharacterEllipsis;
            var facts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, used, which } };
            DockPanel.SetDock(water, Dock.Left);

            var label = new TextBlock { Style = V.StyleOf("OwnInk"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var shield = V.Icon("IcShield", 15, Brushes.Transparent);
            shield.Margin = V.Space(right: 8);
            shield.VerticalAlignment = VerticalAlignment.Center;
            var now = V.Button(null, (s, e) => Begin(), "Primary");
            now.Content = new DockPanel { Children = { shield, label } };
            now.MinHeight = 42;
            now.FontSize = 15;
            shield.SetBinding(System.Windows.Shapes.Shape.FillProperty, new Binding(nameof(Foreground)) { Source = now });

            var rows = new StackPanel { Visibility = Visibility.Collapsed, Margin = V.Space(top: 14) };
            var choose = V.Button(Words.Get("Choose drives"), (s, e) => rows.Visibility = rows.IsVisible ? Visibility.Collapsed : Visibility.Visible, "Chip");
            choose.ContentTemplate = (DataTemplate)FindResource("DropdownLabel");
            choose.HorizontalAlignment = HorizontalAlignment.Left;
            choose.Margin = V.Space(top: 8);
            facts.Children.Add(choose);
            var about = V.Text(offer.Text);
            about.TextWrapping = TextWrapping.Wrap;
            about.Margin = V.Space(top: 6, bottom: 18);
            about.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            var words = new StackPanel
            {
                Margin = new Thickness(side, 16, side, 18),
                Children =
                {
                    new TextBlock { Text = offer.Title, FontSize = 19, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = V.Space(right: 26) }, about,
                    new DockPanel { Visibility = offer.Drives.Count == 0 ? Visibility.Collapsed : Visibility.Visible, Children = { water, facts } }, rows,
                },
            };
            var foot = new Border { Style = V.StyleOf("PopFoot"), CornerRadius = default, Padding = new Thickness(side, 12, side, 14), Child = now };
            Fill(words, foot, () => Ask());
            List();
            _scanDrives = offer.Watch;
            if (_scanDrives != null) _scanDrives.Changed += List;

            var room = (Grid)ToastHost.Parent;
            var host = new Grid { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Children = { card } };
            Grid.SetRow(host, Grid.GetRow(ToastHost));
            Grid.SetColumn(host, Grid.GetColumn(ToastHost));
            host.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                EndScanOffer();
                e.Handled = true;
            };
            // it comes up from behind the edge it stands on, and its shadow ends there
            host.SizeChanged += (s, e) => host.Clip = new RectangleGeometry(new Rect(-card.Shade, -card.Shade, e.NewSize.Width + card.Shade, e.NewSize.Height + card.Shade));
            room.Children.Insert(room.Children.IndexOf(SheetRoom), host);   // (under what opens over the page)
            _scanCard = host;
            PlaceScanOffer();
            int time = Settings.Current.Moves(360);
            if (time > 0 && !App.Unattended)
            {
                host.UpdateLayout();
                var rise = new DoubleAnimation(host.ActualHeight + card.Shade, 0, TimeSpan.FromMilliseconds(time)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                rise.Completed += (s, e) => (water.Child as WaterGauge)?.Sway();
                card.RenderTransform.BeginAnimation(TranslateTransform.YProperty, rise);
            }

            void Fill(FrameworkElement body, FrameworkElement under, Action closes)
            {
                var close = V.Button(null, (s, e) => closes(), "CloseButton");
                close.HorizontalAlignment = HorizontalAlignment.Right;
                close.VerticalAlignment = VerticalAlignment.Top;
                close.Margin = new Thickness(0, 12, 12, 0);
                var whole = new DockPanel();
                if (under != null)
                {
                    DockPanel.SetDock(under, Dock.Bottom);
                    whole.Children.Add(under);
                }
                whole.Children.Add(new Grid { Children = { new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, close } });
                card.Child = whole;
            }

            // the drives to tick, by letter.  One that comes while the card is open belongs to them for as long as all the others are ticked
            void List()
            {
                offer.Drives = offer.Watch?.Ready ?? offer.Drives;
                var places = offer.Drives.Concat<object>(offer.Watch?.Slow ?? new List<string>()).OrderBy(RootOf, StringComparer.OrdinalIgnoreCase).ToList();
                var roots = places.ConvertAll(RootOf);
                bool all = chosen.Count == rows.Children.Count;
                chosen.IntersectWith(roots);
                if (all) chosen.UnionWith(roots.Where(root => !left.Contains(root)));
                _scanOffers.UnionWith(roots);
                for (int i = rows.Children.Count - 1; i >= 0; i--)
                    if (!places.Contains(((FrameworkElement)rows.Children[i]).Tag)) rows.Children.RemoveAt(i);
                for (int i = 0; i < places.Count; i++)
                    if (i == rows.Children.Count || !places[i].Equals(((FrameworkElement)rows.Children[i]).Tag)) rows.Children.Insert(i, Row(places[i]));
                choose.Visibility = offer.Target == null && places.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                if (choose.Visibility != Visibility.Visible) rows.Visibility = Visibility.Collapsed;
                if (fast == null && FastScanHelps(offer.Drives)) words.Children.Add(Rights());
                Count();
            }

            // (a drive that is still to answer is its root alone)
            static string RootOf(object place) => (place as VolumeInfo)?.Root ?? (string)place;
            string Called(string root) => offer.Drives.Find(drive => drive.Root == root)?.DisplayNameIn(Words.Get) ?? LocationButton.DriveName(root);

            // a drive to tick, with how full it is
            FrameworkElement Row(object place)
            {
                var drive = place as VolumeInfo;
                string root = RootOf(place), called = Called(root);
                var box = new CheckBox { IsChecked = chosen.Contains(root), Content = new TextBlock { Text = called, TextTrimming = TextTrimming.CharacterEllipsis } };
                AutomationProperties.SetName(box, called);
                box.Click += (s, e) =>
                {
                    (box.IsChecked == true ? chosen : left).Add(root);
                    (box.IsChecked == true ? left : chosen).Remove(root);
                    Count();
                };
                var size = V.Text(drive == null ? Words.Get("Reading the drive…") : string.Format(Words.Get("{0} of {1}"), Format.Bytes(drive.UsedBytes), Format.Bytes(drive.TotalBytes)), "Sub");
                size.Margin = V.Space(left: 12);
                size.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(size, Dock.Right);
                var bar = new ProgressBar { Maximum = Math.Max(1, drive?.TotalBytes ?? 1), Value = drive?.UsedBytes ?? 0, Focusable = false, IsHitTestVisible = false, Margin = V.Space(left: 26, top: 5), Visibility = drive == null ? Visibility.Hidden : Visibility.Visible };
                bar.SetResourceReference(BackgroundProperty, "Bg");
                AutomationProperties.SetName(bar, size.Text);
                return new StackPanel { Tag = place, Margin = V.Space(bottom: 12), Children = { new DockPanel { Children = { size, box } }, bar } };
            }

            // what stands in the way of the quick way to scan, and the way out
            FrameworkElement Rights()
            {
                var sign = V.Icon("IcShield", 18, V.Res("AlertBg"));
                sign.Margin = V.Space(top: 1, right: 8);   // (as wide as the box under it, and as far from its words)
                sign.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(sign, Dock.Left);
                TextBlock Line(string text, FontWeight weight) => new TextBlock { Text = Words.Get(text), FontWeight = weight, TextWrapping = TextWrapping.Wrap };
                fast = new CheckBox { Content = Line("Restart as administrator for Fast scan (recommended)", FontWeights.Normal), HorizontalAlignment = HorizontalAlignment.Left, Margin = V.Space(top: 10) };
                AutomationProperties.SetName(fast, Words.Get("Restart as administrator for Fast scan (recommended)"));
                fast.Click += (s, e) => Count();
                var says = new StackPanel { Children = { Line("SpaceTide is running without administrator rights.", FontWeights.SemiBold), Line("Drive scans can take longer.", FontWeights.Normal) } };
                var plate = new Border { Padding = new Thickness(14, 12, 14, 13), Margin = V.Space(top: 18), Child = new StackPanel { Children = { new DockPanel { Children = { sign, says } }, fast } } };
                plate.SetResourceReference(Border.BackgroundProperty, "WarningSoft");
                plate.SetResourceReference(Border.CornerRadiusProperty, "Radius6");
                return plate;
            }

            // the drives that are ticked, taken together
            void Count()
            {
                var those = offer.Drives.FindAll(drive => chosen.Contains(drive.Root));
                string one = chosen.Count == 1 ? chosen.First() : null;
                bool all = offer.Target == null && chosen.Count > 1 && chosen.Count == rows.Children.Count;
                long total = those.Sum(drive => drive.TotalBytes), full = those.Sum(drive => drive.UsedBytes);
                double share = total > 0 ? full / (double)total : 0;
                var figure = V.Text(Format.Percent(share), size: 15, weight: FontWeights.SemiBold);
                figure.HorizontalAlignment = HorizontalAlignment.Center;
                figure.VerticalAlignment = VerticalAlignment.Center;
                water.Child = new WaterGauge(one?[0] ?? 'P', share, figure);
                name.Text = all ? Words.Get("This PC") : one != null ? Called(one) : string.Format(Words.Get("{0} drives"), chosen.Count);
                used.Text = those.Count == 0 && chosen.Count > 0 ? Words.Get("Reading the drive…") : string.Format(Words.Get("{0} used of {1}"), Format.Bytes(full), Format.Bytes(total));
                which.Text = chosen.Count > 1 ? PlaceNames(chosen.OrderBy(root => root, StringComparer.OrdinalIgnoreCase).ToList()) : null;
                which.Visibility = chosen.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                label.Text = offer.Do ?? (all ? Words.Get("Scan This PC") : one != null ? string.Format(Words.Get("Scan {0}"), ScanSet.ShortName(one)) : Words.Get("Scan now"));
                AutomationProperties.SetName(now, label.Text);
                shield.Visibility = fast?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                now.IsEnabled = offer.Target != null || chosen.Count > 0;
            }

            // closed with the cross: one question in its place, as the line about administrator rights has it
            void Ask()
            {
                var where = V.Text(Words.Get("You can change this in Settings."));
                where.TextWrapping = TextWrapping.Wrap;
                where.Margin = V.Space(top: 4, bottom: 16);
                where.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
                var again = V.Button(Words.Get("Show again"), (s, e) => EndScanOffer());
                var never = V.Button(Words.Get("Don’t show again"), (s, e) =>
                {
                    Settings.Current.AskToScan = false;
                    Settings.Current.Save();
                    if (_views.TryGetValue("settings", out var page)) (page as SettingsView)?.Refresh();
                    EndScanOffer();
                });
                again.MinHeight = never.MinHeight = 38;
                again.Margin = V.Space(right: 5);
                never.Margin = V.Space(left: 5);
                double before = card.ActualHeight;
                Fill(new StackPanel
                {
                    Margin = new Thickness(side, 16, side, side),
                    Children =
                    {
                        new TextBlock { Text = Words.Get("Show this reminder the next time SpaceTide starts?"), FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = V.Space(right: 26) },
                        where, new UniformGrid { Columns = 2, Children = { again, never } },
                    },
                }, null, EndScanOffer);

                // (its upper edge comes down to it)
                int time = Settings.Current.Moves(220);
                if (time == 0 || App.Unattended) return;
                card.UpdateLayout();
                var shrink = new DoubleAnimation(before, card.ActualHeight, TimeSpan.FromMilliseconds(time)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop };
                card.BeginAnimation(HeightProperty, shrink);
            }

            void Begin()
            {
                string target = offer.Target ?? ScanSet.Canonical(chosen);
#if TESTS
                if (_scansOfferedForTest != null) { _scansOfferedForTest.Add(target); EndScanOffer(); return; }
#endif
                if (fast?.IsChecked == true)
                {
                    if (!RestartNow()) return;
                    if (Elevation.RelaunchElevated("--scan " + QuoteArg(target), restarting: true))
                    {
                        StopAndExit();
                        return;
                    }
                }
                EndScanOffer();
                offer.Scan(target);   // (also where Windows was told No: the standard way)
            }
        }

        /// <summary>In the corner of the page, right on the status line.  Where a page has something else to do at that end of the strip under
        /// it, right on that; Overview has the scan there that the card offers.</summary>
        void PlaceScanOffer()
        {
            if (_scanCard != null) _scanCard.Margin = new Thickness(24, 24, 0, _current is "home" or "settings" or "about" ? 0 : (double)FindResource("StripHeight"));
        }

        /// <summary>It was answered, or a scan began some other way.</summary>
        void EndScanOffer()
        {
            if (_scanCard == null) return;
            ((Grid)ToastHost.Parent).Children.Remove(_scanCard);
            _scanCard = null;
            _scanDrives?.Close();
            _scanDrives = null;
        }

        static VolumeInfo DriveOf(string root) =>
#if TESTS
            HomeView.FakeDrives?.Find(drive => drive.Root == root) ??
#endif
            VolumeInfo.ForPath(root);

#if TESTS
        static bool OffersScansForTest;
        List<string> _scansOfferedForTest;

        /// <summary>--dialog scan-offer: the card for all drives, with --dialog-target for one, and with --dialog-steps old, cut (a scan that was cut
        /// off), choose (its drives) and close (its question).</summary>
        async Task PictureScanOffer(string target, string steps)
        {
            var watch = new DriveWatch();
            await watch.Began;
            var drives = watch.Ready;
            string age = Words.Age(DateTime.UtcNow.AddDays(-75).ToFileTimeUtc());
            ShowScanOffer(steps == "old" ? new ScanOffer
            {
                Title = Words.Get("Time for a new scan"), Text = string.Format(Words.Get("The scan of {0} is from {1}. A lot may have changed since."), Words.Label(target ?? @"C:\"), age), Do = Words.Get("Scan again"),
                Drives = drives.Take(1).ToList(), Target = target ?? @"C:\",
            } : steps == "cut" ? new ScanOffer
            {
                Title = Words.Get("Your last scan was interrupted"), Text = string.Format(Words.Get("Still missing: {0}. What was already scanned is kept."), drives[1].DisplayNameIn(Words.Get)), Do = Words.Get("Finish the scan"),
                Drives = drives.Skip(1).Take(1).ToList(), Target = target ?? drives[1].Root,
            } : target != null ? new ScanOffer
            {
                Title = string.Format(Words.Get("Searches on {0} are slow until you scan it"), ScanSet.ShortName(target)), Text = AfterOneScan, Do = string.Format(Words.Get("Scan {0}"), ScanSet.ShortName(target)),
                Drives = drives.Where(drive => drive.Root == target).ToList(), Target = target,
            } : new ScanOffer { Title = Words.Get("Searches are slow until you scan"), Text = AfterOneScan, Drives = drives, Watch = watch });
            string press = steps == "choose" ? Words.Get("Choose drives") : null;
            UpdateLayout();
            foreach (var button in Descendants<Button>(_scanCard).ToList())
                if (press != null && Equals(button.Content, press) || steps == "close" && button.Style == V.StyleOf("CloseButton")) button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
#endif
    }
}
