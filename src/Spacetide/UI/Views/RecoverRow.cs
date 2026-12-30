using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>What the Recover page says of a file, best first (the Recovery status column sorts by it).</summary>
    public enum RecoverState : byte { Restored, InBin, Whole, WholeByStructure, InPoint, AsOfPoint, CannotCheck, Partly, SavedInPart, Checking, NotChecked, Erased, Broken, NotRead, NameOnly, Empty, FoundRecord }

    /// <summary>The states as the filters, the large numbers and the marks take them together.</summary>
    static class RecoverStates
    {
        internal const int Count = (int)RecoverState.FoundRecord + 1;

        internal static bool Complete(RecoverState s) => s is RecoverState.Whole or RecoverState.WholeByStructure or RecoverState.InPoint or RecoverState.AsOfPoint;
        internal static bool Partial(RecoverState s) => s is RecoverState.Partly or RecoverState.SavedInPart;
        internal static bool Open(RecoverState s) => s is RecoverState.NotChecked or RecoverState.Checking or RecoverState.FoundRecord;
        internal static bool Gone(RecoverState s) => s is RecoverState.Erased or RecoverState.Broken or RecoverState.NotRead or RecoverState.NameOnly or RecoverState.Empty;
        internal static bool Saved(RecoverState s) => s is RecoverState.Restored or RecoverState.SavedInPart;

        /// <summary>There is something to give back: all of it, a part, or what only restoring will tell.</summary>
        internal static bool CanMark(RecoverState s) => Complete(s) || s is RecoverState.InBin or RecoverState.Partly or RecoverState.CannotCheck or RecoverState.NotChecked or RecoverState.Checking or RecoverState.Empty;

        // (a file that held nothing gives back only its name: it is not counted or restored with the complete files)
        internal static RecoverState Of(Recovery.Outcome o, bool recordGone) =>
            o.Proof == Proof.RestorePoint ? (o.Copy.AsDeleted ? RecoverState.InPoint : RecoverState.AsOfPoint) :
            o.Proof == Proof.InRecord && o.What == Recovery.EmptyFile ? RecoverState.Empty :
            recordGone && o.Proof == Proof.NotRead && o.What.StartsWith("only its name", StringComparison.Ordinal) ? RecoverState.NameOnly : Of(o.Proof);

        static RecoverState Of(Proof p) =>
            p == Proof.InRecord || p == Proof.EveryByte ? RecoverState.Whole : p == Proof.Structure ? RecoverState.WholeByStructure :
            p == Proof.NoCheck ? RecoverState.CannotCheck : p == Proof.Partly ? RecoverState.Partly : p == Proof.Erased ? RecoverState.Erased : p == Proof.Broken ? RecoverState.Broken : RecoverState.NotRead;

        internal static SignMark Sign(RecoverState s) =>
            Partial(s) ? SignMark.Part : s == RecoverState.CannotCheck ? SignMark.Dot : s is RecoverState.Checking or RecoverState.FoundRecord ? SignMark.Half
            : s == RecoverState.NotChecked ? SignMark.Empty : Gone(s) ? SignMark.Cross : SignMark.Full;

        internal static string Ink(RecoverState s) =>
            Partial(s) || s == RecoverState.CannotCheck ? "Warning" : s is RecoverState.Checking or RecoverState.FoundRecord ? "Text"
            : s == RecoverState.NotChecked ? "Text2" : Gone(s) ? "Muted" : "Success";
    }

    public sealed class RecoverRow : INotifyPropertyChanged
    {
        const double Reach = 0.45;              // of the row's width, for the largest file listed

        internal RecoverySource Source;
        internal int Place;                     // in the list
        internal int PreviewRecord = -1;
        public int File = -1;                   // which of the search's files; -1: an item of the Recycle Bin (or a made-up row)
        public int Deletion = -1;               // or: which deletion of Windows' record of changes - a file whose own record is gone
        public int Found = -1;                  // or: which of the files found in the drive's free space
        /// <summary>What the page keeps of a row by: its file, its deletion, or its place among the files found.</summary>
        public int Key => File >= 0 ? File : Found >= 0 ? int.MinValue + Found : -2 - Deletion;
        /// <summary>One of the drive's files, not an item of the Recycle Bin or a name read a moment ago.</summary>
        internal bool OfDrive => File >= 0 || Deletion >= 0 || Found >= 0;
        public RecycleBinList.Item BinItem;
        public string Name { get; set; }
        public override string ToString() => Name;
        // A list can hold millions of records. Paths and cell values are put together when they are displayed.
        string _sizeText, _whenText, _whenTip, _folder;
        public string SizeText => _sizeText ??= Format.Bytes(Bytes);
        bool HasDeletedTime => Deletion >= 0 || (File >= 0 && Source?.Search?.Files.DeletedAt[File] > 0);
        public string WhenText
        {
            get => _whenText ??= When <= 0 ? Words.Get("Unknown") : Words.Alone(string.Format(HasDeletedTime ? Words.Get("deleted {0}") : Words.Get("changed {0}"), Words.Age(When)));
            set => _whenText = value;
        }
        public string WhenTip
        {
            get
            {
                if (_whenTip != null || (File < 0 && Deletion < 0)) return _whenTip;
                if (Deletion >= 0) return _whenTip = string.Format(Words.Get("Deleted {0}"), Moment(When));
                var files = Source?.Search?.Files;
                if (files == null) return null;
                return _whenTip = HasDeletedTime
                    ? string.Format(Words.Get("Deleted {0}; last changed {1}"), Moment(files.DeletedAt[File]), Moment(files.Modified[File]))
                    : string.Format(Words.Get("Deletion date unknown. Last changed {0}"), Moment(files.Modified[File]));
            }
            set => _whenTip = value;
        }
        internal static string Moment(long fileTime) => Format.Date(fileTime) is { Length: > 0 } known ? known : "?";

        /// <summary>When it was deleted and when it was last changed, as far as the drive's records say (0: they do not).</summary>
        internal (long Deleted, long Changed) Times()
        {
            var files = Source?.Search?.Files;
            return Deletion >= 0 ? (When, 0) : File >= 0 && files != null ? (files.DeletedAt[File], files.Modified[File])
                : BinItem.Original != null ? (BinItem.RecycledAt, 0) : (0, 0);
        }

        internal string OriginalPath()
        {
            if (!string.IsNullOrEmpty(BinItem.Original)) return BinItem.Original;
            var files = Source?.Search?.Files;
            if (files == null || File < 0 && Deletion < 0) return null;
            string path = File >= 0 ? files.PathOf(File, out int kind) : Recovery.PathOfGone(files, Deletion, out kind);
            return kind == DeletedFiles.PathLost ? null : path;
        }

        public string Folder
        {
            get
            {
                if (_folder != null || (File < 0 && Deletion < 0)) return _folder;
                var files = Source?.Search?.Files;
                if (files == null) return null;
                string path = File >= 0 ? files.PathOf(File, out int kind) : Recovery.PathOfGone(files, Deletion, out kind);
                return _folder = kind == DeletedFiles.PathLost ? string.Format(Words.Get("{0} (folder unknown)"), Source.Volume.Root) : FileTree.FolderOf(path);
            }
            set => _folder = value;
        }

        public string Path => string.IsNullOrEmpty(Folder) ? Name : FileTree.Join(Folder, Name);

        /// <summary>The one drive all rows are of ("D:\"), which their column of folders then names; null: each row names its own.</summary>
        internal string Within;
        public string FolderText
        {
            get
            {
                string folder = Folder;
                return Within != null && folder != null && folder.Length > Within.Length && folder.StartsWith(Within, StringComparison.OrdinalIgnoreCase) ? folder.Substring(Within.Length) : folder;
            }
        }

        internal bool IsFolder;
        public string TypeText => FolderContents.FileType(Name, IsFolder);
        FileCategory Kind => FileTypes.OfName(Name);
        public ItemSymbol Icon => IsFolder ? ItemSymbol.ForPath(Name, true) : ItemSymbol.File(Kind);

        /// <summary>The size of the largest file listed, which the bar behind the row is measured by.</summary>
        internal long Largest;
        public double BarShare => Largest > 0 ? Reach * Bytes / Largest : 0;
        public double BarWithin => 0;
        public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, IsFolder ? FileCategory.Folder : Kind, When) : null;

        public string StateText { get; private set; }
        // by name: a chosen row has inks of its own for them
        public string StateInk => RecoverStates.Ink(State);
        public SignMark Sign => RecoverStates.Sign(State);
        public FontWeight StateWeight => State == RecoverState.NotChecked || RecoverStates.Gone(State) ? FontWeights.Normal : FontWeights.SemiBold;
        public string StateTip { get; private set; }
        public RecoverState State { get; private set; }
        /// <summary>Of a partial file, how much of it is there (percent; -1: not known).</summary>
        internal int Share { get; private set; } = -1;
        /// <summary>Where it was saved to.</summary>
        internal string Saved => Source?.Outcomes.TryGetValue(Key, out var o) == true ? o.Path : null;
        /// <summary>What the list said of it when it was checked, before anything was restored.</summary>
        public string StateTextWhenChecked { get; private set; }
        public long Bytes, When;                // what the columns sort by

        public event PropertyChangedEventHandler PropertyChanged;
        void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

        // ---- the mark that says it is to be restored: kept by the drive for its files, by the row for an item of the Recycle Bin

        internal Action<RecoverRow, bool> Mark;
        bool _marked;
        public bool CanMark => Mark != null && RecoverStates.CanMark(State);
        public bool Marked
        {
            get => OfDrive ? Source.IsMarked(Key) : _marked;
            set
            {
                if (value == Marked || value && !CanMark) return;
                if (OfDrive) Source.SetMark(Key, value); else _marked = value;
                MarkChanged();
                Mark?.Invoke(this, value);
            }
        }
        internal void MarkChanged() => Changed(nameof(Marked));

        /// <summary>Marks an item of the Recycle Bin without telling the page.</summary>
        internal void Remark(bool on)
        {
            _marked = on;
            MarkChanged();
        }

        /// <summary>How large it is - known from the start, or (a file whose record is gone) once a restore point has it.</summary>
        public void Size(long bytes, bool known = true)
        {
            Bytes = bytes;
            _sizeText = known ? null : "";
            Changed(nameof(SizeText));
        }

        /// <summary>What the list says of the file from now on; <paramref name="tip"/>: how that is known, in a sentence.
        /// <paramref name="share"/>: of a file that is there in part, how much (percent; -1: not known).
        /// <paramref name="asOf"/>: of a file taken from a restore point as it was then, the day of that point.</summary>
        public void Set(RecoverState state, string tip = null, int share = -1, string asOf = null)
        {
            State = state;
            StateTip = tip;
            Share = share;
            StateText = state switch
            {
                RecoverState.Restored => Words.Get("Restored"),
                RecoverState.InBin => Words.Get("Ready to restore"),
                RecoverState.Whole => Words.Get("Complete"),
                RecoverState.WholeByStructure => Words.Get("Looks complete"),
                RecoverState.InPoint => Words.Get("In a restore point"),
                RecoverState.AsOfPoint => asOf != null ? string.Format(Words.Get("Version from {0}"), asOf) : Words.Get("Version from a restore point"),
                RecoverState.NameOnly => Words.Get("Name only"),
                RecoverState.Empty => Words.Get("Empty file"),
                RecoverState.CannotCheck => Words.Get("Could not verify"),
                RecoverState.Partly => share >= 0 ? string.Format(Words.Get("Partial ({0}%)"), share) : Words.Get("Partial"),
                RecoverState.SavedInPart => share >= 0 ? string.Format(Words.Get("Partially saved ({0}%)"), share) : Words.Get("Partially saved"),
                RecoverState.FoundRecord => Words.Get("Reading file record"),
                RecoverState.Checking => Words.Get("Checking…"),
                RecoverState.NotChecked => Words.Get("Not checked yet"),
                RecoverState.Erased => Words.Get("Erased"),
                RecoverState.Broken => Words.Get("Overwritten"),
                _ => Words.Get("Could not read"),
            };
            if (!RecoverStates.Saved(state) && state != RecoverState.Checking) StateTextWhenChecked = StateText;
            if (!RecoverStates.CanMark(state)) _marked = false;
            // (null: all of what a row says may be new)
            Changed(null);
        }
    }
}
