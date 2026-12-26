#if HOSTED_DESKTOP || TESTS
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Spacetide.Core;

namespace Spacetide.UI
{
    internal sealed partial class ExplorerPaste
    {
        internal const string RepairSwitch = "--repair-explorer-paste", EnableSwitch = "--enable-explorer-paste";

        // Setup runs as the original user. A normal launch also gets here before
        // single-instance forwarding or the optional restart as administrator.
        internal static int UpdatePackage(bool optIn)
        {
            try
            {
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SPACETIDE_DATA"))) return 0;
                if (!optIn && Status == PasteMode.System) return 0;
                // (setup may run as administrator from the start, and the app after it too: the desktop then starts the helper, which
                // setup ended to replace it; for somebody else's desktop there is nothing to do)
                if (!SupportsShell || Elevation.IsAdministrator && !StandardDesktop(mine: true)) return 0;
                using var refresh = new ShellIntegration.MenuRefresh();
                return UpdateRegistration(Registry.CurrentUser, optIn, typeof(ExplorerPaste).Assembly.GetName().Version,
                    refresh, () => StartListener(refresh)) ? 0 : 1;
            }
            catch (Exception ex) when (Expected(ex))
            {
                // An inaccessible old package or registration must not prevent desktop startup.
                return 1;
            }
        }

        static bool Expected(Exception ex) => ex is IOException || ex is UnauthorizedAccessException ||
            ex is System.Security.SecurityException || ex is System.ComponentModel.Win32Exception ||
            ex is ArgumentException || ex is InvalidOperationException || ex is NotSupportedException;

        // Wakes this copy's listener or starts it, and returns once it answers.
        static void StartListener(ShellIntegration.MenuRefresh refresh)
        {
            string exe = ShellIntegration.ExePath;
            var current = ListenerWindow(exe, Title);
            if (current != IntPtr.Zero)
            {
                using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
                if (!Enabled(Status) || !EnsureShell(classes, refresh)) throw new IOException();
                PostMessage(current, ShellRestored, IntPtr.Zero, IntPtr.Zero);
                return;
            }
            // A window running as administrator (Settings, when the user chose this copy) cannot start the
            // unelevated helper itself: the desktop does.
            using var process = Elevation.IsAdministrator ? null
                : Process.Start(new ProcessStartInfo(exe, Switch) { UseShellExecute = false }) ?? throw new IOException();
            if (process == null) ShellOps.StartFromDesktop(exe, Switch);
            // Do not retire the previous listener until its replacement is ready.
            var wait = Stopwatch.StartNew();
            IntPtr window;
            while ((window = ListenerWindow(exe, Title)) == IntPtr.Zero)
            {
                bool ended = process != null && process.WaitForExit(15);
                if (process == null) System.Threading.Thread.Sleep(15);
                if (ended || wait.ElapsedMilliseconds >= 4000) throw new IOException();
            }
            // The message window exists before the shell hooks are ready.
            // WM_NULL returns once the listener has entered its message loop.
            if (SendMessageTimeoutW(window, 0, IntPtr.Zero, IntPtr.Zero, 2, 2000, out _) == IntPtr.Zero)
                throw new IOException();
        }

        /// <summary>The copy File Explorer pasted with until this newer copy took over at this start, for the one
        /// line that says so.</summary>
        internal static string TookOverFrom { get; private set; }

        /// <summary>Another copy of SpaceTide holds Paste in File Explorer, and this copy may take it when the user
        /// says so: both are programs on fixed local drives, and the other one is still there and is SpaceTide.
        /// A copy that was moved or deleted is Settings' other case (<see cref="StaleOther"/>).</summary>
        internal static bool OtherCopy(RegistryKey user, out string exe, out Version version)
        {
            exe = null;
            version = null;
            try
            {
                using var read = user.OpenSubKey(Run);
                if (!(read?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string command) ||
                    read.GetValueKind(Name) != RegistryValueKind.String || !command.StartsWith("\"", StringComparison.Ordinal)) return false;
                int end = command.IndexOf('"', 1);
                if (end < 4) return false;
                string old = command.Substring(1, end - 1), suffix = command.Substring(end + 1), mine = ShellIntegration.ExePath;
                if (suffix != " " + Switch && suffix != " " + Switch + " " + Direct) return false;
                if (string.Equals(old, mine, StringComparison.OrdinalIgnoreCase) || !LocalPackage(mine) || !LocalPackage(old) ||
                    !Genuine(old, out version)) return false;
                exe = old;
                return true;
            }
            catch (Exception ex) when (Expected(ex)) { return false; }
        }

