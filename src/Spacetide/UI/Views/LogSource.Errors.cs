using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>What did not work, with the files it was about and the reasons.</summary>
    internal sealed class ErrorSource : LogSource
    {
        // by the page it happened on; what none of them names is of the app itself
        static readonly (string Name, string Ink, string Icon, string[] Pages)[] All =
        {
            ("Scans", "ItemInkAudio", "IcDrive", new[] { "home", "explore", "files", "types", "changes" }),
            ("Files", "ItemInkDocuments", "IcFolder", new[] { "commander", "compare" }),
            ("Copy / Move", "ItemInkArchives", "IcCopy", new[] { "copy" }),
            ("Rename", "ItemInkImages", "IcLabel", new[] { "rename" }),
            ("Delete", "DangerBrush", "IcTrash", new[] { "delete" }),
            ("Cleanup", "ItemInkVideo", "IcBroom", new[] { "clean" }),
            ("Duplicates", "Warning", "IcFiles", new[] { "dupes" }),
            ("Apps & games", "ItemInkApps", "IcApps", new[] { "apps" }),
            ("Recover", "ItemInkData", "IcUndo", new[] { "recover" }),
            ("Drive health", "ItemInkCode", "IcPulse", new[] { "drives" }),
            ("Other", "ItemInkSystem", "IcInfo", new string[0]),
        };
        static readonly ItemSymbol[] Signs = All.Select(kind => ItemSymbol.Sign(kind.Icon, kind.Ink)).ToArray();

        internal override string Key => "errors";
        internal override string EmptyTitle => Words.Get("No errors");
        internal override string EmptyText => Words.Get("What does not work appears here, with the files and the reasons.");
        internal override (string, string)[] Kinds { get; } = All.Select(kind => (Words.Get(kind.Name), kind.Ink)).ToArray();
        internal override string KindCaption => Words.Get("Tool");
        internal override string StateCaption => "";
        internal override (string, Func<LogEntry, bool>)[] States { get; } = new (string, Func<LogEntry, bool>)[0];
        internal override string[] Columns => new[] { "result" };
        internal override string Count(int entries, bool of = false) => ToolList.Count(entries, "error", "errors", of);

        internal override List<LogEntry> List() => ErrorLog.All().ConvertAll(error => (LogEntry)new Entry(error));

        internal override NameSearch.RowFacts Answers => NameSearch.RowFacts.Date | NameSearch.RowFacts.Path;
        internal override bool Mentions(LogEntry entry, NameSearch.Query words, CancellationToken stop)
        {
            bool Is(string path, string text)
            {
                var row = RowOf(entry);
                (row.Folder, row.Name, row.Text) = (path, FileTree.NameIn(path), text);
                return NameSearch.Matches(row, words);
            }
            string said = entry.Title + "\n" + ((Entry)entry).Error.Text;
            var files = ((Entry)entry).Error.Files;
            return files.Length == 0 ? Is("", said) : files.Any(file => Is(file.Path, file.Path + "\n" + said + "\n" + file.Reason));
        }

        internal sealed class Entry : LogEntry
        {
            internal readonly ErrorLog.Entry Error;

            internal Entry(ErrorLog.Entry error)
            {
                (Error, When) = (error, KnownDate(error.When.ToLocalTime()));
                int kind = Array.FindIndex(All, known => known.Pages.Contains(error.Page));
                Kind = kind < 0 ? All.Length - 1 : kind;
            }

            internal override string Id => Error.Id;
            internal override int Kind { get; }
            public override ItemSymbol Icon => Signs[Kind];
            public override string Title => Words.Get(Error.Page == CompareView.Page ? "Compare 2 folders" : All[Kind].Name);
            string First => Error.Files.Length == 0 ? "" : Error.Files[0].Path;
            public override string Where => First.Replace("\n", ", ") + (Error.Count > 1 && First.Length > 0 ? ", " + string.Format(Words.Get("and {0} more"), (Error.Count - 1).ToString("N0")) : "");
            /// <summary>What was said; of a single file the reason, too.</summary>
            public override string Result => Error.Files.Length == 1 && Error.Files[0].Reason.Length > 0 ? Error.Text.Replace("\n", " ").TrimEnd('.', '。', '।', '۔') + ": " + Error.Files[0].Reason : Error.Text.Replace("\n", " ");
            public override string NoteInk => "Warning";

            internal override string Said => Error.Text + string.Concat(Error.Files.Select(file => "\n\n" + string.Join("\n", new[] { file.Path, Words.Sentence(file.Reason) }.Where(line => line.Length > 0)))) +
                (Error.Count > Error.Files.Length && Error.Files.Length > 0 ? "\n\n" + string.Format(Words.Get("… and {0} more."), (Error.Count - Error.Files.Length).ToString("N0")) : "");
            internal override string Folder => First.Length > 2 && First.IndexOf('\n') < 0 ? ScanSet.IsDriveRoot(First) ? First : FileTree.FolderOf(First) : null;

            internal override IEnumerable<(string About, string Text, string Ink)> Facts()
            {
                if (Error.Count > 0) yield return ("Files", Error.Count.ToString("N0"), null);
            }
        }
    }
}
