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
            readonly Queue<(double Seconds, long Bytes, long Files)> _samples = new Queue<(double, long, long)>();
            (double Seconds, long Bytes, long Files) _last;
            int _phase = -1;

            internal (double Bytes, double Files) Rate(int phase, double seconds, long bytes, long files)
            {
                if (phase != _phase || _samples.Count > 0 && (seconds < _last.Seconds || bytes < _last.Bytes || files < _last.Files))
                {
                    _samples.Clear();
                    _phase = phase;
                }
                _samples.Enqueue(_last = (seconds, bytes, files));
                while (_samples.Count > 1 && seconds - _samples.Peek().Seconds > Window) _samples.Dequeue();
                var first = _samples.Peek();
                double span = seconds - first.Seconds;
                // (its first second: the speed so far)
                return span < 1 ? (bytes / seconds, files / seconds) : ((bytes - first.Bytes) / span, (files - first.Files) / span);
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
                return (Words.Get("Removing the originals"), -1, $"{progress.Removed():N0} {of} {ToolList.Count(files, "file", "files")}", "", 0);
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
            bytesPerSecond >= 1 << 20 ? $"{Format.Bytes((long)bytesPerSecond)}/s" : files > 0 ? $"{filesPerSecond:N0} {Words.Get("files")}/s" : "";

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
                said.Add(checking > TimeSpan.Zero ? string.Format(Words.Get("Read-back verification passed in {0}."), Format.Duration(checking))
                    : Words.Get("Read-back verification passed."));
            said.AddRange(Notes(r));
            if (said.Count == (r.NoAnswer ? 1 : 0))
                said.Add(Words.Get(r.Stopped ? "Files already copied or moved stay where they are now, and the rest are left where they were."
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
                done += " " + Words.Get("Read-back verification passed.");
            if (r.Stopped && !headed) done = Words.Get("Stopped") + ". " + done;
            var notes = Notes(r);
            if (r.Failed == 0 && r.Kept == 0 && r.StreamsLost == 0)
                return (done + (notes.Count > 0 ? " " + string.Join(" ", notes) : ""), null);
            long notCopied = r.Failed - r.VerificationFailures;
            string failed = notCopied == 0 ? "" : !move
                ? Counted(notCopied, "1 item could not be copied.", "{0} items could not be copied.")
                : Counted(notCopied, "1 item could not be moved, and stayed where it was.", "{0} items could not be moved, and stayed where they were.");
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
            if (r.Skipped > 0) notes.Add(string.Format(Words.Get("Skipped {0} to keep the files already there."),
                ToolList.Count(r.Skipped, "file", "files")));
            if (r.TakenOff > 0) notes.Add(string.Format(Words.Get(move ? "Removed from this run, so not moved: {0}." : "Removed from this run, so not copied: {0}."),
                ToolList.Count(r.TakenOff, "file", "files")));
            if (r.KeptByStop > 0) notes.Add(Counted(r.KeptByStop, "1 original was copied but not removed, because the move was stopped.",
                "{0} originals were copied but not removed, because the move was stopped."));
            if (r.Kept > r.KeptByStop)
                notes.Add(Counted(r.Kept - r.KeptByStop, "1 original was copied but not removed: a program has it open, or it changed meanwhile.",
                    "{0} originals were copied but not removed: a program has them open, or they changed meanwhile."));
            if (r.LinksLeft > 0) notes.Add(Counted(r.LinksLeft, "1 link to another folder was not followed.", "{0} links to other folders were not followed."));
            if (r.StreamsLost > 0)
                notes.Add(Counted(r.StreamsLost, "1 file lost data stored beside it, which the drive written to cannot keep.",
                    "{0} files lost data stored beside them, which the drive written to cannot keep."));
            if (r.DatesLeft > 0) notes.Add(Counted(r.DatesLeft, "1 copy could not be given the original's dates.", "{0} copies could not be given the original's dates."));
            if (r.UndoNotSaved) notes.Add(Words.Get("This move cannot be undone: its undo record could not be saved."));
            if (r.NoAnswer) notes.Add(Words.Get("The drive or server did not answer."));
            return notes;
        }

        // Why, for the first few that went wrong, and how many more there were.
        static List<string> Errors(CopyResult r)
        {
            int count = Math.Min(12, r.Errors.Count);
            var errors = new List<string>(count + 1);
            for (int i = 0; i < count; i++) errors.Add(Reason(r.Errors[i]).Replace("\n", "\n    "));
            if (r.ErrorCount > errors.Count) errors.Add(string.Format(Words.Get("… and {0} more."), (r.ErrorCount - errors.Count).ToString("N0")));
            return errors;
        }

        static string Counted(long count, string one, string many) =>
            count == 1 ? Words.Get(one) : string.Format(Words.Get(many), count.ToString("N0"));

        /// <summary>Why something was not copied, moved, renamed or put back, as Core gives it in English (it compares
        /// some of these), in the reader's language: each line on its own (a path stays as it is), Windows' own words
        /// left as Windows gave them.  The file tools and the Explorer window all say it this way.</summary>
        internal static string Reason(string text) => SafetyReasons.Say(text, Words.Get, Reasons);

        // Core's reasons with something put in: true where what is put in may itself be a reason (or Windows' words).
        // The ones that start with what is put in come last, so that a longer start is found first.
        internal static readonly (string Template, bool Nested)[] Reasons =
        {
            ("the new name is one Windows keeps for itself ({0})", false),
            ("the folder name is one Windows keeps for itself ({0})", false),
            ("where it would go: {0}", true),
            ("the original could not be held for the move: {0}", true),
            ("it could not be copied: {0}", true),
            ("the copy could not be opened to write it through to the drive ({0}) - the original is untouched", true),
            ("the copy could not be made read-only again ({0}) - the original is untouched", true),
            ("the copy could not be written through to the drive ({0}) - the original is untouched", true),
            ("the drive it goes to cannot keep the data stored beside it ({0}) - the original is untouched", false),
            ("the copy's timestamps could not be preserved: {0}", true),
            ("the copy could not be given its name: {0}", true),
            ("copied, but the original could not be removed ({0}) - both are there", true),
            (Core.Organize.UndoLog.Ended, true),
            (Core.Organize.UndoLog.NoWayBack, true),
            ("The undo record at line {0} could not be read.", false),
            ("The history record could not be marked as undone. {0}", false),
            ("Windows answered 0x{0}", false),
            ("This folder could not be listed: {0}", true),
            ("It could not be opened: {0}", true),
            ("It could not be read: {0}", true),
            ("It could not be written: {0}", true),
            ("It could not be copied: {0}", true),
            ("It could not be moved: {0}. It is where it was.", true),
            ("It could not be given its length: {0}", true),
            ("It could not replace the file that is there: {0}", true),
            ("It was copied, and the original was kept: {0}", true),
            ("The copy could not be made: {0}", true),
            ("The copy could not be opened to check it: {0}", true),
            ("The finished copy could not be given its name: {0}", true),
            ("The drive could not finish writing the copy: {0}", true),
            ("The new file could not be identified or held: {0}", true),
            ("The data stored beside the file could not be listed: {0}", true),
            ("The destination cannot keep data stored beside this file ({0}).", false),
            ("The drive it goes to cannot keep what is stored beside it ({0}).", false),
            ("What is stored beside it ({0}) could not be read: {1}", true),
            ("What is stored beside it ({0}) could not be written: {1}", true),
            ("What is stored beside it ({0}): {1}", true),
            ("Its folder could not be made: {0}", true),
            ("Its folder could not be opened: {0}", true),
            ("This folder could not be made: {0}", true),
            ("This folder could not be moved: {0}", true),
            ("This folder was kept. {0}", true),
            ("All {0} originals were kept.", false),
            ("The drive did not confirm that the copies are safely on it ({0}). {1}", true),
            ("Verification failed: {0}", true),
            ("the copy could not be held: {0}.", true),
            ("This needs {0}, and {1} is free where it goes.", false),
            ("Cannot confirm the queued location. Check it and try again: {0}", false),
            ("A selected item changed while waiting. Select it again: {0}", false),
            ("Could not change File Explorer’s menu. {0}", true),
            ("{0} is for the Rename page, which reads what each file says of itself", false),
            ("{0}: its containing folder still needs to be restored", false),
            ("{0}: the undo record has an invalid file size", false),
            ("{0}: invalid file identity in the undo record", false),
            ("{0}: the undo record cannot verify which item belongs here", false),
            ("{0}: a folder rename must stay in its original location", false),
            ("{0}: no longer there", false),
            ("{0}: changed since or was replaced", false),
            ("{0}: something has its old name now", false),
            ("{0}: something has its old name now.", false),
            ("{0}: the copy could not be held for undo", false),
            ("{0}: the copy and the original are no longer the same - both kept", false),
            ("{0}: the original location or the current location is unavailable or protected.", false),
            ("{0}: missing, in use or changed since the move.", false),
            ("{0}: something inside this folder changed after the move.", false),
            ("{0}: the original drive or folder changed.", false),
            ("{0}: could not restore the original name.", false),
            ("{0}. The link was created and the original copy is at {1}", true),
            ("{0}. The original copy is at {1}", true),
            ("Overwriting started. The file may be partly or fully overwritten and still at its path. {0}", true),
            ("{0}: {1}", true),   // a path and why it stayed (a path has no ": " in it)
        };
    }
}
