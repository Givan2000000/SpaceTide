using System;
using System.Threading;

namespace Spacetide.Core.Scanning
{
    public enum ScanMethod { Auto, Mft, Enumerate }

    public sealed class ScanOptions
    {
        public string Path = "C:\\";
        public ScanMethod Method = ScanMethod.Auto;
        public int Threads;                 // 0 = automatic
        public SizeMetric Metric = SizeMetric.OnDisk;
        public int RecentDays = 30;
        /// <summary>Fast scans: keep what a later refresh needs to read only the changed records.</summary>
        public bool KeepRefreshState = true;
        /// <summary>A scan nobody waits for (bringing a shown scan up to date): its threads give way to the window's.</summary>
        public bool Background;
        internal FileTree PreviousSet;
        internal bool ExtendSelection;    // browsing from a finished scan, never an explicit refresh
        /// <summary>For a scan of several places in full: an earlier scan of the same ones. A stop that keeps what is finished
        /// (<see cref="ScanProgress.KeepFinished"/>) shows the others as they are there. Null: <see cref="PreviousSet"/>.</summary>
        internal FileTree EarlierSet;
        /// <summary>For a check of a set after SpaceTide changed files: the paths it changed. Unrelated roots
        /// keep their parts of <see cref="PreviousSet"/> as they are, and only the others are read again. Null: all are.</summary>
        internal string[] ChangedPaths;
        internal DirectoryScanner.FolderListings Listings; // one operation can affect several overlapping scans
        /// <summary>The one folder of <see cref="ChangedPaths"/> that is read again from the start, with everything in it and
        /// whatever Windows recorded of its changes. The rest of <see cref="PreviousSet"/> is brought up to date or stays.</summary>
        internal string Rescan;
        /// <summary>Places of a scan of several that another scan reads right now: they are not read a second time, and stay as they are in
        /// <see cref="PreviousSet"/> or <see cref="EarlierSet"/>.</summary>
        internal string[] LeaveOut;
        internal bool UseSavedDriveIndex; // a requested update may use a saved baseline; a forced full scan always reads the drive
        /// <summary>The saved scan that was opened to be brought up to date: it need not be opened again to compare with it.</summary>
        internal FileTree Opened;
        internal string HistoryName;
        internal System.Collections.Generic.Dictionary<string, FileTree> PreviousDrives;
        internal bool RequireCompleteListing; // private Delete review cannot proceed with a partial directory listing
        /// <summary>Puts the progress of several drives read at once (<see cref="ScanProgress.Drives"/>) into the
        /// reader's language (the UI passes its word list in); without it, English.</summary>
        public Func<string, string> Say;
    }

    /// <summary>Live counters updated by scanner threads (read by the UI on a timer).</summary>
    public sealed class ScanProgress
    {
        internal volatile LiveRecords Records;
        internal volatile Func<SizeMetric, int, System.Collections.Generic.IDictionary<string, FileTree>, FileTree> FatIndex;
        internal volatile LiveScan Live;
        /// <summary>Set just before a stop: a scan of several places then ends with those it has read to the end, instead of
        /// with nothing (<see cref="FileTree.StoppedParts"/> has the others).</summary>
        internal volatile bool KeepFinished;
        public long Files;
        public long Dirs;
        public long Bytes;
        public long BytesRead;          // MFT: bytes of the MFT read so far
        public long BytesToRead;        // MFT: total MFT bytes in use
        public int Errors;
        public volatile string Phase = "Starting";

        /// <summary>The steps with a number or a name in them.</summary>
        public const string DrivesAtOnce = "Scanning {0} drives at once",
            NoAnswer = "Waiting for {0} to answer";
        static readonly string[] PhaseTemplates = { DrivesAtOnce, NoAnswer };

        /// <summary>A step (<see cref="Phase"/>, which stays in English: it is compared and logged) in the reader's
        /// language: <paramref name="say"/> is the UI's word list.  A step with a number or a name in it is found by
        /// the words around them.</summary>
        public static string Said(string phase, Func<string, string> say)
        {
            if (string.IsNullOrEmpty(phase)) return phase;
            foreach (string template in PhaseTemplates)
            {
                int at = template.IndexOf("{0}", StringComparison.Ordinal);
                string head = template.Substring(0, at), tail = template.Substring(at + 3);
                if (phase.Length > head.Length + tail.Length && phase.StartsWith(head, StringComparison.Ordinal) && phase.EndsWith(tail, StringComparison.Ordinal))
                    return string.Format(say(template), phase.Substring(head.Length, phase.Length - head.Length - tail.Length));
            }
            return say(phase);
        }
        public volatile string CurrentPath = "";
        public volatile string Method = "";
        /// <summary>Several drives at once: which are still being read, and how far each has got (empty otherwise).</summary>
        public volatile string Drives = "";
        internal volatile string ReadingTarget;    // when some roots of a set have been kept without reading them
        /// <summary>Priority of the scanner's worker threads (set from <see cref="ScanOptions.Background"/>).</summary>
        public System.Threading.ThreadPriority WorkerPriority = System.Threading.ThreadPriority.Normal;
        public readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        /// <summary>The Pause button of the scan this reports on; null where nobody can pause it.  The drives of a
        /// scan of several share one.</summary>
        public WorkPause Pause;
        long _finishedTicks = -1;
        TimeSpan _heldAtStart;

