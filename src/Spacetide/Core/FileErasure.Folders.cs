using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;

namespace Spacetide.Core
{
    internal static partial class FileErasure
    {
        internal static Target PreviewFolder(FileTree tree, int node, string path)
        {
            CheckLocalPath(path);
            var stamp = ScannedDelete.Review(tree, node, path, exactLocation: true);
            CheckFolderKind(File.GetAttributes(Organize.Organizer.Long(path)));
            return Target.Preview(path, stamp, tree, node);
        }

        internal static Target ReviewFolder(string path, ScannedDelete.Stamp? selected = null,
            ScanProgress progress = null, CancellationToken stop = default)
        {
            stop.ThrowIfCancellationRequested();
            path = path.TrimEnd('\\');
            CheckLocalPath(path);
            string why = Safety.WhyKept(path, folder: true);
            if (why != null) throw new IOException(why);
            if (selected is ScannedDelete.Stamp queued)
            {
                // Use the stamp from the start of this read for retries. A change before this read only
                // affects the totals on the confirmation, provided it is still the same folder.
                using var h = Open(path, 0, Native.FILE_SHARE_ALL, folder: true);
                if (!RawFiles.GetFileInformationByHandle(h, out var info)) throw new Win32Exception();
                CheckFolderKind((FileAttributes)info.Attributes);
                CheckOriginalLocation(path, h, "folder");
                var current = new ScannedDelete.Stamp(info);
                if (!queued.IdentifiesSameObject(current))
                    throw new IOException("A different folder is now at this path. Refresh the scan and select it again.");
                selected = current;
            }
            else CheckFolderKind(File.GetAttributes(Organize.Organizer.Long(path)));

            var options = new ScanOptions
            {
                Path = path, KeepRefreshState = false, Method = ScanMethod.Enumerate, RequireCompleteListing = true,
                Metric = SizeMetric.Logical
            };
            progress ??= new ScanProgress();
            for (int attempt = 0; ; attempt++)
            {
                // Keep a private index of the names and identities accepted into this queue.
                progress.Phase = "Starting";
                Interlocked.Exchange(ref progress.Files, 0);
                Interlocked.Exchange(ref progress.Dirs, 0);
                Interlocked.Exchange(ref progress.Bytes, 0);
                Interlocked.Exchange(ref progress.Errors, 0);
                var tree = ScanEngine.Scan(options, progress, stop);
                if (tree.DeniedCount > 0 || tree.OrphanCount > 0)
                    throw new IOException("The folder could not be read in full. Try a folder inside it that can be opened.");
                var reviewed = ScannedDelete.ReviewFolderRoot(tree, path);
                if (selected == null || selected.Value.Matches(reviewed)) return Target.Reviewed(path, tree, reviewed);
                if (!selected.Value.IdentifiesSameObject(reviewed))
                    throw new IOException("A different folder is now at this path. Refresh the scan and select it again.");
                if (attempt != 0)
                    throw new IOException("The folder changed while SpaceTide was reviewing it. Add it again when it stops changing.");
                // A write can change the directory timestamp during the read. Retry only for the same directory.
                selected = reviewed;
            }
        }

        static void CheckFolderKind(FileAttributes attributes)
        {
            if ((attributes & FileAttributes.Directory) == 0 ||
                (attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.System)) != 0)
                throw new IOException("Choose an ordinary local folder at its original location.");
        }

        internal static void CheckFolder(Target target, CancellationToken stop)
        {
            var tree = target.Folder;
            if (IgnoredPaths.Current.Block(target.Path, true) is string reason) throw new IOException(reason);
            if (tree == null) throw new IOException("Review the current folder contents before deleting it.");
            if (!target.Stamp.Matches(ScannedDelete.ReviewFolderRoot(tree, target.Path)))
                throw new IOException("The folder changed since review. Remove it from the list and add it again.");
            ScannedDelete.CheckRecycleContents(tree, tree.Root, target.Path, stop, exactLocation: true);
        }

        /// <param name="rest">What is still there of a folder that went in part, reviewed: the same names without those that
        /// are gone, so a second try takes them and refuses what somebody else changed.  Null when all went or nothing did.</param>
        internal static FastDelete.Result RemoveFolder(Target target, Writer writer, FastDelete.Progress progress, CancellationToken stop, out Target rest)
        {
            rest = null;
            CheckFolder(target, stop);
            var tree = target.Folder;
            var went = new bool[tree.Count];
            Action<int, string> erase = writer == null ? null : (node, path) =>
            {
                try { writer.RemoveFromScan(tree, node, path, stop); }
                catch (IOException) when (writer.Damaged)
                {
                    // (written to by this run, not changed by somebody else: a second try takes it)
                    if (AfterDamage(path, tree.IdentityOf(node), tree.Size[node]) is Target now) tree.Modified[node] = now.Modified;
                    throw;
                }
            };
            var result = ScannedDelete.Remove(tree, tree.Root, target.Path, target.Stamp, progress, stop,
                writer == null ? FastDelete.DefaultThreads(target.Path) : 1, exactLocation: true, eraseFile: erase, went: went);
            if (result.RootRemoved) return result;
            var gone = new List<int>();   // (what was in a folder that went goes with it)
            for (int i = 0; i < went.Length; i++)
                if (went[i] && !went[tree.Parent[i]]) gone.Add(i);
            if (gone.Count == 0) return result;
            tree.RemoveMany(gone);
            try { rest = Target.Reviewed(target.Path, tree, ScannedDelete.ReviewFolderRoot(tree, target.Path)); }
            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException) { }   // (then it is refused as changed)
            return result;
        }

        /// <summary>A file this run wrote to and could not delete, as it is now; null when it is not that file any more.</summary>
        internal static Target AfterDamage(string path, long id, long bytes)
        {
            try { return Review(path) is Target now && now.Id == id && now.Bytes == bytes ? now : null; }
            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException) { return null; }
        }

        /// <summary>Whether an item of a scan holds anything it did not hold in an earlier one, or that is not as it was there.</summary>
        internal static bool HoldsMore(FileTree now, int node, FileTree before, int was)
        {
            bool Other(int a, int b) => now.IsDir(a) != before.IsDir(b) || now.IdentityOf(a) is long id && before.IdentityOf(b) is long old && id != old && id != 0 && old != 0 ||
                !now.IsDir(a) && (now.Size[a] != before.Size[b] || now.Modified[a] != before.Modified[b]);
            if (Other(node, was)) return true;
            var pending = new Stack<(int Now, int Before)>();
            var known = new Dictionary<string, int>(StringComparer.Ordinal);
            pending.Push((node, was));
            while (pending.Count > 0)
            {
                var folder = pending.Pop();
                if (!now.IsDir(folder.Now)) continue;
                known.Clear();
                foreach (int child in before.Children(folder.Before)) known[before.GetName(child)] = child;
                foreach (int child in now.Children(folder.Now))
                {
                    if (!known.TryGetValue(now.GetName(child), out int same) || Other(child, same)) return true;
                    pending.Push((child, same));
                }
            }
            return false;
        }
    }
}
