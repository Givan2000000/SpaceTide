using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>A set or one of its copies, as the list shows it: its words are put together when it is on screen.</summary>
    public sealed class DupRow : INotifyPropertyChanged
    {
        readonly DuplicatesView _page;
        internal readonly DuplicateGroup Group;
        /// <summary>The copy; null for the row of the set itself.</summary>
        internal readonly DupFile File;
        internal readonly int Position;

        internal DupRow(DuplicatesView page, DuplicateGroup group, DupFile file, int position = 0) => (_page, Group, File, Position) = (page, group, file, position);

        public bool IsSet => File == null;
        public bool InChosen => _page.IsChosen(Group);
        bool OnlyPrograms => Group.Files.All(f => f.ProgramFile);
        internal bool Program => Group.Files.Any(f => f.ProgramFile);
        bool AnyMarked => Group.Files.Any(f => f.Selected);

        public ItemSymbol Icon => IsSet ? ItemSymbol.File(_page.Marks.KindOf(Group)) : null;
        public string Name => FileTree.NameIn(Group.Files[0].Path);
        public override string ToString() => File == null ? Name : FileTree.NameIn(File.Path);
        public string Path => File?.Path;
        public string CopiesText => string.Format(Words.Get("{0} copies"), Copies);
        public string Copies => IsSet ? Group.Files.Count.ToString("N0") : "";
        public string Reclaimable => IsSet ? Format.Bytes(_page.Marks.Frees(Group)) : "";
        public string ReclaimableInk => Program ? "Text2" : "Text";   // (no rule marks these)
        public string Each => IsSet ? Format.Bytes(Group.Size) : "";
        long Newest => File?.Modified ?? Group.Files.Max(f => f.Modified);
        public string Sub => Settings.Current.LastChange(Newest);
        public string SubTip => (IsSet ? Words.Get("The newest of these copies") + "\n" : "") + Format.Date(Newest);
        public double BarShare => IsSet && ShareBars.BehindRows ? _page.Marks.Frees(Group) / (double)System.Math.Max(1, _page.Marks.Bytes) : 0;
        public Brush BarInk => IsSet ? ShareBars.Row(0, _page.Marks.KindOf(Group), Newest) : null;

        /// <summary>This copy stays, and others of its set are marked.</summary>
        internal bool Stays => File != null && !File.Selected && AnyMarked;

        public string Status => IsSet ? Rule.Length > 0 ? Rule : Words.Get("Check each one") :   // (program files only: no rule marks them)
            File.Selected ? Words.Get("Extra copy") : File.ProgramFile ? Words.Get("Program file") : AnyMarked ? Words.Get("Keep") : "";
        string Rule => Group.Kept != KeepRule.None ? DuplicatesView.Said(Group.Kept) : OnlyPrograms ? "" : Words.Get("Keep");
        public Visibility RuleVisibility => Rule.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility NoteVisibility => Rule.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        public string StatusInk => File == null || File.ProgramFile && !File.Selected ? "Text" : File.Selected ? "Text2" : "Success";
        public string StatusTip => IsSet ? Words.Get(Program ? "Program files are marked one by one: an app may need one at each of its places." : "Choose which copy of this set stays")
            : File.ProgramFile ? Words.Get("A game or app may need this file here.") : null;

        // One copy in each set stays: the last copy left unchecked cannot be checked too, so the copy marked keep is
        // never also checked. Unchecking another copy frees it, to keep that one instead.
        public bool CanMark => File != null && CopyMarks.CanMark(Group, File);
        public double MarkOpacity => CanMark ? 1 : 0;   // (the copy that stays has none to press: its status says so)
        public string MarkTip => File == null ? null : Words.Get(CanMark ? "Mark this copy for removal or replacement with a hard link" : "This copy stays. To mark it, clear the mark of another copy first.");
        public string MarkName => File == null ? null : string.Format(Words.Get("Mark {0} as an extra copy"), File.Path);

        public bool Marked
        {
            get => File?.Selected == true;
            set
            {
                if (File != null && !_page.MarkByHand(Group, File, value)) Refresh();
            }
        }

        public string Spoken => IsSet ? string.Join(", ", Name, CopiesText, Reclaimable, Status) : string.IsNullOrEmpty(Status) ? File.Path : File.Path + ", " + Status;

        public event PropertyChangedEventHandler PropertyChanged;
        internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        internal void ShowChosen() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InChosen)));
    }

    /// <summary>What a cell holds in the row of a set, and in the row of a copy.</summary>
    public sealed class SetOrCopy : DataTemplateSelector
    {
        public DataTemplate Set { get; set; }
        public DataTemplate Copy { get; set; }
        static readonly DataTemplate Nothing = new DataTemplate();
        public override DataTemplate SelectTemplate(object item, DependencyObject container) => (item is DupRow { IsSet: false } ? Copy : Set) ?? Nothing;
    }
}
