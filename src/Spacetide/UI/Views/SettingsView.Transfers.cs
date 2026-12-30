using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        const string UseThisCopy = "Use this copy";
        const string PastesWithThisCopy = "File Explorer now pastes with this copy.";

        // Two copies of SpaceTide on one PC (an installed one and a portable one, say): File Explorer pastes with
        // one of them. A newer copy takes Paste over by itself when it starts. Any other copy says which one has
        // it and lets the user choose, here and once when it starts.
        static bool OtherPasteCopy(out string exe, out Version version)
        {
#if TESTS
            // (--render … --other-paste-copy pictures the row for two copies on one PC)
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--other-paste-copy") >= 0)
            {
                exe = @"C:\Program Files\SpaceTide\SpaceTide.exe";
                version = new Version(1, 6, 0);
                return true;
            }
#endif
#if HOSTED_DESKTOP || TESTS
            return ExplorerPaste.CanTakeOver(out exe, out version);
#else
            exe = null;
            version = null;
            return false;
#endif
        }

        // The other copy's helper gives way and this one's answers first, which takes seconds on a busy PC: not on the window's time.
        // Null when it is done, or what to say.
        static async System.Threading.Tasks.Task<string> TakePaste(DependencyObject page)
        {
#if HOSTED_DESKTOP || TESTS
            using (Loading.Begin(page, Words.Get("Switching File Explorer to this copy…"), report: false))
                return await System.Threading.Tasks.Task.Run(ExplorerPaste.TakeOver);
#else
            await System.Threading.Tasks.Task.CompletedTask;
            return null;
#endif
        }

        static string Short(Version version) => version.ToString(version.Revision > 0 ? 4 : version.Build >= 0 ? 3 : 2);

        /// <summary>What the question at the start says: why it is asked, what each copy is, what the choice does and
        /// where to change it later.</summary>
        internal static string PasteCopyQuestion(string otherExe, Version other, string thisExe, Version current) =>
            Words.Get("SpaceTide can handle Ctrl+V and Paste in File Explorer, so copies and moves run faster. There are two copies of SpaceTide on this PC, and only one of them can do that at a time.") + "\n\n" +
            string.Format(Words.Get("File Explorer uses SpaceTide {0} in {1}."), Short(other), Path.GetDirectoryName(otherExe)) + "\n" +
            string.Format(Words.Get("You opened SpaceTide {0} in {1}."), Short(current), Path.GetDirectoryName(thisExe)) +
            (current > other ? " " + Words.Get("The one you opened is newer.") : current < other ? " " + Words.Get("The one you opened is older.") : "") + "\n\n" +
            Words.Get("Choose “Use this copy” to copy and move with the one you opened from now on. The other copy is not removed and only stops handling Paste.") + "\n\n" +
            Words.Get("You can change this at any time in Settings → File Explorer.");

        /// <summary>Before a restart as administrator: the window that follows says that this newer copy took Paste
        /// over.</summary>
        internal static void KeepPasteNote()
        {
#if HOSTED_DESKTOP || TESTS
            if (!(ExplorerPaste.TookOverFrom is string before)) return;
            S.PasteTookOverFrom = before;
            S.Save();
#endif
        }

        /// <summary>Once the window is up: says that this newer copy took Paste over, or asks which copy File Explorer
        /// should use when another one that is not older has it. "Keep the other copy" is remembered for that pair,
        /// so the question comes once.</summary>
        internal static void CheckPasteCopy(MainWindow main)
        {
            main.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                if (main.IsClosed || !main.IsVisible) return;
                string before = S.PasteTookOverFrom;
#if HOSTED_DESKTOP || TESTS
                before = ExplorerPaste.TookOverFrom ?? before;
#endif
                if (before.Length > 0)
                {
                    if (S.PasteTookOverFrom.Length > 0)
                    {
                        S.PasteTookOverFrom = "";
                        S.Save();
                    }
                    string folder;
                    try { folder = Path.GetDirectoryName(before); }
                    catch (ArgumentException) { folder = null; }
                    if (!string.IsNullOrEmpty(folder))
                        main.Toast(string.Format(Words.Get("File Explorer now pastes with this newer copy of SpaceTide. Before, it used the copy in {0}."), folder));
                    return;
                }
                if (!OtherPasteCopy(out string exe, out Version version)) return;
#if HOSTED_DESKTOP || TESTS
                if (!ExplorerPaste.AsksWhichCopy(version)) return;
#endif
                string mine = ShellIntegration.ExePath;
                string pair = Core.Copy.CopyHistory.PathHash(mine + "|" + exe + "|" + version).ToString("x16");
                if (Array.IndexOf(S.PasteCopyKept.Split(';'), pair) >= 0) return;
                int choice = Dialogs.Choose(main, Words.Get("Which SpaceTide should File Explorer use?"),
                    PasteCopyQuestion(exe, version, mine, typeof(SettingsView).Assembly.GetName().Version),
                    new[] { Words.Get(UseThisCopy), Words.Get("Keep the other copy") }, primaryIndex: 1);
                if (main.IsClosed) return;
                if (choice == 0)
                {
                    string problem = await TakePaste(main);
                    if (!main.IsClosed) main.Toast(Words.Get(problem ?? PastesWithThisCopy));
                }
                else
                {
                    // Keep the other copy, and the same for a closed question: it is asked once.
                    // (the last eight answers: more than two copies on one PC is rare, more than a few unheard of)
                    var kept = new System.Collections.Generic.List<string>(S.PasteCopyKept.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                    kept.Add(pair);
                    if (kept.Count > 8) kept.RemoveRange(0, kept.Count - 8);
                    S.PasteCopyKept = string.Join(";", kept);
                    S.Save();
                }
            }));
        }

        /// <summary>All that SpaceTide does in File Explorer.</summary>
        void AddExplorer(Panel page)
        {
            _transferShortcuts = ExplorerPaste.Status;
            _pasteStartupDisabled = ExplorerPaste.Enabled(_transferShortcuts) && ExplorerPaste.StartupDisabled;
            _legacyTransfers = ShellIntegration.HasLegacyTransfers;
            // A copy that was moved or deleted leaves its paste helper registered. It shows as on with no way of pasting
            // chosen: turned off, or with one chosen, that registration is replaced.
            bool stale = _transferShortcuts == PasteMode.Other && ExplorerPaste.StaleOther;
            // Another copy that is still there has Paste: the row says which one, and offers to use this one.
            string otherExe = null;
            Version otherVersion = null;
            bool other = !stale && OtherPasteCopy(out otherExe, out otherVersion);
            // On or off in one switch (off is the usual paste of Windows); while on, how a paste goes
            bool pasteOn = ExplorerPaste.Enabled(_transferShortcuts) || stale;
            var onOff = Toggle(pasteOn, on => CommandsChanged(ExplorerPaste.SetMode(on ? PasteMode.Ask : PasteMode.System)));
            onOff.IsEnabled = (_transferShortcuts != PasteMode.Other || stale) && _transferShortcuts != PasteMode.Unavailable;
            var paste = V.Segments("settings-explorer-paste", _transferShortcuts, mode => CommandsChanged(ExplorerPaste.SetMode(mode)),
                (Words.Get("Ask each time"), PasteMode.Ask), (Words.Get("Always use SpaceTide"), PasteMode.SpaceTide));
            page.Children.Add(Section("Copy / Move",
                Row("Copy and move in File Explorer", other
                    ? string.Format(Words.Get("File Explorer pastes with another copy: SpaceTide {0} in {1}. Only one copy can handle Paste."),
                        Short(otherVersion), Path.GetDirectoryName(otherExe))
                    : !onOff.IsEnabled ? _transferShortcuts == PasteMode.Other
                    ? "Another copy of SpaceTide controls Ctrl+V in File Explorer." : "Could not check the File Explorer commands."
                    : _pasteStartupDisabled ? "Windows has disabled SpaceTide Paste at sign-in. To start it automatically, enable SpaceTide in Task Manager under Startup apps."
                    : stale ? "A copy of SpaceTide that was moved or deleted is still set to handle Ctrl+V in File Explorer. Choose an option to replace it."
                    : ExplorerPaste.SupportsShell
                    ? "Faster, safer copies when you paste in File Explorer. A small helper starts with Windows."
                    : "Faster, safer copies when you press Ctrl+V in File Explorer. A small helper starts with Windows.",
                    !other ? (FrameworkElement)onOff : V.Button(Words.Get(UseThisCopy), async (s, e) =>
                    {
                        ((UIElement)s).IsEnabled = false;
                        string problem = await TakePaste(this);
                        if (_main.IsClosed) return;
                        if (problem == null) _main.Toast(Words.Get(PastesWithThisCopy));
                        CommandsChanged(problem);
                    })),
                !pasteOn || other ? null : Row("When you paste", null, paste),
                !_legacyTransfers ? null : Row("Copy, Move and Paste commands from older versions of SpaceTide", null,
                    V.Button(Words.Get("Remove"), (s, e) => CommandsChanged(ShellIntegration.RemoveLegacyTransfers()))),
                Row("Review before pasting", "Only for pastes from other file managers.",
                    Toggle(S.PasteAsks, v => S.PasteAsks = v)),
                Row("Copies at once in File Explorer", "Auto lets copies wait their turn when they need the same drive.",
                    Choice("paste-jobs", S.PasteJobs, v => S.PasteJobs = v, (Words.Get("Auto"), 0), (Words.Get("Parallel"), Settings.ParallelTransfers), ("1", 1), ("2", 2), ("4", 4)))));
            page.Children.Add(Section("Copy window",
                Row("Copy window in File Explorer", null,
                    Choice("paste-theme", S.PasteTheme, v => S.PasteTheme = v, (Words.Get("Same as SpaceTide"), TransferTheme.App), (Words.Get("Same as Windows"), TransferTheme.System),
                        (Words.Get("Light"), TransferTheme.Light), (Words.Get("Dark"), TransferTheme.Dark))),
                // (the app's own bars, by the words of Appearance's Progress bars, and the system's)
                Row("Progress bar in File Explorer", null,
                    Choice("paste-bar", S.PasteBar, v => S.PasteBar = v, (Words.Get("Same as SpaceTide"), TransferBar.App), ("Windows", TransferBar.System),
                        (Words.Get("Automatic"), TransferBar.Automatic), (Words.Get("Sweep"), TransferBar.Sweep),
                        (Words.Get("Blocks"), TransferBar.Blocks), (Words.Get("Chomper"), TransferBar.Chomper),
                        (Words.Get("Static"), TransferBar.Still))),
                Row("Keep the copy window open", "It always stays open if something went wrong.",
                    Toggle(S.PasteReport, v => S.PasteReport = v)),
                Row("Use this window in SpaceTide too", "For files you paste or drop in Disk usage and File manager.",
                    Toggle(S.PasteInWindow, v => S.PasteInWindow = v))));
            _scanShortcuts = ShellIntegration.ScanStatus;
            string otherScan = _scanShortcuts == ShellIntegration.MenuState.Partial ? ShellIntegration.OtherScan : null;
#if TESTS
            // (--render … --other-scan-copy <program> pictures the row for commands of another copy)
            int asked = Array.IndexOf(Environment.GetCommandLineArgs(), "--other-scan-copy");
            if (asked >= 0) (_scanShortcuts, otherScan) = (ShellIntegration.MenuState.Partial, Environment.GetCommandLineArgs()[asked + 1]);
#endif
            page.Children.Add(Section("Right-click menu",
                otherScan != null ? OtherScanRow(otherScan) : ExplorerRow("SpaceTide… in the right-click menu",
                    "Open anything in SpaceTide with a right-click. In Windows 11 it is under Show more options.",
                    _scanShortcuts, ShellIntegration.SetEnabled),
                _scanShortcuts != ShellIntegration.MenuState.Partial ? null : Row("Remove remaining scan commands", null,
                    V.Button(Words.Get("Remove"), (s, e) => CommandsChanged(ShellIntegration.SetEnabled(false))))));
        }

        void AddTransfers(Panel page)
        {
            var verifyMoves = new CheckBox { IsChecked = S.VerifyMoves };
            var skipFlush = new CheckBox { IsChecked = S.SkipMoveFlush && !S.VerifyMoves, IsEnabled = !S.VerifyMoves };
            skipFlush.Checked += (s, e) =>
            {
                if (S.VerifyMoves || !Dialogs.Confirm(_main, Words.Get("Delete originals before the copies are safely on the drive?"),
                    Words.Get(Settings.MoveFlushWarning), Words.Get("Skip write confirmation"),
                    danger: true, cancelText: "Keep protection", review: true))
                {
                    skipFlush.IsChecked = false;
                    return;
                }
                S.SkipMoveFlush = true;
                if (!S.TrySave())
                {
                    S.SkipMoveFlush = false;
                    skipFlush.IsChecked = false;
                    Dialogs.Info(_main, Words.Get("Could not save settings"), Words.Get("Write confirmation is still on."));
                }
            };
            skipFlush.Unchecked += (s, e) =>
            {
                if (!S.SkipMoveFlush) return;
                S.SkipMoveFlush = false;
                if (!S.TrySave())
                    Dialogs.Info(_main, Words.Get("Could not save settings"),
                        Words.Get("Write confirmation is on in this window. File Explorer and future sessions may still use your old setting."));
            };
            verifyMoves.Unchecked += (s, e) =>
            {
                if (!Dialogs.Confirm(_main, Words.Get("Turn off move verification?"),
                    Words.Get(Settings.MoveVerificationWarning), Words.Get("Turn off verification"),
                    danger: true, cancelText: "Keep verification on", review: true))
                {
                    verifyMoves.IsChecked = true;
                    return;
                }
                S.VerifyMoves = false;
                if (!S.TrySave())
                {
                    S.VerifyMoves = true;
                    verifyMoves.IsChecked = true;
                    Dialogs.Info(_main, Words.Get("Could not save settings"), Words.Get("Move verification is still on."));
                }
                else skipFlush.IsEnabled = true;
            };
            verifyMoves.Checked += (s, e) =>
            {
                if (S.VerifyMoves) return;
                S.VerifyMoves = true;
                S.SkipMoveFlush = false;
                skipFlush.IsChecked = false;
                skipFlush.IsEnabled = false;
                if (!S.TrySave())
                    Dialogs.Info(_main, Words.Get("Could not save settings"),
                        Words.Get("Verification is on in this window. File Explorer and future sessions may still use your old setting."));
            };
            foreach (var box in new[] { verifyMoves, skipFlush })
            {
                box.Checked += (s, e) => RefreshPreview();
                box.Unchecked += (s, e) => RefreshPreview();
            }
            page.Children.Add(Section("Checking copies",
                Row("Hash algorithm", "Auto is the fastest one on this PC.", HashChoices()),
                Row("Auto verify", "Compares every copy with the original. Takes longer.",
                    Toggle(S.PasteVerify, v => S.PasteVerify = v)),
                Row("Verify moves between drives", "Verifies each copy before the original is deleted. Recommended.",
                    verifyMoves)));

            page.Children.Add(Section("Performance",
                Row("Files copied at once", "Auto finds the best speed for your drives.",
                    Choice("copy-threads", S.CopyThreads, v => S.CopyThreads = v, (Words.Get("Auto"), 0), ("1", 1), ("2", 2), ("4", 4), ("8", 8), ("16", 16), ("24", 24), ("32", 32))),
                Row("Skip write confirmation for moves", "Moves finish sooner, but a power loss could cost you files. Has no effect while moves are verified.",
                    skipFlush),
                Row("Wait until each copy is on the drive", "Slower, but your files are fully written to the drive when a copy finishes.",
                    Toggle(S.CopyWaitForDrive, v => S.CopyWaitForDrive = v))));
        }

        FrameworkElement HashChoices()
        {
            var fastest = ContentHash.Resolve(HashChoice.Auto);
            var options = new System.Collections.Generic.List<(string, HashChoice)>
            {
                (Words.Get("Auto") + " (" + fastest + ")", HashChoice.Auto)
            };
            foreach (var choice in new[] { HashChoice.ChainHash, HashChoice.XXH3, HashChoice.XXH64 })
                if (ContentHash.Resolve(choice) == choice) options.Add((choice.ToString(), choice));
            var selected = S.HashAlgorithm;
            if (ContentHash.Resolve(selected) != selected) selected = HashChoice.Auto;
            return Choice("content-hash", selected, v => S.HashAlgorithm = v, options.ToArray());
        }
    }
}
