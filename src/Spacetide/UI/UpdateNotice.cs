using System;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>
    /// When SpaceTide asks the website whether there is a newer version, and what it found.  It asks once after it
    /// starts, when the window or the tray icon is up and the app has nothing left to do, and again once a day while
    /// it keeps running with its window minimized or in the system tray.  Without an internet connection, as Windows
    /// tells it, it asks nothing and looks again within the hour.  Only a copy signed by its publisher asks
    /// (<see cref="UpdateCheck.Publisher"/>): a copy someone builds from the source is unsigned and never asks.
    /// Failures say nothing.
    ///
    /// Nothing is shown from here.  The main window offers what was found, and only while the person is in it
    /// (MainWindow.Updates.cs).
    /// </summary>
    internal static class UpdateNotice
    {
        /// <summary>Whether this copy may ask; null until its signature has been read, at start.</summary>
        internal static bool? Official { get; private set; }

        /// <summary>The version found and its page, or null.</summary>
        static UpdateCheck.Release _found;
        /// <summary>The version "Not now" put away until SpaceTide starts again.</summary>
        static Version _notNow;
        static DateTime _lastAsked;
        internal enum Status { None, Checking, Offline, Failed, Current, Available }
        internal static Status Last { get; private set; }
        internal static string Latest => _found?.Number;
        // Check now can show a previously skipped version, without changing either saved preference.
        static bool _manualCheck, _revoked;
        static UpdateCheck.Release _requested;
        static DispatcherTimer _timer;

        /// <summary>Something to offer, or nothing any more: raised on the window's thread.</summary>
        internal static event Action Changed;

        static readonly Version ThisVersion = typeof(UpdateNotice).Assembly.GetName().Version;
        internal static Version Running =>
#if TESTS
            UpdateInstall.RunningForTest != null ? UpdateCheck.Normal(UpdateInstall.RunningForTest) :
#endif
            ThisVersion;

        /// <summary>After start, with the window shown or the app started into the tray.</summary>
        internal static void Start(Dispatcher dispatcher)
        {
            if (Settings.Disabled || _timer != null) return;
            // first idle: the window and its saved scan are on screen; then the signature is read on a thread of its
            // own, and the question waits a few seconds more, out of the way of the start's own work
            dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                OffThread(UpdateCheck.SignedProgram, signed =>
                {
                    Official = signed;
                    if (!signed || _timer != null) return;
                    Changed?.Invoke();   // Settings shows its check box from now on
                    _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
                    _timer.Tick += (s, e) =>
                    {
                        _timer.Interval = TimeSpan.FromHours(1);
                        if (_lastAsked == default || DateTime.UtcNow - _lastAsked >= TimeSpan.FromDays(1) && Away()) Ask();
                    };
                    _timer.Start();
                });
            }));
        }

        /// <summary>No window of SpaceTide is open and in use: it is in the tray, or minimized.</summary>
        static bool Away()
        {
            foreach (Window w in Application.Current.Windows)
                if (w is MainWindow && w.IsVisible && w.WindowState != WindowState.Minimized) return false;
            return true;
        }

        internal static void CheckNow() => Ask(manual: true);

        internal static void AccessChanged(UpdateCheck.Release offer, bool revoked)
        {
            // Keep the result of the download the person chose on screen until they acknowledge it.
            if (revoked && Offer == offer) _requested = offer;
            _revoked = revoked;
            if (revoked && Last == Status.Available) Last = Status.None;
            if (revoked) Changed?.Invoke();
        }

        internal static void AcknowledgeRevocation()
        {
            Dismiss();
            _found = null;
            if (Last != Status.Checking) Last = Status.None;
            Changed?.Invoke();
        }

        static void Ask(bool manual = false)
        {
            if (Last == Status.Checking || Official != true || !manual && !Settings.Current.CheckForUpdates) return;
            if (!manual)
            {
                // Setup may have validated this key since the last check, or installed a different one.
                _revoked = UpdateInstall.AccessRevoked;
                if (_revoked) return;
            }
            Last = Status.Checking;
            _manualCheck = manual;
            Changed?.Invoke();
            string app = Branding.AppName;
            var running = Running;
            OffThread(() =>
            {
#if TESTS
                if (AddressForTest != null)
                    return Tuple.Create(AddressForTest != "", AddressForTest == "" ? null : UpdateCheck.Ask(app, AddressForTest));
#endif
                if (!UpdateCheck.Online()) return Tuple.Create(false, (UpdateCheck.Release)null);
                var newest = UpdateCheck.Ask(app);
                // nothing newer: an installer Download and install fetched earlier has done its work
                if (newest != null && !UpdateCheck.Offers(newest, running, null)) UpdateDownload.Forget();
                return Tuple.Create(true, newest);
            }, result =>
            {
                var found = result?.Item2;
                if (result?.Item1 == true) _lastAsked = DateTime.UtcNow;
                if (_revoked && !_manualCheck) Last = Status.None;
                else if (found == null) Last = result?.Item1 == false ? Status.Offline : Status.Failed;
                else
                {
                    // A second check of the same release keeps its download, progress and held installer.
                    // After revocation, a manual retry or restored access needs a fresh action even for the same version.
                    if (_found?.Version != found.Version || _found.Page != found.Page ||
                        UpdateInstall.For == _found && UpdateInstall.Problem == "revoked")
                    {
                        UpdateInstall.Hold();
                        _found = found;
                    }
                    Last = UpdateCheck.Offers(_found, running, null) ? Status.Available : Status.Current;
                    if (_manualCheck) _requested = _found;
                }
                _manualCheck = false;
                Changed?.Invoke();
            });
        }

        /// <summary>The newer version to offer now, or null: none found, put away, skipped, or reminders off.</summary>
        internal static UpdateCheck.Release Offer
        {
            get
            {
                var found = _found;
                if (found == null || Official != true) return null;
                if (_requested == found) return UpdateCheck.Offers(found, Running, null) ? found : null;
                if (_revoked || !Settings.Current.CheckForUpdates || !UpdateCheck.Offers(found, Running, Settings.Current.UpdateSkip)) return null;
                return _notNow != null && found.Version <= _notNow ? null : found;
            }
        }

        /// <summary>"Not now": until SpaceTide starts again (a newer version found meanwhile is offered).</summary>
        internal static void NotNow()
        {
            _notNow = _found?.Version;
            Dismiss();
            Changed?.Invoke();
        }

        /// <summary>"Skip this version": never offered again; a later one is.</summary>
        internal static void Skip()
        {
            if (_found == null) return;
            Dismiss();
            Settings.Current.UpdateSkip = _found.Number;
            Settings.Current.Save();
            Changed?.Invoke();
        }

        static void Dismiss()
        {
            _requested = null;
            _manualCheck = false;
            UpdateInstall.Hold();
        }

        internal static void ClearSkip()
        {
            Settings.Current.UpdateSkip = "";
            Settings.Current.Save();
            Changed?.Invoke();
        }

        /// <summary>The check box in Settings.  Turned on, SpaceTide asks at once.</summary>
        internal static void Choose(bool on)
        {
            if (!on) Dismiss();
            if (Settings.Current.CheckForUpdates == on) { Changed?.Invoke(); return; }
            Settings.Current.CheckForUpdates = on;
            Settings.Current.Save();
            if (on) Ask();
            Changed?.Invoke();
        }

        /// <summary>Whether Windows has this window in front: the one the person is working in.</summary>
        internal static bool InFront(IntPtr window) => window != IntPtr.Zero && Native.GetForegroundWindow() == window;

        [SuppressUnmanagedCodeSecurity]
        static class Native
        {
            [DllImport("user32.dll")]
            internal static extern IntPtr GetForegroundWindow();
        }

        static void OffThread<T>(Func<T> work, Action<T> then)
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            new Thread(() =>
            {
                T result = default;
                try { result = work(); } catch { }
                dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => then(result)));
            }) { IsBackground = true, Name = "Update check", Priority = ThreadPriority.BelowNormal }.Start();
        }

#if TESTS
        internal static string AddressForTest;
        internal static void AutomaticForTest() => Ask();
        /// <summary>The developer copy's checks: what a question would have found, as if this copy were signed.</summary>
        internal static void DeliverForTest(UpdateCheck.Release found)
        {
            Official = true;
            _found = found;
            Changed?.Invoke();
        }

        internal static void ResetForTest()
        {
            _found = _requested = null;
            _notNow = null;
            _revoked = _manualCheck = false;
            Last = Status.None;
            AddressForTest = null;
            _lastAsked = default;
            Official = null;
        }

        internal static void SetOfficialForTest(bool? official) => Official = official;
#endif
    }
}
