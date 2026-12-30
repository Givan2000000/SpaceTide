using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        Button _updateChip, _updateSkip, _updateLater, _updateCancel, _updatePage, _updateGo, _updateOk, _updatePrimary;
        TextBlock _updateChipText, _updateTitle, _updateText;
        ProgressBar _updateMeter;
        CheckBox _updateNever;
        MenuPopup _updateCard;
        Border _updateFrame;
        Grid _updateActions;
        DispatcherTimer _updateWait;
        bool _watchingUpdates;
        int _usedAt;   // the last click, turn of the wheel or key in this window (Environment.TickCount)
        UpdateCheck.Release _updateSeen;   // its card was closed by the person: from then on only the title bar has it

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
            Deactivated += (s, e) =>
            {
#if TESTS
                // The offscreen update check controls foreground changes itself, including leaving during a download.
                if (_updateActiveForTest == true) return;
#endif
                LeaveUpdate();
            };
            IsVisibleChanged += (s, e) => { if (!IsVisible) LeaveUpdate(); };
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) LeaveUpdate(); };
            PreviewMouseDown += (s, e) =>
            {
                _usedAt = Environment.TickCount;
                // A card that opened by itself leaves the mouse to the page: a press beside it is noticed here.
                if (_updateCard?.IsOpen != true || !_updateCard.StaysOpen || _updateFrame.IsMouseOver) return;
                _updateCard.IsOpen = false;
                ButtonMenu.ClosedBy(e, _updateChip);
            };
            PreviewMouseUp += (s, e) => _usedAt = Environment.TickCount;
            PreviewMouseWheel += (s, e) => _usedAt = Environment.TickCount;
            PreviewKeyDown += (s, e) => _usedAt = Environment.TickCount;
            LocationChanged += (s, e) => { if (_updateCard != null) _updateCard.IsOpen = false; };   // (it does not move with the window)
            SizeChanged += (s, e) => { if (_updateCard != null) _updateCard.IsOpen = false; };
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
        /// Shows the title bar's note of a newer version with its card open below it, or takes them away.  They appear only while the
        /// person is in this window - shown, not minimized, the window Windows has in front - and nothing is being worked on in the footer
        /// (copying, moving, deleting, renaming), asked in a dialog or chosen in a menu.  A version found while they are elsewhere waits
        /// until they come back to the window.  A card they closed does not open by itself again; one that was open when they left does.
        /// Nothing else ever tells of it: no toast, no notification by the clock,
        /// no window of its own, no sound.  It goes in the title bar, left of what is there, so nothing moves under the pointer.
        /// </summary>
        void OfferUpdate()
        {
            var offer = UpdateNotice.Offer;
            if (offer == null) { HideUpdate(); return; }
            if (!InWindow()) { LeaveUpdate(); return; }   // Activated offers it
            if (_updateChip?.Visibility == Visibility.Visible)
            {
                if (_updateChip.Tag == offer) { OpenInPause(offer); return; }
                HideUpdate();   // never leave the previous release's card over a new offer
            }
            if (InTheWay())
            {
                LookAgain();   // while the person stays in the window; once they leave, Activated offers it
                return;
            }
            ShowUpdate(offer);
            OpenInPause(offer);
        }

        /// <summary>
        /// The card opens by itself until the person has closed it once: as soon as they have not clicked, turned the wheel or typed for a
        /// second, so that it never opens under a click that is on its way, such as the one that brought the window to the front.
        /// </summary>
        void OpenInPause(UpdateCheck.Release offer)
        {
            if (_updateSeen == offer || _updateCard?.IsOpen == true || _scanCard != null) return;   // (one card at a time)
            if (InTheWay() || Mouse.LeftButton == MouseButtonState.Pressed || unchecked(Environment.TickCount - _usedAt) < 1000) LookAgain(500);
            else OpenUpdateCard(byItself: true);
        }

        bool InTheWay() => WorkRunning() || Mouse.Captured != null || PopupOpen();   // (captured: something is dragged)

        /// <summary>A Settings page made before this copy's signature was read gets its Updates card.</summary>
        void UpdatesKnown()
        {
            if (_views.TryGetValue("settings", out var view) && view is SettingsView settings) settings.UpdatesKnown();
        }

        bool InWindow() => IsVisible && WindowState != WindowState.Minimized && (
#if TESTS
            _updateActiveForTest ??
#endif
            (IsActive && UpdateNotice.InFront(new WindowInteropHelper(this).Handle)));

        /// <summary>SpaceTide is working on something or asks about it: no time to offer a new version, and none to close for it.</summary>
        bool WorkRunning() => Works || BusyOverlay.IsVisible || OwnedWindows.Count > 0 || ComponentDispatcher.IsThreadModal;

        /// <summary>One more window of SpaceTide can be working as well, and installing closes that one too.</summary>
        bool WorkAnywhere() => WorkRunning() || SingleInstance.MoreWorks;

        /// <summary>A menu, a list that dropped down or a tip lies over the window.  (The card of a version before this one is on its way out.)</summary>
        /// <param name="tips">Tips too: one is there for as long as the pointer rests on what it is about.</param>
        bool PopupOpen(bool tips = true) => PresentationSource.CurrentSources.OfType<HwndSource>().Any(s => s.RootVisual is FrameworkElement { IsVisible: true } root && root is not Window &&
            (tips || (root.Parent as Popup)?.Child is not System.Windows.Controls.ToolTip) && (_updateFrame == null || !root.IsAncestorOf(_updateFrame)));

        /// <summary>In a moment: whether a version can be offered now, and whether one that is ready can be installed.</summary>
        void LookAgain(int ms = 2000)
        {
            if (_updateWait == null)
            {
                _updateWait = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
                _updateWait.Tick += (s, e) =>
                {
                    _updateWait.Stop();
                    OfferUpdate();
                    InstallChanged();
                };
            }
            _updateWait.Interval = TimeSpan.FromMilliseconds(ms);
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
            if (chosen && !WorkAnywhere()) UpdateInstall.Install(Dispatcher);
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
            _updateChip.UpdateLayout();   // (its card stands below it)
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

        /// <param name="byItself">Nobody asked for it: the mouse and the keys stay with the page.</param>
        void OpenUpdateCard(bool byItself = false)
        {
            if (!InWindow() || _updateChip?.Visibility != Visibility.Visible || _updateChip.Tag != UpdateNotice.Offer ||
                ButtonMenu.JustClosed(_updateChip) || !FillUpdateCard()) return;
            _updateCard.StaysOpen = byItself;
            if (_updateCard.IsOpen) _updatePrimary?.Focus();   // (Enter on the button, of a card that opened by itself)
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
            bool works = WorkAnywhere();
            string closes = string.Format(Words.Get("{0} closes, is updated and reopens. Your settings and saved scans are kept."), Branding.AppName);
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
                case UpdateInstall.Stage.Failed when UpdateInstall.Problem == "revoked":
                    _updateText.Text = Words.Get("Update access for this purchase has been revoked. You can keep using this version.") + "\n" +
                        string.Format(Words.Get("If you think this is a mistake, email {0}."), "support@spacetide.app");
                    primary = _updateOk;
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
                    _updateText.Text = string.Format(Words.Get(possible ? "You have version {0}. The update replaces it. Your settings and saved scans are kept."
                        : "You have version {0}. Open the download page to get the new one."), running);
                    _updateGo.Content = Words.Get("Download and install");
                    primary = possible ? _updateGo : _updatePage;
                    break;
            }
            _updateMeter.Visibility = stage == UpdateInstall.Stage.Downloading ? Visibility.Visible : Visibility.Collapsed;
            // Skip and Not now while nothing is fetched or started; the download page also beside another try
            bool offering = stage == UpdateInstall.Stage.None, failed = stage == UpdateInstall.Stage.Failed && primary != _updateOk;
            _updateNever.Visibility = offering && Settings.Current.CheckForUpdates ? Visibility.Visible : Visibility.Collapsed;
            int index = 0;
            Show(_updateSkip, 0, offering);
            Show(_updateLater, 1, offering || failed || stage == UpdateInstall.Stage.Ready);
            Show(_updateGo, 4, primary == _updateGo);
            Show(_updateCancel, 4, primary == _updateCancel);
            Show(_updateOk, 4, primary == _updateOk);
            Show(_updatePage, 3, primary == _updatePage || failed || stage == UpdateInstall.Stage.NotInstalled);
            _updatePage.Style = V.StyleOf(primary == _updatePage ? "Primary" : "Quiet");
            _updateGo.IsEnabled = !works || UpdateInstall.For != offer || failed;
            _updatePrimary = primary;
            _updateFrame.MinWidth = Math.Max(442, _updateFrame.ActualWidth);   // (it grows with its words, and does not shrink under the pointer)
            return true;

            // Keep only the current actions in the popup. An old button must not paint over its replacement.
            void Show(Button button, int column, bool on)
            {
                if (!on)
                {
                    if (button.Parent != null) _updateActions.Children.Remove(button);
                    return;
                }
                if (button.Parent == null)
                {
                    Grid.SetColumn(button, column);
                    _updateActions.Children.Insert(index, button);
                }
                index++;
            }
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
            _updateOk = V.Button(Words.Get("OK"), (s, e) => UpdateNotice.AcknowledgeRevocation(), "Primary");
            _updateLater = V.Button(Words.Get("Not now"), (s, e) => UpdateNotice.NotNow(), "Quiet");
            _updateCancel = V.Button(Words.Get("Cancel"), (s, e) => UpdateInstall.Cancel(), "Quiet");
            _updatePage = V.Button(Words.Get("Open download page"), (s, e) =>
            {
                if (Offer() is UpdateCheck.Release offer)
                {
                    _updateSeen = offer;
                    ShellOps.OpenWithShell(offer.Page);
                }
                _updateCard.IsOpen = false;
            }, "Primary");
            // Download and install, then Install now
            _updateGo = V.Button(null, (s, e) =>
            {
                if (Offer() is not UpdateCheck.Release offer) return;
                if (UpdateInstall.For == offer && UpdateInstall.Waits)
                {
                    if (WorkAnywhere()) FillUpdateCard();
                    else UpdateInstall.Install(Dispatcher);
                }
                else UpdateInstall.Begin(offer, Dispatcher, startWhenReady: true);
            }, "Primary");
            _updateSkip.Margin = _updateLater.Margin = V.Space(right: 8);
            _updateCancel.Margin = _updateGo.Margin = _updatePage.Margin = V.Space(left: 8);
            _updateActions = new Grid
            {
                Margin = new Thickness(12),
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto }, // Skip this version
                    new ColumnDefinition { Width = GridLength.Auto }, // Not now
                    new ColumnDefinition(),
                    new ColumnDefinition { Width = GridLength.Auto }, // Open download page
                    new ColumnDefinition { Width = GridLength.Auto }, // the current action
                }
            };
            var strip = new Border { Child = _updateActions };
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
                if (Offer() == null) LeaveUpdate();
                else if (!popup.StaysOpen) _updatePrimary?.Focus();
            };
            // Closed with the window still in front and the version still offered: by the person. (Going to another program closes it
            // too, and Windows may tell of that only afterwards.)
            popup.Closed += (s, e) =>
            {
                var closed = (UpdateCheck.Release)_updateChip.Tag;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    if (!popup.IsOpen && Offer() == closed) _updateSeen = closed;
                }));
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
