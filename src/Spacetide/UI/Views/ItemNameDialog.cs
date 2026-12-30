using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    /// <summary>Another name for one file or folder, typed as in File Explorer. It is carried out and logged as the Rename page
    /// does it, so Undo and the action log know it.</summary>
    internal static class ItemNameDialog
    {
        /// <summary>Why the item keeps its name; null when it can get another.</summary>
        internal static string WhyNot(FileTree tree, int node, string path)
        {
            if (node == tree.Root || tree.IsSet && tree.Parent[node] == tree.Root)
                return Words.Get("The scan starts at this folder. To rename it, open the folder above it first.");
            var protect = RenameView.Protect();
            if (tree.IsDir(node)) return RenameView.FolderRestriction(tree, node, path, protect.Folders);
            return protect.Files(path) is string why ? RenameView.Kept(why) : tree.Has(node, NodeFlags.System) ? Words.Get("Windows uses this file.") : null;
        }

        /// <summary>The same for an item no scan needs to hold.</summary>
        internal static string WhyNot(string path, bool dir, FolderEntry marks)
        {
            var protect = RenameView.Protect();
            bool system = (marks.Attributes & Native.FILE_ATTRIBUTE_SYSTEM) != 0;
            if (!dir) return protect.Files(path) is string why ? RenameView.Kept(why) : system ? Words.Get("Windows uses this file.") : null;
            return RenameView.FolderRestriction(path, protect.Folders, marks.IsLink, marks.IsCloudOnly, system);
        }

        internal static void Ask(MainWindow main, FileTree tree, int node)
        {
            string path = tree.GetPath(node);
            if (WhyNot(tree, node, path) is string kept) main.Toast(kept);
            else Ask(main, path, tree.IsDir(node));
        }

        /// <param name="then">Told its new name, once it has it.</param>
        internal static void Ask(MainWindow main, string path, bool dir, Action<string> then = null)
        {
            string old = FileTree.NameIn(path), folder = FileTree.FolderOf(path), page = main.CurrentPage;
            var protect = RenameView.Protect();
            // (the names beside it, from the disk: the scan may be older)
            RenameList Read(CancellationToken ct) => RenameView.Added(RenameList.Empty, new[] { path }, Array.Empty<string>(), false, protect.Files, ct, allowDirectories: true, protect.Folders);
            RenameList beside = null;
            bool busy = false;
            NameBox box = null;
            using var stop = new CancellationTokenSource();

            void Look()
            {
                if (busy) return;
                string to = box.Name.Text, bad = Organizer.BadName(to);
                bool taken = bad == null && beside?.Count > 0 && RenamePlan.One(beside, to).State[0] == FileState.Taken;
                string was = Ending(old), next = Ending(to);
                if (bad != null) box.Say(CopyStatus.Sentence(bad), true);
                else if (taken) box.Say(Words.Sentence(Words.Get("this name is taken")), true);
                else if (!dir && !string.Equals(was, next, StringComparison.OrdinalIgnoreCase))
                    box.Say(string.Format(Words.Get("The extension changes from {0} to {1}. The contents stay the same."), Said(was), Said(next)));
                else box.Say(folder);
                box.Rename.IsEnabled = bad == null && !taken && to != old;
            }

            box = new NameBox(main, Words.Get("Rename"), Words.Get("Name"), Look, async (s, e) =>
            {
                string to = box.Name.Text;
                busy = true;
                box.Name.IsEnabled = box.Rename.IsEnabled = false;
                string failed = null, log = null, title = string.Format(Words.Get("Renamed {0} in {1}"), ToolList.Items(1, dir ? 1 : 0), folder);
                try
                {
                    using var turn = main.ScheduleWork(page, string.Format(Words.Get("Renaming {0}"), old), stop.Token, resource: MainWindow.WorkResource.FileChanges, places: () =>
                    {
                        var places = new WorkPlaces();
                        places.Writes(folder, through: true);
                        return places;
                    });
                    box.Say(turn.Waiting ? Words.Get("Queued") : string.Format(Words.Get("Renaming {0}"), old));
                    if (!await turn.Ready) return;
                    FolderWatch.LetGo(new[] { path });
                    (log, failed) = await Task.Run(() =>
                    {
                        var plan = RenamePlan.One(Read(stop.Token), to);
                        string made = RenameRun.Apply(plan, title, new OrganizeRun.Progress(), stop.Token, protect.Folders);
                        return (made, plan.State[0] == FileState.Renamed ? null : plan.Note[0] ?? (plan.State[0] == FileState.Gone ? OrganizeRun.NoLonger(dir) : Words.Get("Windows uses this file.")));
                    });
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    App.WriteCrash("rename one", ex);
                    failed = ex.Message;
                }
                if (failed == null)
                {
                    if (box.Window.IsLoaded) box.Window.Close();
                    then?.Invoke(to);
                    Done(main, page, path, Path.Combine(folder, to), to, log, title, dir);
                    return;
                }
                failed = Words.Sentence(string.Format(Words.Get("not renamed: {0}"), CopyStatus.Reason(failed)));
                if (!box.Window.IsLoaded) { main.Toast(failed, kind: NoteKind.Failure); return; }
                busy = false;
                box.Name.IsEnabled = true;
                Look();
                box.Say(failed, true);
                box.Name.Focus();
            });
            box.Window.Loaded += async (s, e) =>
            {
                box.Name.Text = old;
                box.Name.Focus();
                box.Name.Select(0, dir ? old.Length : old.Length - Ending(old).Length);
                try { beside = await Task.Run(() => Read(stop.Token)); }
                catch (Exception ex) when (ex is OperationCanceledException || ex is IOException || ex is UnauthorizedAccessException) { return; }   // (said when it is renamed)
                Look();
            };
            box.Window.Closed += (s, e) => stop.Cancel();
            box.Show();
        }

        static void Done(MainWindow main, string page, string from, string to, string name, string log, string title, bool dir)
        {
            AppState.I.Follow(from, to);
            main.RefreshAfterFileChanges(new[] { from, to });
            main.Toast(string.Format(Words.Get("Renamed {0}"), name), Words.Get("Undo"), () =>
            {
                AppState.I.Follow(to, from);
                _ = UndoRuns.Moved(main, page, log, title, 1, folders: dir ? 1 : 0, ask: false);
            }, kind: NoteKind.Done);
        }

        /// <summary>The extension with its dot, as File Explorer leaves it out of the selection; nothing where the whole name begins with it.</summary>
        static string Ending(string name) => name.LastIndexOf('.') is > 0 and int dot ? name.Substring(dot) : "";

        static string Said(string ending) => ending.Length > 1 ? ending : Words.Get("(no extension)");
    }
}
