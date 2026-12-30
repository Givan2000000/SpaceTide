using System;
using System.Collections.Generic;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>The file tool and the Explorer window report the same work, including partial moves.</summary>
    internal static class CopyStatus
    {
        /// <summary>What a file counts for on the bar beside its bytes: making one takes about as long as writing this
        /// much (measured: some 12,000 small files a second where data goes at 2 GB/s).</summary>
        const long FileWeight = 128 << 10;

        /// <summary>
        /// A transfer whose window may close by itself at the end (unless the report is kept open): it did all it was
        /// asked and has nothing to tell. A file skipped, failed or left, a note to read, or a file skipped with Skip this
        /// file keeps the report, so what was not copied is said.
        /// </summary>
        internal static bool Clean(CopyResult r) =>
            !r.Stopped && r.Failed + r.Kept + r.Skipped + r.LinksLeft + r.StreamsLost == 0 && r.TakenOff == 0 &&
            r.DatesLeft == 0 && r.ErrorCount == 0;

        /// <summary>What the write check of a copy that finished early found (WriteCheck): the files the drive refused,
        /// each its path, a line break and why.</summary>
        internal static (string Summary, string Details) Unwritten(List<string> failed)
        {
            const int Listed = 20;
            string summary = Words.Get("Some copies did not reach the drive");
            var details = new System.Text.StringBuilder(string.Format(Words.Get("{0} could not be written to the drive after the copy finished. Copy them again, and check the drive."),
                ToolList.Count(failed.Count, "file", "files")));
            for (int i = 0; i < failed.Count && i < Listed; i++) details.Append("\n\n").Append(failed[i]);
            if (failed.Count > Listed) details.Append("\n\n").Append(string.Format(Words.Get("… and {0} more."), (failed.Count - Listed).ToString("N0")));
            return (summary, details.ToString());
        }

        internal static string VerificationLabel(bool move) =>
            Words.Get(move ? "Verify moves between drives" : "Verify all files after copying");

        /// <summary>What a transfer that has ended is called, in its window and in the list of transfers.</summary>
        internal static string Title(CopyResult r) =>
            Words.Get(r.Stopped ? "Stopped" : r.Failed + r.Kept + r.Skipped + r.LinksLeft + r.StreamsLost > 0 ? "Review the results" :
                r.Move ? "Move complete" : r.Verified && r.Files > 0 ? "Verified" : "Copy complete");

        /// <summary>
        /// The speed of a transfer's last few seconds, not of all of it so far: when it changes, as when other transfers
        /// on the drive stop or start, the speed shown follows within moments instead of creeping toward it.
        /// </summary>
        internal sealed class Recent
        {
            const double Window = 5;
            readonly RecentSamples<(long Bytes, long Files)> _samples = new RecentSamples<(long, long)>();
            long _bytes, _files;
            int _phase = -1;

            internal (double Bytes, double Files) Rate(int phase, double seconds, long bytes, long files)
            {
                if (phase != _phase || seconds < _samples.LastTime || bytes < _bytes || files < _files)
                {
                    _samples.Clear();
                    _phase = phase;
                }
                _bytes = bytes;
                _files = files;
                ref readonly var first = ref _samples.Add(seconds, (bytes, files), Window);
                double span = seconds - first.Seconds;
                // (its first second: the speed so far)
                return span < 1 ? (bytes / seconds, files / seconds) :
                    ((bytes - first.Value.Bytes) / span, (files - first.Value.Files) / span);
            }
        }

        /// <summary>What the window says of a transfer now, and its speed in bytes a second (<c>Rate</c>, for its graph).</summary>
        internal static (string Title, double Fraction, string Count, string Speed, double Rate) Read(CopyPlan plan, CopyProgress progress,
            TimeSpan active, Recent recent = null)
        {
            int phase = progress.Phase;
            bool verifying = phase == 4;
            string of = Words.Get("of");
            long files = verifying ? progress.FilesChecked() : progress.Files();
            if (phase == 3)
                return (Words.Get("Removing the originals"), -1, $"{progress.Removed():N0} {of} {ToolList.Count(files, "file", "files", of: true)}", "", 0);
            long bytes = verifying ? progress.Checked() : progress.Bytes();
            long total = verifying ? progress.VerifyFiles : plan.Files + plan.Kept;
            // items taken off on the way take what they hold off the total, so the bar and the time left follow
            long size = verifying ? progress.VerifyBytes : plan.Bytes - progress.Dropped();
            if (verifying) active = progress.VerificationTime();
            double seconds = Math.Max(0.05, active.TotalSeconds);
            var (perSecond, filesPerSecond) = recent?.Rate(phase, seconds, bytes, files) ?? (bytes / seconds, files / seconds);
            string speed = Speed(perSecond, filesPerSecond, files);
            double fraction = (bytes + (double)files * FileWeight) / Math.Max(1, size + (double)total * FileWeight);
            string title = Words.Get(verifying ? "Verifying" : phase == 2 ? "Finishing" : plan.Move ? "Moving" : "Copying");
            return (title, plan.WholeFolders > 0 && total == 0 ? -1 : Math.Min(1, fraction), Tally(files, total, bytes, size, verifying),
                speed, perSecond);
        }

        /// <summary>"350 MB/s", or "1,200 files/s" while there is little in them.</summary>
        internal static string Speed(double bytesPerSecond, double filesPerSecond, long files) =>
            bytesPerSecond >= 1 << 20 ? $"{Format.Bytes((long)bytesPerSecond)}/s" : files > 0 ? $"{filesPerSecond:N0} {Words.Counted((long)(filesPerSecond + 0.5), "file", "files")}/s" : "";

        // "12,345 of 23,456 files done, 1.2 GB of 4.5 GB" (or checked)
        internal static string Tally(long files, long total, long bytes, long size, bool checking = false) =>
            string.Format(Words.Get(checking
                    ? total == 1 ? "{0} of {1} file checked" : "{0} of {1} files checked"
                    : total == 1 ? "{0} of {1} file done" : "{0} of {1} files done"),
                files.ToString("N0"), total.ToString("N0")) + $", {Format.Bytes(bytes)} {Words.Get("of")} {Format.Bytes(size)}";

        /// <summary>
        /// What a finished transfer's window says, in the places its progress had: the window stays as it was while it
        /// copied, and only its words change. How far it got, as the count said while it ran; its speed on average while
        /// it copied; how long it took, its check of the copies after copying included; and what there is to read below
        /// them: the check of the copies, notes and problems, and their details.
        /// </summary>
        internal static (string Count, string Speed, string Took, string Notes, string Details) Ended(CopyResult r, CopyPlan plan,
            CopyProgress progress, TimeSpan took)
        {
            var checking = progress.Phase == 4 ? progress.VerificationTime?.Invoke() ?? TimeSpan.Zero : TimeSpan.Zero;
            string count = "";
            if (plan != null)
            {
                // (the bar counts a file that failed as passed; what is said at the end is what arrived)
                long arrived = r.Files + r.Moved + r.Skipped + r.TakenOff, bytes = progress.Bytes();
                if (r.Failed > r.VerificationFailures) bytes = Math.Max(0, bytes - plan.FailedBytes());
                count = Tally(arrived, plan.Files + plan.Kept, bytes, plan.Bytes - progress.Dropped(), false);
            }
            double copying = (took - checking).TotalSeconds;
            string speed = r.Bytes >= 1 << 20 && copying >= 0.05 ? string.Format(Words.Get("{0} on average"), Format.Bytes((long)(r.Bytes / copying)) + "/s") : "";
            string tookText = Format.Duration(took);
            // (the count and the time are said above; below, what else there is)
            if (r.Failed > 0)
            {
                var (summary, problems) = Describe(r, took, headed: true);
                return (count, speed, tookText, summary, problems);
            }
            var said = new List<string>();
            if (r.Verified && !r.Stopped && r.Files > 0 && r.Checked >= r.Bytes && r.StreamsLost == 0)
                said.Add(checking > TimeSpan.Zero ? string.Format(Words.Get("Every copy was verified in {0}."), Format.Duration(checking))
                    : Words.Get("Every copy was verified."));
            said.AddRange(Notes(r));
            if (said.Count == (r.NoAnswer ? 1 : 0))
                said.Add(Words.Get(r.Stopped ? "Files already copied or moved stay in the destination. The rest stay in their original folders."
                    : r.Move ? "Every file was moved." : "Every file was copied."));
            string details = r.Kept + r.StreamsLost > 0 ? string.Join("\n\n", Errors(r)) : null;
            return (count, speed, tookText, string.Join(" ", said), string.IsNullOrEmpty(details) ? null : details);
        }

        /// <param name="headed">Whether a heading above it already says that the transfer was stopped (the copy windows'
        /// report): then the summary does not say it again.</param>
        internal static (string Summary, string Details) Describe(CopyResult r, TimeSpan took, bool headed = false)
        {
            bool move = r.Move;
            long gone = r.Moved + r.Removed;
            string amount = move && gone == 0 && r.FoldersMoved > 0
                ? ToolList.Count(r.FoldersMoved, "folder", "folders")
                : ToolList.Count(move ? gone : r.Files, "file", "files");
            if (move && gone > 0 && r.FoldersMoved > 0)
                amount += ", " + ToolList.Count(r.FoldersMoved, "whole folder", "whole folders");
            if (r.Bytes > 0) amount += " (" + Format.Bytes(r.Bytes) + ")";
            string done = string.Format(Words.Get(move ? "Moved {0} in {1}." : "Copied {0} in {1}."), amount, Format.Duration(took));
            if (r.Verified && !r.Stopped && r.Files > 0 && r.Checked >= r.Bytes && r.Failed == 0 && r.StreamsLost == 0)
                done += " " + Words.Get("Every copy was verified.");
            if (r.Stopped && !headed) done = Words.Get("Stopped") + ". " + done;
            var notes = Notes(r);
            if (r.Failed == 0 && r.Kept == 0 && r.StreamsLost == 0)
                return (done + (notes.Count > 0 ? " " + string.Join(" ", notes) : ""), null);
            long notCopied = r.Failed - r.VerificationFailures;
            string failed = notCopied == 0 ? "" : !move
                ? Counted(notCopied, "1 item could not be copied.", "{0} items could not be copied.")
                : Counted(notCopied, "1 item could not be moved and is still in its original folder.", "{0} items could not be moved and are still in their original folders.");
            if (r.VerificationFailures > 0)
            {
                if (notCopied > 0) notes.Add(failed);
                failed = Words.Get("Verification failed. Files were left in place.");
            }
            if (r.Failed > 0) notes.Insert(0, done);
            notes.AddRange(Errors(r));
            notes.RemoveAll(string.IsNullOrEmpty);
            return (r.Failed > 0 ? failed : done, string.Join("\n\n", notes));
        }

        // What else a finished transfer has to say: what it skipped, took off or left, and what it could not keep.
        internal static List<string> Notes(CopyResult r)
        {
            bool move = r.Move;
            var notes = new List<string>();
            if (r.Skipped > 0) notes.Add(string.Format(Words.Get("Skipped {0} to keep the existing files."),
                ToolList.Count(r.Skipped, "file", "files")));
            if (r.TakenOff > 0) notes.Add(string.Format(Words.Get(move ? "Removed from the list, so not moved: {0}." : "Removed from the list, so not copied: {0}."),
                ToolList.Count(r.TakenOff, "file", "files")));
            if (r.KeptByStop > 0) notes.Add(Counted(r.KeptByStop, "1 file was copied, but the original was kept, because the move was stopped.",
                "{0} files were copied, but the originals were kept, because the move was stopped."));
            if (r.KeptLocked > 0 && !Core.Elevation.IsAdministrator) notes.Add(Words.Get("Needs administrator rights."));
            if (r.Kept > r.KeptByStop + r.KeptLocked)
                notes.Add(Counted(r.Kept - r.KeptByStop - r.KeptLocked, "1 file was copied, but the original was kept: a program is using it, or it changed during the move.",
                    "{0} files were copied, but the originals were kept: a program is using them, or they changed during the move."));
            if (r.LinksLeft > 0) notes.Add(Counted(r.LinksLeft, "1 link to another folder was not followed.", "{0} links to other folders were not followed."));
            if (r.StreamsLost > 0)
                notes.Add(Counted(r.StreamsLost, "1 file lost its extra data, because the destination drive does not support such data.",
                    "{0} files lost their extra data, because the destination drive does not support such data."));
            if (r.DatesLeft > 0) notes.Add(Counted(r.DatesLeft, "The original's dates could not be set on 1 copy.", "The original's dates could not be set on {0} copies."));
            if (r.UndoNotSaved) notes.Add(Words.Get("This move cannot be undone: its undo record could not be saved."));
            if (r.NoAnswer) notes.Add(Words.Get("The drive or server did not answer."));
            return notes;
        }

        // Why, for the first few that went wrong, and how many more there were.
        static List<string> Errors(CopyResult r)
        {
            int count = Math.Min(12, r.Errors.Count);
            var errors = new List<string>(count + 1);
            for (int i = 0; i < count; i++) errors.Add(Sentence(r.Errors[i]).Replace("\n", "\n    "));
            if (r.ErrorCount > errors.Count) errors.Add(string.Format(Words.Get("… and {0} more."), (r.ErrorCount - errors.Count).ToString("N0")));
            return errors;
        }

        static string Counted(long count, string one, string many) =>
            count == 1 ? Words.Get(one) : string.Format(Words.Get(many), count.ToString("N0"));

        /// <summary>Why something was not copied, moved, renamed or put back, as Core gives it in English (it compares
        /// some of these), in the reader's language: each line on its own (a path stays as it is), Windows' own words
        /// left as Windows gave them.  The file tools and the Explorer window all say it this way.</summary>
        internal static string Reason(string text) => SafetyReasons.Say(text, Words.Get, Reasons);

        /// <summary>The same where it stands by itself, not behind a path or in a sentence.</summary>
        internal static string Sentence(string text) => Words.Sentence(Reason(text));

        // Core's reasons with something put in: true where what is put in may itself be a reason (or Windows' words).
        // The ones that start with what is put in come last, so that a longer start is found first.
        internal static readonly (string Template, bool Nested)[] Reasons =
        {
            ("the new name is one Windows keeps for itself ({0})", false),
            ("the folder name is one Windows keeps for itself ({0})", false),
            ("where it would go: {0}", true),
            ("the original could not be protected from changes during the move: {0}", true),
            ("this file could not be copied: {0}", true),
            ("the copy could not be opened to confirm that it was saved ({0}), so the original was kept", true),
            ("the copy could not be made read-only ({0}), so the original was kept", true),
            ("the drive did not confirm that the copy is saved ({0}), so the original was kept", true),
            ("the destination drive does not support the extra data stored with this file ({0}), so the original was kept", false),
            ("the copy's timestamps could not be preserved: {0}", true),
            ("the copy could not be renamed to its final name: {0}", true),
            ("copied, but the original could not be removed ({0}), so both were kept", true),
            (Core.Organize.UndoLog.Ended, true),
            (Core.Organize.UndoLog.NoWayBack, true),
            ("The undo record at line {0} could not be read.", false),
            ("The history record could not be marked as undone. {0}", false),
            ("Windows answered 0x{0}", false),
            ("This folder could not be listed: {0}", true),
            ("This file could not be opened: {0}", true),
            ("This file could not be read: {0}", true),
            ("The copy could not be written: {0}", true),
            ("This file could not be copied: {0}", true),
            ("This file could not be moved: {0}. It is still in its original folder.", true),
            ("Space for the copy could not be allocated: {0}", true),
            ("The existing file could not be replaced: {0}", true),
            ("This file was copied, but the original was kept: {0}", true),
            ("The copy could not be created: {0}", true),
            ("The copy could not be opened to check it: {0}", true),
            ("The finished copy could not be renamed to its final name: {0}", true),
            ("The drive could not finish writing the copy: {0}", true),
            ("The new file could not be checked or protected from changes: {0}", true),
            ("The extra data stored with this file could not be read: {0}", true),
            ("The destination drive does not support the extra data stored with this file ({0}).", false),
            ("The destination drive does not support the extra data stored with this file ({0}).", false),
            ("The extra data stored with this file ({0}) could not be read: {1}", true),
            ("The extra data stored with this file ({0}) could not be written: {1}", true),
            ("The extra data stored with this file ({0}): {1}", true),
            ("The destination folder could not be created: {0}", true),
            ("Its folder could not be opened: {0}", true),
            ("This folder could not be created: {0}", true),
            ("This folder could not be moved: {0}", true),
            ("This folder was kept. {0}", true),
            ("All {0} originals were kept.", false),
            ("The drive did not confirm that the copies were saved ({0}). {1}", true),
            ("Verification failed: {0}", true),
            ("the copy could not be protected from changes: {0}.", true),
            ("This needs {0}, but only {1} is free on the destination drive.", false),
            ("This could not be opened. Check that it still exists and try again: {0}", false),
            ("A selected item changed while waiting. Select it again: {0}", false),
            ("Could not change File Explorer’s menu. {0}", true),
            ("{0} works only on the Rename page, because only that page reads the details inside each file", false),
            ("{0}: its original folder must be restored first", false),
            ("{0}: this file no longer exists", false),
            ("{0}: this folder no longer exists", false),
            ("{0}: this file was changed or replaced since then", false),
            ("{0}: this folder was changed or replaced since then", false),
            ("{0}: its drive is not connected", false),
            ("{0}: the undo record has an invalid file size", false),
            ("{0}: the Undo record does not clearly identify this file", false),
            ("{0}: Undo cannot tell for certain which item belongs here", false),
            ("{0}: a folder rename must stay in its original location", false),
            ("{0}: in the Recycle Bin. Restore it first, then undo again.", false),
            ("{0}: a later change must be undone first, but that change cannot be undone. {1}", true),
            ("{0}: a later change must be undone first, but that change cannot be undone", false),
            ("{0}: its old name is now taken", false),
            ("{0}: its old name is now taken.", false),
            ("{0}: the copy could not be protected from changes during the undo", false),
            ("{0}: the copy and the original no longer match, so both were kept", false),
            ("{0}: the original location or the current location is unavailable or protected.", false),
            ("{0}: missing, in use or changed since the move.", false),
            ("{0}: the contents of this folder changed after the move.", false),
            ("{0}: the original drive or folder changed.", false),
            ("{0}: could not restore the original name.", false),
            ("{0}. The link was created and the original copy is at {1}", true),
            ("{0}. The original copy is at {1}", true),
            ("Overwriting started. The file may be partly or fully overwritten and still at its path. {0}", true),
            ("{0}: {1}", true),   // a path and why it stayed (a path has no ": " in it)
        };
    }
}
