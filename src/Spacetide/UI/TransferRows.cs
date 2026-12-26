using System;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;

namespace Spacetide.UI
{
    /// <summary>
    /// The files of a running transfer, row by row, as its window lists them once they are shown: those done, the ones
    /// being copied, the next ones, and those that failed or were skipped. Everything is read from the plan's arrays and
    /// the results the workers write into them, for the rows on screen only: no object or string per file, so a million
    /// files cost the list one number per folder. A file that waits or is being copied can be skipped. A copy that is
    /// checked shows it: each file as it is checked, and checked once it is. The Explorer paste helper and the desktop's
    /// transfer window list them alike.
    /// </summary>
    internal sealed class TransferRows
    {
        internal const int Waiting = 0, Copying = 1, Done = 2, Failed = 3, Skipped = 4, Verifying = 5, Verified = 6;
        /// <summary>How many states a row can be in: one word for each.</summary>
        internal const int States = 7;

        /// <summary>Each copy is checked as it is made (where files are replaced, a move's check): a file done is a file checked.</summary>
        internal bool CheckedAsCopied;
        // What the check after copying found, per part of the plan and file: 0 not yet, 1 the same, 2 not. A part's
        // bytes are made with its first file checked, so a copy that is not checked after costs nothing.
        byte[][] _checks;

        readonly CopyPlan _plan;
        readonly CopyProgress _progress;
        // per folder of the plan its first row, and one more at the end: how many rows there are
        readonly int[] _first;
        readonly (int Folder, long Key)[] _working = new (int, long)[64];
        int _workingCount;
        /// <summary>What the run is given (<see cref="CopyOptions.Items"/>), for <see cref="Skip"/>.</summary>
        internal readonly CopyItems Items;

        internal int Count => _first[_first.Length - 1];

        internal TransferRows(CopyPlan plan, CopyProgress progress)
        {
            _plan = plan;
            _progress = progress;
            _first = new int[plan.Folders + 1];
            long rows = 0;
            for (int d = 0; d < plan.Folders; d++)
            {
                _first[d] = (int)Math.Min(rows, int.MaxValue);
                rows += plan.Count[d];
            }
            _first[plan.Folders] = (int)Math.Min(rows, int.MaxValue);
            Items = new CopyItems(plan);
        }

        /// <summary>The folder a row is in: the last folder whose first row is at or before it. (A folder without files
        /// shares its first row with the next one, so the last of them is the one that holds the row.)</summary>
        int FolderOf(int row)
        {
            int low = 0, high = _plan.Folders - 1;
            while (low < high)
            {
                int middle = (low + high + 1) >> 1;
                if (_first[middle] <= row) low = middle;
                else high = middle - 1;
            }
            return low;
        }

        bool Find(int row, out int folder, out CopyPlan.Part part, out int index)
        {
            folder = index = 0;
            part = null;
            if (row < 0 || row >= Count) return false;
            folder = FolderOf(row);
            index = _plan.First[folder] + (row - _first[folder]);
            part = _plan.Parts[_plan.PartOf[folder]];
            return index < part.Count;
        }

        /// <summary>A row's file name, the folder it goes to under the destination ("" for the destination itself), and
        /// its size. False for a row that is not there.</summary>
        internal bool Describe(int row, out string name, out string where, out long size)
        {
            name = where = "";
            size = 0;
            if (!Find(row, out int d, out var part, out int i)) return false;
            name = part.Name(i);
            size = part.Size[i];
            string to = _plan.To[d], target = _plan.Target;
            if (to != null && target != null && to.Length > target.Length &&
                to.StartsWith(target, StringComparison.OrdinalIgnoreCase)) where = to.Substring(target.Length).Trim('\\');
            return true;
        }

        bool Busy(int folder, long key)
        {
            for (int k = 0; k < _workingCount; k++)
                if (_working[k].Key == key && _working[k].Folder == folder) return true;
            return false;
        }

        /// <summary>A retry starts with the copied files. The previous pass may have failed or stopped,
        /// and the new one can still be waiting for writes before it has any readings of its own.</summary>
        internal void PrepareCheck()
        {
            _progress.Phase = 2;
            _progress.VerificationTime = null;
            Volatile.Write(ref _checks, null);
        }

