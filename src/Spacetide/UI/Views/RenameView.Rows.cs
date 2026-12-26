using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The Rename page: the rows of its list, and what is said of each.
    public partial class RenameView
    {
        static string ModifiedText(long time) => Organizer.HasFileDate(time) ? Settings.Current.LastChange(time) : Words.Get("Unavailable");

        readonly HashSet<int> _undated = new HashSet<int>();

        /// <summary>Folders on screen whose own date the scan did not have (it has that of the newest thing in them): asked for, a
        /// screenful at a time.</summary>
        void AskDate(int index)
        {
            _undated.Add(index);
            if (_undated.Count > 1) return;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                var list = _list;
                var asked = _undated.Where(i => i < list.Count).ToArray();
                _undated.Clear();
                var paths = Array.ConvertAll(asked, i => list.Folders[list.Folder[i]].PathOf(list.Name[i]));
                var dates = await Task.Run(() => Array.ConvertAll(paths, path => { try { return Directory.GetLastWriteTimeUtc(path).ToFileTimeUtc(); } catch { return 0; } }));
                if (!ReferenceEquals(list, _list)) return;
                for (int k = 0; k < asked.Length; k++)
                    if (list.Modified[asked[k]] == 0) list.Modified[asked[k]] = Math.Max(1, dates[k]);   // (1: asked, and there is none)
                _shownVersion++;
                _rows?.Each(row => row.Refresh());
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>One row: what it shows is worked out when it is looked at, from the plan then on screen.</summary>
        sealed class Row : INotifyPropertyChanged
        {
            static readonly PropertyChangedEventArgs Everything = new PropertyChangedEventArgs(string.Empty);
            static readonly NamePart[] Nothing = new NamePart[0];

            readonly RenameView _page;
            /// <summary>The name it stands for, by its number in the list (-1: only for the folders over it), and its place among the rows.</summary>
            public readonly int Index, Position;
            int _madeFor = -1;
            NameLine _before, _after;
            ItemSymbol _icon;
            Geometry _stateIcon;
            string _stateInk, _stateWord, _why, _tip, _folder, _place, _changed, _kind;
            bool _filesInside;

            public Row(RenameView page, int index, int position)
            {
                _page = page;
                Index = index;
                Position = position;
            }

            public event PropertyChangedEventHandler PropertyChanged;

            public void Refresh() => PropertyChanged?.Invoke(this, Everything);

            /// <summary>The added folders whose names start here, and those after the last name that bring none.</summary>
            public FolderHead[] Above => _page.HeadsAt(Position);
            public FolderHead[] Below => Position == _page._rows.Count - 1 ? _page.HeadsAt(Position + 1) : null;
            public bool IsName => Index >= 0;

            public ItemSymbol Icon { get { Make(); return _icon; } }
            public NameLine Before { get { Make(); return _before; } }
            public NameLine After { get { Make(); return _after; } }
            public Geometry StateIcon { get { Make(); return _stateIcon; } }
            public string StateWord { get { Make(); return _stateWord; } }
            public string StateInk { get { Make(); return _stateInk; } }
            /// <summary>Under the name: why it stays as it is, where a word does not say it.</summary>
            public string Why { get { Make(); return _why; } }
            public string WhyInk => StateInk == "Muted" ? "Text2" : StateInk;
            /// <summary>The row itself where there is such a sentence, else null.</summary>
            public Row Reason => Why == null ? null : this;
            public bool FilesInside { get { Make(); return _filesInside; } }
            public string Tip { get { Make(); return _tip; } }
            public string Folder { get { Make(); return _folder; } }
            public string Place { get { Make(); return _place; } }
            public string Changed { get { Make(); return _changed; } }
            public string Kind { get { Make(); return _kind; } }
            public string Spoken { get { Make(); return _tip; } }
            public override string ToString()
            {
                var list = (_page._done == null ? null : _page._shown?.List) ?? _page._list;
                return IsName && Index < list.Count ? list.Name[Index] : "";
            }

            void Make()
            {
                if (_madeFor == _page._shownVersion) return;
                _madeFor = _page._shownVersion;
                var plan = _page._shown;
                if (_page._done == null && !ReferenceEquals(plan?.List, _page._list)) plan = null;
                var list = plan?.List ?? _page._list;
                int i = Index;
                _icon = null;
                _stateIcon = null;
                _stateInk = "Muted";
                _stateWord = _why = null;
                _filesInside = false;
                _tip = _folder = _place = _changed = _kind = "";
                _before = _after = new NameLine { Parts = Nothing };
                if (i < 0 || i >= list.Count) return;
                string name = list.Name[i], next = plan?.NewName[i];
                bool directory = list.IsDirectory(i);
                _kind = directory ? Words.Get("Folder") : Words.Get("File");
                var state = plan?.State[i] ?? FileState.Unchanged;
                var folder = list.Folders[list.Folder[i]];
                string path = folder.PathOf(name);
                _icon = IconOf(path, directory);
                _folder = _page._done != null ? _page._list.Folders[_page._list.Folder[i]].Path : folder.Path;
                _place = _page.PlaceOf(i, _folder);
                bool undated = directory && list.Modified[i] == 0 && ReferenceEquals(list, _page._list);
                _changed = undated ? "" : ModifiedText(list.Modified[i]);
                if (undated) _page.AskDate(i);
                string note = Say(state, plan?.Note[i], list, i, path);
                bool stays = state == FileState.Unchanged || state == FileState.Protected || state == FileState.Gone || state == FileState.Pending;
                if (next != null && !stays) Compare(name, next, directory, plan, note);
                else
                {
                    // nothing to compare: the name, and beside it the name again or in a few words why there is no other
                    string ink = state == FileState.Unchanged && _page._done == null || plan == null ? "Text" : "Muted";
                    _before = new NameLine { Parts = new[] { new NamePart { Text = name } }, Old = true, Ink = ink, KeepInView = true };
                    _after = new NameLine { Parts = note == null && plan != null ? new[] { new NamePart { Text = name } } : Nothing, Ink = "Muted",
                        Note = note, NoteInk = "Muted", KeepInView = true };
                }
                _tip = path + (next != null && !stays ? Environment.NewLine + "→ " + next : "") +
                    ((_why ?? note) is string more ? Environment.NewLine + more : "");
            }

            // A regular expression alone made it: each of its groups in a colour of its own, in the old name and where it
            // went in the new one; else what goes and what comes, letter by letter.
            void Compare(string name, string next, bool directory, RenamePlan plan, string note)
            {
                if (directory || plan?.Rules == null || !plan.Rules.Explain(name, next, out var gone, out var added))
                    NameDiff.Compare(name, next, out gone, out added);
                _before = new NameLine { Parts = gone, Old = true, Ink = "Text", KeepInView = true };
                _after = new NameLine { Parts = added, Ink = "Text", Note = note, NoteInk = _stateInk, KeepInView = true };
            }

            // The State column and the line under the name; gives the few words beside the new name.
            string Say(FileState state, string said, RenameList list, int i, string path)
            {
                void Sign(string icon, string ink)
                {
                    _stateIcon = Visuals.Icon(icon);
                    _stateInk = ink;
                }
                void Word(string word, string ink, string why = null)
                {
                    _stateWord = Words.Get(word);
                    _stateInk = ink;
                    _why = why;
                }
                switch (state)
                {
                    case FileState.Pending: return Words.Get("not checked yet");
                    case FileState.Ready: Sign("IcArrowRight", "Text2"); break;
                    case FileState.Numbered: Sign("IcArrowRight", "Warning"); return Words.Get("a number added: the name was taken");
                    case FileState.Taken: Word("Taken", "Warning"); return Words.Get("this name is taken");
                    case FileState.Ring: Word("Taken", "Warning", Words.Get("These names would swap. Rename one of them to a temporary name first.")); break;
                    case FileState.Invalid: Word("Not allowed", "DangerText", Sentence(RuleError(said))); break;
                    // a rule did not match it, as the file does not say what the rule asks: said quietly, as no change
                    case FileState.Unchanged when said != null: return string.Format(Words.Get("No change: {0}"), Reason(said));
                    case FileState.Unchanged when _page._done != null: return Words.Get("no change");
                    case FileState.Protected:
                        var kept = _page.Protection(list, i, path);
                        Word(kept.Word, "Muted", kept.Why);
                        _filesInside = kept.FilesInside;
                        return Words.Get("keeps its name");
                    // (an item SpaceTide itself removed - here or on another page - says what became of it)
                    case FileState.Gone:
                        Word("Gone", "Warning");
                        string why = list.Folders[list.Folder[i]].Why;
                        return RemovedHere.Of(path) is bool recycled ? Words.Get(recycled ? "moved to the Recycle Bin" : "deleted permanently")
                            : why != null ? Reason(why) : Words.Get("no longer there");
                    case FileState.Renamed: Sign("IcCheck", "Success"); return said == null ? null : Reason(said);
                    case FileState.Failed:
                        Word(Elevation.Lacks(said) ? Elevation.IsAdministrator ? "No access" : "Needs administrator" : "Failed", "DangerText",
                            Sentence(string.Format(Words.Get("not renamed: {0}"), Reason(said))));
                        break;
                }
                return null;
            }
        }

        internal static string Sentence(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpper(text[0]) + text.Substring(1).TrimEnd('.') + ".";

        /// <summary>The folder as the column shows it: under a heading of an added folder what is below that one.</summary>
        string PlaceOf(int i, string folder)
        {
            if (!ReferenceEquals(_headList, _list) || _list.AddedWith[i] == 0) return Below(folder);
            string above = _list.Added[_list.AddedWith[i] - 1].Path;
            return folder.Length > above.Length + 1 && PathScope.IsUnder(folder, above) ? folder.Substring(above.Length).TrimStart('\\') : "";
        }

        (Func<string, string> Files, Func<string, string> Folders) _protection;

        /// <summary>
        /// What keeps a name as it is: a word for the State column and the sentence under the row. The list only knows that it
        /// is kept, so the reason is asked for the rows on screen.
        /// </summary>
        (string Word, string Why, bool FilesInside) Protection(RenameList list, int i, string path)
        {
            if (_protection.Files == null) _protection = Protect();
            bool directory = list.IsDirectory(i);
            string why = directory ? _protection.Folders(path) : list.Folders[list.Folder[i]].Why ?? _protection.Files(path);
            if (!directory) return ("System", why == null ? Words.Get("Windows uses this file.") : Kept(why), false);
            if (ScanSet.IsDriveRoot(path)) return ("Drive", Words.Get("Choose “Rename drive…” in the menu of the drive to give it another name. The files on it can be renamed here."), true);
            if (SafetyReasons.Within(why, SafetyReasons.Installation) is string app)
                return ("App folder", string.Format(Words.Get("{0} is installed here. It would no longer start if this folder had another name."), app), false);
            if (SafetyReasons.Within(why, SafetyReasons.HoldsInstallation) is string inside)
                return ("App folder", string.Format(Words.Get("{0} is installed in this folder. It would no longer start if the folder had another name."), inside), false);
            if (why == null)
                return (list.Flags[i] & FileFlags.Link) != 0 ? ("Link", Words.Get("SpaceTide keeps linked folders at their original names."), false) :
                    (list.Flags[i] & FileFlags.CloudOnly) != 0 ? ("Cloud", Words.Get("The folder is only available in the cloud."), false) :
                    ("System", Words.Get("Windows marks this as a system folder."), false);
            return Safety.IsMainFolder(path) ? ("Main folder", Words.Get("Windows needs this folder's name. The files inside can be renamed."), true) : ("System", Kept(why), false);
        }

        // A reason that is a sentence is said as it is, one of a few words made one.
        internal static string Kept(string why) => why.EndsWith(".", StringComparison.Ordinal) ? SafetyReasons.Say(why, Words.Get) : Sentence(Reason(why));
    }
}
