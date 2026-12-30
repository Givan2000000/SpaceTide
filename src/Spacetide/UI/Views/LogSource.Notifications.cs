using System;
using System.Collections.Generic;
using System.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>Recent messages from this window. Keep only text, never buttons or their actions.</summary>
    internal sealed class NotificationSource : LogSource
    {
        const int Limit = 200;
        readonly Queue<LogEntry> _recent = new Queue<LogEntry>();
        long _next;

        internal override string Key => "notifications";
        internal override string EmptyTitle => Words.Get("Nothing to show");
        internal override string EmptyText => Words.Get("The last 200 messages are kept until you close SpaceTide.");
        internal override (string, string)[] Kinds { get; } = new[]
        {
            (Words.Get("Note"), "Text2"), (Words.Get("Done"), "Success"),
            (Words.Get("Warning"), "Warning"), (Words.Get("Failed"), "DangerBrush")
        };
        internal override string KindCaption => Words.Get("Type");
        internal override string StateCaption => "";
        internal override (string, Func<LogEntry, bool>)[] States => Array.Empty<(string, Func<LogEntry, bool>)>();
        internal override string[] Columns { get; } = new[] { "result" };
        internal override string Count(int entries, bool of = false) => ToolList.Count(entries, "item", "items", of);

        internal void Add(string page, string text, NoteKind kind)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (_recent.Count == Limit) _recent.Dequeue();
            _recent.Enqueue(new Entry(++_next, page, text, kind, Kinds[(int)kind].Item1));
        }

        internal void Clear() => _recent.Clear();

        // Both the toast and the list snapshot are made on the window thread.
        internal override List<LogEntry> List()
        {
            var entries = new List<LogEntry>(_recent);
            entries.Reverse();
            return entries;
        }

        internal override NameSearch.RowFacts Answers => NameSearch.RowFacts.Date;
        internal override bool Mentions(LogEntry entry, NameSearch.Query words, CancellationToken stop)
        {
            var row = RowOf(entry);
            row.Name = row.Text = entry.Title + "\n" + entry.Where + "\n" + entry.Said;
            return NameSearch.Matches(row, words);
        }

        sealed class Entry : LogEntry
        {
            internal Entry(long id, string page, string text, NoteKind kind, string title)
            {
                Id = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                When = DateTime.Now;
                Kind = (int)kind;
                Title = title;
                Where = page;
                Said = text;
                Result = text.Replace("\r", "").Replace('\n', ' ');
            }

            internal override string Id { get; }
            internal override int Kind { get; }
            public override string Title { get; }
            public override string Where { get; }
            public override string Result { get; }
            internal override string Said { get; }
            public override ItemSymbol Icon => (NoteKind)Kind switch
            {
                NoteKind.Done => ItemSymbol.Sign("IcCheck", "Success"),
                NoteKind.Problem => ItemSymbol.Sign("IcAlert", "Warning"),
                NoteKind.Failure => ItemSymbol.Sign("IcAlert", "DangerBrush"),
                _ => ItemSymbol.Sign("IcInfo", "Text2")
            };

            internal override IEnumerable<(string About, string Text, string Ink)> Facts()
            {
                yield return ("Page", Where, null);
            }
        }
    }
}