        /// <summary>What the check after copying found for one file (CopyProgress.FileVerified): whether its
        /// copy is the same. Called by the workers that check, at once.</summary>
        internal void Checked(int part, int index, bool same)
        {
            var parts = Volatile.Read(ref _checks) ?? Interlocked.CompareExchange(ref _checks, new byte[_plan.Parts.Length][], null) ?? _checks;
            if ((uint)part >= (uint)parts.Length || index < 0 || index >= _plan.Parts[part].Count) return;
            var files = Volatile.Read(ref parts[part]) ??
                Interlocked.CompareExchange(ref parts[part], new byte[_plan.Parts[part].Count], null) ?? parts[part];
            Volatile.Write(ref files[index], same ? (byte)1 : (byte)2);
        }

        /// <summary>What has become of a row's file: waiting, being copied, done, failed or skipped (also when a file being
        /// copied was skipped and its copy is still being taken away); once copies are checked, being checked or checked
        /// (one whose copy is not the same: failed).</summary>
        internal int State(int row)
        {
            if (!Find(row, out int d, out var part, out int i)) return Waiting;
            byte result = Volatile.Read(ref part.Result[i]);
            if (result == CopyPlan.Copied || result == CopyPlan.Moved)
            {
                if (CheckedAsCopied) return Verified;
                int p = _plan.PartOf[d];
                var files = Volatile.Read(ref _checks) is byte[][] parts ? Volatile.Read(ref parts[p]) : null;
                byte check = files == null ? (byte)0 : Volatile.Read(ref files[i]);
                if (check != 0) return check == 1 ? Verified : Failed;
                return _progress.Phase == 4 && Busy(d, CopyPlan.Key(p, i)) ? Verifying : Done;
            }
            if (result == CopyPlan.Failed) return Failed;
            if (result == CopyPlan.Skipped || Items.Skipped(_plan.PartOf[d], i)) return Skipped;
            return Busy(d, CopyPlan.Key(_plan.PartOf[d], i)) ? Copying : Waiting;
        }

        int _current = -1;
        long _file = -1;
        string _name;

        /// <summary>The heading, active rows and Skip this file all use the same moment. A worker may already
        /// be on another file by the time a click arrives.</summary>
        internal int Current() => _current;
        internal string CurrentName => _progress.Phase is 1 or 4 ? _name : null;

        internal void Look(bool all = true)
        {
            var (count, file) = _progress.Working(all ? _working : null, _file);
            _workingCount = Math.Min(count, _working.Length);
            _current = -1;
            if (file != _file)
            {
                _name = file < 0 ? null : _plan.Parts[(int)(file >> 32)].Name((int)file);
                _file = file;
            }
            if (!all || file < 0) return;
            for (int k = 0; k < _workingCount; k++)
            {
                var (d, key) = _working[k];
                if (key != file) continue;
                int index = (int)key;
                // A folder and a place read as a worker moved on can be of two files.
                if (d < 0 || d >= _plan.Folders || (int)(key >> 32) != _plan.PartOf[d] ||
                    index < _plan.First[d] || index >= _plan.First[d] + _plan.Count[d]) continue;
                long row = (long)_first[d] + (index - _plan.First[d]);
                if (row < Count) _current = (int)row;
                return;
            }
        }

        /// <summary>Skips the file of a row if it waits or is being copied: it stays where it is, or its unfinished copy is
        /// removed. False when that file is done, failed or skipped already.</summary>
        internal bool Skip(int row)
        {
            int state = State(row);
            if (state != Waiting && state != Copying || !Find(row, out int d, out _, out int i)) return false;
            Items.Skip(_plan.PartOf[d], i);
            return true;
        }
    }

    /// <summary>
    /// The speed of a transfer as the graph above its files draws it: while it copies its last minute, and once it is done
    /// all of it. During the first minute what there is so far fills the width, its first reading at the left edge and now
    /// at the right; after that it scrolls, the oldest second leaving on the left. Time is copying time: a pause adds none.
    /// The readings fall into slots fixed in time, each drawn as the mean of its readings, so the picture only moves along
    /// and never changes shape as it goes. Its scale: lines across it at round speeds up to one at or above the highest in
    /// view, and marks along its bottom at round times of copying, as charts have.
    /// </summary>
    internal sealed class TransferSpeed
    {
        internal const int Points = 160;
        /// <summary>How many numbers <see cref="Read"/> fills: two a point.</summary>
        internal const int Values = 2 * Points;
        internal const double Seconds = 60;
        const double Slot = Seconds / Points;
        // The last minute: slots of Slot seconds from the first reading, in a ring by their number.
        readonly double[] _sum = new double[Points];
        readonly int[] _in = new int[Points];
        long _last = -1;
        double _began, _now;
        // All of it: as many slots, each twice as long once they are all used.
        readonly double[] _allSum = new double[Points];
        readonly int[] _allIn = new int[Points];
        int _used;
        double _width = Slot;

