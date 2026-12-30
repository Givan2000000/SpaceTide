using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>A line of a log: something SpaceTide did to files, or a scan.  Its texts are made as it is shown.</summary>
    internal abstract class LogEntry : FixedRow
    {
        internal DateTime When;

        // History keeps the recorded value for identity. Only show and search dates
        // that can also be used for a Windows file time.
        static readonly DateTime FirstDate = DateTime.FromFileTime(TimeSpan.TicksPerDay);
        protected static DateTime KnownDate(DateTime local) => local < FirstDate ? default : local;

        /// <summary>What it did, a place among the kinds of its log; and every kind it did some of, as bits.</summary>
        internal abstract int Kind { get; }
        internal virtual int Kinds => 1 << Kind;
        internal virtual long Bytes => -1;
        internal virtual TimeSpan? Took => null;
        /// <summary>What it is known by when the log is read again.</summary>
        internal abstract string Id { get; }

        public virtual ItemSymbol Icon => null;
        public abstract string Title { get; }
        public virtual string What => "";
        /// <summary>After it, what is not as it was asked for ("Stopped"), or has changed since ("Undone").</summary>
        public virtual string Note => "";
        public virtual string NoteInk => "Text2";
        // (no blanks behind the last word: a row with room for its words alone would cut them)
        public string WhatBeside => Beside(What);
        public string NoteBeside => Beside(Note);
        static string Beside(string text) => text.Length == 0 ? "" : "  " + text;
        public abstract string Where { get; }
        public virtual string Result => "";
        public virtual string Status => "";
        /// <summary>The words of the row's own command; none, it cannot be undone.</summary>
        public virtual string Undo => null;
        /// <summary>What that does, or why it cannot be.</summary>
        internal virtual string UndoTip => null;

        /// <summary>Everything known of it, for the pane beside the list: what a line is about, and what it says.</summary>
        internal abstract IEnumerable<(string About, string Text, string Ink)> Facts();
        /// <summary>What there is to read besides, in place of a list of files.</summary>
        internal virtual string Said => null;
        /// <summary>Its files, each on its own; null where they were not recorded.</summary>
        internal virtual LogItems OpenItems(CancellationToken stop) => null;
        /// <summary>The folder it was about, for Open folder.</summary>
        internal virtual string Folder => null;
    }

    /// <summary>Where the entries of a log come from, and what is particular to it.  The page (<see cref="LogView"/>) is the same for each.</summary>
    internal abstract class LogSource
    {
        internal abstract string Key { get; }
        internal abstract string EmptyTitle { get; }
        internal abstract string EmptyText { get; }
        /// <summary>What an entry can be: its name in the filter, its colour in the chart and on the rows.</summary>
        internal abstract (string Name, string Ink)[] Kinds { get; }
        internal abstract string KindCaption { get; }
        /// <summary>How an entry can have ended, or what can be done about it: the choices of a second filter.</summary>
        internal abstract (string Name, Func<LogEntry, bool> Is)[] States { get; }
        internal abstract string StateCaption { get; }
        /// <summary>The columns only this log has.</summary>
        internal abstract string[] Columns { get; }

        /// <summary>Every entry, the newest first, as much of each as is known without opening its record.</summary>
        internal abstract List<LogEntry> List();
        /// <param name="known">The same entry as it was read before; null for a new one.</param>
        internal virtual void Read(LogEntry entry, LogEntry known, CancellationToken stop) { }
        /// <summary>What the search box can ask of an entry.</summary>
        internal abstract NameSearch.RowFacts Answers { get; }
        internal abstract bool Mentions(LogEntry entry, NameSearch.Query words, CancellationToken stop);
        /// <summary>An entry as the box asks it, by its title so far.</summary>
        protected static NameSearch.Row RowOf(LogEntry entry) =>
            new NameSearch.Row { Text = entry.Title, Size = entry.Bytes, Modified = entry.When == default ? 0 : entry.When.ToFileTime() };
        internal abstract string Count(int entries, bool of = false);
        /// <summary>What the entries of a day come to besides their number; null for nothing.</summary>
        internal virtual string Total(IEnumerable<LogEntry> entries) => null;
    }

    /// <summary>A row of the list: an entry, or the heading of a day.</summary>
    internal sealed class LogRow : FixedRow
    {
        /// <summary>How far the bar of the largest one goes, of the row's width.</summary>
        const double Reach = 0.4;

        readonly double _share;
        readonly string _ink;
        readonly bool _byDay;

        internal LogRow(LogEntry entry, int place, long largest, string ink, bool byDay)
        {
            (Entry, Place, _ink, _byDay) = (entry, place, ink, byDay);
            _share = entry.Bytes > 0 ? entry.Bytes / (double)Math.Max(1, largest) : 0;
        }

        internal LogRow(string day, string total, int place) => (Day, Total, Place) = (day, total, place);

        internal int Place { get; }
        public LogEntry Entry { get; }
        public string Day { get; }
        public string Total { get; }
        public bool IsDay => Day != null;
        public string SizeText => Entry == null || Entry.Bytes < 0 ? "" : Format.Bytes(Entry.Bytes);
        /// <summary>Under the heading of its day the time is enough.</summary>
        public string WhenText => Entry == null ? "" : Entry.When == default ? Words.Get("Date unavailable")
            : _byDay ? Format.Clock(Entry.When) : Format.ShortDay(Entry.When) + " " + Format.Clock(Entry.When);
        public string WhenTip => Entry == null || Entry.When == default ? null : Format.FullDay(Entry.When) + ", " + Format.Clock(Entry.When, seconds: true);
        public string TookText => Entry?.Took is TimeSpan took ? Format.Duration(took) : "";
        public double BarShare => _share * Reach;
        public double BarWithin => 0;
        public Brush BarInk => _ink != null && ShareBars.BehindRows ? ShareBars.Tint(_ink) : null;
        public override string ToString() => IsDay ? Day + ", " + Total : string.Join(", ", new[] { Entry.Title + " " + Entry.What, Entry.Note, SizeText, WhenText, Entry.Where }.Where(s => s.Trim().Length > 0));
    }

    /// <summary>A file of an action, in the pane beside the list.</summary>
    internal sealed class LogItemRow : FixedRow
    {
        const double Reach = 0.6;
        readonly LogItems.Item _item;
        readonly FileCategory _kind;
        readonly long _largest;

        internal LogItemRow(LogItems.Item item, bool back, long largest, int place)
        {
            (_item, IsBack, _largest, Place) = (item, back, Math.Max(1, largest), place);
            _kind = item.Folder ? FileCategory.Folder : FileTypes.OfPath(item.Path);
        }

        internal int Place { get; }
        internal bool IsBack { get; }
        public ItemSymbol Icon => _item.Path.Length == 0 ? ItemSymbol.Sign("IcAlert", "Warning") : ItemSymbol.ForPath(_item.Path, _item.Folder);
        public string Path => _item.Path;
        public string Other => _item.Other;
        public string Name => _item.Path.Length == 0 ? Words.Get("Record unavailable") : FileTree.NameIn(_item.Path);
        public string NewName => _item.Other.Length == 0 ? "" : FileTree.NameIn(_item.Other);
        public string SizeText => _item.Size < 0 ? "" : Format.Bytes(_item.Size);
        public string Folder => FileTree.FolderOf(_item.Path);
        public string NewFolder => _item.Other.Length == 0 ? "" : FileTree.FolderOf(_item.Other);
        public string Became => Words.Get(IsBack ? "Restored" : _item.Action);
        public double BarShare => _item.Size > 0 ? _item.Size / (double)_largest * Reach : 0;
        public double BarWithin => 0;
        public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, _kind) : null;
        public override string ToString() => Name;
    }
}
