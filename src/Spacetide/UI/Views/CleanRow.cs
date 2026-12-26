using System;
using System.ComponentModel;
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
        internal const string Builds = "Project build folders", Tools = "Bigger wins";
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

        public bool Heading => Item == null && Folder == null;
        public Geometry Sign => Heading ? Visuals.Icon(Folded ? "IcChevronRight" : "IcChevronDown") : null;
        public string Also => Heading ? Aside : null;

        // ---- what is known about it
        internal bool Cleans => Folder != null || Item?.Action is CleanupAction.CleanFolders or CleanupAction.EmptyRecycleBin;
        internal bool Suggested => Item is { Action: CleanupAction.CleanFolders, Risk: Risk.Safe };
        internal bool NeedsRights => Item is { NeedsAdmin: true } && !Admin;
        internal bool Review => Item?.Risk == Risk.Review;
        internal long Bytes => Heading ? Sum : Folder?.Reclaimable ?? Item.Bytes;
        internal long Files => Folder?.Files ?? Item?.Files ?? 0;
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
        public bool HasBox => Cleans && Bytes > 0;
        public bool CanMark => HasBox && !Blocked && !NeedsRights && !Measuring;
        /// <summary>Marked; null when only some of its folders are.</summary>
        public bool? Marked => !Wanted || !CanMark ? false : Part != null ? null : true;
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
        public string Name => Folder != null ? ProjectFolder(Folder.Path) : Words.Get(Item?.Title ?? Group);
        public override string ToString() => Name;

        /// <summary>"web-shop\node_modules": the project, whose name tells it from others, and the folder in it.</summary>
        static string ProjectFolder(string path)
        {
            string project = FileTree.NameIn(FileTree.FolderOf(path));
            return project.Length > 0 ? project + "\\" + FileTree.NameIn(path) : path;
        }

        public string Size => Measuring ? "…" : Bytes < 0 ? Heading ? "" : Format.Unknown :
            Bytes == 0 ? Heading ? "" : "0 B" : (Item?.FixedEstimate > 0 && Bytes == Item.FixedEstimate ? "~" : "") + Format.Bytes(Bytes);

        public string SizeTip => Folder == null || Folder.Total <= Folder.Reclaimable ? null :
            string.Format(Words.Get("{0} is hard-linked elsewhere and would not be freed"), Format.Bytes(Folder.Total - Folder.Reclaimable));

        // (what a measurement could not do, unless the row says it better already)
        string Problem => string.IsNullOrEmpty(Item?.Note) || Item.FixedEstimate > 0 ? null : Item.Note;

        public string Note => Heading || Folder != null ? null :
            Blocked ? Words.Get("Running") :
            NeedsRights && Cleans || Item.ShortOfRights ? Words.Get("Needs administrator") :
            Problem ?? (Review ? Words.Get("Review") : null);

        public string NoteTip => Heading || Folder != null ? null :
            Blocked ? string.Format(Words.Get("{0} is running. Close it to clean its cache."), Item.BlockingName) :
            NeedsRights && Cleans ? Problem ?? Words.Get("Needs administrator rights.") :
            Problem ?? (Review ? Words.Get("Review what will be removed.") : null);

        /// <summary>The note wants attention now: it keeps the row from being cleaned, or what is to go should be looked at first.</summary>
        public bool Mind => Blocked || Problem != null || NeedsRights && Cleans || Review && Marked != false;

        public string What => Heading ? Said :
            Folder != null ? Folder.LastChange > 0 ? string.Format(Words.Get("{0}, changed {1}"), Words.Get(Folder.Kind), Words.Age(Folder.LastChange)) : Words.Get(Folder.Kind) :
            Blocked && Item.Action == CleanupAction.CleanFolders ? string.Format(Words.Get("Close {0} to clean it"), Item.BlockingName) :
            Item.Action == CleanupAction.EmptyRecycleBin && Files > 0 ? ToolList.Say(Files, "1 item on all drives", "{0} items on all drives") :
            Words.Get(Item.Short);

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
                string about = Words.Get(Item.Description);
                if (Item.MinAge > TimeSpan.Zero) about = AgeRule + " " + about + " " + Words.Get("Includes files in subfolders. Old, empty subfolders may also be removed.");
                if (!string.IsNullOrEmpty(Item.FilePattern)) about += " " + string.Format(Words.Get("Only files matching {0} are deleted."), Item.FilePattern);
                // (a note of the measurement is longer than its column)
                return Problem == null ? about : about + " " + Problem;
            }
        }

        internal string AgeRule => string.Format(Words.Get("Only files created and last changed at least {0} hours ago are deleted."), Item.MinAge.TotalHours.ToString("0.##"));

        public string WhatTip => Heading ? Said : Item != null && What != Words.Get(Item.Short) ? What + "\n" + About : About;
        public string NameTip => Heading ? null : Name + "\n" + About + (Path == null ? "" : "\n" + Path);
        /// <summary>Its name, and what stands in brackets after it: "Compress Windows" and "(CompactOS)", which a narrow table leaves out.</summary>
        public string ShortName => Bracket < 0 ? Name : Name.Substring(0, Bracket).TrimEnd();
        public string InBrackets => Bracket < 0 ? null : Name.Substring(Bracket);
        int Bracket => Name.IndexOfAny(new[] { '(', '（' });

        /// <summary>What a click does with it; none where there is nothing to do.</summary>
        public string Act => Heading ? null :
            Folder != null ? Words.Get("Delete…") :
            Item.Command.Length > 0 ? Words.Get("Copy command") :
            Cleans && !Item.PreviewTempFiles && Bytes <= 0 && !Measuring ? null : Words.Get(Item.ActionLabel);

        public bool CanAct => (!Measuring || HandsOver) && !(Blocked && Item?.Action == CleanupAction.CleanFolders);
        public string ActTip => !CanAct || Shield ? NoteTip : Item?.Command is { Length: > 0 } command ? command : null;
        /// <summary>The action asks to start again as administrator first: it has the sign that Windows gives such buttons.</summary>
        public bool Shield => NeedsRights && Act != null && Item is { Action: CleanupAction.CleanFolders, PreviewTempFiles: false };
        /// <summary>The action hands over to a tool of Windows.</summary>
        internal bool HandsOver => Item?.Action is CleanupAction.RunCommand or CleanupAction.Open;

        // ---- how it looks
        public ItemSymbol Icon => Heading ? null : IconAs(Lit);
        internal ItemSymbol IconAs(bool lit) => lit && Box >= 0 ? ItemSymbol.InBoxColor(Box) : ItemSymbol.ForPath(Path ?? @"C:\-", true);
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
