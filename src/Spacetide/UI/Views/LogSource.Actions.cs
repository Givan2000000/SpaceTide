using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>What SpaceTide did to files: copies, moves, renames, what was removed, made, stored in another way and brought back.</summary>
    internal sealed class ActionSource : LogSource
    {
        internal enum Did { Copied, Moved, Renamed, Recycled, Deleted, Linked, Restored, Emptied, Created, Compressed, Uninstalled }

        static readonly (string Name, string Ink, string Icon)[] All =
        {
            ("Copied", "ItemInkAudio", "IcCopy"), ("Moved", "ItemInkDocuments", "IcArrowRight"), ("Renamed", "ItemInkArchives", "IcLabel"),
            ("Recycled", "Warning", "IcTrash"), ("Deleted permanently", "DangerBrush", "IcTrash"), ("Replaced with links", "ItemInkImages", "IcLink"),
            ("Restored", "ItemInkData", "IcUndo"), ("Emptied Recycle Bin", "ItemInkSystem", "IcBroom"),
            ("Created", "Success", "IcPlus"), ("Compressed", "ItemInkApps", "IcCompress"), ("Uninstalled", "ItemInkCode", "IcApps"),
        };
        static readonly ItemSymbol[] Signs = All.Select(kind => ItemSymbol.Sign(kind.Icon, kind.Ink)).ToArray();
        static readonly ItemSymbol NoRecord = ItemSymbol.Sign("IcAlert", "Warning");

        internal override string Key => "log";
        internal override string EmptyTitle => Words.Get("Nothing done yet");
        internal override string EmptyText => Words.Get("What SpaceTide changes on your drives will appear here.");
        internal override (string, string)[] Kinds { get; } = All.Select(kind => (Words.Get(kind.Name), kind.Ink)).ToArray();
        internal override string KindCaption => Words.Get("Action");
        internal override string StateCaption => Words.Get("Undo");
        internal override (string, Func<LogEntry, bool>)[] States { get; } =
        {
            (Words.Get("Can be undone"), entry => entry.Undo != null), (Words.Get("Already undone"), entry => ((Entry)entry).AllBack),
            (Words.Get("Cannot be undone"), entry => entry.Undo == null && !((Entry)entry).AllBack),
        };
        internal override string[] Columns => new[] { "size", "undo", "took" };
        internal override string Count(int entries, bool of = false) => ToolList.Count(entries, "action", "actions", of);

        internal override List<LogEntry> List() => ActionLog.All().ConvertAll(action => (LogEntry)new Entry(action));

        internal override void Read(LogEntry entry, LogEntry known, CancellationToken stop)
        {
            var row = (Entry)entry;
            ActionLog.Read(row.Action, ((Entry)known)?.Action, stop);
            if (known is Entry previous && row.Action.Removal != null && ReferenceEquals(row.Action.Removal, previous.Action.Removal))
                row.MissingFromBin = previous.MissingFromBin;
        }

        internal override NameSearch.RowFacts Answers => NameSearch.RowFacts.File;
        internal override bool Mentions(LogEntry entry, NameSearch.Query words, CancellationToken stop) => ActionLog.Mentions(((Entry)entry).Action, words, RowOf(entry), stop);

        internal override string Total(IEnumerable<LogEntry> entries)
        {
            // (what was put back is not deleted)
            long bytes = entries.Where(e => (Did)e.Kind is Did.Recycled or Did.Deleted or Did.Emptied or Did.Uninstalled && e.Bytes > 0 && !((Entry)e).AllBack)
                .Sum(e => Math.Max(0, e.Bytes - (((Entry)e).Action.Removal?.RestoredBytes ?? 0)));
            return bytes == 0 ? null : string.Format(Words.Get("{0} deleted"), Format.Bytes(bytes));
        }

        /// <summary>The folder a move by Copy / Move or by Paste went to; null for every other run.</summary>
        internal static string MovedTo(OrganizeRun.Run run) =>
            run.Title.StartsWith(OrganizeRun.MovedTo, StringComparison.Ordinal) ? run.Title.Substring(OrganizeRun.MovedTo.Length) : null;

        internal sealed class Entry : LogEntry, INotifyPropertyChanged
        {
            internal readonly LoggedAction Action;
            public event PropertyChangedEventHandler PropertyChanged;
            bool _missing;
            internal bool MissingFromBin
            {
                get => _missing;
                set
                {
                    if (_missing == value) return;
                    _missing = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Undo)));
                }
            }
            internal Entry(LoggedAction action) => (Action, When) = (action, KnownDate(action.When));

            internal override string Id => Action.Record == null ? "copy " + Action.When.Ticks : Path.GetFileNameWithoutExtension(Action.Record);

            Did Done => Action.Copy != null ? Action.Copy.Move ? Did.Moved : Did.Copied
                : Action.Run != null ? Action.Run.Kind == OrganizeRun.RunKind.Rename ? Did.Renamed : Did.Moved
                : Action.Removal is not FileHistory.Removal run ? Did.Emptied
                : run.Recovered > 0 ? Did.Restored
                : run.Items == 0 ? run.Entries > 0 ? Did.Deleted : run.App != null ? Did.Uninstalled : Did.Emptied
                : run.Created > 0 ? Did.Created : run.Stored > 0 ? Did.Compressed
                : run.Linked > run.Recycled + run.Deleted ? Did.Linked
                : run.Deleted + run.Damaged > run.Recycled ? Did.Deleted : Did.Recycled;

            internal override int Kind => (int)Done;
            bool Unknown => Action.Removal?.Unknown == true;

            internal override int Kinds
            {
                get
                {
                    int kinds = 1 << Kind;
                    if (Action.Removal is not FileHistory.Removal run) return kinds;
                    if (run.Unknown) return 0;
                    void Some(bool did, Did what) { if (did) kinds |= 1 << (int)what; }
                    Some(run.Recycled > 0, Did.Recycled);
                    Some(run.Deleted + run.Damaged + run.Entries > 0, Did.Deleted);
                    Some(run.Linked > 0, Did.Linked);
                    Some(run.Emptied, Did.Emptied);
                    return kinds;
                }
            }

            // (how much was in folders that were moved whole is not recorded)
            internal override long Bytes => Action.Copy is { } copy ? copy.Move && copy.Folders > 0 ? -1 : copy.Bytes
                : Action.Run != null ? Done == Did.Moved && Action.Run.Bytes > 0 ? Action.Run.Bytes : -1
                : Action.Removal?.Bytes > 0 ? Action.Removal.Bytes : -1;

            internal override TimeSpan? Took => Action.Copy?.Took ?? Action.Run?.Took ?? Action.Removal?.Took;

            int Items => Action.Run != null ? Action.Run.Files + Action.Run.Folders : Action.Removal?.Items ?? 0;

            public override ItemSymbol Icon => Unknown ? NoRecord : Signs[Kind];
            public override string Title => Words.Get(Unknown ? "File changes missing from log" : Done == Did.Compressed ? Action.Removal.Storage : All[Kind].Name);

            public override string What
            {
                get
                {
                    // (folders moved whole count beside the files; those a copy made hold the files it counts)
                    if (Action.Copy is { } copy) return copy.Move ? ToolList.Items(copy.Files + copy.Folders, copy.Folders)
                        : copy.Files > 0 || copy.Folders == 0 ? ToolList.Count(copy.Files, "file", "files") : ToolList.Count(copy.Folders, "folder", "folders");
                    if (Action.Run != null) return Action.Run.Unavailable ? "" : Items == 0 ? Words.Get("Folder cleanup") : ToolList.Items(Items, Action.Run.Folders);
                    if (Action.Removal?.App is string app) return app;
                    string items = Items == 0 ? Action.Removal?.EmptiedItems > 0 ? ToolList.Count(Action.Removal.EmptiedItems, "item", "items") : "" : ToolList.Count(Items - Action.Removal.Damaged, "item", "items");
                    int entries = Action.Removal?.Entries ?? 0;
                    return entries == 0 ? items : (items.Length > 0 ? items + ", " : "") + ToolList.Count(entries, "registry entry", "registry entries");
                }
            }

            bool Stopped => Action.Copy?.Stopped ?? Action.Run?.Stopped ?? Action.Removal?.Stopped ?? false;
            bool Cut => Stopped || Action.Copy is { } copy && (copy.Failed > 0 || copy.Kept > 0) || Action.Run?.Left > 0 || Action.Removal is { } run && (run.Left > 0 || run.Damaged > 0);
            /// <summary>How many of its items are where they were before.</summary>
            int Back => Action.Run?.Restored ?? Action.Removal?.Restored ?? 0;
            internal bool AllBack => Action.Run?.Undone == true || Action.Removal is { Recycled: > 0, Emptied: false } run &&
                run.Items == run.Recycled && run.Restored >= run.Recycled;

            public override string Note => AllBack ? Words.Get("Undone") : Back > 0 ? string.Format(Words.Get("{0} restored"), Back.ToString("N0"))
                : Stopped ? Words.Get("Stopped") : Cut ? Words.Get("Incomplete") : Action.Run?.Unavailable == true || Unknown ? Words.Get("Record unavailable") : "";
            public override string NoteInk => !AllBack && Back == 0 && Cut ? "Warning" : "Text2";

            /// <summary>How many Undo would put back; -1 where that is not known, 0 where there is nothing to undo.</summary>
            internal int Undoable => Action.Run != null ? Action.Run.Undone || Action.Run.Unavailable ? 0 : Items == 0 ? -1 : Items - Back
                : Action.Removal != null && !MissingFromBin ? Math.Max(0, Action.Removal.Recycled - Back) : 0;

            public override string Undo => Undoable == 0 ? null : Back > 0 && Undoable > 0 ? string.Format(Words.Get("Undo {0} left…"), Undoable.ToString("N0")) : Words.Get("Undo…");

            internal override string UndoTip => Words.Get(
                Undo != null ? Action.Run != null ? "Each item gets its original name and location back. SpaceTide reports any it skips."
                    : "Items return to their original locations. If a name is already in use, that item stays in the Recycle Bin."
                : MissingFromBin ? "No longer in the Recycle Bin"
                : AllBack ? "Everything is back where it was"
                : Action.Run != null || Action.Copy?.Move == true || Unknown ? Action.Copy?.UndoDisabled == true ? "Undo was off" : "Undo record unavailable"
                : Action.Removal is { } run && (run.Deleted + run.Damaged > 0 || run.Emptied && Items == 0) ? "Permanent deletion cannot be undone."
                : "Undo is for what was moved, renamed or recycled.");

            internal override string Folder => Action.Copy?.Target ?? Action.Run?.ToFolder ?? Action.Removal?.Folder;

            public override string Where
            {
                get
                {
                    if (Action.Copy != null) return From(FileTree.FolderOf(Action.Copy.Source), Action.Copy.Target);
                    if (Action.Run != null) return From(Action.Run.Folder ?? Rest(Action.Run.From), Action.Run.ToFolder ?? Rest(Action.Run.To));
                    if (Action.Removal == null || Items == 0) return "";
                    return Action.Removal.Folder ?? Rest(Action.Removal.First);
                }
            }

            /// <summary>Items on several drives have no folder in common: the first of them stands for all.</summary>
            string Rest(string first) => first == null ? "" : Items > 1 ? string.Format(Words.Get("{0} + {1} more"), first, (Items - 1).ToString("N0")) : first;

            static string From(string from, string to) => string.IsNullOrEmpty(from) || string.Equals(from.TrimEnd('\\'), to?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ? to ?? ""
                : string.IsNullOrEmpty(to) ? from : from + "  \u2192  " + to;

            /// <summary>What was done, for a question about it: "Recycled 10 items".</summary>
            internal string Named => Action.Removal is { Recycled: > 0 } run && run.Recycled != Items
                ? Words.Get("Recycled") + " " + ToolList.Count(run.Recycled, "item", "items") +
                    (run.Deleted + run.Damaged > 0 ? ". " + Words.Get("Permanent deletion cannot be undone.") : "")
                : (Title + " " + What).Trim();

            internal override IEnumerable<(string About, string Text, string Ink)> Facts()
            {
                string N(long n) => n.ToString("N0");
                if (Action.Copy is Core.Copy.CopyHistory.Entry copy)
                {
                    yield return ("Done with", Words.Get(copy.Origin switch { "paste" or "explorer" => "File Explorer", "handed" => "Another file manager", "explore" => "Disk usage",
                        "commander" or Core.Copy.CopyHistory.Archive or Core.Copy.CopyHistory.Server => "File manager", _ => "Copy / Move" }), null);
                    if (copy.Source.Length > 0) yield return ("Source", copy.Items > 1 ? string.Format(Words.Get("{0} + {1} more"), copy.Source, N(copy.Items - 1)) : copy.Source, null);
                    yield return ("Destination", copy.Target, null);
                    if (copy.Bytes > 0 && copy.Took.TotalSeconds >= 0.05) yield return ("Speed", Format.Bytes((long)(copy.Bytes / copy.Took.TotalSeconds)) + "/s", null);
                    if (copy.Files > 0 && copy.Folders > 0) yield return ("Folders", N(copy.Folders), null);
                    if (copy.Replaced > 0) yield return ("Replaced", ToolList.Count(copy.Replaced, "file", "files"), null);
                    if (copy.Skipped > 0) yield return ("Left alone", ToolList.Count(copy.Skipped, "file", "files"), null);
                    if (copy.Kept > 0) yield return ("Not removed", ToolList.Count(copy.Kept, "original", "originals"), "Warning");
                    if (copy.Failed > 0) yield return ("Failed", ToolList.Count(copy.Failed, "item", "items"), "DangerText");
                    if (copy.Stopped) yield return ("Result", Words.Get("Stopped before it was finished"), "Warning");
                    if (copy.Verified) yield return ("Checked", Words.Get("Each copy was read again and compared"), null);
                    if (copy.SkippedMoveFlush) yield return ("Checked", Words.Get("Without waiting for the drive to confirm each write"), null);
                    if (!copy.Move) yield return ("Undo", Words.Get("Undo is for what was moved, renamed or recycled."), null);
                    else if (Action.Run == null) yield return ("Undo", Words.Get(copy.UndoDisabled ? "Undo was off" : "Undo record unavailable"), null);
                }
                else if (Action.Run != null)
                {
                    yield return ("Done with", Words.Get(Done == Did.Renamed ? "Rename" : "Move and sort files"), null);
                    // (named in the language of its day; a rename's title says no more than the entry itself)
                    if (Done == Did.Moved && MovedTo(Action.Run) == null && Action.Run.Title != LogView.TitleOf(Action.Run)) yield return ("Task", Action.Run.Title, null);
                    if (Done == Did.Moved && Action.Run.Folder != null) yield return ("Source", Action.Run.Folder, null);
                    if (Action.Run.ToFolder != null) yield return (Done == Did.Moved ? "Destination" : "Where", Action.Run.ToFolder, null);
                    if (Action.Run.Stopped) yield return ("Result", Words.Get("Stopped before it was finished"), "Warning");
                    if (Action.Run.Left > 0) yield return (Done == Did.Moved ? "Not moved" : "Not renamed", ToolList.Count(Action.Run.Left, "item", "items"), "Warning");
                }
                else if (Action.Removal is FileHistory.Removal run)
                {
                    if (run.Source.Length > 0) yield return ("Done with", Words.Get(run.Source switch { "Files" => "Disk usage", "commander" => "File manager", _ => run.Source }), null);   // (the tool, as its page is called)
                    if (run.Folder != null) yield return ("Where", run.Folder, null);
                    if (run.Recycled > 0 && run.Recycled != Items) yield return ("Recycled", ToolList.Count(run.Recycled, "item", "items"), null);
                    if (run.Deleted > 0) yield return ("Deleted", ToolList.Count(run.Deleted, "item", "items") + ". " + Words.Get("This cannot be undone."), "DangerText");
                    if (run.Method != null)
                    {
                        yield return ("Method", MethodOf(run.Method), null);
                        if (run.Method.EndsWith(" verified", StringComparison.Ordinal)) yield return ("Checked", Words.Get("The final write is verified"), null);
                    }
                    if (run.Stopped) yield return ("Result", Words.Get("Stopped before it was finished"), "Warning");
                    if (run.Left > 0) yield return (run.Stored > 0 ? "Left alone" : run.Recycled > run.Deleted ? "Not moved" : "Not deleted",
                        Items == 0 ? ToolList.Count(run.Left, "item", "items") : ToolList.Count(run.Left, "file", "files"), "Warning");
                    if (run.Freed != 0) yield return ("Size on disk", string.Format(Words.Get(run.Freed > 0 ? "{0} freed" : "{0} added"), Format.Bytes(Math.Abs(run.Freed))), null);
                    if (run.Damaged > 0) yield return ("Partly overwritten", run.Damaged > 1 ? string.Format(Words.Get("{0} + {1} more"), FileTree.NameIn(run.FirstDamaged), N(run.Damaged - 1)) : FileTree.NameIn(run.FirstDamaged), "DangerText");
                    if (run.Linked > 0 && run.Linked != Items) yield return ("Replaced with links", ToolList.Count(run.Linked, "file", "files"), null);
                    if (run.Emptied && Items > 0) yield return ("Recycle Bin", Words.Get("Emptied") + (run.EmptiedItems > 0 ? ", " + ToolList.Count(run.EmptiedItems, "item", "items") : ""), null);
                    if (run.Entries > 0) yield return ("Registry", ToolList.Count(run.Entries, "registry entry", "registry entries"), null);
                    if (run.Backup != null) yield return ("Backup", run.Backup, null);
                }
                if (!MissingFromBin && (Undoable != 0 || Back > 0))
                    yield return ("Undo", AllBack ? Words.Get("Everything is back where it was") : Undoable == 0 ? Note : Back > 0
                        ? string.Format(Words.Get("{0} restored, {1} left"), N(Back), N(Undoable)) : Words.Get("Puts everything back where it was"), AllBack ? "Success" : null);
            }

            /// <summary>The method as Delete offers it, from its record ("Zero 3 verified").</summary>
            static string MethodOf(string record)
            {
                var parts = record.Split(' ');
                string name = Words.Get(parts[0] switch
                {
                    "Zero" => "Overwrite with zeros", "Random" => "Overwrite with random data", "ThreePass" => "DoD-style (3 passes)",
                    "SevenPass" => "Alternating (7 passes)", "Gutmann" => "Gutmann (35 passes)", _ => record,
                });
                return parts[0] is "Zero" or "Random" && parts.Length > 1 && parts[1] != "1" ? name + ", " + parts[1] + "×" : name;
            }

            internal override string Said => Action.Record == null ? Words.Get("A copy is recorded as a whole, not file by file.") : null;

            internal override LogItems OpenItems(CancellationToken stop) => Action.Record == null || Items == 0 ? null : new LogItems(Action, stop);
        }
    }
}