        /// <summary>Waits between folders or reads without holding a queue lock. A directory
        /// being listed keeps its cursor until resumed or stopped.</summary>
        internal void WaitWhilePaused(CancellationToken ct) => Pause?.Wait(ct);

        internal void RestartClock()
        {
            _heldAtStart = Pause?.Held ?? TimeSpan.Zero;
            Clock.Restart();
        }

        /// <summary>The time since the clock started, without the time the scan was paused.</summary>
        TimeSpan Running => Pause?.Without(Clock.Elapsed, _heldAtStart) ?? Clock.Elapsed;
        internal void FinishDrive() => Interlocked.Exchange(ref _finishedTicks, Running.Ticks);
        internal TimeSpan DriveElapsed
        {
            get
            {
                long ticks = Interlocked.Read(ref _finishedTicks);
                return ticks >= 0 ? TimeSpan.FromTicks(ticks) : Running;
            }
        }

        public double Fraction
        {
            get
            {
                long total = Interlocked.Read(ref BytesToRead);
                if (total <= 0) return -1;
                return Math.Min(1.0, Interlocked.Read(ref BytesRead) / (double)total);
            }
        }
    }

    public class ScanException : Exception
    {
        public ScanException(string message, Exception inner = null) : base(message, inner) { }

        /// <summary>The reasons with a path, a name or a number in them (written with these, so that <see cref="Said"/>
        /// knows them), and which part is itself a reason (-1: none).</summary>
        internal const string NotThere = "SpaceTide could not read the original location at {0}. Check that its drive is connected.",
            NotOpened = "Could not open {0} (access denied or not found).",
            NeitherThere = "Neither {0} nor {1} could be found. Check that the drive is connected.",
            NoneThere = "None of the {0} folders of this scan could be found. Check that their drives are connected.",
            NoneRead = "None of the folders of this scan could be read. {0}",
            PartFailed = "{0} could not be scanned: {1}",
            Failed = "The scan failed: {0}",
            NotFastFileSystem = "Fast scan works on NTFS, exFAT and FAT drives (this one is {0}). Set \"How drives are scanned\" to Automatic in Settings.",
            NoWsl = "WSL could not be started ({0}). Is the Windows Subsystem for Linux installed?";
        static readonly (string Template, int Reason)[] Templates =
        {
            (NotThere, -1), (NotOpened, -1), (NeitherThere, -1), (NoneThere, -1), (NoneRead, 0), (Failed, 0), (NotFastFileSystem, -1), (NoWsl, -1), (WslSessions.StartFirst, -1), (WslSessions.CannotOpen, -1),
            (PartFailed, 1),   // last: its start is a path, which the others begin with words
        };
        static System.Text.RegularExpressions.Regex[] _templates;

        /// <summary>A reason the scan gives (in English: it is also logged) in the reader's language: <paramref name="say"/>
        /// is the UI's word list.  A reason with a path or a name in it is found by the words around them.</summary>
        public static string Said(string message, Func<string, string> say)
        {
            if (string.IsNullOrEmpty(message) || say == null) return message;
            var templates = _templates ??= Array.ConvertAll(Templates, t => new System.Text.RegularExpressions.Regex(
                "^" + System.Text.RegularExpressions.Regex.Escape(t.Template).Replace(@"\{0}", "(.*?)").Replace(@"\{1}", "(.*?)") + "$",
                System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.CultureInvariant));
            for (int i = 0; i < templates.Length; i++)
            {
                var match = templates[i].Match(message);
                if (!match.Success) continue;
                var parts = new object[match.Groups.Count - 1];
                for (int g = 0; g < parts.Length; g++)
                    parts[g] = g == Templates[i].Reason ? Said(match.Groups[g + 1].Value, say) : match.Groups[g + 1].Value;
                return string.Format(say(Templates[i].Template), parts);
            }
            return say(message);
        }
    }

    internal sealed class ScanUnavailableException : ScanException
    {
        internal ScanUnavailableException(string message) : base(message) { }

        internal static ScanUnavailableException ForPath(string path) => new ScanUnavailableException(string.Format(NotThere, path));
    }
}