        /// <summary>The highest speed in view when last read, in bytes a second.</summary>
        internal double Peak { get; private set; }
        /// <summary>The top of the graph when last read: its highest line, at or above <see cref="Peak"/>, in bytes a second.</summary>
        internal double Top { get; private set; }
        /// <summary>How many lines go across the graph above its base when last read, evenly up to <see cref="Top"/>, each
        /// a round speed more than the one below: 25, 50, 75 and 100 MB/s. None before a reading.</summary>
        internal int Lines { get; private set; }
        /// <summary>The words for the top line: "4 GB/s". Empty before a reading.</summary>
        internal string TopText => LineText(Lines);
        /// <summary>The copying time at the left and the right edge of the view when last read, in seconds.</summary>
        internal double From { get; private set; }
        internal double To { get; private set; }
        // (the lines' speeds in the unit they are said in)
        double _step;
        string _unit = "";
        readonly float[] _markAt = new float[8];
        readonly string[] _markText = new string[8];

        /// <summary>A reading: the speed in bytes a second after <paramref name="seconds"/> of the transfer, pauses not
        /// counted. Readings come in order of time.</summary>
        internal void Add(double seconds, double rate)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || double.IsNaN(rate) || double.IsInfinity(rate) || rate < 0) return;
            // (no speed is known yet as a transfer starts: its graph begins with the first one)
            if (_last < 0)
            {
                if (rate == 0) return;
                _began = seconds;
            }
            else if (seconds < _now) return;
            _version++;
            _now = seconds;
            long slot = (long)((seconds - _began) / Slot);
            if (slot > _last)
            {
                for (long k = Math.Max(_last + 1, slot - Points + 1); k <= slot; k++)
                {
                    _sum[k % Points] = 0;
                    _in[k % Points] = 0;
                }
                _last = slot;
            }
            _sum[slot % Points] += rate;
            _in[slot % Points]++;
            int at;
            while ((at = (int)Math.Min(int.MaxValue, (seconds - _began) / _width)) >= Points)
            {
                // (twice as long a slot: each pair becomes one)
                for (int i = 0; i < Points / 2; i++)
                {
                    _allSum[i] = _allSum[2 * i] + _allSum[2 * i + 1];
                    _allIn[i] = _allIn[2 * i] + _allIn[2 * i + 1];
                }
                Array.Clear(_allSum, Points / 2, Points / 2);
                Array.Clear(_allIn, Points / 2, Points / 2);
                _used = (_used + 1) / 2;
                _width *= 2;
            }
            _allSum[at] += rate;
            _allIn[at]++;
            _used = Math.Max(_used, at + 1);
        }

        // During verification no more speeds are added. Keep the points and axis labels until the view changes.
        int _version;

        internal int ReadChanges(float[] into, bool whole, ref int last)
        {
            int view = (_version << 1) | (whole ? 1 : 0);
            if (view == last) return -1;
            last = view;
            return Read(into, whole);
        }

        /// <summary>The points of the view, from the left, two numbers each: where it starts, as a share of the width (it
        /// ends where the next one starts, the last one at the right edge), and its speed, as a share of
        /// <see cref="Top"/>. <paramref name="whole"/>: all of the transfer, else its last minute. A slot with no reading of
        /// its own takes the one before it. How many points; none before the first reading.</summary>
        internal int Read(float[] into, bool whole = false)
        {
            Peak = Top = From = To = 0;
            Lines = 0;
            int most = Math.Min(Points, into.Length / 2), n = 0;
            if (_last < 0 || most == 0) return 0;
            double from = whole ? _began : Math.Max(_began, _now - Seconds), span = _now - from, width = whole ? _width : Slot;
            From = from;
            To = _now;
            double[] sum = whole ? _allSum : _sum;
            int[] count = whole ? _allIn : _in;
            long last = whole ? _used - 1 : _last, first = whole ? 0 : Math.Max(0, _last - Points + 1);
            // (the oldest slot in view is the one that holds its left edge)
            while (first < last && _began + (first + 1) * width <= from) first++;
            double before = -1;
            for (long k = first; k <= last && n < most; k++)
            {
                int at = (int)(k % Points);
                double rate = count[at] > 0 ? sum[at] / count[at] : before;
                // (a first slot without a reading takes the next one's)
                for (long j = k + 1; rate < 0 && j <= last; j++)
                    if (count[j % Points] > 0) rate = sum[j % Points] / count[j % Points];
                before = rate = Math.Max(0, rate);
                into[2 * n] = span > 0 ? (float)Math.Max(0, (_began + k * width - from) / span) : 0;
                into[2 * n + 1] = (float)rate;
                if (rate > Peak) Peak = rate;
                n++;
            }
            Scale();
            for (int i = 0; i < n; i++) into[2 * i + 1] = Top > 0 ? (float)(into[2 * i + 1] / Top) : 0;
            return n;
        }

        static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };
        static readonly double[] Steps = { 1, 2, 2.5, 5 };

        // The lines: three to five, a round speed apart (1, 2, 2.5 or 5 of a power of ten in the unit sizes are said in),
        // the top one as little above the highest speed as can be, with fewer lines where two would end as high: 25, 50,
        // 75 and 100 MB/s over 95 MB/s; 50 to 250 MB/s over 202 MB/s; 1 to 4 GB/s over 3.86 GB/s.
        void Scale()
        {
            if (Peak <= 0) return;
            double size = Format.DecimalUnits ? 1000 : 1024, unit = 1;
            int u = 0;
            while (Peak / unit >= size && u < Units.Length - 1)
            {
                unit *= size;
                u++;
            }
            double value = Peak / unit, step = 0, best = double.MaxValue;
            Lines = 0;
            // (a step from a fifth of the highest speed to a half of it gives three to five lines: one of them always does)
            double ten = Math.Pow(10, Math.Floor(Math.Log10(value / 5)));
            for (int decade = 0; decade < 3; decade++, ten *= 10)
                foreach (double m in Steps)
                {
                    double each = m * ten;
                    int count = (int)Math.Ceiling(value / each * (1 - 1e-9));
                    if (count < 3 || count > 5) continue;
                    double top = count * each;
                    if (top < best * (1 - 1e-9) || top < best * (1 + 1e-9) && count < Lines)
                    {
                        best = top;
                        step = each;
                        Lines = count;
                    }
                }
            Top = Lines * step * unit;
            // (a top of 1000 MB/s is said as 1 GB/s, and its lines as 0.25 to 1 GB/s)
            if (Lines * step >= size && u < Units.Length - 1)
            {
                step /= size;
                u++;
            }
            _step = step;
            _unit = Units[u];
        }

        /// <summary>The words for a line, from 0 at the base to <see cref="Lines"/> at the top: "0", "25 MB/s".</summary>
        internal string LineText(int line) => Lines == 0 || line < 0 || line > Lines ? "" : line == 0 ? "0" :
            (line * _step).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) + " " + _unit + "/s";

        // (marks a second apart up to a day apart, as many as fit five)
        static readonly int[] MarkSteps = { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400 };

        /// <summary>The marks along the bottom of the view when last read: the round times of copying in it, at most five, each
        /// where it is as a share of the width and in words ("0:45", "1:02:00"). How many.</summary>
        internal int Marks(float[] at, string[] words)
        {
            double span = To - From;
            if (Lines == 0 || span <= 0) return 0;
            int step = MarkSteps[MarkSteps.Length - 1];
            foreach (int m in MarkSteps)
                if (span / m <= 4) { step = m; break; }
            int n = 0, most = Math.Min(at.Length, words.Length);
            for (long t = (long)Math.Ceiling(From / step) * step; t <= To && n < most; t += step)
            {
                at[n] = (float)((t - From) / span);
                words[n++] = Clock(t);
            }
            return n;
        }

        /// <summary>Time as it runs: "0:42", "1:02:07".</summary>
        internal static string Clock(long seconds)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            return seconds >= 3600
                ? (seconds / 3600).ToString(culture) + ":" + (seconds / 60 % 60).ToString("00", culture) + ":" + (seconds % 60).ToString("00", culture)
                : (seconds / 60).ToString(culture) + ":" + (seconds % 60).ToString("00", culture);
        }

        /// <summary>The scale in one text for the helper's window: the words for each line from the base up, then a line
        /// break and each mark along the bottom, as where it is in thousandths of the width, a space and its words; tabs
        /// between.</summary>
        internal string Axes()
        {
            var text = new System.Text.StringBuilder(160);
            for (int i = 0; i <= Lines && Lines > 0; i++) text.Append(i > 0 ? "\t" : "").Append(LineText(i));
            text.Append('\n');
            int n = Marks(_markAt, _markText);
            for (int i = 0; i < n; i++)
                text.Append(i > 0 ? "\t" : "").Append(((int)Math.Round(_markAt[i] * 1000)).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append(' ').Append(_markText[i]);
            return text.ToString();
        }
    }
}