        internal static bool CanTakeOver(out string exe, out Version version)
        {
            exe = null;
            version = null;
            // (test and developer runs with a data folder of their own leave the user's File Explorer alone)
            return SupportsShell && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SPACETIDE_DATA")) &&
                OtherCopy(Registry.CurrentUser, out exe, out version);
        }

        /// <summary>The user chose the copy that holds Paste over a newer one: a newer copy does not take Paste from
        /// it at its start, it asks.</summary>
        internal static bool KeepsChoice(RegistryKey user)
        {
            try
            {
                using var server = user.OpenSubKey(@"Software\Classes\" + Server);
                return server?.GetValue(Chosen) as string == "1";
            }
            catch (Exception ex) when (Expected(ex)) { return false; }
        }

        /// <summary>Whether to ask at the start which copy File Explorer should use: the other copy is not older
        /// (an older one hands Paste over by itself), or the user chose it over a newer one.</summary>
        internal static bool AsksWhichCopy(Version other) =>
            other >= typeof(ExplorerPaste).Assembly.GetName().Version || KeepsChoice(Registry.CurrentUser);

        internal const string NotSwitched = "Could not switch. If the other copy is copying or waiting for an answer, let it finish and try again.";

        /// <summary>The user chose this copy for File Explorer: the switch a newer copy makes by itself at its start,
        /// with the same checks. Null when it is done, or what to tell them.</summary>
        internal static string TakeOver()
        {
            try
            {
                if (Elevation.IsAdministrator && !StandardDesktop()) return "File Explorer must be running without administrator rights.";
                using var refresh = new ShellIntegration.MenuRefresh();
                return UpdateRegistration(Registry.CurrentUser, false, typeof(ExplorerPaste).Assembly.GetName().Version,
                    refresh, () => StartListener(refresh), chosen: true) ? null : NotSwitched;
            }
            catch (Exception ex) when (Expected(ex) || ex is COMException || ex is System.Reflection.TargetInvocationException)
            {
                return NotSwitched;
            }
        }

        // A saved preference, a shortcut verb or a leftover COM key is not consent.
        // Only the unchecked Setup option can create a new sign-in command here.
        // chosen: the user picked this copy in the program, so an equal or older one may take over as well.
        internal static bool UpdateRegistration(RegistryKey user, bool optIn, Version version,
            ShellIntegration.MenuRefresh refresh, Action start, bool chosen = false)
        {
            using var read = user.OpenSubKey(Run);
            var raw = read?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (optIn ? raw != null : raw == null) return true;
            // (Windows' own Startup apps switch is off: a choice made here cannot take effect, and must not say it did)
            if (!StartupAllowed(user)) return !chosen;

            string exe = ShellIntegration.ExePath;
            string old = exe, previous = raw as string;
            bool direct = false;
            if (!optIn)
            {
                if (previous == null || read.GetValueKind(Name) != RegistryValueKind.String ||
                    !previous.StartsWith("\"", StringComparison.Ordinal)) return false;
                int end = previous.IndexOf('"', 1);
                if (end < 4) return false;
                old = previous.Substring(1, end - 1);
                string suffix = previous.Substring(end + 1);
                direct = suffix == " " + Switch + " " + Direct;
                if (!direct && suffix != " " + Switch) return false;
            }

            bool moving = !string.Equals(old, exe, StringComparison.OrdinalIgnoreCase);
            if (moving && (!LocalPackage(exe) || !LocalPackage(old))) return false;
            string oldTitle = moving ? WindowTitle(old, false) : Title;
            string oldLibrary = Path.Combine(Path.GetDirectoryName(old), "SpaceTide.Explorer.dll");
            using var classes = user.OpenSubKey(@"Software\Classes");
            using var server = classes?.OpenSubKey(Server);
            if (server != null && (!string.Equals(server.GetValue("") as string, oldLibrary, StringComparison.OrdinalIgnoreCase) ||
                server.GetValue("Listener") as string != oldTitle || server.GetValue("ThreadingModel") as string != "Apartment")) return false;
            bool legacy = false, older = false, kept = server?.GetValue(Chosen) as string == "1";
            if (moving && !OlderPackage(old, version, server != null, chosen, kept, out legacy, out older)) return false;
            foreach (string type in DropTypes)
            {
                using var hook = classes?.OpenSubKey(Hook(type));
                if (hook != null && hook.GetValue("") as string != ClassId) return false;
            }
            if (!moving && !optIn)
            {
                start();
                return true;
            }

            // Replace only the verified previous owner. The new listener installs any
            // missing hooks and retires the obsolete Drive entry in EnsureShell.
            var prior = moving ? ListenerWindow(old, oldTitle, legacy) : IntPtr.Zero;
            if (prior != IntPtr.Zero && !Idle(prior)) return false;
            using var run = user.CreateSubKey(Run);
            using var change = moving && server != null ? user.OpenSubKey(@"Software\Classes\" + Server, true) : null;
            if (moving && server != null && (change == null ||
                !string.Equals(change.GetValue("") as string, oldLibrary, StringComparison.OrdinalIgnoreCase) ||
                change.GetValue("Listener") as string != oldTitle)) return false;
            string command = direct ? Command + " " + Direct : Command;
            if (!Equals(run.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), raw)) return false;
            try
            {
                if (change != null)
                {
                    change.SetValue("", Library);
                    change.SetValue("Listener", Title);
                    // The user's choice of a copy that is not newer stands until they choose again.
                    if (chosen && !older) change.SetValue(Chosen, "1");
                    else change.DeleteValue(Chosen, false);
                    refresh.Mark();
                }
                run.SetValue(Name, command);
                start();
            }
            catch
            {
                if (run.GetValue(Name) as string == command)
                {
                    if (previous == null) run.DeleteValue(Name, false);
                    else run.SetValue(Name, previous);
                }
                if (change?.GetValue("") as string == Library)
                {
                    change.SetValue("", oldLibrary);
                    if (kept) change.SetValue(Chosen, "1");
                    else change.DeleteValue(Chosen, false);
                }
                if (change?.GetValue("Listener") as string == Title) change.SetValue("Listener", oldTitle);
                throw;
            }
            // Early previews understand only Quit, and accept it only after the
            // sign-in command points elsewhere. Never send it to an open question.
            if (prior != IntPtr.Zero && prior == ListenerWindow(old, oldTitle, legacy) && (!legacy || Idle(prior)))
                PostMessage(prior, legacy ? Quit : StopForUpgrade, IntPtr.Zero, IntPtr.Zero);
            if (moving && !chosen && ReferenceEquals(user, Registry.CurrentUser)) TookOverFrom = old;
            return true;
        }

        static bool LocalPackage(string exe) => exe.Length > 3 && char.IsLetter(exe[0]) && exe[1] == ':' && exe[2] == '\\' &&
            string.Equals(Path.GetFileName(exe), "SpaceTide.exe", StringComparison.OrdinalIgnoreCase) &&
            Path.GetFullPath(exe) == exe && Native.GetDriveTypeW(exe.Substring(0, 3)) == 3;

        static bool OlderPackage(string exe, Version version, bool hadShell, bool chosen, bool kept, out bool legacy, out bool older)
        {
            legacy = false;
            older = true;
            // Never run code from the old command. Don't switch back by itself when an
            // older or same-version portable copy is opened: only the user's own choice
            // in that copy does, and a newer copy then leaves Paste with it (kept). A moved
            // folder must also have the matching registration, and a definite file/path-not-found.
            try { File.GetAttributes(exe); }
            catch (FileNotFoundException) { return hadShell; }
            catch (DirectoryNotFoundException) { return hadShell; }
            older = false;
            if (!Genuine(exe, out var previous)) return false;
            legacy = previous < new Version(1, 5, 0, 0);
            older = previous < version;
            return chosen || older && !kept;
        }

        static bool Genuine(string exe, out Version version)
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            return Version.TryParse(info.FileVersion, out version) && info.ProductName == "SpaceTide" &&
                info.CompanyName == "Zitah LLC" && info.OriginalFilename == "SpaceTide.exe";
        }
    }
}
#endif
