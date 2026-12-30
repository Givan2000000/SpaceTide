using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>
    /// Download and install, as the update card offers it: one download at a time for the whole run of the app, so a
    /// window opened again shows where it is.  Everything here runs on the window's thread but the download itself.
    /// </summary>
    internal static class UpdateInstall
    {
        internal enum Stage { None, Downloading, Ready, Installing, Failed, NotInstalled }

        internal static Stage Now { get; private set; }
        /// <summary>An installer was fetched and checked and can be started.</summary>
        internal static bool Waits => _held != null && (Now == Stage.Ready || Now == Stage.NotInstalled);
        /// <summary>While downloading: the bytes so far, and the whole (0 while not known).</summary>
        internal static long Received => _run?.Received ?? 0;
        internal static long Whole => _run?.Whole ?? 0;
        /// <summary>The version being fetched, or ready to install.</summary>
        internal static UpdateCheck.Release For { get; private set; }
        /// <summary>Set by Download and install: the installer starts as soon as it is ready, while the person is still in
        /// the window and nothing is being worked on.  Otherwise the card waits with Install now.</summary>
        internal static bool StartWhenReady { get; private set; }
        /// <summary>What went wrong last, in a word, for the developer copy's checks.</summary>
        internal static string Problem { get; private set; }
        internal static event Action Changed;

        /// <summary>SpaceTide Free: it fetches SpaceTide Free's installer, needs no key, and can only ever install SpaceTide Free.</summary>
        internal static readonly bool Free = Branding.AppName != "SpaceTide";

        static string _file;
        static FileStream _held;

        // One download, from Download and install to its end. Cancel lets go of it at once. Its thread can be in a call to a
        // server that does not answer until that gives up, and whatever it comes back with then is nobody's any more.
        sealed class Run { internal long Received, Whole; }
        static volatile Run _run;

        static string Folder =>
#if TESTS
            FolderForTest ??
#endif
            UpdateDownload.Folder;

        internal static string AccessData =>
#if TESTS
            FolderForTest != null ? Path.Combine(FolderForTest, "profile") :
#endif
            AppData.Dir;

        internal static bool AccessRevoked => !Free && UpdateDownload.Revoked(AccessData, Folder);

        /// <summary>
        /// Whether this copy can fetch and install a newer version itself: a signed copy that its installer put on the PC,
        /// and for the full app one that holds a buyer's key.  A portable copy, or a full app installed without a key (an
        /// installer from before 1.5, or a renamed one), is sent to the download page.  Reads two small files: call it when the card opens.
        /// </summary>
        internal static bool Possible =>
            UpdateNotice.Official == true && UpdateDownload.Installed(Folder) && (Free || UpdateDownload.ReadKey(Folder) != null);

        /// <summary>Download and install: fetches the installer of <paramref name="offer"/> and checks it.</summary>
        internal static void Begin(UpdateCheck.Release offer, Dispatcher dispatcher, bool startWhenReady)
        {
            if (offer == null || Now == Stage.Downloading || Now == Stage.Installing) return;
            Let();
            For = offer;
            StartWhenReady = startWhenReady;
            Problem = null;
            var run = _run = new Run();
            Now = Stage.Downloading;
            Changed?.Invoke();

            string version = offer.Number;
            string key = Free ? null : UpdateDownload.ReadKey(Folder);
            if (!Free && key == null)
            {
                Done(run, null, null, "refused");
                return;
            }
            string install = Free ? null : UpdateDownload.ReadInstall(Folder);
            string address = Free ? string.Format(UpdateDownload.FreeInstaller, version) : UpdateDownload.Address;
#if TESTS
            address = AddressForTest ?? address;
#endif
            string folder = UpdateDownload.FreshFolder();
            if (folder == null)
            {
                Done(run, null, null, "folder");
                return;
            }
            string file = Path.Combine(folder, (Free ? "SpaceTide-Free-" : "SpaceTide-") + version + "-setup.exe");
            var running = UpdateNotice.Running;
            var thread = new Thread(() =>
            {
                int shown = unchecked(Environment.TickCount - 100);
                var outcome = UpdateDownload.Fetch(address, key, file, (got, whole) =>
                {
                    run.Received = got;
                    run.Whole = whole;
                    // the card's count, ten times a second at most
                    if (unchecked(Environment.TickCount - shown) < 100) return;
                    shown = Environment.TickCount;
                    dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (run == _run && Now == Stage.Downloading) Changed?.Invoke(); }));
                }, () => run != _run, out string named, out string sha256, install: install);
                FileStream held = null;
                string why = outcome == UpdateDownload.Outcome.Done ? null : outcome.ToString().ToLowerInvariant();
                if (outcome == UpdateDownload.Outcome.Done && run == _run)
                {
                    try
                    {
                        // readable by others, changed by no one, until the installer has started
                        held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                        // Always check the version the person agreed to install. The shop must also
                        // name exactly that release and its digest. Free uses a versioned file URL.
                        why = UpdateDownload.Check(held, sha256, Branding.AppName, running, offer.Version);
                        if (why == null && !Free)
                        {
                            if (!Version.TryParse(named ?? "", out var expected) ||
                                UpdateCheck.Normal(expected) != UpdateCheck.Normal(offer.Version)) why = "version";
                            else if (string.IsNullOrEmpty(sha256)) why = "SHA-256";
                        }
                    }
                    catch (Exception ex) { why = ex.GetType().Name; }
                    if (why != null)
                    {
                        held?.Dispose();
                        held = null;
                    }
                }
                if (held == null) UpdateDownload.Remove(file);
                dispatcher.BeginInvoke(new Action(() => Done(run, file, held, why, key)));
            }) { IsBackground = true, Name = "SpaceTide update download" };
            thread.Start();
        }

        static void Done(Run run, string file, FileStream held, string why, string key = null)
        {
            if (run != _run)
            {
                held?.Dispose();
                UpdateDownload.Remove(file);
                return;
            }
            if (held != null)
            {
                _held = held;
                _file = file;
                Now = Stage.Ready;
            }
            else
            {
                Problem = why;
                Now = Stage.Failed;
            }
            // Ignore cancellations, connection failures and installers that did not pass every check.
            if (key != null && (held != null || why == "revoked"))
            {
                UpdateDownload.RememberAccess(AccessData, key, why == "revoked");
                UpdateNotice.AccessChanged(For, why == "revoked");
            }
            Changed?.Invoke();
        }

        /// <summary>It does not start by itself any more: "Not now".</summary>
        internal static void Hold() => StartWhenReady = false;

        /// <summary>Stops the download; the card offers it again at once.</summary>
        internal static void Cancel()
        {
            if (Now != Stage.Downloading) return;
            _run = null;
            Now = Stage.None;
            For = null;
            Changed?.Invoke();
        }

        /// <summary>
        /// Starts the installer that is ready: silently but for its progress.  Windows asks the person to let it change the
        /// PC; it then closes SpaceTide, puts the new version in place and starts it.  If it ends while SpaceTide still runs
        /// (Windows was told no, or it failed), the card says so and offers it again.
        /// </summary>
        internal static void Install(Dispatcher dispatcher)
        {
            if (!Waits) return;
            StartWhenReady = false;   // (told no by Windows, it does not ask again by itself)
            UpdateDownload.Started started;
            Process process;
#if TESTS
            if (StartForTest != null) started = StartForTest(_file, out process);
            else
#endif
            started = UpdateDownload.Start(_file, out process);
            if (started != UpdateDownload.Started.Yes)
            {
                process?.Dispose();
                Problem = started == UpdateDownload.Started.Declined ? "declined" : "not started";
                Now = Stage.NotInstalled;
                Changed?.Invoke();
                return;
            }
            Now = Stage.Installing;
            Changed?.Invoke();
            if (process == null) return;
            var thread = new Thread(() =>
            {
                int code;
                try
                {
                    process.WaitForExit();
                    code = process.ExitCode;
                }
                catch { code = -1; }
                finally { process.Dispose(); }
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Now != Stage.Installing) return;
                    Problem = "ended with " + code;
                    Now = Stage.NotInstalled;
                    Changed?.Invoke();
                }));
            }) { IsBackground = true, Name = "SpaceTide update installer" };
            thread.Start();
        }

        /// <summary>Lets go of the installer held for starting.</summary>
        static void Let()
        {
            _held?.Dispose();
            _held = null;
            _file = null;
        }

#if TESTS
        internal static string AddressForTest, FolderForTest;
        internal static Version RunningForTest;
        internal delegate UpdateDownload.Started Starter(string installer, out Process process);
        internal static Starter StartForTest;
        internal static string HeldForTest => _held?.Name;

        internal static void ResetForTest()
        {
            _run = null;
            Let();
            Now = Stage.None;
            For = null;
            StartWhenReady = false;
            Problem = null;
            AddressForTest = FolderForTest = null;
            RunningForTest = null;
            StartForTest = null;
        }
#endif
    }
}
