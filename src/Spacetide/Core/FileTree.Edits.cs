using System;
using System.Collections.Generic;

namespace Spacetide.Core
{
    // What SpaceTide itself took off a scan or changed in it since it was made, for the history: the scan after it is compared
    // with what this one found on the drive, not with what is left of it.
    public sealed unsafe partial class FileTree
    {
        internal struct Edit
        {
            /// <summary>The entry that was removed; the complement of one whose size changed.</summary>
            internal int Id;
            /// <summary>What it had when it was removed, or by how much it changed.</summary>
            internal long Size, Alloc;
        }

        /// <summary>The time of the recorded scan that found what this one holds, less its <see cref="Edits"/>: a check that finds
        /// nothing new moves <see cref="ScannedAt"/> on, and this follows once the check is recorded.  Default: not recorded yet.</summary>
        internal DateTime RecordedAt;

        /// <summary>A set put together from scans of different times (some drives were kept, or not read to the end): that of
        /// each location.</summary>
        internal Dictionary<string, DateTime> PartTimes;

        /// <summary>As <see cref="RecordedAt"/>, for one drive or folder in it.</summary>
        internal DateTime RecordedOf(string path)
        {
            if (PartTimes is { } times)   // (once recorded it is taken away, which can be meanwhile)
                foreach (var part in times)
                    if (ScanSet.Contains(part.Key, path)) return part.Value;
            return RecordedAt;
        }

        /// <summary>The time the history knows this drive or folder by.</summary>
        internal DateTime HistoryTime(string path) => RecordedOf(path) is var time && time == default ? ScannedAt : time;

        /// <summary>When this drive or folder was read: in a set, another one may have been scanned since.</summary>
        internal DateTime ScannedOf(string path) => FullIndex.PartTimes == null ? ScannedAt : FullIndex.HistoryTime(path);

        readonly List<Edit> _edits = new List<Edit>();

        void Edited(int id, long size, long alloc)
        {
            if (_fullIndex != null) return;   // (kept once, for all that was scanned)
            lock (_edits) _edits.Add(new Edit { Id = id, Size = size, Alloc = alloc });
        }

        internal Edit[] Edits
        {
            get { lock (_edits) return _edits.ToArray(); }
        }

        /// <summary>The <see cref="Edits"/> with the time they count from, to be saved with the scan.</summary>
        internal Edit[] EditsSince(out DateTime recorded)
        {
            lock (_edits)
            {
                recorded = RecordedAt == default ? ScannedAt : RecordedAt;
                return _edits.ToArray();
            }
        }

        /// <summary>The scan is opened again, with what was taken off it before it was saved.</summary>
        internal void Reopened(DateTime recorded, Edit[] edits)
        {
            RecordedAt = recorded;
            lock (_edits) _edits.AddRange(edits);
        }

        /// <summary>These are in the history now, and so is the scan as it was after them.</summary>
        internal void Recorded(DateTime at, int edits)
        {
            lock (_edits)
            {
                _edits.RemoveRange(0, Math.Min(edits, _edits.Count));
                if (RecordedAt != default) PartTimes = null;   // (checked again since: all of it is of this time)
                RecordedAt = at;
            }
        }
    }
}
