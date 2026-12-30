using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        internal bool Ignore(IEnumerable<string> paths)
        {
            var before = Settings.Current.Exclusions;
            var next = new IgnoredPaths(before.Paths.Concat(paths));
            int added = next.Paths.Length - before.Paths.Length;
            if (added == 0)
            {
                Toast(Words.Get("No new paths to ignore. See Settings → Ignore list."));
                return false;
            }
            if (!SetExclusions(next)) return false;
            var mine = next.Paths.Except(before.Paths).ToArray();
            Toast(string.Format(Words.Get("Ignored: {0}"), added == 1 ? Pins.NameOf(mine[0]) : ToolList.Count(added, "path", "paths")),
                Words.Get("Undo"), () => SetExclusions(new IgnoredPaths(Settings.Current.Exclusions.Paths.Except(mine))), kind: NoteKind.Done);
            return true;
        }

        /// <summary>What the ignore list leaves out of the open scan, "Ignore list: 1,204 files (3.2 GB) hidden"; null where it is nothing.</summary>
        internal static string Ignored => !(AppState.I.Tree is FileTree { AppliedIgnores: not null, FilteredFiles: > 0 } t) ? null
            : Words.Get("Ignore list") + ": " + HiddenFiles(t.FilteredFiles, t.FilteredBytes);

        internal static string HiddenFiles(int files, long bytes) => files == 1 ? string.Format(Words.Get("1 file ({0}) hidden"), Format.Bytes(bytes))
            : string.Format(Words.Get("{0} files ({1}) hidden"), files.ToString("N0"), Format.Bytes(bytes));

        void IgnoredBtn_Click(object sender, RoutedEventArgs e) => OpenSettings("ignore");

        internal bool SetExclusions(IgnoredPaths rules)
        {
            var settings = Settings.Current;
            var previous = settings.Exclusions;
            settings.Exclusions = rules;
            if (!settings.TrySave())
            {
                settings.Exclusions = previous;
                settings.Apply();
                Toast(Words.Get("Could not save the ignore list. Your previous list is still in use."), kind: NoteKind.Failure);
                return false;
            }
            AppState.I.ApplyExclusions();
            foreach (var other in _deletions)
                if (other != GetView<DeleteFilesView>("delete")) other.ExclusionsChanged();
            foreach (var other in _transfers)
                if (other != GetView<CopyView>("copy")) other.ExclusionsChanged();
            foreach (var page in _views.Values.ToArray())
            {
                if (page is CopyView copy) copy.ExclusionsChanged();
                if (page is DeleteFilesView delete) delete.ExclusionsChanged();
                if (page is RenameView rename) rename.ExclusionsChanged();
                if (page is DuplicatesView duplicates) duplicates.ExclusionsChanged(previous);
                if (page is GrowthView growth) growth.ExclusionsChanged();
                if (page is RecoverView recover) recover.ExclusionsChanged();
                if (page is CleanupView cleanup) cleanup.ExclusionsChanged();
                if (page is CommanderView commander) commander.Refresh();
            }
            return true;
        }
    }
}
