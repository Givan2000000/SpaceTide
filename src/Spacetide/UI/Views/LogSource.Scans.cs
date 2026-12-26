using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>What SpaceTide looked at: scans, refreshes, and the searches of the other pages.</summary>
    internal sealed class ScanSource : LogSource
    {
        static readonly (string Name, string Ink, string Icon, string[] Recorded)[] All =
        {
            ("Scans", "ItemInkAudio", "IcDrive", new string[0]),   // and whatever is not named below
            ("Refreshes", "ItemInkSystem", "IcRefresh", new[] { "Scan refresh", "Check saved scan", "Background drive check" }),
            (ScanHistory.Scheduled, "ItemInkArchives", "IcCalendar", new[] { ScanHistory.Scheduled }),
            ("Duplicates", "ItemInkImages", "IcCopy", new[] { "Duplicate search", "Index locations for duplicates" }),
            ("Recover", "ItemInkData", "IcUndo", new[] { "Look for deleted files", "Check deleted files", "Free-space search" }),
            ("Drive health", "ItemInkCode", "IcPulse", new[] { "Read drive health", "Drive speed test" }),
            ("Cleanup", "ItemInkVideo", "IcBroom", new[] { "Measure cleanup items", "Find project build folders" }),
        };
        static readonly ItemSymbol[] Signs = All.Select(kind => ItemSymbol.Sign(kind.Icon, kind.Ink)).ToArray();
        internal static readonly int ScheduledKind = Array.FindIndex(All, kind => kind.Name == ScanHistory.Scheduled);

        internal override string Key => "scans";
        internal override string EmptyTitle => Words.Get("No scans yet");
        internal override string EmptyText => Words.Get("Each scan, search and drive check appears here with its time and its result.");
        internal override (string, string)[] Kinds { get; } = All.Select(kind => (Words.Get(kind.Name), kind.Ink)).ToArray();
        internal override string KindCaption => Words.Get("Kind");
        internal override string StateCaption => Words.Get("Status");
        internal override (string, Func<LogEntry, bool>)[] States { get; } =
        {
            (Words.Get("Completed"), entry => ((Entry)entry).Ended == Ending.Well), (Words.Get("Stopped or incomplete"), entry => ((Entry)entry).Ended == Ending.Early),
            (Words.Get("Failed"), entry => ((Entry)entry).Ended == Ending.Badly),
        };
        internal override string[] Columns => new[] { "result", "status" };
        internal override string Count(int entries) => ToolList.Count(entries, "entry", "entries");

        internal override List<LogEntry> List() => ScanHistory.Read(0, int.MaxValue).ConvertAll(scan => (LogEntry)new Entry(scan));

        internal override NameSearch.RowFacts Answers => NameSearch.RowFacts.Date | NameSearch.RowFacts.Path;
        internal override bool Mentions(LogEntry entry, NameSearch.Query words, CancellationToken stop)
        {
            var row = RowOf(entry);
            row.Folder = ((Entry)entry).Scan.Target ?? "";
            row.Name = FileTree.NameIn(row.Folder);
            row.Text = string.Join("\n", row.Folder, entry.Title, entry.Where, entry.Said, entry.Status);
            return NameSearch.Matches(row, words);
        }

        internal enum Ending { Well, Early, Badly, Open }

        internal sealed class Entry : LogEntry
        {
            internal readonly ScanHistory.Entry Scan;

            internal Entry(ScanHistory.Entry scan)
            {
                (Scan, When) = (scan, scan.Start);
                Kind = Math.Max(0, Array.FindIndex(All, kind => kind.Recorded.Contains(scan.Kind)));
            }

            internal override string Id => Scan.Start.Ticks + Scan.Kind + Scan.Target;
            internal override int Kind { get; }
            internal override TimeSpan? Took => Scan.Duration;

            internal Ending Ended => Scan.Status switch
            {
                "Stopped" or "Partial" or "Interrupted" => Ending.Early,
                "Failed" or "Unreadable" => Ending.Badly,
                "Running" => Ending.Open,
                _ => Ending.Well,
            };

            public override ItemSymbol Icon => Signs[Kind];
            public override string Title => Words.Get(Scan.Kind switch
            {
                null or "Drive or folder scan" => "Scan", "Scan refresh" => "Refresh", ScanHistory.Scheduled => "Scheduled scan", _ => Scan.Kind
            });
            public override string Where => Words.Get(ScanSet.Describe(Scan.Target ?? ""));
            public override string Status => Words.Get(Scan.Status);
            public override string NoteInk => Ended switch { Ending.Early => "Warning", Ending.Badly => "DangerText", Ending.Open => "Text", _ => "Text2" };
            /// <summary>The first line of what it says; the rest is in the pane beside the list.</summary>
            public override string Result => Said.Split('\n')[0];
            internal override string Said => Say(Scan.Detail, Words.Get);
            internal override string Folder => Scan.Target?.Length > 2 && Scan.Target[1] == ':' && Scan.Target.IndexOf('|') < 0 ? Scan.Target : null;

            internal override IEnumerable<(string About, string Text, string Ink)> Facts()
            {
                yield return ("Where", Where.Replace("|", ", "), null);
                yield return ("Status", Status, Ended == Ending.Well ? "Success" : NoteInk);
            }
        }

        // Sentences of a record that hold numbers: what stands in for {0}, {1} and {2} begins with a digit.
        static readonly (string Text, Regex Pattern)[] Counted = new[]
        {
            "{0} files in {1} folders, {2} on disk", "{0} folders could not be read", "{0} files could not be read", "1 set containing {0} files, {1} in extra copies",
            "{0} sets containing {1} files, {2} in extra copies", "{0} of {1} files checked", "{0} of {1} items",
            "{0} items", "{0} files", "{0} folders", "{0} drives",
        }.Select(text => (text, new Regex("^" + Regex.Replace(Regex.Escape(text), @"\\\{\d}", @"(\d.*?)") + "$", RegexOptions.CultureInvariant))).ToArray();

        /// <summary>What a record says of its run, in the reader's words.  Records are kept in English, because the
        /// language may be another one by the time they are read.</summary>
        internal static string Say(string detail, Func<string, string> say)
        {
            string Sentence(string text)
            {
                string said = say(text);
                if (said != text) return said;
                foreach (var (template, pattern) in Counted)
                {
                    var match = pattern.Match(text);
                    if (match.Success) return string.Format(say(template), match.Groups.Cast<Group>().Skip(1).Select(g => (object)g.Value).ToArray());
                }
                int label = text.IndexOf(": ", StringComparison.Ordinal);
                return label > 0 ? say(text.Substring(0, label)) + text.Substring(label) : text;   // "Read: 540.0 MB/s"
            }
            if (string.IsNullOrEmpty(detail)) return "";
            var lines = detail.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string whole = say(lines[i]);
                if (whole != lines[i]) { lines[i] = whole; continue; }
                var parts = lines[i].Split(new[] { ". " }, StringSplitOptions.None);
                string first = Sentence(parts[0]);
                if (first != parts[0]) lines[i] = string.Join(". ", parts.Skip(1).Select(Sentence).Prepend(first));   // (else a message of Windows' own, left whole)
            }
            return string.Join("\n", lines);
        }
    }
}
