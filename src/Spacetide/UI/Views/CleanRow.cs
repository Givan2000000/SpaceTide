using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Controls;
using FilePreview = Spacetide.Core.Cleanup.CleanupRunner.FilePreview;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// A line of the Cleanup page: something Windows or an app can do without, a project's build folder, or the heading of a
    /// group of them.  It stays the same object while the list is sorted, filtered and measured again, and keeps its mark.
    /// </summary>
    internal sealed class CleanRow : INotifyPropertyChanged
    {
        internal const string Builds = "Project build folders", Tools = "Bigger wins", Done = "Already clean";
        internal const long MinimumBuildBytes = 1L << 20;
        static readonly long Untouched = TimeSpan.FromDays(90).Ticks;

        internal readonly string Group;
        internal readonly CleanupItem Item;
        internal readonly DevFolder Folder;
        internal readonly FileTree Tree;      // what the build folder was found in
        /// <summary>The mark, kept also while the row cannot be cleaned: an app is running, or it needs rights.</summary>
        internal bool Wanted;
        /// <summary>An app that uses these files was running when last asked.  Kept, because asking Windows lists every process.</summary>
        internal bool Blocked;
        internal bool Measuring;
        /// <summary>What it came to last time: shown while it is measured again, until the new size is there.</summary>
        (long Bytes, long Files)? _before;
        bool? _personal;
        /// <summary>What of the location is to go, once its folders were looked at; none, all of it.</summary>
        internal FilePreview.FolderSelection Picked;
        /// <summary>The largest size listed, which a full bar stands for.</summary>
        internal long Most;
        /// <summary>Its place among the colors of boxes, in the page's map and while it is washed away; below zero, none yet.</summary>
        internal int Hue = -1;
        /// <summary>Its box in the map has its color, not gray, and its row the same.</summary>
        internal bool Lit;


        internal CleanRow(CleanupItem item) { Item = item; Group = item.Group; }

        internal CleanRow(DevFolder folder, FileTree tree) { Folder = folder; Tree = tree; Group = Builds; }

        /// <summary>The heading of a group.</summary>
        internal CleanRow(string group) { Group = group; }

        public event PropertyChangedEventHandler PropertyChanged;
        internal void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

        // ---- the heading's own
        internal bool Folded;
        internal long Sum = -1;
        internal string Aside, Said;
        /// <summary>The rows under it that the filter leaves.</summary>
        internal List<CleanRow> Under = new List<CleanRow>();
        bool _box, _free;
        bool? _marked = false;

        /// <summary>Its box says how the rows under it are marked.</summary>
        internal void CountMarks()
        {
            bool any = false, all = true;
            _box = _free = false;
            foreach (var row in Under)
            {
                _box |= row.WithSection;
                if (!row.CanMark) continue;
                _free |= row.WithSection;
                if (row.Marked != false) any = true;
                if (row.Marked != true) all = false;
            }
            _marked = !any ? false : all ? true : null;
        }

        /// <summary>What a click on its box marks is marked, so that the next click clears the marks.</summary>
        internal bool FullyMarked => _marked != false && Under.All(row => row.Marked == true || !row.CanMark || !row.WithSection);

        public bool Heading => Item == null && Folder == null;
        public Geometry Sign => Heading ? Visuals.Icon(Folded ? "IcChevronRight" : "IcChevronDown") : null;
        public string Also => Heading ? Aside : null;

        // ---- what is known about it
        internal bool Cleans => Folder != null || Item?.Action is CleanupAction.CleanFolders or CleanupAction.EmptyRecycleBin or CleanupAction.CleanRegistry;
        /// <summary>It comes from a cleaning list: winapp2.ini or winapp3.ini.</summary>
        internal WinappMatch Rule => Item?.Rule;
        /// <summary>It removes entries of the registry: its files are none, but so many keys and values.</summary>
        internal bool Keys => Item?.Action == CleanupAction.CleanRegistry;
        internal bool Suggested => Item is { Action: CleanupAction.CleanFolders, Risk: Risk.Safe };
        internal bool NeedsRights => Item is { NeedsAdmin: true } && !Admin;
        internal bool Review => Item?.Risk == Risk.Review;
        /// <summary>There is nothing to clean in it, and nothing to say about it.</summary>
        internal bool Clean => Cleans && Folder == null && !Unknown && Bytes == 0 && !HasBox && Problem == null && !Item.ShortOfRights;
        /// <summary>The heading it is listed under.</summary>
        internal string Section => Clean ? Done : Group;
        internal long Bytes => Heading ? Sum : Folder?.Reclaimable ?? _before?.Bytes ?? Item.Bytes;
        internal long Files => Folder?.Files ?? _before?.Files ?? Item?.Files ?? 0;
        /// <summary>It is measured, and what it comes to was never known.</summary>
        bool Unknown => Measuring && _before == null;
        /// <summary>A rule that may take sign-ins, history or settings with it.</summary>
        bool Personal => _personal ??= WinappList.IsPersonal(Item);

        /// <param name="keep">What is known of it stays until then; not after a clean-up, when it is no longer true.</param>
        internal void Measure(bool keep)
        {
            _before = keep && Item is { Measured: true, Bytes: >= 0 } ? (Item.Bytes, Item.Files) : null;
            Measuring = true;
            Changed();
        }

        /// <param name="stopped">Before there was anything new: what was known is still all there is.</param>
        internal void Measured(bool blocked, bool stopped = false)
        {
            if (stopped && _before is var (bytes, files)) (Item.Bytes, Item.Files) = (bytes, (int)files);
            _before = null;
            _personal = null;
            Measuring = false;
            Blocked = blocked;
            Changed();
        }
        internal bool Old => Folder is { LastChange: > 0 } && DateTime.Now.ToFileTime() - Folder.LastChange > Untouched;
        /// <summary>Where it is; the first of its places when it has several, none for what is no folder.</summary>
        public string Path => Folder?.Path ?? (Item?.Folders.Count > 0 ? Item.Folders[0].TrimEnd('\\') : null);

        static bool Admin =>
#if TESTS
            RightsInPicture ??
#endif
            Elevation.IsAdministrator;
#if TESTS
        /// <summary>Pictures show the page as it is with these rights, whoever makes them.</summary>
        internal static bool? RightsInPicture;
#endif

        // ---- the mark
        public bool HasBox => Heading ? _box : Cleans && (Bytes > 0 || (Keys || Item?.Action == CleanupAction.EmptyRecycleBin) && Bytes == 0 && Files > 0);
        public bool CanMark => Heading ? _free : HasBox && !Blocked && !NeedsRights && !Unknown;
        /// <summary>Marked; null when only some of its folders are, and of a heading when only some of its rows are.</summary>
        public bool? Marked => Heading ? _marked : !Wanted || !CanMark ? false : Part != null ? null : true;
        public string BoxTip => Heading ? Words.Get(FullyMarked ? "Clear marks in this section" : "Mark all in this section") : NoteTip;
        /// <summary>Marked with its whole section.  Of a cleaning list only what is no loss: a rule that it warns about, or that may take
        /// passwords or a history with it, is a choice of its own, and so is every rule of winapp3.ini.</summary>
        internal bool WithSection => HasBox && !NeedsRights && (Rule == null || Rule.List != WinappStore.Three && Rule.Rule.Warning.Length == 0 && !Personal);
        /// <summary>The folders picked, where that is not all of them.</summary>
        internal FilePreview.FolderSelection Part => Picked is { All: false } ? Picked : null;
        internal long MarkedBytes => Marked == false ? 0 : Part?.Bytes ?? Bytes;
        internal long MarkedFiles => Marked == false ? 0 : Part?.Files ?? Files;

        internal void Mark(bool on)
        {
            Wanted = on;
            Picked?.SetAll(on);
            Changed();
        }

        // ---- the columns
        public string Name => Folder != null ? ProjectFolder(Folder.Path) : Rule != null ? Item.Title : Words.Get(Item?.Title ?? Group);
        public override string ToString() => Name;

        /// <summary>"web-shop\node_modules": the project, whose name tells it from others, and the folder in it.</summary>
        static string ProjectFolder(string path)
        {
            string project = FileTree.NameIn(FileTree.FolderOf(path));
            return project.Length > 0 ? project + "\\" + FileTree.NameIn(path) : path;
        }

        public string Size => Unknown ? "…" : Bytes < 0 ? Heading ? "" : Format.Unknown :
            Bytes == 0 ? Heading || Keys ? "" : "0 B" : (Item?.FixedEstimate > 0 && Bytes == Item.FixedEstimate ? "~" : "") + Format.Bytes(Bytes);

        public string SizeTip => Folder == null || Folder.Total <= Folder.Reclaimable ? null :
            string.Format(Words.Get("{0} is also used by files elsewhere and would not be freed"), Format.Bytes(Folder.Total - Folder.Reclaimable));

        // (what a measurement could not do, unless the row says it better already)
        string Problem => string.IsNullOrEmpty(Item?.Note) || Item.FixedEstimate > 0 ? null : Item.Note;

        public string Note => Heading ? Group == Builds ? string.Format(Words.Get("At least {0}"), Format.Bytes(MinimumBuildBytes)) : null :
            Folder != null ? null :
            Blocked ? Words.Get("Running") :
            NeedsRights && Cleans || Item.ShortOfRights ? Words.Get("Needs administrator") :
            Problem ?? (Review ? Words.Get("Review") : null);

        public string NoteTip => Heading ? NameTip : Folder != null ? null :
            Blocked ? string.Format(Words.Get("{0} is running. Close it to clean this."), Item.BlockingName) :
            NeedsRights && Cleans ? Problem ?? Words.Get("Needs administrator rights.") :
            Problem ?? (Review ? Words.Get("Review what will be removed.") : null);

        /// <summary>The note wants attention now: it keeps the row from being cleaned, or what is to go should be looked at first.</summary>
        public bool Mind => Blocked || Problem != null || NeedsRights && Cleans || Review && Marked != false;

        public string What => Heading ? Said :
            Folder != null ? Folder.LastChange > 0 ? string.Format(Words.Get("{0}, changed {1}"), Words.Get(Folder.Kind), Words.Age(Folder.LastChange)) : Words.Get(Folder.Kind) :
            Blocked && Item.Action is CleanupAction.CleanFolders or CleanupAction.CleanRegistry ? string.Format(Words.Get("Close {0} to clean it"), Item.BlockingName) :
            Rule != null ? OfRule :
            Item.Action == CleanupAction.EmptyRecycleBin && Files > 0 ? ToolList.Say(Files, "1 item on all drives", "{0} items on all drives") :
            Words.Get(Item.Short);

        // "Google Chrome, may hold sign-ins or settings": the program it is for, and what makes a second look worth it
        string OfRule => Words.Alone(string.Join(", ", new[]
        {
            Keys ? ToolList.Count(Files, "entry", "entries") : null, Item.Short.Length > 0 ? Words.Get(Item.Short) : null,
            Rule.Rule.Warning.Length > 0 ? Words.Get("with a warning") : Personal ? Words.Get("may contain sign-ins or settings") : null,
        }.Where(part => part != null)));

        string AboutRule => string.Join(" ", new[]
        {
            string.Format(Words.Get("A rule of {0}. Look at what it removes before you clean it."), Rule.List.Name),
            Personal ? Words.Get("It may take sign-ins, history, settings or saved work with it.") : null,
            Rule.Rule.Warning.Length > 0 ? string.Format(Words.Get("The list warns: {0}"), Rule.Rule.Warning) : null,
            Keys ? Words.Get("This frees almost no space.") + " " + Words.Get("SpaceTide saves a backup of the registry entries first.") : null,
        }.Where(part => part != null));

        /// <summary>All there is to say about it.  The columns have room for a few words of it, and in a narrow window none.</summary>
        internal string About
        {
            get
            {
                if (Folder != null)
                {
                    string text = Words.Get(Folder.Kind) + ".";
                    if (Folder.RebuildHint.Length > 0) text += " " + string.Format(Words.Get("Rebuild with: {0}"), Words.Get(Folder.RebuildHint)) + ".";
                    if (Folder.LastChange > 0) text += " " + string.Format(Words.Get("The project was last changed {0}."), Words.Age(Folder.LastChange));
                    return SizeTip == null ? text : text + " " + SizeTip + ".";
                }
                if (Rule != null) return AboutRule;
                string about = Words.Get(Item.Description);
                if (Item.MinAge > TimeSpan.Zero) about = AgeRule + " " + about + " " + Words.Get("Includes files in subfolders. Old, empty subfolders may also be removed.");
                if (!string.IsNullOrEmpty(Item.FilePattern)) about += " " + string.Format(Words.Get("Only files matching {0} are deleted."), Item.FilePattern);
                // (a note of the measurement is longer than its column)
                return Problem == null ? about : about + " " + Problem;
            }
        }

        internal string AgeRule => string.Format(Words.Get("Only files created and last changed at least {0} hours ago are deleted."), Item.MinAge.TotalHours.ToString("0.##"));

        public string WhatTip => Heading ? Said : Item != null && Rule == null && What != Words.Get(Item.Short) ? What + "\n" + About : About;
        public string NameTip => Heading ? Group == Builds ? Name + "\n" + Note + (Said == null ? "" : "\n" + Said) : null :
            Name + "\n" + About + (Path == null ? "" : "\n" + Path);
        /// <summary>Its name, and what stands in brackets after it: "Compress Windows" and "(CompactOS)", which a narrow table leaves out.</summary>
        public string ShortName => Bracket < 0 ? Name : Name.Substring(0, Bracket).TrimEnd();
        public string InBrackets => Bracket < 0 ? null : Name.Substring(Bracket);
        int Bracket => Name.IndexOfAny(new[] { '(', '（' });

        /// <summary>What a click does with it; none where there is nothing to do.</summary>
        public string Act => Heading ? null :
            Folder != null ? Words.Get("Delete…") :
            Item.Command.Length > 0 ? Words.Get("Copy command") :
            Cleans && !Item.PreviewTempFiles && !HasBox && !Measuring ? null : Words.Get(Item.ActionLabel);

        public bool CanAct => (!Measuring || HandsOver) && !(Blocked && Item?.Action is CleanupAction.CleanFolders or CleanupAction.CleanRegistry);
        public string ActTip => !CanAct || Shield ? NoteTip : Item?.Command is { Length: > 0 } command ? command : null;
        /// <summary>The action asks to start again as administrator first: it has the sign that Windows gives such buttons.</summary>
        public bool Shield => NeedsRights && Act != null && Item is { Action: CleanupAction.CleanFolders or CleanupAction.CleanRegistry, PreviewTempFiles: false };
        /// <summary>The action hands over to a tool of Windows.</summary>
        internal bool HandsOver => Item?.Action is CleanupAction.RunCommand or CleanupAction.Open;

        // ---- how it looks
        public ItemSymbol Icon => Heading ? null : IconAs(Lit);
        static ItemSymbol _keysSign;
        internal ItemSymbol IconAs(bool lit) => Keys ? _keysSign ??= ItemSymbol.Sign("IcCode", "Text2") : lit && Box >= 0 ? ItemSymbol.InBoxColor(Box) : ItemSymbol.ForPath(Path ?? @"C:\-", true);
        /// <summary>The place of its color among those of the boxes; below zero, none.</summary>
        internal int Box => Hue < 0 ? -1 : CleanMap.PlaceOf(Hue);
        public double BarShare => Heading ? 0 : QueueRow.Share(Bytes, Most);
        public Brush BarInk => Heading ? null : BarAs(Lit);
        internal Brush BarAs(bool lit) => ShareBars.BehindRows ? ShareBars.Box(lit ? Box : -1, Folder?.LastChange ?? 0) : null;
        // (the row's look has a line for what there is to say about an item: here a column does)
        public string Why => null;
        public Brush Ink => null;
    }
}
