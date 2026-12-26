#if TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>Stands in the checks for "the window Windows has in front": a picture's window is never activated.</summary>
        bool _updateActiveForTest;

        /// <summary>
        /// --render &lt;png&gt; --action update-check: a newer version, as the question at start would find it, is offered in the
        /// title bar only while the person is in the window and nothing is being worked on; it waits otherwise, and
        /// nothing else tells of it (no toast, no window of its own).  Then the card's buttons: Not now and Skip this version;
        /// and the Updates card in Settings, there only in a signed copy.  Pictures beside the
        /// output: .update-chip.png, .update-card.png, .update-settings.png; .update.txt ends with UPDATE NOTICE PASSED.
        /// Never opens the download page and never asks the website.
        /// </summary>
        async Task CheckUpdateNotice(string output)
        {
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            string Beside(string suffix) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), Path.GetFileNameWithoutExtension(output) + suffix);
            var lines = new List<string>();
            bool passed = true;
            void Note(bool ok, string what)
            {
                lines.Add((ok ? "ok      " : "FAILED  ") + what);
                passed &= ok;
            }
            bool Shown() => _updateChip != null && _updateChip.Visibility == Visibility.Visible && _updateChip.IsVisible;
            UpdateCheck.Release At(int minor, int build = 0) => new UpdateCheck.Release
            {
                Version = new Version(UpdateNotice.Running.Major, UpdateNotice.Running.Minor + minor, build),
                Page = "https://www.spacetide.app/download",
            };
            Button CardButton(string text) => Descendants<Button>(_updateCard.Child).Single(b => Equals(b.Content, text));

            var s = Settings.Current;
            bool keepBefore = s.CheckForUpdates;
            string skipBefore = s.UpdateSkip;
            int toasts = ToastHost.Children.Count, windows = Application.Current.Windows.Count;
            s.CheckForUpdates = true;
            s.UpdateSkip = "";
            UpdateNotice.ResetForTest();
            WatchForUpdates();
            try
            {
                lines.Add($"SpaceTide {UpdateNotice.Running.ToString(3)}; window shown {IsVisible}, minimized {WindowState == WindowState.Minimized}, WPF's active window {IsActive}, " +
                    $"in front {UpdateNotice.InFront(new System.Windows.Interop.WindowInteropHelper(this).Handle)}");

                // ---- found while the person is elsewhere: it waits
                var newer = At(1);
                _updateActiveForTest = false;
                UpdateNotice.DeliverForTest(newer);
                await Idle();
                Note(!InWindow() && !Shown() && UpdateNotice.Offer == newer, $"{newer.Version.ToString(3)} found while the window is not in front: nothing shown, kept for later");
                Hide();
                _updateActiveForTest = true;
                OfferUpdate();   // what coming back would do, while the window is in the tray
                await Idle();
                Note(!Shown(), "the window in the system tray (hidden): nothing shown");
                Show();
                _updateActiveForTest = false;
                OfferUpdate();
                await Idle();
                Note(IsVisible && !Shown(), "shown again but not in front: nothing shown");

                // ---- the person comes back while a copy runs: it waits for the copy to end
                var slot = ScheduleWork("copy", "Copying (update check test)", resource: WorkResource.FileChanges);
                await slot.Ready;
                _updateActiveForTest = true;
                OfferUpdate();   // as Activated does
                await Idle();
                Note(!Shown(), "in the window while files are copied: nothing shown");
                await Task.Delay(2500);
                Note(!Shown(), "still nothing 2.5 s later while the copy runs");
                var watch = Stopwatch.StartNew();
                slot.Dispose();
                while (!Shown() && watch.ElapsedMilliseconds < 4000) await Task.Delay(50);
                Note(Shown(), $"the copy ended: shown {watch.ElapsedMilliseconds:N0} ms later, without leaving and coming back");
                Note(Shown() && _updateChipText.Text == "Update" && Equals(_updateChip.ToolTip, $"{Branding.AppName} {newer.Version.ToString(3)} is available"),
                    $"the title bar says \"{_updateChipText?.Text}\", its tip \"{_updateChip?.ToolTip}\"");
                HideUpdate();
                using (Loading.Begin((DependencyObject)ViewHost.Content, "Reading"))
                {
                    OfferUpdate();
                    Note(HasActiveWork && Shown(), "while a page only reads its list: shown at once");
                }
                HideUpdate();
                var menu = new ContextMenu { PlacementTarget = this, Items = { new MenuItem { Header = "Menu" } }, IsOpen = true };
                await Idle();
                OfferUpdate();
                await Idle();
                Note(!Shown(), "with a menu open: nothing shown");
                menu.IsOpen = false;
                watch.Restart();
                while (!Shown() && watch.ElapsedMilliseconds < 4000) await Task.Delay(50);
                Note(Shown(), $"the menu closed: shown {watch.ElapsedMilliseconds:N0} ms later");
                var row = OwnTabs;
                Note(row.Children.IndexOf(_updateChip) == 0, "first in the title bar's row: nothing to its right moved");
                await Capture(Beside(".update-chip.png"), TitleBar);

                // ---- the card
                Note(FillUpdateCard(), "the card is made");
                var frame = (FrameworkElement)_updateCard.Child;
                frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                frame.Arrange(new Rect(frame.DesiredSize));
                frame.UpdateLayout();
                Note(Equals(_updateChip.ToolTip, _updateTitle.Text) && _updateText.Text.Contains(UpdateNotice.Running.ToString(3)),
                    $"the card: \"{_updateTitle.Text}\" / \"{_updateText.Text}\"");
                Note(new[] { "Skip this version", "Not now", "Open download page" }.All(t => Descendants<Button>(frame).Any(b => Equals(b.Content, t))),
                    "its buttons: Skip this version, Not now, Open download page");
                SaveUpdateCardPicture(Beside(".update-card.png"));

                OpenUpdateCard();
                await Idle();
                Note(_updateCard.IsOpen, "the chip opens the card while the window is in front");
                _updateActiveForTest = false;
                LeaveUpdate();
                OpenUpdateCard();
                await Idle();
                Note(!Shown() && !_updateCard.IsOpen, "leaving closes the card and an old click cannot reopen it");
                _updateActiveForTest = true;
                OfferUpdate();
                await Idle();
                Note(Shown() && !_updateCard.IsOpen, "on returning only the chip appears");

                // Exercise the window's actual state event, including a late notification after minimizing.
                var restore = WindowState;
                WindowState = WindowState.Minimized;
                await Idle();
                Note(_updateChip.Visibility == Visibility.Collapsed, "minimizing takes the offer off the title bar");
                OfferUpdate();
                OpenUpdateCard();
                await Idle();
                Note(WindowState == WindowState.Minimized && !Shown() && !_updateCard.IsOpen,
                    "a minimized window stays minimized even with a waiting offer");
                _updateActiveForTest = false;
                WindowState = restore;
                if (!IsVisible) Show();
                await Idle();
                Note(!Shown() && !_updateCard.IsOpen, "restoring without focus keeps the offer hidden");
                _updateActiveForTest = true;
                OfferUpdate();
                await Idle();
                Note(Shown() && !_updateCard.IsOpen, "regaining focus offers only the chip");

                // ---- Not now: until SpaceTide starts again; a newer version found meanwhile is offered
                CardButton("Not now").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle();
                Note(!Shown() && UpdateNotice.Offer == null && s.UpdateSkip == "", "Not now: gone, nothing skipped for good");
                UpdateNotice.DeliverForTest(newer);
                await Idle();
                Note(!Shown(), "the same version found again (the daily check): not shown again");
                var newest = At(2);
                UpdateNotice.DeliverForTest(newest);
                await Idle();
                Note(Shown() && _updateChip.Tag == newest, $"a newer one ({newest.Version.ToString(3)}) is shown");

                // ---- Skip this version: never again; a later one is
                FillUpdateCard();
                CardButton("Skip this version").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle();
                Note(!Shown() && s.UpdateSkip == newest.Version.ToString(3), $"Skip this version: gone, {s.UpdateSkip} kept in the settings");
                UpdateNotice.DeliverForTest(At(2));
                await Idle();
                Note(!Shown(), "the skipped version found again: not shown");
                var later = At(2, 1);
                UpdateNotice.DeliverForTest(later);
                await Idle();
                Note(Shown() && _updateChip.Tag == later, $"a later one ({later.Version.ToString(3)}) is shown");

                // ---- the card can also stop all automatic reminders
                FillUpdateCard();
                _updateNever.IsChecked = true;
                await Idle();
                Note(!Shown() && !s.CheckForUpdates, "Don’t show again: the setting switched off and the chip is gone");
                UpdateNotice.DeliverForTest(At(3));
                await Idle();
                Note(!Shown(), "with the setting off nothing is shown");
                s.CheckForUpdates = true;   // (Choose(true) would ask the website)

                // ---- the same or an older version: never
                UpdateNotice.ResetForTest();
                s.UpdateSkip = "";
                UpdateNotice.DeliverForTest(new UpdateCheck.Release { Version = UpdateNotice.Running, Page = UpdateCheck.Website });
                await Idle();
                Note(!Shown(), "the version running now: nothing shown");
                if (UpdateNotice.Running.Minor > 0)
                {
                    UpdateNotice.DeliverForTest(At(-1));
                    await Idle();
                    Note(!Shown(), "an older version: nothing shown");
                }

                await CheckDownloadAndInstall(Beside, Note, Idle, Shown, At);

                Note(ToastHost.Children.Count == toasts && Application.Current.Windows.Count == windows && OwnedWindows.Count == 0,
                    "no toast and no window of its own at any point");

                // ---- Settings: the Updates card only in a signed copy
                UpdateNotice.SetOfficialForTest(true);
                UpdatesKnown();
                ShowView("settings");
                var page = GetView<SettingsView>("settings");
                page.ShowCategory("general");
                await Idle();
                await Task.Delay(300);   // the page fades in
                var heading = Descendants<TextBlock>(page).FirstOrDefault(t => t.Text == "Updates" && t.IsVisible);
                FrameworkElement card = heading;
                while (card != null && !(card is Border b && b.Style == V.StyleOf("Card"))) card = VisualTreeHelper.GetParent(card) as FrameworkElement;
                Note(card != null, "Settings, General: the Updates card in a signed copy");
                if (card != null)
                {
                    var box = Descendants<CheckBox>(card).SingleOrDefault();
                    Note(box?.IsChecked == true, "its check box shows the setting (on)");
                    card.BringIntoView();
                    await Idle();
                    await Task.Delay(300);
                    await Capture(Beside(".update-settings.png"), card);
                    var now = Descendants<Button>(card).Single(b => Equals(b.Content, "Check now"));
                    using var local = new Cli.UpdateFixtures.TestServer();
                    string url = local.Address + "/version.txt";
                    UpdateNotice.AddressForTest = url;
                    async Task Check(UpdateNotice.Status expected)
                    {
                        now.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Note(!now.IsEnabled && UpdateNotice.Last == UpdateNotice.Status.Checking, "Check now waits for its one request");
                        var timer = Stopwatch.StartNew();
                        while (UpdateNotice.Last == UpdateNotice.Status.Checking && timer.ElapsedMilliseconds < 5000) await Task.Delay(20);
                        await Idle();
                        Note(now.IsEnabled && UpdateNotice.Last == expected, $"manual check returned {UpdateNotice.Last}, expected {expected}");
                    }
                    box.IsChecked = false;
                    local.Answer = () => (200, Branding.AppName + "=" + UpdateNotice.Running);
                    await Check(UpdateNotice.Status.Current);
                    Note(!Shown() && !s.CheckForUpdates && local.LastRequest.StartsWith("GET /version.txt "),
                        "an explicit check works with automatic checks off and stays off");
                    local.Answer = () => (503, "");
                    await Check(UpdateNotice.Status.Failed);
                    UpdateNotice.AddressForTest = "";
                    await Check(UpdateNotice.Status.Offline);
                    UpdateNotice.AddressForTest = url;
                    local.Answer = () => (200, Branding.AppName + "=99.0.0.2");
                    _updateActiveForTest = false;
                    LeaveUpdate();
                    await Check(UpdateNotice.Status.Available);
                    Note(!Shown() && !s.CheckForUpdates && UpdateNotice.Offer?.Number == "99.0.0.2",
                        "a manual result received elsewhere waits for focus and keeps its revision");
                    _updateActiveForTest = true;
                    OfferUpdate();
                    await Idle();
                    Note(Shown() && !_updateCard.IsOpen, "a manual result shows only the title bar chip");
                    UpdateNotice.Skip();
                    await Idle();
                    Note(!Shown() && s.UpdateSkip == "99.0.0.2", "the complete revision is skipped");
                    page.ShowCategory("general");
                    await Idle();
                    now = Descendants<Button>(page).Single(b => b.IsVisible && Equals(b.Content, "Check now"));
                    await Check(UpdateNotice.Status.Available);
                    Note(Shown() && s.UpdateSkip == "99.0.0.2" && !s.CheckForUpdates,
                        "a one-time request can show a skipped release without changing either saved choice");
                    UpdateNotice.NotNow();
                    Descendants<Button>(page).Single(b => b.IsVisible && Equals(b.Content, "Show again"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Idle();
                    Note(!Shown() && s.UpdateSkip == "" && !s.CheckForUpdates, "Show again clears only the skip");
                    UpdateNotice.ResetForTest();
                    UpdateNotice.SetOfficialForTest(true);
                    UpdateNotice.AddressForTest = url;
                    UpdateNotice.Choose(true);
                    var waited = Stopwatch.StartNew();
                    while (UpdateNotice.Last == UpdateNotice.Status.Checking && waited.ElapsedMilliseconds < 5000) await Task.Delay(20);
                    await Idle();
                    Note(Shown() && UpdateNotice.Last == UpdateNotice.Status.Available, "turning automatic checks back on checks immediately");
                    FillUpdateCard();
                    _updateNever.IsChecked = true;
                    await Idle();
                    Note(!Shown() && !s.CheckForUpdates && Descendants<CheckBox>(page).Any(b =>
                        b.IsVisible && b.IsChecked == false && AutomationProperties.GetLabeledBy(b) is TextBlock t && t.Text == "Check automatically"),
                        "Don’t show again also updates an already open Settings page");
                    s.CheckForUpdates = true;
                }
                UpdateNotice.SetOfficialForTest(false);
                UpdatesKnown();
                page.ShowCategory("general");
                await Idle();
                Note(!Descendants<TextBlock>(page).Any(t => t.Text == "Updates" && t.IsVisible), "a copy that is not signed: no Updates card");
            }
            catch (Exception ex)
            {
                Note(false, "the check stopped: " + ex);
            }
            finally
            {
                _updateActiveForTest = false;
                s.CheckForUpdates = keepBefore;
                s.UpdateSkip = skipBefore;
                UpdateInstall.ResetForTest();
                UpdateNotice.ResetForTest();
                HideUpdate();
                if (!IsVisible) Show();
                ShowView(Arg("--view") ?? "home");
            }
            File.WriteAllLines(Beside(".update.txt"), lines.Concat(new[] { passed ? "UPDATE NOTICE PASSED" : "UPDATE NOTICE FAILED" }));
        }

        /// <summary>
        /// Download and install, against a server on this PC that stands for www.spacetide.app/api/update: which copies
        /// are offered it (installed, with a buyer's key), the download with its progress and Cancel, the checks before the
        /// installer may start, Install now while the person is elsewhere, Windows told no, and a refusal.  A copy of the
        /// signed SpaceTide installed on this PC stands for the installer; nothing is started (the start is recorded).
        /// Pictures: .update-install-*.png.
        /// </summary>
        async Task CheckDownloadAndInstall(Func<string, string> beside, Action<bool, string> note, Func<Task> idle, Func<bool> shown,
                                           Func<int, int, UpdateCheck.Release> at)
        {
            var s = Settings.Current;
            string copy = beside(".update-install");
            if (Directory.Exists(copy)) Directory.Delete(copy, true);
            Directory.CreateDirectory(copy);
            async Task<bool> Until(Func<bool> done, int ms)
            {
                var watch = Stopwatch.StartNew();
                while (!done() && watch.ElapsedMilliseconds < ms) await Task.Delay(25);
                return done();
            }
            FrameworkElement Card()
            {
                FillUpdateCard();
                var frame = (FrameworkElement)_updateCard.Child;
                frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                frame.Arrange(new Rect(frame.DesiredSize));
                frame.UpdateLayout();
                return frame;
            }
            string Buttons() => string.Join(", ", Descendants<Button>(Card()).Where(b => b.Visibility == Visibility.Visible).Select(b => b.Content));
            void Click(string text) => Descendants<Button>(Card()).Single(b => Equals(b.Content, text) && b.Visibility == Visibility.Visible)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            void Picture(string name)
            {
                Card();
                SaveUpdateCardPicture(beside(".update-install-" + name + ".png"));
            }

            UpdateNotice.ResetForTest();
            s.UpdateSkip = "";
            UpdateNotice.SetOfficialForTest(true);
            UpdateInstall.ResetForTest();
            UpdateInstall.FolderForTest = copy;
            _updateActiveForTest = true;
            var offer = at(4, 0);
            UpdateNotice.DeliverForTest(offer);
            await idle();
            note(shown() && Buttons() == "Skip this version, Not now, Open download page",
                $"a portable copy (no uninstaller beside it): the download page, as before ({Buttons()})");
            File.WriteAllBytes(Path.Combine(copy, "unins000.exe"), new byte[1]);
            note(Buttons() == "Skip this version, Not now, Open download page",
                "installed by an installer from before 1.5, without a buyer's key: the download page");
            File.WriteAllText(Path.Combine(copy, UpdateDownload.KeyFile), Cli.UpdateDownloadFixtures.Key + "\r\n");
            const string number = "0123456789abcdef0123456789abcdef";
            File.WriteAllText(Path.Combine(copy, UpdateDownload.InstallFile), number + "\r\n");
            note(Buttons() == "Skip this version, Not now, Download and install" && _updateText.Text.Contains("Your settings and saved scans stay"),
                $"installed, with the key its installer brought: {Buttons()} / \"{_updateText.Text}\"");
            Picture("offer");

            string installed = Cli.UpdateDownloadFixtures.SignedSample;
            if (!File.Exists(installed) || !UpdateCheck.SignedBy(installed, UpdateCheck.Publisher))
            {
                note(Environment.GetEnvironmentVariable("SPACETIDE_TEST_SIGNED_INSTALLER") == null,
                    "NOTE no publisher-signed sample available: the download's checks were not run here");
                return;
            }
            byte[] signed = File.ReadAllBytes(installed);
            string version = FileVersionInfo.GetVersionInfo(installed).ProductVersion.Trim();
            string sha;
            using (var hash = System.Security.Cryptography.SHA256.Create()) sha = BitConverter.ToString(hash.ComputeHash(signed)).Replace("-", "");
            UpdateInstall.RunningForTest = new Version(0, 1);
            offer = new UpdateCheck.Release { Version = UpdateCheck.Normal(Version.Parse(version)), Page = offer.Page };
            UpdateNotice.DeliverForTest(offer);
            await idle();
            note(shown() && _updateChip.Tag == offer, "the release shown is the one in the signed sample");
            string started = null;
            var answers = new Queue<UpdateDownload.Started>();
            UpdateInstall.StartForTest = (string file, out Process process) =>
            {
                process = null;
                started = file;
                return answers.Count > 0 ? answers.Dequeue() : UpdateDownload.Started.Yes;
            };
            using var server = new Cli.DownloadServer();
            UpdateInstall.AddressForTest = server.Address + "/api/update";
            server.Answer = () => new Cli.DownloadServer.Reply
            {
                Body = signed, ChunkDelayMs = 25, Headers = $"X-SpaceTide-Version: {version}\r\nX-SpaceTide-SHA256: {sha}\r\n",
            };

            // ---- the download: progress, then Cancel
            Click("Download and install");
            bool going = await Until(() => UpdateInstall.Received > 200 * 1024, 5000);
            await Task.Delay(150);   // the card's count follows ten times a second
            note(going && UpdateInstall.Now == UpdateInstall.Stage.Downloading && Buttons() == "Cancel" && _updateMeter.Visibility == Visibility.Visible && _updateMeter.Value > 0 &&
                 _updateText.Text.StartsWith("Downloading: ") && _updateText.Text.Contains(" of "),
                $"downloading: \"{_updateText.Text}\", a meter at {_updateMeter.Value:P0}, {Buttons()}");
            note(server.LastBody == Cli.UpdateDownloadFixtures.Key + "\n" + number && (server.LastRequest ?? "").StartsWith("POST /api/update "),
                "the key and the install number kept beside the app are the body of the request");
            Picture("downloading");
            Click("Cancel");
            bool stopped = UpdateInstall.Now == UpdateInstall.Stage.None;
            bool emptied = await Until(() => !Directory.EnumerateFileSystemEntries(Path.Combine(Path.GetTempPath(), "SpaceTide update")).Any(), 3000);
            note(stopped && emptied && started == null && Buttons() == "Skip this version, Not now, Download and install",
                "Cancel: the download stops, its part is removed, the card offers it again");

            // ---- the person goes elsewhere while it downloads: it waits, ready, for Install now
            server.Answer = () => new Cli.DownloadServer.Reply { Body = signed, Headers = $"X-SpaceTide-Version: {version}\r\nX-SpaceTide-SHA256: {sha}\r\n" };
            Click("Download and install");
            _updateActiveForTest = false;
            LeaveUpdate();
            bool ready = await Until(() => UpdateInstall.Now == UpdateInstall.Stage.Ready, 10000);
            await idle();
            note(ready && started == null && !shown() && !_updateCard.IsOpen && !UpdateInstall.StartWhenReady,
                "leaving during the download suppresses the card and cancels automatic launch");
            _updateActiveForTest = true;
            OfferUpdate();
            InstallChanged();   // a delayed progress notification or timer after returning
            await idle();
            note(ready && started == null && shown() && !_updateCard.IsOpen && Equals(_updateChip.ToolTip, $"{Branding.AppName} {offer.Version.ToString(3)} is ready to install") &&
                 Buttons() == "Not now, Install now" && UpdateInstall.HeldForTest != null &&
                 File.ReadAllBytes(UpdateInstall.HeldForTest).SequenceEqual(signed),
                $"fetched and checked while the person was elsewhere: not started; the title bar's tip says \"{_updateChip.ToolTip}\", the card {Buttons()}");
            bool locked;
            try
            {
                using (new FileStream(UpdateInstall.HeldForTest, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { }
                locked = false;
            }
            catch (IOException) { locked = true; }
            note(locked, "the checked installer is held: nothing can change it before it starts");
            Picture("ready");

            // ---- Windows told no, then yes
            _updateActiveForTest = true;
            answers.Enqueue(UpdateDownload.Started.Declined);
            Click("Install now");
            await idle();
            note(started != null && UpdateInstall.Now == UpdateInstall.Stage.NotInstalled && Buttons() == "Install now, Open download page",
                $"Windows told no: \"{_updateText.Text}\" ({Buttons()})");
            Picture("not-installed");
            started = null;
            Click("Install now");
            await idle();
            note(started == UpdateInstall.HeldForTest && UpdateInstall.Now == UpdateInstall.Stage.Installing && Buttons() == "",
                $"Install now: the installer that was checked starts (recorded, not run); \"{_updateText.Text}\"");
            Picture("installing");

            // ---- straight through, while the person stays in the window
            UpdateInstall.ResetForTest();
            UpdateInstall.FolderForTest = copy;
            UpdateInstall.RunningForTest = new Version(0, 1);
            UpdateInstall.AddressForTest = server.Address + "/api/update";
            UpdateInstall.StartForTest = (string file, out Process process) => { process = null; started = file; return UpdateDownload.Started.Yes; };
            started = null;
            Click("Download and install");
            bool through = await Until(() => UpdateInstall.Now == UpdateInstall.Stage.Installing, 10000);
            note(through && started != null, "Download and install while in the window: the installer starts as soon as it has passed the checks");

            // ---- a copy began while it downloaded: SpaceTide does not close under it, the installer starts when it has ended
            UpdateInstall.ResetForTest();
            UpdateInstall.FolderForTest = copy;
            UpdateInstall.RunningForTest = new Version(0, 1);
            UpdateInstall.AddressForTest = server.Address + "/api/update";
            UpdateInstall.StartForTest = (string file, out Process process) => { process = null; started = file; return UpdateDownload.Started.Yes; };
            started = null;
            var slot = ScheduleWork("copy", "Copying (update check test)", resource: WorkResource.FileChanges);
            await slot.Ready;
            Click("Download and install");
            ready = await Until(() => UpdateInstall.Now == UpdateInstall.Stage.Ready, 10000);
            Card();
            note(ready && started == null && !_updateGo.IsEnabled && _updateText.Text.StartsWith("Installs when the running tasks have finished."),
                $"ready while files are copied: Install now is off, \"{_updateText.Text}\"");
            Picture("waits");
            await Task.Delay(2500);
            note(started == null, "still not started 2.5 s later while the copy runs");
            slot.Dispose();
            note(await Until(() => started != null, 4000) && UpdateInstall.Now == UpdateInstall.Stage.Installing, "the copy ended: the installer starts");

            // ---- what never starts: a refusal, another SHA-256, another version, a file not signed
            async Task<string> Fails(Func<Cli.DownloadServer.Reply> reply)
            {
                UpdateInstall.ResetForTest();
                UpdateInstall.FolderForTest = copy;
                UpdateInstall.RunningForTest = new Version(0, 1);
                UpdateInstall.AddressForTest = server.Address + "/api/update";
                UpdateInstall.StartForTest = (string file, out Process process) => { process = null; started = file; return UpdateDownload.Started.Yes; };
                started = null;
                server.Answer = reply;
                Click("Download and install");
                await Until(() => UpdateInstall.Now == UpdateInstall.Stage.Failed || UpdateInstall.Now == UpdateInstall.Stage.Installing, 10000);
                return UpdateInstall.Now == UpdateInstall.Stage.Failed && started == null ? UpdateInstall.Problem : "started";
            }
            string refused = await Fails(() => new Cli.DownloadServer.Reply { Status = 403, Body = System.Text.Encoding.ASCII.GetBytes("No.") });
            note(refused == "refused" && Buttons() == "Not now, Open download page" && _updateText.Text.Contains("download page"),
                $"the website does not take the key (a refund): \"{_updateText.Text}\" ({Buttons()})");
            Picture("failed");
            string broken = await Fails(() => new Cli.DownloadServer.Reply { Status = 500, Body = System.Text.Encoding.ASCII.GetBytes("No.") });
            note(broken == "failed" && Buttons() == "Not now, Try again, Open download page", $"the download breaks off: \"{_updateText.Text}\" ({Buttons()})");
            Picture("try-again");
            string otherSum = await Fails(() => new Cli.DownloadServer.Reply { Body = signed, Headers = $"X-SpaceTide-SHA256: {new string('0', 64)}\r\n" });
            string otherVersion = await Fails(() => new Cli.DownloadServer.Reply { Body = signed, Headers = "X-SpaceTide-Version: 99.0.0\r\n" });
            string noVersion = await Fails(() => new Cli.DownloadServer.Reply { Body = signed, Headers = $"X-SpaceTide-SHA256: {sha}\r\n" });
            string noSum = await Fails(() => new Cli.DownloadServer.Reply { Body = signed, Headers = $"X-SpaceTide-Version: {version}\r\n" });
            note(noVersion == "version" && noSum == "SHA-256", "a licensed download must have both the version and the hash");
            byte[] changed = (byte[])signed.Clone();
            changed[changed.Length / 2] ^= 0xFF;
            string notSigned = await Fails(() => new Cli.DownloadServer.Reply { Body = changed });
            note(otherSum == "SHA-256" && otherVersion == "version" && notSigned == "signature",
                $"never started: another SHA-256 than named ({otherSum}), another version than named ({otherVersion}), a signed file changed on the way ({notSigned})");
            UpdateNotice.DeliverForTest(at(4, 0));
            await idle();
            string differentOffer = await Fails(() => new Cli.DownloadServer.Reply
            {
                Body = signed, Headers = $"X-SpaceTide-Version: {version}\r\nX-SpaceTide-SHA256: {sha}\r\n",
            });
            note(differentOffer == "version", "never installs a different version from the one offered, even if the file and headers agree");
            note(!Directory.EnumerateFileSystemEntries(Path.Combine(Path.GetTempPath(), "SpaceTide update")).Any(), "a file that failed its checks is removed");
            UpdateInstall.ResetForTest();
            HideUpdate();
        }

        /// <summary>The title bar with the card under the chip, where the popup opens (left edges level, kept in the window).</summary>
        void SaveUpdateCardPicture(string file)
        {
            var root = RootBorder;
            var frame = (FrameworkElement)_updateCard.Child;
            var dpi = VisualTreeHelper.GetDpi(root);
            var under = _updateChip.TransformToAncestor(root).Transform(new Point(0, _updateChip.ActualHeight));
            double x = Math.Max(0, Math.Min(under.X, root.ActualWidth - frame.ActualWidth));
            double left = Math.Max(0, x - 160), w = root.ActualWidth - left, h = Math.Min(root.ActualHeight, under.Y + frame.ActualHeight + 24);
            var picture = new DrawingVisual();
            using (var dc = picture.RenderOpen())
            {
                dc.DrawRectangle(new VisualBrush(root)
                {
                    Viewbox = new Rect(left, 0, w, h), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top
                }, null, new Rect(0, 0, w, h));
                // the card's own area, as its popup shows it: whatever reaches past its edges does not move it
                dc.DrawRectangle(new VisualBrush(frame)
                {
                    Viewbox = new Rect(0, 0, frame.ActualWidth, frame.ActualHeight), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top
                }, null, new Rect(x - left, under.Y, frame.ActualWidth, frame.ActualHeight));
            }
            SavePicture(picture, w, h, dpi.DpiScaleX, dpi.DpiScaleY, file);
        }
    }
}
#endif
