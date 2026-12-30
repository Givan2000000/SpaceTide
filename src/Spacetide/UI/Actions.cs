using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>Shared user actions on scanned items (open, reveal, recycle, delete).</summary>
    public static partial class Actions
    {
        static AppState S => AppState.I;

        internal static FileHistory History(string source) => new FileHistory(source, error =>
            Application.Current?.Dispatcher.BeginInvoke(new Action(() => Dialogs.Info(Application.Current.MainWindow,
                Words.Get("File changes missing from log"), Words.Get("SpaceTide could not record some file changes.") + "\n\n" + error))));

        /// <summary>Notes a folder or a file that was made on the Files page.</summary>
        internal static void NoteMade(string path, long size = -1)
        {
            using var history = History("commander");
            history.Record(FileHistory.Created, path, size);
        }

        public static void ShowInExplore(int node)
        {
            var t = S.Tree;
            if (t == null || node < 0) return;
            S.Select(node);
            S.Navigate(t.IsDir(node) ? node : t.Parent[node]);
            (Application.Current.MainWindow as MainWindow)?.ShowInFolders();
        }

        /// <summary>Opens a file with its program, or a folder in File Explorer.</summary>
        internal static void Open(string path) => OnDisk(ShellOps.Open, path);

        internal static void OpenFolder(string path) => OnDisk(ShellOps.OpenFolder, path, shows: true);

        /// <summary>File Explorer with the item picked.</summary>
        /// <param name="moved">Where it may be now instead.</param>
        internal static void ShowInExplorer(string path, string moved = null) => OnDisk(ShellOps.ShowInExplorer, path, moved, shows: true);

        const string TooLongToShow = "File Explorer can’t show a path this long. It opened the nearest folder above.";

        /// <summary>The same with several items: those of one folder are picked together in one window.</summary>
        internal static async void ShowInExplorer(IReadOnlyList<string> paths)
        {
            if (paths.Count < 2)
            {
                if (paths.Count == 1) ShowInExplorer(paths[0]);
                return;
            }
            var (opened, of, above) = await Task.Run(() => ShellOps.ShowInExplorer(paths));
            if (opened == 0) ShowInExplorer(paths[0]);   // (which says why)
            else if (opened < of || above)
                (Application.Current?.MainWindow as MainWindow)?.Toast(opened == of ? Words.Get(TooLongToShow)
                    : string.Format(Words.Get("{0} of {1} folders shown"), opened.ToString("N0"), of.ToString("N0")));
        }

        /// <summary>Windows' own window about an item.</summary>
        internal static async void ShowProperties(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            // (looked for elsewhere, as in OnDisk; the window itself is opened from here, whose thread stays)
            if (!await Task.Run(() => ShellOps.There(path)) || !ShellOps.ShowProperties(path)) OnDisk(_ => false, path);
        }

        /// <summary>A drive that sleeps or a share that is off takes its time to answer: the window does not wait for it.  What could
        /// not be opened is said, with what is known of it.</summary>
        /// <param name="shows">In File Explorer, which does not find a path that is too long.</param>
        static async void OnDisk(Func<string, bool> open, string path, string moved = null, bool shows = false)
        {
            if (string.IsNullOrEmpty(path)) return;
            string problem = await Task.Run(() =>
            {
                if (!string.IsNullOrEmpty(moved) && !ShellOps.There(path)) path = moved;
                if (open(path)) return shows && ShellOps.Reachable(path) == null ? TooLongToShow : null;
                if (ShellOps.There(path)) return "Could not open {0}";
                return DriveThere(path) ? "{0} no longer exists." : path.Length > 2 && path[1] == ':' ? "The drive of {0} is not connected." : "Could not open {0}";
            });
            if (problem != null) (Application.Current?.MainWindow as MainWindow)?.Toast(string.Format(Words.Get(problem), path), kind: NoteKind.Problem);
        }

        /// <summary>The drive or share a path is on answers.</summary>
        static bool DriveThere(string path) => DriveOf(path) is not string root || Directory.Exists(root);

        /// <summary>Why a path that was to go on a list is not found.</summary>
        internal static string NotFound(string path) => DriveThere(path) ? Words.Get("This file or folder does not exist.") : Words.Get("The drive is not connected.");

        internal static string DriveOf(string path)
        {
            // (cut from the text, as in ErasedNote below)
            int server = path.StartsWith(@"\\") ? path.IndexOf('\\', 2) : -1, share = server < 0 ? -1 : path.IndexOf('\\', server + 1);
            return path.Length > 2 && path[1] == ':' ? path.Substring(0, 3) : server < 0 ? null : share < 0 ? path : path.Substring(0, share);
        }

        public static void CopyPath(string path, Window owner = null) => CopyText(path, owner, "Could not copy path");

#if TESTS
        /// <summary>For the checks: takes the text that is copied, and the clipboard of this PC keeps what it has.</summary>
        internal static Action<string> TextCopied;
#endif

        internal static bool CopyText(string text, Window owner, string failure = "Could not copy text") =>
            !string.IsNullOrEmpty(text) && OnClipboard(() =>
            {
#if TESTS
                if (TextCopied != null) { TextCopied(text); return; }
#endif
                Clipboard.SetText(text);
            }, owner, failure);

        /// <summary>The files and folders themselves, to be pasted in File Explorer or in another program; where text is written, their
        /// paths.  With <paramref name="cut"/> they are moved there, and leave the lists here.</summary>
        internal static void CopyFiles(IEnumerable<string> paths, Window owner, bool cut = false)
        {
            var list = paths.Where(path => !string.IsNullOrEmpty(path)).ToArray();
            if (list.Length == 0) return;
            if (cut && Array.Exists(list, Wsl.ReadOnly))
            {
                (owner as MainWindow)?.Toast(Words.Get(Wsl.ReadOnlyNote));
                return;
            }
            var window = owner ?? Application.Current?.MainWindow;
            if (OnClipboard(() => FilesOut.OnClipboard(window == null ? IntPtr.Zero : new WindowInteropHelper(window).Handle, list, cut), window, "Could not copy files") &&
                cut && Application.Current?.MainWindow is MainWindow main) MovedAway.Expect(main, list);
        }

        /// <summary>Cuts items of the scan, but none that SpaceTide keeps where they are.</summary>
        internal static void Cut(MainWindow main, FileTree t, IList<int> nodes)
        {
            foreach (int node in nodes)
                if (!Safety.CanDelete(t, node, out string why))
                {
                    main.Toast(SafetyReasons.Say(why, Words.Get));
                    return;
                }
            CopyFiles(nodes.Select(t.GetPath), main, cut: true);
        }

        static bool OnClipboard(Action put, Window owner, string failure)
        {
            try { put(); return true; }
            catch (ExternalException)
            {
                Dialogs.Info(owner ?? Application.Current?.MainWindow,
                    Words.Get(failure), Words.Get("The Windows clipboard is unavailable. Try copying again."));
                return false;
            }
        }

        internal static void AddDeleteMenu(ItemsControl parent, int count, Action recycle, Action delete, bool enabled, string why)
        {
            var deletion = new MenuItem { Header = Words.Get("Delete"), Icon = Views.V.Icon("IcTrash", 14, Views.V.Res("Text2")), IsEnabled = enabled, ToolTip = why };
            ToolTipService.SetShowOnDisabled(deletion, true);
            AddDeleteItems(deletion, count, recycle, delete, enabled, why: why);
            parent.Items.Add(deletion);
        }

        /// <summary>The two ways to remove something, as menu entries: the same words, and the same keys beside
        /// them, wherever files are listed.</summary>
        public static void AddDeleteItems(ItemsControl m, int count, Action recycle, Action delete, bool enabled = true, Action review = null, string why = null)
        {
            void Item(string header, string icon, string keys, Action a)
            {
                var mi = new MenuItem { Header = header, InputGestureText = keys, IsEnabled = enabled, ToolTip = why };
                ToolTipService.SetShowOnDisabled(mi, true);
                mi.Icon = Views.V.Icon(icon, 14, Views.V.Res("Text2"));
                mi.Click += (s, e) => a();
                m.Items.Add(mi);
            }
            Item(count == 1 ? Words.Get("Move to Recycle Bin") : string.Format(Words.Get("Move {0} to Recycle Bin"), count.ToString("N0")), "IcTrash", "Del", recycle);
            if (review != null) Item(Words.Get("Review deletion options…"), "IcTrash", "", review);
            Item(count == 1 ? Words.Get("Delete permanently…") : string.Format(Words.Get("Delete {0} permanently…"), count.ToString("N0")), "IcClose", "Shift+Del", delete);
        }

        /// <summary>A "Delete…" button was clicked: the two ways, in a menu at the button.  Each still asks before
        /// anything goes.</summary>
        public static void DeleteMenu(System.Windows.Controls.Primitives.ButtonBase at, int count, Action recycle, Action delete, Action review = null) => ButtonMenu.Toggle(at, () =>
        {
            var m = new ContextMenu();
            AddDeleteItems(m, count, recycle, delete, review: review);
            return m;
        });

        /// <summary>Starts an app's own uninstaller, after a question that says how it goes.</summary>
        /// <param name="bytes">What it uses, where that is known.</param>
        internal static void Uninstall(MainWindow main, Core.Programs.InstalledApp app, long bytes)
        {
            if (!app.UninstallInLauncher && !AskToUninstall(main, app, bytes)) return;
            string err = Core.Programs.InstalledApps.Uninstall(app, Words.Get);
            if (err != null) { Dialogs.Error(main, Words.Get("Could not uninstall"), err); return; }
            main.Toast(app.UninstallInLauncher ? app.HowUninstalledIn(Words.Get)
                : string.Format(Words.Get("Started the uninstaller for {0}. SpaceTide updates its lists and charts when it finishes."), app.Name));
            UninstallWatcher.Watch(app, ours: true);
        }

        internal static bool AskToUninstall(Window owner, Core.Programs.InstalledApp app, long bytes) =>
            Dialogs.Confirm(owner, string.Format(Words.Get("Uninstall {0}?"), app.Name), app.HowUninstalledIn(Words.Get) +
                (bytes > 0 && app.EditionFolder.Length == 0 && !app.SharesFolder ? " " + string.Format(Words.Get("It uses about {0}."), Format.Bytes(bytes)) : "") +
                "\n\n" + Words.Get("SpaceTide updates the charts after the uninstall finishes."), Words.Get("Uninstall"), danger: true, review: app.IsStore);

        /// <summary>A paragraph more for a question about deleting for good, when a drive these are on is an SSD that
        /// erases what is deleted: "cannot be undone" then also means that no recovery program will help.  Empty on
        /// any other drive.</summary>
        public static string ErasedNote(IEnumerable<string> paths)
        {
            // (cut from the text: Path.GetPathRoot refuses a name Linux wrote, and a network path has no such drive)
            string note = paths.Select(p => p.Length > 2 && p[1] == ':' ? p.Substring(0, 3) : "").Distinct(StringComparer.OrdinalIgnoreCase).Where(p => p.Length > 0)
                               .Select(Core.Recover.TrimStatus.DeleteNote).FirstOrDefault(n => n != null);
            return note == null ? "" : "\n\n" + Words.Get(note);
        }
    }
}
