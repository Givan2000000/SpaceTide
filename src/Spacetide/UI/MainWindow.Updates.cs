using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The main window: a newer version, offered in the title bar.
    public partial class MainWindow
    {
        Button _updateChip, _updateSkip, _updateLater, _updateCancel, _updatePage, _updateGo, _updatePrimary;
        TextBlock _updateChipText, _updateTitle, _updateText;
        ProgressBar _updateMeter;
        CheckBox _updateNever;
        MenuPopup _updateCard;
        Border _updateFrame;
        DispatcherTimer _updateWait;
        bool _watchingUpdates;

        /// <summary>Once the window is up: a newer version found now or later is offered here.</summary>
        void WatchForUpdates()
        {
            if (_watchingUpdates) return;
            _watchingUpdates = true;
            UpdateNotice.Changed += OfferUpdate;
            UpdateNotice.Changed += UpdatesKnown;
            UpdateInstall.Changed += InstallChanged;
            // once the activation is done, when Windows has the window in front
            Activated += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(OfferUpdate));
            Deactivated += (s, e) => LeaveUpdate();
            IsVisibleChanged += (s, e) => { if (!IsVisible) LeaveUpdate(); };
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) LeaveUpdate(); };
            Closed += (s, e) =>
            {
                LeaveUpdate();
                UpdateNotice.Changed -= OfferUpdate;
                UpdateNotice.Changed -= UpdatesKnown;
                UpdateInstall.Changed -= InstallChanged;
            };
            OfferUpdate();
        }

        /// <summary>
        /// Shows the title bar's note of a newer version, or takes it away.  It appears only while the person is in this
        /// window - shown, not minimized, the window Windows has in front - and nothing is being worked on in the footer
        /// (copying, moving, deleting, renaming), asked in a dialog or chosen in a menu.  A version found while they are elsewhere waits
        /// until they come back to the window.  Nothing else ever tells of it: no toast, no notification by the clock,
        /// no window of its own, no sound.  It goes in the title bar, left of what is there, so nothing moves under the pointer.
        /// </summary>
        void OfferUpdate()
        {
            var offer = UpdateNotice.Offer;
            if (offer == null) { HideUpdate(); return; }
            if (!InWindow()) { LeaveUpdate(); return; }   // Activated offers it
            if (_updateChip?.Visibility == Visibility.Visible)
            {
                if (_updateChip.Tag == offer) return;
                HideUpdate();   // never leave the previous release's card over a new offer
            }
            if (WorkRunning() || Mouse.Captured != null || PopupOpen())   // (captured: something is dragged)
            {
                LookAgain();   // while the person stays in the window; once they leave, Activated offers it
                return;
            }
            ShowUpdate(offer);
        }

        /// <summary>A Settings page made before this copy's signature was read gets its Updates card.</summary>
        void UpdatesKnown()
        {
            if (_views.TryGetValue("settings", out var view) && view is SettingsView settings) settings.UpdatesKnown();
        }

        bool InWindow() => IsVisible && WindowState != WindowState.Minimized && (IsActive && UpdateNotice.InFront(new WindowInteropHelper(this).Handle)
#if TESTS
            || _updateActiveForTest
#endif
            );

        /// <summary>SpaceTide is working on something or asks about it: no time to offer a new version, and none to close for it.</summary>
        bool WorkRunning() => Works || BusyOverlay.IsVisible || OwnedWindows.Count > 0 || ComponentDispatcher.IsThreadModal;

        /// <summary>A menu, a list that dropped down or a tip lies over the window.</summary>
        static bool PopupOpen() => PresentationSource.CurrentSources.OfType<HwndSource>().Any(s => s.RootVisual is FrameworkElement { IsVisible: true } root && root is not Window);

        /// <summary>In a moment: whether a version can be offered now, and whether one that is ready can be installed.</summary>
        void LookAgain()
        {
            if (_updateWait == null)
            {
                _updateWait = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(2) };
                _updateWait.Tick += (s, e) =>
                {
                    _updateWait.Stop();
                    OfferUpdate();
                    InstallChanged();
                };
            }
            _updateWait.Start();
        }

        static string Available(UpdateCheck.Release offer) =>
            UpdateInstall.Now == UpdateInstall.Stage.Ready && UpdateInstall.For == offer
                ? string.Format(Words.Get("{0} is ready to install"), Branding.AppName + " " + offer.Number)
                : string.Format(Words.Get("{0} is available"), Branding.AppName + " " + offer.Number);

        /// <summary>
        /// The download moved on: the card and the title bar show where it is.  An installer that is ready starts by itself if the person
        /// chose Download and install and is still in the window - once nothing is being worked on, as it closes SpaceTide.  Otherwise it
        /// waits for Install now.
        /// </summary>
        void InstallChanged()
        {
            if (_updateChip?.Visibility != Visibility.Visible) return;
            if (!InWindow()) { LeaveUpdate(); return; }
            if (_updateChip.Tag != UpdateNotice.Offer) { OfferUpdate(); return; }
            NameUpdate();
            if (_updateCard?.IsOpen == true) FillUpdateCard();
            if (!UpdateInstall.Waits || UpdateInstall.For != _updateChip.Tag) return;
            bool chosen = UpdateInstall.StartWhenReady;
            if (!WorkRunning() && chosen) UpdateInstall.Install(Dispatcher);
            else if (chosen || _updateCard?.IsOpen == true) LookAgain();
        }

        /// <summary>The words in the title bar: short, with how far a download is; what they stand for is in the tip.</summary>
        void NameUpdate()
        {
            var offer = (UpdateCheck.Release)_updateChip.Tag;
            bool downloading = UpdateInstall.For == offer && UpdateInstall.Now == UpdateInstall.Stage.Downloading && UpdateInstall.Whole > 0;
            _updateChipText.Text = Words.Get("Update") + (downloading ? " " + Format.Done((double)UpdateInstall.Received / UpdateInstall.Whole) : "");
            string what = Available(offer);
            _updateChip.ToolTip = what;
            AutomationProperties.SetName(_updateChip, what);
        }

        void ShowUpdate(UpdateCheck.Release offer)
        {
            if (_updateChip == null)
            {
                _updateChipText = new TextBlock { Style = V.StyleOf("OwnInk"), Margin = V.Space(left: 7), VerticalAlignment = VerticalAlignment.Center };
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                var sign = V.Icon("IcDownload", 13, V.Res("Text"));
                sign.Margin = V.Space(top: 1, bottom: -1);   // (the middle of the letters)
                content.Children.Add(sign);
                content.Children.Add(_updateChipText);
                _updateChip = new Button { Style = V.StyleOf("Chip"), Content = content, VerticalAlignment = VerticalAlignment.Center };
                sign.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = _updateChip });
                _updateChip.Click += (s, e) => OpenUpdateCard();
                // before Settings: what is to its right stays where it was
                System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(_updateChip, true);
                OwnTabs.Children.Insert(0, _updateChip);
            }
            _updateChip.Tag = offer;
            NameUpdate();
            _updateChip.Visibility = Visibility.Visible;
        }

        // Leaving during a download also withdraws the instruction to run it automatically.
        // Returning can show the chip again. Only Install now can start that download then.
        void LeaveUpdate()
        {
            if (_updateChip?.Visibility == Visibility.Visible) UpdateInstall.Hold();
            HideUpdate();
        }

        void HideUpdate()
        {
            _updateWait?.Stop();
            if (_updateCard != null) _updateCard.IsOpen = false;
            if (_updateChip != null) _updateChip.Visibility = Visibility.Collapsed;
        }

        void OpenUpdateCard()
        {
            if (!InWindow() || _updateChip?.Visibility != Visibility.Visible || _updateChip.Tag != UpdateNotice.Offer ||
                ButtonMenu.JustClosed(_updateChip) || !FillUpdateCard()) return;
            _updateCard.IsOpen = true;
            InstallChanged();
        }

        bool FillUpdateCard()
        {
            if (_updateChip?.Tag is not UpdateCheck.Release offer) return false;
            _updateCard ??= NewUpdateCard();
            _updateTitle.Text = Available(offer);
            string running = UpdateNotice.Running.ToString(3);
            // a download of an older offer is not this one's
            var stage = UpdateInstall.For == offer ? UpdateInstall.Now : UpdateInstall.Stage.None;
            // installing closes SpaceTide: never while it works on something
            bool works = WorkRunning();
            string closes = string.Format(Words.Get("{0} closes, is replaced and opens again. Your settings and saved scans stay."), Branding.AppName);
            Button primary;
            switch (stage)
            {
                case UpdateInstall.Stage.Downloading:
                    long got = UpdateInstall.Received, whole = UpdateInstall.Whole;
                    _updateText.Text = whole > 0
                        ? string.Format(Words.Get("Downloading: {0} of {1}"), Format.Bytes(got), Format.Bytes(whole))
                        : string.Format(Words.Get("Downloading: {0}"), Format.Bytes(got));
                    _updateMeter.IsIndeterminate = whole <= 0;
                    _updateMeter.Value = whole > 0 ? Math.Min(1, (double)got / whole) : 0;
                    primary = _updateCancel;
                    break;
                case UpdateInstall.Stage.Ready:
                    _updateText.Text = (!works ? "" : Words.Get(UpdateInstall.StartWhenReady ? "Installs when the running tasks have finished." : "Can be installed when the running tasks have finished.") + " ") + closes;
                    _updateGo.Content = Words.Get("Install now");
                    primary = _updateGo;
                    break;
                case UpdateInstall.Stage.Installing:
                    _updateText.Text = Words.Get("Windows asks whether the installer may change this PC.") + " " + closes;
                    primary = null;
                    break;
                case UpdateInstall.Stage.Failed:
                    // (a connection that broke is worth another try; an installer that was refused or is not the right one is not)
                    bool again = UpdateInstall.Problem == "failed";
                    _updateText.Text = Words.Get(again ? "The download stopped before it was complete. Check the internet connection and try again, or get the new version from the download page."
                        : "The download did not work. Get the new version from the download page instead.");
                    _updateGo.Content = Words.Get("Try again");
                    primary = again ? _updateGo : _updatePage;
                    break;
                case UpdateInstall.Stage.NotInstalled:
                    _updateText.Text = Words.Get("The new version was not installed. Install now tries again.");
                    _updateGo.Content = Words.Get("Install now");
                    primary = _updateGo;
                    break;
                default:
                    bool possible = UpdateInstall.Possible;
                    _updateText.Text = string.Format(Words.Get(possible ? "You have version {0}. The new one takes its place. Your settings and saved scans stay."
                        : "You have version {0}. Open the download page to get the new one."), running);
                    _updateGo.Content = Words.Get("Download and install");
                    primary = possible ? _updateGo : _updatePage;
                    break;
            }
            _updateMeter.Visibility = stage == UpdateInstall.Stage.Downloading ? Visibility.Visible : Visibility.Collapsed;
            // Skip and Not now while nothing is fetched or started; the download page also beside another try
            bool offering = stage == UpdateInstall.Stage.None, failed = stage == UpdateInstall.Stage.Failed;
            _updateNever.Visibility = offering && Settings.Current.CheckForUpdates ? Visibility.Visible : Visibility.Collapsed;
            Show(_updateSkip, offering);
            Show(_updateLater, offering || failed || stage == UpdateInstall.Stage.Ready);
            Show(_updateCancel, stage == UpdateInstall.Stage.Downloading);
            Show(_updatePage, primary == _updatePage || failed || stage == UpdateInstall.Stage.NotInstalled);
            Show(_updateGo, primary == _updateGo);
            _updatePage.Style = V.StyleOf(primary == _updatePage ? "Primary" : "Quiet");
            _updateGo.IsEnabled = !works || UpdateInstall.For != offer || failed;
            _updatePrimary = primary;
            _updateFrame.MinWidth = Math.Max(442, _updateFrame.ActualWidth);   // (it grows with its words, and does not shrink under the pointer)
            return true;

            static void Show(Button b, bool on) => b.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        MenuPopup NewUpdateCard()
        {
            _updateTitle = new TextBlock { FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            // the card is as wide as its buttons need on one line, and as its text up to here
            _updateText = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left, LineHeight = 20, Margin = V.Space(top: 8) };
            _updateText.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            _updateMeter = new ProgressBar { Maximum = 1, Margin = V.Space(top: 12), Visibility = Visibility.Collapsed };
            var words = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            words.Children.Add(_updateTitle);
            words.Children.Add(_updateText);
            words.Children.Add(_updateMeter);

            _updateNever = new CheckBox
            {
                Content = Words.Get("Don’t show again"), ToolTip = Words.Get("You can still check for updates in Settings."),
                Margin = V.Space(top: 14), HorizontalAlignment = HorizontalAlignment.Left,
            };
            _updateNever.Checked += (s, e) =>
            {
                UpdateNotice.Choose(false);
                _updateNever.IsChecked = false;
            };
            words.Children.Add(_updateNever);

            UpdateCheck.Release Offer() => InWindow() && _updateChip?.Visibility == Visibility.Visible && _updateChip.Tag == UpdateNotice.Offer
                ? UpdateNotice.Offer : null;
            _updateSkip = V.Button(Words.Get("Skip this version"), (s, e) => UpdateNotice.Skip(), "Quiet");
            _updateLater = V.Button(Words.Get("Not now"), (s, e) => UpdateNotice.NotNow(), "Quiet");
            _updateCancel = V.Button(Words.Get("Cancel"), (s, e) => UpdateInstall.Cancel(), "Quiet");
            _updatePage = V.Button(Words.Get("Open download page"), (s, e) =>
            {
                if (Offer() is UpdateCheck.Release offer) ShellOps.OpenWithShell(offer.Page);
                _updateCard.IsOpen = false;
            }, "Primary");
            // Download and install, then Install now
            _updateGo = V.Button(null, (s, e) =>
            {
                if (Offer() is not UpdateCheck.Release offer) return;
                if (UpdateInstall.For == offer && UpdateInstall.Waits)
                {
                    if (WorkRunning()) FillUpdateCard();
                    else UpdateInstall.Install(Dispatcher);
                }
                else UpdateInstall.Begin(offer, Dispatcher, startWhenReady: true);
            }, "Primary");
            _updateSkip.Margin = _updateLater.Margin = V.Space(right: 8);
            _updateCancel.Margin = _updateGo.Margin = _updatePage.Margin = V.Space(left: 8);
            var actions = new DockPanel { Margin = new Thickness(12, 12, 12, 12), LastChildFill = false };
            foreach (var (button, side) in new[] { (_updateSkip, Dock.Left), (_updateLater, Dock.Left), (_updateGo, Dock.Right), (_updateCancel, Dock.Right), (_updatePage, Dock.Right) })
            {
                DockPanel.SetDock(button, side);
                actions.Children.Add(button);
            }
            var strip = new Border { Child = actions };
            strip.SetResourceReference(Border.BackgroundProperty, "BarBg");
            if (TryFindResource("Radius10") is CornerRadius round) strip.CornerRadius = new CornerRadius(0, 0, Math.Max(0, round.BottomRight - 1), Math.Max(0, round.BottomLeft - 1));
            var body = new StackPanel();
            body.Children.Add(words);
            body.Children.Add(strip);
            _updateFrame = new Plate { Style = V.StyleOf("PopCard"), Padding = default, Child = body };
            System.Windows.Media.RenderOptions.SetClearTypeHint(_updateFrame, System.Windows.Media.ClearTypeHint.Enabled);
            var popup = new MenuPopup
            {
                PlacementTarget = _updateChip,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = MenuPopup.Floating(_updateFrame),
            };
            // beside its button: it takes the window's fonts and colours
            OwnTabs.Children.Insert(OwnTabs.Children.IndexOf(_updateChip) + 1, popup);
            popup.Opened += (s, e) =>
            {
                if (Offer() != null) _updatePrimary?.Focus();
                else LeaveUpdate();
            };
            popup.Child.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                popup.IsOpen = false;
                e.Handled = true;
            };
            return popup;
        }
    }
}
